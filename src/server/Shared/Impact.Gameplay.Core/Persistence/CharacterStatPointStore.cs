using Impact.Server.Domain;
using Impact.Server.Persistence.Archive;
using Impact.Server.Persistence.ClientData;

namespace Impact.Server.Persistence;

public sealed record StatPointCommit(CharacterInitialProfile Profile, bool AttributesChanged, ulong? GoldAfter);

public sealed class CharacterStatPointStore(BusinessDatabaseTarget databasePath, ClientCharacterGrowthCatalog growth,
    ClientResourceCatalog resources, PlayerWeaponResourceStore weapons)
{
    public CharacterInitialProfile Reconcile(Character character) => Mutate(character, null, 0, 0, 0, false, null).Profile;

    public StatPointCommit Allocate(Character character, byte side, byte first, byte second, byte third,
        Action<StatPointCommit, Action> commitOwner, WeaponAttributePercentages? active)
        => Mutate(character, side, first, second, third, false, commitOwner, active);

    public StatPointCommit Reset(Character character, byte side, Action<StatPointCommit, Action> commitOwner,
        WeaponAttributePercentages? active) => Mutate(character, side, 0, 0, 0, true, commitOwner, active);

    private StatPointCommit Mutate(Character character, byte? side, byte first, byte second, byte third,
        bool reset, Action<StatPointCommit, Action>? commitOwner, WeaponAttributePercentages? active = null)
    {
        if (side > 1) throw new InvalidDataException("stat-points-invalid-side");
        if (databasePath.IsArchive && (databasePath.Assets is null || databasePath.Assets.Commands.CurrentExecution is null))
            return ArchiveMemoryOperation.Run(databasePath, character.AccountId, character.Id,
                () => Mutate(character, side, first, second, third, reset, commitOwner, active));
        if (databasePath.Assets is { } assets)
        {
            StatPointCommit? prepared = null;
            return assets.Mutate(character.AccountId, character.Id, source =>
            {
                var proposal = PlanMemory(source, character, side, first, second, third, reset, active);
                prepared = proposal.Result; return proposal;
            }, commitMemory: accept => { if (commitOwner is null) accept(); else commitOwner(prepared!, accept); });
        }
        using var db = BusinessDatabase.OpenForCharacter(databasePath, character.Id);
        using var tx = db.BeginTransaction(deferred: false);
        BusinessDatabase.RequireOwner(db, tx, character.AccountId, character.Id);
        var before = CharacterProfilePersistence.Read(db, tx, character.Id)
            ?? throw new InvalidDataException("stat-points-profile-missing");
        if (before.ClassMask != character.ClassId) throw new InvalidDataException("stat-points-class-mismatch");
        var planned = PlanState(before, side, first, second, third, reset,
            cost => CharacterCurrencyStore.Debit(db, tx, character.Id, 1, cost));
        var after = planned.After; var attributesChanged = planned.AttributesChanged; var gold = planned.Gold;
        if (before.StatPoints != after.StatPoints)
        {
            CharacterProfilePersistence.Patch(db, tx, character.Id, new Dictionary<string, object?>
            {
                [nameof(CharacterInitialProfile.StatPoints)] = after.StatPoints
            });
        }
        after = CharacterCurrencyStore.Hydrate(db, tx, character.Id, after);
        if (attributesChanged) after = weapons.RecalculateInTransaction(db, tx, character.AccountId, character.Id, active).Profile;
        var result = new StatPointCommit(after, attributesChanged, gold);
        bool committed = false;
        void Commit()
        {
            if (committed) throw new InvalidOperationException("Stat points cannot commit twice.");
            tx.Commit();
            committed = true;
        }
        if (commitOwner is null) Commit();
        else commitOwner(result, Commit);
        if (!committed) throw new InvalidOperationException("Stat point scene owner did not commit.");
        return result;
    }
    internal CharacterAssetMutation<StatPointCommit> PlanMemory(CharacterAssetMutationContext source, Character character,
        byte? side, byte first, byte second, byte third, bool reset, WeaponAttributePercentages? active)
    {
        var before = source.State.Profile;
        if (side > 1 || before.ClassMask != character.ClassId) throw new InvalidDataException("stat-points-class-or-side-mismatch");
        var balances = before.ExtendedProperties.ToDictionary();
        var planned = PlanState(before, side, first, second, third, reset, cost =>
        { var remaining = CharacterCurrencyStore.PreviewDebit(balances.GetValueOrDefault((ushort)1), cost); balances[1] = remaining; return remaining; });
        var after = planned.Gold is null ? planned.After : planned.After with { ExtendedProperties = balances };
        var durable = planned.AttributesChanged ? weapons.ProjectSnapshot(after, source.State.Inventory).Profile : after;
        var live = planned.AttributesChanged ? weapons.ProjectSnapshot(durable, source.State.Inventory, active).Profile : durable;
        return new(source.State.Inventory, durable, new(live, planned.AttributesChanged, planned.Gold)) { Changed = durable != before };
    }

    private (CharacterInitialProfile After, bool AttributesChanged, ulong? Gold) PlanState(CharacterInitialProfile before,
        byte? side, byte first, byte second, byte third, bool reset, Func<ulong, ulong> debit)
    {
        var after = growth.ReconcileStatPoints(before);
        ulong? gold = null;
        if (side is { } group)
        {
            if (reset)
            {
                if ((group == 0 ? after.StatPoints.AttackUsed : after.StatPoints.DefenceUsed) != 0)
                {
                    // Current 140C79070 uses LevelRecord+208 for either PP reset as well as road reset.
                    var row = resources.GetByClientId("C_Level.ini", after.Level);
                    if (row.Count != 1 || row[0].Fields.Length != 102
                        || !ulong.TryParse(row[0].Fields[34], System.Globalization.NumberStyles.None,
                            System.Globalization.CultureInfo.InvariantCulture, out var cost))
                        throw new InvalidDataException($"C_Level client_key={after.Level}: stat-point-reset-cost-missing");
                    gold = debit(cost);
                }
                after = after with { StatPoints = after.StatPoints.Reset(group) };
            }
            else after = after with { StatPoints = after.StatPoints.Allocate(group, first, second, third) };
        }
        var attributesChanged = before.StatPoints.Damage != after.StatPoints.Damage
            || before.StatPoints.Critical != after.StatPoints.Critical || before.StatPoints.Speed != after.StatPoints.Speed
            || before.StatPoints.Hp != after.StatPoints.Hp || before.StatPoints.Defence != after.StatPoints.Defence
            || before.StatPoints.Dodge != after.StatPoints.Dodge;
        return (after, attributesChanged, gold);
    }

}
