using Impact.Server.Domain;
using Impact.Server.Persistence.Archive;
using Impact.Server.Persistence.ClientData;

namespace Impact.Server.Persistence
{
    public sealed record WeaponExpertCommit(CharacterInitialProfile Profile, bool Changed, ulong? GoldAfter);
    public sealed class CharacterWeaponExpertStore(BusinessDatabaseTarget database, ClientWeaponExpertCatalog catalog,
        ClientWeaponExpertEffectCatalog effects, PlayerWeaponResourceStore weapons, ClientAdventureRoadCatalog costs)
    {
        public WeaponExpertCommit Reconcile(Character character) => Mutate(character, null, null, false, 0, null, null);
        public WeaponExpertCommit Change(Character character, short branch, long now, Action<WeaponExpertCommit, Action> owner,
            WeaponAttributePercentages active) => Mutate(character, branch, null, false, now, owner, active);
        public WeaponExpertCommit Learn(Character character, IReadOnlyDictionary<uint, short> delta,
            Action<WeaponExpertCommit, Action> owner, WeaponAttributePercentages active)
            => Mutate(character, null, delta, false, 0, owner, active);
        public WeaponExpertCommit Reset(Character character, Action<WeaponExpertCommit, Action> owner, WeaponAttributePercentages active)
            => Mutate(character, null, null, true, 0, owner, active);

        private WeaponExpertCommit Mutate(Character character, short? selection, IReadOnlyDictionary<uint, short>? delta,
            bool reset, long now, Action<WeaponExpertCommit, Action>? owner, WeaponAttributePercentages? active)
        {
            if (database.IsArchive && (database.Assets is null || database.Assets.Commands.CurrentExecution is null))
                return ArchiveMemoryOperation.Run(database, character.AccountId, character.Id,
                    () => Mutate(character, selection, delta, reset, now, owner, active));
            if (database.Assets is { } assets)
            {
                WeaponExpertCommit? prepared = null;
                return assets.Mutate(character.AccountId, character.Id, source =>
                {
                    var proposal = PlanMemory(source, character, selection, delta, reset, now, active); prepared = proposal.Result; return proposal;
                }, commitMemory: accept => { if (owner is null) accept(); else owner(prepared!, accept); });
            }
            using var db = BusinessDatabase.OpenForCharacter(database, character.Id);
            using var tx = db.BeginTransaction();
            BusinessDatabase.RequireOwner(db, tx, character.AccountId, character.Id);
            var before = CharacterProfilePersistence.Read(db, tx, character.Id)
                ?? throw new InvalidDataException("weapon-expert-profile-missing");
            if (before.ClassMask != character.ClassId) throw new InvalidDataException("weapon-expert-class-mismatch");
            var planned = PlanState(before, selection, delta, reset, now,
                cost => CharacterCurrencyStore.Debit(db, tx, character.Id, 1, cost));
            var after = planned.After; var changed = planned.Changed; var gold = planned.Gold;
            if (changed) CharacterProfilePersistence.Patch(db, tx, character.Id,
                new Dictionary<string, object?> { [nameof(CharacterInitialProfile.WeaponExpert)] = after.WeaponExpert });
            after = changed ? weapons.RecalculateInTransaction(db, tx, character.AccountId, character.Id, active).Profile
                : CharacterCurrencyStore.Hydrate(db, tx, character.Id, after);
            var result = new WeaponExpertCommit(after, changed, gold);
            var committed = false;
            void Commit() { if (committed) throw new InvalidOperationException("weapon-expert-double-commit"); tx.Commit(); committed = true; }
            if (owner is null) Commit(); else owner(result, Commit);
            if (!committed) throw new InvalidOperationException("weapon-expert-owner-did-not-commit");
            return result;
        }

        internal CharacterAssetMutation<WeaponExpertCommit> PlanMemory(CharacterAssetMutationContext source, Character character,
            short? selection, IReadOnlyDictionary<uint, short>? delta, bool reset, long now, WeaponAttributePercentages? active)
        {
            var before = source.State.Profile;
            if (before.ClassMask != character.ClassId) throw new InvalidDataException("weapon-expert-class-mismatch");
            var balances = before.ExtendedProperties.ToDictionary();
            var planned = PlanState(before, selection, delta, reset, now, cost =>
            { var remaining = CharacterCurrencyStore.PreviewDebit(balances.GetValueOrDefault((ushort)1), cost); balances[1] = remaining; return remaining; });
            var after = planned.Gold is null ? planned.After : planned.After with { ExtendedProperties = balances };
            var durable = planned.Changed ? weapons.ProjectSnapshot(after, source.State.Inventory).Profile : after;
            var live = planned.Changed ? weapons.ProjectSnapshot(durable, source.State.Inventory, active).Profile : durable;
            return new(source.State.Inventory, durable, new(live, planned.Changed, planned.Gold)) { Changed = durable != before };
        }

        private (CharacterInitialProfile After, bool Changed, ulong? Gold) PlanState(CharacterInitialProfile before,
            short? selection, IReadOnlyDictionary<uint, short>? delta, bool reset, long now, Func<ulong, ulong> debit)
        {
            var state = catalog.Initialize(before.Level, before.ClassMask, before.WeaponExpert);
            if (selection is { } side) state = catalog.Select(before.Level, before.ClassMask, state, side, now, 10000, false, false);
            if (delta is not null) state = catalog.Learn(before.Level, before.ClassMask, state, delta);
            ulong? gold = null;
            if (reset)
            {
                if (before.Level < catalog.OpeningLevel || state.SelectedBranch < 0
                    || !state.Weapons.TryGetValue(before.ClassMask, out var routes))
                    throw new InvalidDataException("weapon-expert-reset-ineligible");
                if (routes[state.SelectedBranch].Allocation.Count != 0)
                {
                    // Current140CB3F90 reads the same current-level +208 reset fee.
                    gold = debit(costs.ResetGold(before.Level));
                    state = state.Replace(before.ClassMask, state.SelectedBranch,
                        routes[state.SelectedBranch] with { Allocation = new Dictionary<uint, ushort>() });
                }
            }
            var changed = state != before.WeaponExpert;
            var after = before with { WeaponExpert = state.Freeze() };
            effects.RequireLearnable(after);
            return (after, changed, gold);
        }
    }
}
