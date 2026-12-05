using Impact.Server.Domain;
using Impact.Server.Persistence.Archive;
using Impact.Server.Persistence.ClientData;

namespace Impact.Server.Persistence;

public sealed record AdventureRoadCommit(CharacterInitialProfile Profile, AdventureRoadState State,
    bool Changed, ulong? GoldAfter);

// The caller owns its live scene gate and supplies a preflight/commit wrapper.
// The SQLite transaction changes only road selections and the shared currency
// ledger. Sending a snapshot occurs afterwards and never retries a committed debit.
public sealed class CharacterAdventureRoadStore(BusinessDatabaseTarget databasePath, ClientAdventureRoadCatalog catalog,
    PlayerWeaponResourceStore? weapons = null)
{
    internal BusinessDatabaseTarget DatabasePath => databasePath;

    public AdventureRoadCommit Reconcile(Character character, Action<AdventureRoadCommit, Action>? commitOwner = null)
        => Mutate(character, null, reset: false, commitOwner);

    public AdventureRoadCommit Learn(Character character, IReadOnlyList<uint> requested,
        Action<AdventureRoadCommit, Action> commitOwner, WeaponAttributePercentages? active = null)
        => Mutate(character, requested, reset: false, commitOwner, active);

    public AdventureRoadCommit Reset(Character character, Action<AdventureRoadCommit, Action> commitOwner,
        WeaponAttributePercentages? active = null) => Mutate(character, null, reset: true, commitOwner, active);

    private AdventureRoadCommit Mutate(Character character, IReadOnlyList<uint>? requested, bool reset,
        Action<AdventureRoadCommit, Action>? commitOwner, WeaponAttributePercentages? active = null)
    {
        if (databasePath.IsArchive && (databasePath.Assets is null || databasePath.Assets.Commands.CurrentExecution is null))
            return ArchiveMemoryOperation.Run(databasePath, character.AccountId, character.Id,
                () => Mutate(character, requested, reset, commitOwner, active));
        if (databasePath.Assets is { } assets)
        {
            AdventureRoadCommit? prepared = null;
            return assets.Mutate(character.AccountId, character.Id, source =>
            {
                var proposal = PlanMemory(source, character, requested, reset, active); prepared = proposal.Result; return proposal;
            }, commitMemory: accept => { if (commitOwner is null) accept(); else commitOwner(prepared!, accept); });
        }
        using var db = BusinessDatabase.OpenForCharacter(databasePath, character.Id);
        using var tx = db.BeginTransaction(deferred: false);
        BusinessDatabase.RequireOwner(db, tx, character.AccountId, character.Id);
        var before = CharacterProfilePersistence.Read(db, tx, character.Id)
            ?? throw new InvalidDataException("Adventure road requires initialized progress.");
        if (before.ClassMask != character.ClassId) throw new InvalidDataException("Adventure road class identity differs.");
        var planned = PlanState(before, requested, reset, cost => CharacterCurrencyStore.Debit(db, tx, character.Id, 1, cost));
        var definition = planned.Definition; var selected = planned.Selected; var changed = planned.Changed; var goldAfter = planned.Gold;
        if (changed)
        {
            CharacterProfilePersistence.Patch(db, tx, character.Id, new Dictionary<string, object?>
            {
                [nameof(CharacterInitialProfile.AdventureRoadNodes)] = selected
            });
        }
        var after = CharacterCurrencyStore.Hydrate(db, tx, character.Id, before with { AdventureRoadNodes = selected });
        if (weapons is not null && changed)
            after = weapons.RecalculateInTransaction(db, tx, character.AccountId, character.Id, active).Profile;
        var state = new AdventureRoadState(after.ClassMask, after.Level, selected,
            selected.Count == 0 ? 0 : definition.Budget(after.Level) - selected.Count, definition.Provenance);
        var result = new AdventureRoadCommit(after, state, changed, goldAfter);
        bool committed = false;
        void Commit()
        {
            if (committed) throw new InvalidOperationException("Adventure road transaction cannot commit twice.");
            tx.Commit();
            committed = true;
        }
        if (commitOwner is null) Commit();
        else commitOwner(result, Commit);
        if (!committed) throw new InvalidOperationException("Adventure road scene owner did not commit its transaction.");
        return result;
    }
    internal CharacterAssetMutation<AdventureRoadCommit> PlanMemory(CharacterAssetMutationContext source, Character character,
        IReadOnlyList<uint>? requested, bool reset, WeaponAttributePercentages? active)
    {
        var before = source.State.Profile;
        if (before.ClassMask != character.ClassId) throw new InvalidDataException("adventure-road-class-mismatch");
        var balances = before.ExtendedProperties.ToDictionary();
        var planned = PlanState(before, requested, reset, cost =>
        { var remaining = CharacterCurrencyStore.PreviewDebit(balances.GetValueOrDefault((ushort)1), cost); balances[1] = remaining; return remaining; });
        // Validation returns a detached list even for an exact replay. Preserve
        // the original fact object when no node changed, rather than turning
        // an idempotent request into another durable asset revision.
        var after = planned.Changed ? before with { AdventureRoadNodes = planned.Selected } : before;
        if (planned.Gold is not null) after = after with { ExtendedProperties = balances };
        var durable = weapons is not null && planned.Changed ? weapons.ProjectSnapshot(after, source.State.Inventory).Profile : after;
        var live = weapons is not null && planned.Changed ? weapons.ProjectSnapshot(durable, source.State.Inventory, active).Profile : durable;
        var state = new AdventureRoadState(live.ClassMask, live.Level, planned.Selected,
            planned.Selected.Count == 0 ? 0 : planned.Definition.Budget(live.Level) - planned.Selected.Count, planned.Definition.Provenance);
        return new(source.State.Inventory, durable, new(live, state, planned.Changed, planned.Gold)) { Changed = durable != before };
    }

    private (AdventureRoadDefinition Definition, IReadOnlyList<uint> Selected, bool Changed, ulong? Gold) PlanState(
        CharacterInitialProfile before, IReadOnlyList<uint>? requested, bool reset, Func<ulong, ulong> debit)
    {
        var definition = catalog.Get(before.ClassMask);
        var selected = definition.ValidateSelection(before.Level, before.AdventureRoadNodes);
        if (selected.Count == 0 && before.Level >= AdventureRoadDefinition.OpeningLevel)
            selected = Array.AsReadOnly(new[] { AdventureRoadDefinition.CenterPosition });
        ulong? goldAfter = null;
        if (requested is not null) selected = definition.Add(before.Level, selected, requested);
        if (reset && selected.Count > 1)
        {
            goldAfter = debit(catalog.ResetGold(before.Level));
            selected = Array.AsReadOnly(new[] { AdventureRoadDefinition.CenterPosition });
        }
        var changed = !before.AdventureRoadNodes.SequenceEqual(selected);
        return (definition, selected, changed, goldAfter);
    }

}
