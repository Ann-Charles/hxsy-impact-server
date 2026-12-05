using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Nodes;
using Impact.Server.Domain;
using Impact.Server.Domain.Quests;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

namespace Impact.Server.Persistence;

// Current item/scene/effect references; V15 business candidates are documented in
// quest-starter-branches-20261010. No old ID, packed event key or enum goes on the wire.
public sealed partial class QuestStarterEffects(ClientResourceCatalog resources, InventoryStore inventory, ClientSkillCatalog? skillCatalog = null)
{
    private readonly ClientQuestRewardItemCatalog rewardItems = new(resources, inventory.GetDefinition);
    private readonly Lazy<ClientSkillCatalog> skills = new(() => skillCatalog ?? new(resources));
    private readonly ClientCombatEffectCatalog buffs = new(resources);
    private readonly ConcurrentDictionary<uint, SpellOnEvent?> spellOnEvents = new();
    private readonly ConcurrentDictionary<uint, bool> knownMissions = new();
    private readonly ClientItemUseCatalog itemUse = new(resources);
    private sealed record SpellOnEvent(uint Minimum, uint Maximum);
    public ClientCharacterGrowthCatalog Growth { get; } = new(resources);
    public ClientQuestSceneEventCatalog SceneEvents { get; } = new(resources);

    public QuestItemRewardFactory ItemFactory => new(ValidateItem, CreateItem);

    private string? ValidateItem(uint id)
    {
        if (rewardItems.Validate(id) is { } error) return error;
        var definition = inventory.GetDefinition(id)!;
        if (!definition.WireUsesDurability)
        {
            var inspection = itemUse.Inspect(id);
            if (inspection.ItemType == 57 && inspection.HasUseFlag
                && inspection.ControlParametersRaw.Count == 4 && inspection.ControlParametersRaw[1] is not ("" or "0"))
            {
                var plan = itemUse.Plan(id, ItemUseRequestKind.Normal);
                return plan.Supported ? null : plan.Diagnostic;
            }
        }
        return null;
    }

    private InventoryItem CreateItem(uint id)
    {
        if (ValidateItem(id) is { } error) throw new InvalidDataException(error);
        return rewardItems.Create(id);
    }

    public void Register(QuestTransactionalEffects effects)
    {
        QuestSceneEventStore.Register(effects, new ClientQuestCatalog(resources), SceneEvents);
        SceneTransferStore.Register(effects, SceneEvents);
        RegisterEidolonRewards(effects);
        effects.Register(QuestNativeEffects.CloseMissions, e => e.Arguments.All(a =>
            uint.TryParse(a, out var id) && id != 0 && knownMissions.GetOrAdd(id,
                mission => resources.GetByClientId("C_Mission.ini", mission).Count == 1))
            ? null : "Disabled branch lacks a current mission definition.", (db, tx, character, effect) =>
        {
            var profile = ReadNode(db, tx, character);
            var closed = ReadDisabled(profile).ToHashSet();
            foreach (var id in effect.Arguments.Select(QuestNativeRules.U))
            {
                using var check = Command(db, tx, character, "SELECT status FROM character_quests WHERE character_id=@character AND mission_id=@mission;");
                check.Parameters.AddWithValue("@mission", (long)id);
                // This mapped career-branch subset disables unaccepted branches only. Never
                // convert somebody else's active/completed task into a prerequisite completion.
                if (check.ExecuteScalar() is not null) throw new InvalidDataException("Cannot close an already recorded mission in the starter subset.");
                closed.Add(id);
            }
            CharacterProfilePersistence.Patch(db, tx, character, new Dictionary<string, object?>
            {
                [nameof(CharacterInitialProfile.QuestDisabledMissions)] = closed.Order().ToArray()
            });
        });
        effects.Register(QuestNativeEffects.Buff, e => TrySpellOn(e, out _, out _, out var reason) ? null : reason,
            (db, tx, character, effect) =>
        {
            if (!TrySpellOn(effect, out var minimumLevel, out var maximumLevel, out var reason)) throw new InvalidDataException(reason);
            var profile = ReadNode(db, tx, character).Deserialize<CharacterInitialProfile>()
                ?? throw new InvalidDataException("Skill shortcut event requires a qualified profile.");
            profile = CharacterCurrencyStore.Hydrate(db, tx, character, profile);
            if (profile.Level < minimumLevel || maximumLevel != 0 && profile.Level > maximumLevel) return;
            var profession = skills.Value.Classes.SingleOrDefault(c => c.ClassMask == profile.ClassMask)
                ?? throw new InvalidDataException("Unknown current profession for spell_on.");
            var registered = skills.Value.GetLevelAbilities(profile).Where(a => a.RawValue != 0).Select(a => a.SkillId).ToHashSet();
            var values = profession.Skills.Where(s => s.Kind == 2 && registered.Contains(s.SkillId)
                && s.MainRequiredLevel <= profile.Level).OrderBy(s => s.SkillId)
                .Select(s => (6UL << 56) | ((ulong)s.SkillId << 28) | s.SkillId).ToArray();
            var bars = ReadHotbars(db, tx, character).Select(b => b.ToArray()).ToArray();
            foreach (var value in values)
            {
                if (bars.SelectMany(b => b).Contains(value)) continue;
                var slot = Array.IndexOf(bars[0], HotbarPackets.EmptySlot);
                if (slot < 0) break; // candidate: preserve custom slots; only seed free main-bar slots
                bars[0][slot] = value;
                HotbarStore.Save(db, tx, character, new(0, checked((ushort)slot), value));
            }
        });
        effects.RegisterMemory(QuestNativeEffects.CloseMissions, (context, effect) =>
        {
            var closed = context.Profile.QuestDisabledMissions.ToHashSet();
            foreach (var id in effect.Arguments.Select(QuestNativeRules.U))
            {
                if (context.Quests.Progress.ContainsKey(id)) throw new InvalidDataException("Cannot close an already recorded mission in the starter subset.");
                closed.Add(id);
            }
            context.Profile = context.Profile with { QuestDisabledMissions = closed.Order().ToArray() };
        });
        effects.RegisterMemory(QuestNativeEffects.Buff, (context, effect) =>
        {
            if (!TrySpellOn(effect, out var minimum, out var maximum, out var reason)) throw new InvalidDataException(reason);
            var profile = context.Profile;
            if (profile.Level < minimum || maximum != 0 && profile.Level > maximum) return;
            var profession = skills.Value.Classes.SingleOrDefault(c => c.ClassMask == profile.ClassMask)
                ?? throw new InvalidDataException("Unknown current profession for spell_on.");
            var learned = skills.Value.GetLevelAbilities(profile).Where(a => a.RawValue != 0).Select(a => a.SkillId).ToHashSet();
            foreach (var value in profession.Skills.Where(s => s.Kind == 2 && learned.Contains(s.SkillId) && s.MainRequiredLevel <= profile.Level)
                .OrderBy(s => s.SkillId).Select(s => (6UL << 56) | ((ulong)s.SkillId << 28) | s.SkillId))
            {
                if (context.Quests.Hotbars.SelectMany(b => b).Contains(value)) continue;
                var slot = Array.IndexOf(context.Quests.Hotbars[0].ToArray(), HotbarPackets.EmptySlot);
                if (slot < 0) break;
                context.Quests = context.Quests.WithHotbar(new(0, checked((ushort)slot), value));
            }
        });
    }

