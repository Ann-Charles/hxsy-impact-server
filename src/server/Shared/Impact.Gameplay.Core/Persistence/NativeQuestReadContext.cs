using System.Collections.Frozen;
using Impact.Server.Persistence.Archive;
using Impact.Server.Domain;
using Impact.Server.Domain.Quests;

namespace Impact.Server.Persistence;

public sealed partial class NativeQuestStore
{
    // One caller-owned transaction, never shared across transactions/characters.
    // Only actual asset mutations invalidate inventory; local objective/status
    // changes update these facts in place and never reread them per mission.
    private sealed class QuestReadContext(NativeQuestStore store, BusinessConnection db, BusinessTransaction tx, long character,
        CharacterInitialProfile? initialProfile = null, InventorySnapshot? initialInventory = null)
    {
        private CharacterInitialProfile? profile = initialProfile;
        private InventorySnapshot? inventory = initialInventory;
        private Dictionary<uint, QuestProgress>? progress;
        private readonly Dictionary<uint, Dictionary<int, long>> counts = new();
        private Dictionary<uint, long>? owned;
        private IReadOnlySet<uint>? equipped;
        private bool weaponRead;
        private uint? weapon;
        private long? verifiedAccount;
        internal void RequireOwner(long account)
        {
            if (verifiedAccount == account) return;
            if (verifiedAccount is not null) throw new InvalidDataException("Quest transaction account differs.");
            BusinessDatabase.RequireOwner(db, tx, account, character);
            verifiedAccount = account;
        }
        internal CharacterInitialProfile Profile => profile ??= ReadProfile(db, tx, character);
        internal InventorySnapshot Inventory => inventory ??= InventoryStore.ReadSnapshot(db, tx, character);
        internal IReadOnlyList<QuestProgress> Progress => (progress ??= ReadProgress(db, tx, character).ToDictionary(p => p.MissionId)).Values.ToArray();
        internal IReadOnlyDictionary<uint, long> Owned => owned ??= OwnedItems(Inventory);
        internal void ReloadInventory() { inventory = null; owned = null; equipped = null; }
        internal void Update(QuestProgress current) { _ = Progress; progress![current.MissionId] = current; }
        internal void EnsureCounts(IEnumerable<uint> missions)
        {
            var missing = missions.Distinct().Where(m => !counts.ContainsKey(m)).ToArray();
            if (missing.Length == 0) return;
            foreach (var mission in missing) counts.Add(mission, new());
            using var command = Command(db, tx, character, "");
            var parameters = missing.Select((mission, index) =>
            {
                var name = "@mission" + index;
                command.Parameters.AddWithValue(name, (long)mission); return name;
            }).ToArray();
            command.CommandText = $"SELECT mission_id,source_slot,count FROM character_quest_objectives WHERE character_id=@character AND mission_id IN ({string.Join(',', parameters)});";
            using var rows = command.ExecuteReader();
            while (rows.Read()) counts[checked((uint)rows.GetInt64(0))].Add(rows.GetInt32(1), rows.GetInt64(2));
        }
        internal Dictionary<int, long> Counts(uint mission) { EnsureCounts([mission]); return counts[mission]; }
        internal QuestNativeFacts Facts(uint mission, bool requireEnchants = true, bool weaponIdentity = false, bool acceptanceOnly = false)
        {
            if (requireEnchants && store.NeedsEnchantFacts(mission) && store.enchantFacts is not { IsComplete: true })
                throw new InvalidDataException($"mission={mission}: complete authoritative Buff facts are unavailable.");
            // These mapped objectives are the only consumers of inventory facts.
            var needsInventory = !acceptanceOnly && store.Definition(mission).Scripts[QuestPhase.Objective].Instructions
                .Any(i => i.Name is "ItemCollect" or "MonsterTreasureGot" or "EquipItem" or "NPCItem" or "ItemGiven" or "ItemGot");
            if (needsInventory && equipped is null)
            {
                var containers = Inventory.Containers.Where(c => c.Kind == InventoryContainerKind.Equipment).Select(c => c.Id).ToHashSet();
                equipped = Inventory.Items.Where(i => containers.Contains(i.ContainerId)).Select(i => i.TemplateId).ToFrozenSet();
            }
            if (weaponIdentity && !weaponRead)
            { weapon = store.WeaponIdentity(db, tx, character, Profile); weaponRead = true; }
            return new(mission, Profile.Level, weaponIdentity ? weapon : null,
                Progress.ToDictionary(p => p.MissionId, p => p.Status), needsInventory ? Owned : new Dictionary<uint, long>(),
                needsInventory ? equipped! : new HashSet<uint>(), acceptanceOnly ? new Dictionary<int, long>() : Counts(mission))
            { CreationBoosted = store.creationBoosted, DisabledMissions = Profile.QuestDisabledMissions.ToFrozenSet(), Enchants = store.enchantFacts };
        }
        internal QuestClientSnapshot Snapshot()
        {
            var tasks = Progress;
            var active = tasks.Where(p => p.Status is QuestStatus.Active or QuestStatus.Ready).ToArray();
            EnsureCounts(active.Select(p => p.MissionId));
            var goals = active.SelectMany(task => store.Definition(task.MissionId).Scripts[QuestPhase.Objective].Instructions
                .Where(i => i.Name == "MonsterKilled").GroupBy(i => QuestNativeRules.U(i.Arguments[0]))
                .Select(group => new QuestClientMonsterGoal(task.MissionId, group.Key, group.Max(i => Counts(task.MissionId).GetValueOrDefault(i.Slot))))).ToArray();
            var heldGoals = active.Any(task => QuestNativeRules.RegisteredObjectives(store.Definition(task.MissionId))
                .Any(i => i.Name is "ItemCollect" or "MonsterTreasureGot"));
            return new(tasks, Profile.QuestDisabledMissions.ToArray(), goals)
            {
                ObjectiveCounts = active.ToDictionary(p => p.MissionId, p => (IReadOnlyDictionary<int, long>)new Dictionary<int, long>(Counts(p.MissionId))),
                InventoryGoals = store.InventoryGoals(tasks, heldGoals ? Inventory : new([], []), mission => Counts(mission))
            };
        }
    }

