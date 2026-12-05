using System.Collections.Frozen;
using System.Runtime.CompilerServices;
using Impact.Server.Domain.Quests;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

public sealed class ClientQuestCatalog(ClientResourceCatalog catalog)
{
    public ClientQuestNpcTransportCatalog NpcTransport { get; } = new(catalog);
    public ClientQuestTravelCatalog Travel { get; } = new(catalog);
    // One detached, hash-checked snapshot per canonical resource catalog. New runtime
    // snapshots use a new catalog; live reward stores reuse the same immutable definitions.
    private static readonly ConditionalWeakTable<ClientResourceCatalog, Lazy<FrozenDictionary<uint, QuestDefinition>>> snapshots = new();
    private readonly Lazy<FrozenDictionary<uint, QuestDefinition>> definitions = snapshots.GetValue(catalog,
        source => new(() => Load(source)));
    private readonly Lazy<ClientSkillCatalog> rewardSkills = new(() => new(catalog));

    public QuestDefinition? Get(uint id) => definitions.Value.GetValueOrDefault(id);

    public IReadOnlyList<QuestDefinition> GetAll() => definitions.Value.Values.OrderBy(d => d.Id).ToArray();
    public CharacterInitialProfile RestoreCompletedFeatures(CharacterInitialProfile profile, IEnumerable<uint> completedMissions)
    {
        var completed = completedMissions.Select(Get).Where(d => d is not null).Select(d => d!).ToArray();
        var next = completed.SelectMany(d => d.FeatureRewards).Aggregate(profile, CharacterFeatures.Grant);
        var learned = next.UtilityAbilities.ToDictionary(a => (uint)a.SkillId);
        var partners = next.QuestEidolonRewards.ToHashSet();
        foreach (var instruction in completed.SelectMany(d => d.Scripts[QuestPhase.RewardAction].Instructions))
        {
            var args = instruction.Arguments;
            if (instruction.Name == "RewardEudemonLevel" && args.Count == 2
                && args[0] is "0" or "3" or "4" && ushort.TryParse(args[1], out var level) && level <= 100)
                next = next with { PacketField176 = (ushort)Math.Max(next.EudemonStage, short.Parse(args[0])),
                    QuestEidolonMinimumLevel = Math.Max(next.QuestEidolonMinimumLevel, level) };
            if (instruction.Name == "RewardAddElf" && args.Count == 1 && uint.TryParse(args[0], out var partner)
                && catalog.GetByClientId("C_Partner.ini", partner).Count == 1) partners.Add(partner);
            if (instruction.Name == "MC" && args.Count == 2 && args[0] == "get_spell" && ushort.TryParse(args[1], out var skill)
                && rewardSkills.Value.GetQuestAbility(skill) is not null) learned.TryAdd(skill, new(skill, 1));
        }
        if (!next.UtilityAbilities.OrderBy(a => a.SkillId).SequenceEqual(learned.Values.OrderBy(a => a.SkillId)))
            next = next with { UtilityAbilities = Array.AsReadOnly(learned.Values.OrderBy(a => a.SkillId).ToArray()) };
        if (!next.QuestEidolonRewards.SequenceEqual(partners.Order()))
            next = next with { QuestEidolonRewards = Array.AsReadOnly(partners.Order().ToArray()) };
        return next;
    }

    public ushort ProgressionEudemonStage(IEnumerable<uint> completedMissions)
        => unchecked((ushort)completedMissions.Select(Get).Where(d => d is not null)
            .SelectMany(d => d!.Scripts[QuestPhase.RewardAction].Instructions)
            .Where(i => i.Name == "RewardEudemonLevel" && i.Arguments.Count == 2 && i.Arguments[0] is "0" or "3" or "4")
            .Select(i => short.Parse(i.Arguments[0])).DefaultIfEmpty((short)-1).Max());

    public string? ValidateItemTransfer(QuestDefinition definition, QuestInstruction instruction)
    {
        var npc = QuestNativeRules.U(instruction.Arguments[0]);
        var biology = catalog.GetByClientId("C_Biology.ini", npc);
        if (biology.Count != 1 || biology[0].Fields.Length != 71 || biology[0].Fields[10] != "3")
            return $"mission={definition.Id}, NPC={npc}: current type3 biology definition is missing.";
        if (instruction.Name != "NPCTalk" && new ClientNpcInteractionCatalog(catalog).GetDialogue(npc) is null)
            return $"mission={definition.Id}, NPC={npc}: current greeting dialogue is outside the mapped menu family.";
        var dialogue = QuestNativeRules.U(instruction.Arguments[1]);
        return catalog.GetByClientId("C_Dialogue.ini", dialogue).Count == 1 ? null
            : $"mission={definition.Id}, dialogue={dialogue}: current reply definition is missing.";
    }

    private static FrozenDictionary<uint, QuestDefinition> Load(ClientResourceCatalog source)
    {
        var dungeonUnlock = checked((uint)new ClientParameterCatalog(source).GetNumericValue(1354));
        var definitions = source.GetAll("C_Mission.ini").Select(row => AddFeatureRewards(source, QuestDefinition.Parse(row.Fields), dungeonUnlock)).ToList();
        if (definitions.Select(definition => definition.Id).Distinct().Count() != definitions.Count)
            throw new InvalidDataException("Ambiguous mission client IDs.");
        return definitions.ToFrozenDictionary(d => d.Id);
    }

    // Local reward policy requested for the whole weapon-jade quest reward family.
    // Never rewrite C_Mission bytes or special-case a sample mission/item ID.
    private static QuestDefinition AddFeatureRewards(ClientResourceCatalog source, QuestDefinition definition, uint dungeonUnlock)
    {
        var gems = definition.Scripts[QuestPhase.RewardAction].Instructions
            .Where(i => i.Name == "RewardItem" && i.Arguments.Count == 2)
            .Select(i => uint.TryParse(i.Arguments[0], out var id) ? id : 0)
            .Any(id => source.GetByClientId("C_Item.ini", id) is { Count: 1 } rows
                && rows[0].Fields.Length == 69 && rows[0].Fields[8] == "119");
        var features = new List<string>();
        if (gems) features.Add(CharacterFeatures.WeaponGems);
        // Current toolbar14077DE10 reads Parameter1354, then completed-state1
        // from the ordinary mission map. Keep the server feature aligned with
        // that current source; no sample task ID or fabricated completion.
        if (definition.Id == dungeonUnlock) features.Add(CharacterFeatures.DungeonEntry);
        return features.Count == 0 ? definition : definition with { FeatureRewards = features.AsReadOnly() };
    }
}