    // Only the current instantaneous ItemTriggerEvent -> ordinary minimum-level ->
    // SpellOn event is mapped. Other buffs/events remain whole-mission diagnostics.
    private bool TrySpellOn(QuestEffect effect, out uint minimum, out uint maximum, out string? reason)
    {
        minimum = maximum = 0; reason = "RewardBuff needs a mapped instantaneous spell_on event.";
        if (effect.Arguments.Count != 2 || effect.Arguments[1] != "1") return false;
        if (spellOnEvents.GetOrAdd(QuestNativeRules.U(effect.Arguments[0]), LoadSpellOn) is not { } qualified) return false;
        minimum = qualified.Minimum; maximum = qualified.Maximum; reason = null; return true;
    }

    private SpellOnEvent? LoadSpellOn(uint id)
    {
        var lookup = buffs.Get(id);
        if (lookup.Definition is not { Kind: 1, Flags: 4096, PeriodTenths: 0, EventKind: 0 } definition
            || definition.Macros.Count != 1 || definition.EventMacroSlots.Count != 0
            || definition.Macros[0].Command is not { Kind: 1076 } macro
            || macro.Parameters.Skip(2).Any(p => p != 0)
            || macro.Parameters[0] < 1 || macro.Parameters[0] != decimal.Truncate(macro.Parameters[0])
            || macro.Parameters[1] < 1 || macro.Parameters[1] != decimal.Truncate(macro.Parameters[1])) return null;
        var scene = resources.GetSceneForMap(checked((uint)macro.Parameters[0]));
        var rows = scene is null ? [] : resources.GetSceneSection(scene, "event")
            .Where(r => r.ClientKey == macro.Parameters[1].ToString(System.Globalization.CultureInfo.InvariantCulture)).ToArray();
        if (rows.Length != 1 || rows[0].Fields.Length < 4 || rows[0].Fields[1] != "5" || rows[0].Fields[2] != "1") return null;
        var parts = rows[0].Fields[3].Split('#', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 2 || parts[1] != ":Event_SpellOn 0 0 0:") return null;
        var condition = parts[0].Trim(':').Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (condition.Length != 4 || condition[0] != "Event_If_Level" || condition[1] != "1"
            || !uint.TryParse(condition[2], out var minimum) || !uint.TryParse(condition[3], out var maximum)) return null;
        return new(minimum, maximum);
    }

    internal static IReadOnlySet<uint> ReadDisabled(JsonObject profile) => profile["QuestDisabledMissions"] is JsonArray array
        ? array.Select(n => n!.GetValue<uint>()).ToHashSet() : new HashSet<uint>();

    internal static IReadOnlyList<IReadOnlyList<ulong>> ReadHotbars(BusinessConnection db, BusinessTransaction tx, long character)
        => HotbarStore.Read(db, tx, character, fillEmpty: true);

    private static JsonObject ReadNode(BusinessConnection db, BusinessTransaction tx, long character)
    {
        return JsonNode.Parse(CharacterProfilePersistence.ReadJson(db, tx, character) ?? "") as JsonObject
            ?? throw new InvalidDataException("Missing quest profile.");
    }
    private static BusinessCommand Command(BusinessConnection db, BusinessTransaction tx, long character, string sql)
    {
        var command = db.CreateCommand(); command.Transaction = tx; command.CommandText = sql;
        command.Parameters.AddWithValue("@character", character); return command;
    }
}