    private static readonly Func<BusinessConnection, BusinessTransaction, long, uint?> ProfileWeaponIdentity =
        (db, tx, character) => ReadProfile(db, tx, character).ClassMask;
    private uint? WeaponIdentity(BusinessConnection db, BusinessTransaction tx, long character, CharacterInitialProfile profile)
        => mainWeaponMask?.Equals(ProfileWeaponIdentity) == true ? profile.ClassMask : mainWeaponMask?.Invoke(db, tx, character);

    internal QuestClientSnapshot ReadClientSnapshot(BusinessConnection db, BusinessTransaction tx, long character,
        CharacterInitialProfile? profile = null, InventorySnapshot? inventory = null)
        => new QuestReadContext(this, db, tx, character, profile, inventory).Snapshot();

    internal IReadOnlyList<QuestProgress> RefreshActive(BusinessConnection db, BusinessTransaction tx, long account, long character)
        => RefreshActive(db, tx, account, character, new(this, db, tx, character));

    private IReadOnlyList<QuestProgress> RefreshActive(BusinessConnection db, BusinessTransaction tx, long account, long character, QuestReadContext facts)
    {
        var active = facts.Progress.Where(p => p.Status is QuestStatus.Active or QuestStatus.Ready)
            .Where(p => Check(p.MissionId).Count == 0 && (!NeedsEnchantFacts(p.MissionId) || enchantFacts is { IsComplete: true })).ToArray();
        facts.EnsureCounts(active.Select(p => p.MissionId));
        var changed = new List<QuestProgress>();
        foreach (var previous in active)
        {
            var definition = Definition(previous.MissionId);
            var counts = facts.Counts(previous.MissionId);
            var initial = QuestNativeRules.MissingAcceptedTalkObjectives(definition, counts);
            foreach (var slot in initial)
            {
                using var save = Command(db, tx, character, """
                    INSERT INTO character_quest_objectives(character_id,mission_id,source_slot,count)
                    VALUES(@character,@mission,@slot,1)
                    ON CONFLICT(character_id,mission_id,source_slot) DO UPDATE SET count=excluded.count;
                    """);
                save.Parameters.AddWithValue("@mission", (long)previous.MissionId);
                save.Parameters.AddWithValue("@slot", slot); save.ExecuteNonQuery(); counts[slot] = 1;
            }
            var plan = engine.Plan(definition, new(account, character, new Dictionary<string, long>())
                { Native = facts.Facts(previous.MissionId) }, previous, QuestOperation.Refresh).Plan;
            if (plan is null || plan.Next == previous.Status && initial.Count == 0) continue;
            var current = previous with { Status = plan.Next, Revision = checked(previous.Revision + 1) };
            QuestStore.Write(db, tx, character, current); facts.Update(current); changed.Add(current);
        }
        return changed;
    }

    public (IReadOnlyList<QuestProgress> Changed, QuestClientSnapshot Snapshot) RefreshActiveWithSnapshot(long account, long character)
    {
        if (databasePath.IsArchive && MemoryAssets is null)
            return ArchiveMemoryOperation.Run(databasePath, account, character,
                () => ForRemoteMemory().RefreshActiveWithSnapshot(account, character));
        if (MemoryAssets is { } assets) return assets.Mutate(account, character,
            source => PlanRefreshMemory(source, account, character));
        using var db = BusinessDatabase.OpenForCharacter(databasePath, character); using var tx = db.BeginTransaction(deferred: false);
        BusinessDatabase.RequireOwner(db, tx, account, character);
        var facts = new QuestReadContext(this, db, tx, character);
        var changed = RefreshActive(db, tx, account, character, facts);
        var snapshot = facts.Snapshot();
        tx.Commit(); return (changed, snapshot);
    }

    public IReadOnlyDictionary<uint, QuestPlanResult> PreviewAcceptances(long account, long character, IEnumerable<uint> missions)
    {
        var candidates = missions.Distinct().ToArray();
        if (databasePath.IsArchive && MemoryAssets is null)
            return ArchiveMemoryOperation.Run(databasePath, account, character,
                () => ForRemoteMemory().PreviewAcceptances(account, character, candidates));
        if (candidates.Length == 0) return new Dictionary<uint, QuestPlanResult>();
        if (TryMemory(account, character, out var state)) return candidates.ToDictionary(id => id, id =>
        {
            var diagnostics = Check(id);
            if (diagnostics.Count != 0) return new QuestPlanResult(null, diagnostics, "Unsupported or malformed mission.");
            if (NeedsEnchantFacts(id) && enchantFacts is not { IsComplete: true }) return new QuestPlanResult(null, [], "Complete authoritative Buff facts are unavailable.");
            return engine.Plan(Definition(id), new(account, character, new Dictionary<string, long>())
                { Native = MemoryFacts(id, state!.Profile, state.Inventory, state.Quests) }, state!.Quests.Progress.GetValueOrDefault(id), QuestOperation.Accept);
        });
        using var db = BusinessDatabase.Open(databasePath); using var tx = db.BeginTransaction(deferred: true, readOnly: true);
        BusinessDatabase.RequireOwner(db, tx, account, character);
        return PreviewAcceptances(db, tx, account, character, candidates);
    }

    internal IReadOnlyDictionary<uint, QuestPlanResult> PreviewAcceptances(BusinessConnection db, BusinessTransaction tx,
        long account, long character, IEnumerable<uint> missions)
    {
        var candidates = missions.Distinct().Select(id => (Id: id, Diagnostics: Check(id),
            Complete: !NeedsEnchantFacts(id) || enchantFacts is { IsComplete: true })).ToArray();
        var facts = new QuestReadContext(this, db, tx, character);
        return candidates.ToDictionary(c => c.Id, c => c.Diagnostics.Count != 0
            ? new QuestPlanResult(null, c.Diagnostics, "Unsupported or malformed mission.")
            : !c.Complete ? new QuestPlanResult(null, [], "Complete authoritative Buff facts are unavailable.")
            : engine.Plan(Definition(c.Id), new(account, character, new Dictionary<string, long>())
                { Native = facts.Facts(c.Id, weaponIdentity: true, acceptanceOnly: true) },
                facts.Progress.SingleOrDefault(p => p.MissionId == c.Id), QuestOperation.Accept));
    }
}
