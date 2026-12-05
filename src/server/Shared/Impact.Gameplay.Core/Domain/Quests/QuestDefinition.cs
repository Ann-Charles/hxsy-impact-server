using System.Globalization;

namespace Impact.Server.Domain.Quests;

public enum QuestPhase { AcceptCondition, AcceptAction, Objective, RewardAction }
public enum QuestStatus { Active = 3, Ready = 4, Completed = 1 }

// Zero-based source ordinals matching the semantic SQL mapping of Impact .58 C_Mission.
public static class QuestSourceColumns
{
    public const int Count = 30;
    public const int Icon = 1;
    public const int Name = 2;
    public const int Level = 3;
    public const int Kind = 4;
    public const int Flags = 5;
    public const int JournalGroup = 8;
    public const int AcceptNpc = 9;
    public const int AcceptItem = 10;
    public const int AcceptCondition = 11;
    public const int AcceptCommand = 14;
    public const int FinishCondition = 15;
    public const int TurnInNpc = 16;
    public const int TurnInItem = 17;
    public const int RewardCommand = 19;
    // Current col23 pair list mapped to V15 Finish.RecycleItemID as a
    // server-business candidate; SQL field_023 remains unconfirmed.
    public const int CompletionItemCleanupCandidate = 22;
    public const int Description = 25;
    public const int JournalRankPoints = 27;
}

public sealed record QuestInstruction(int Slot, string Name, IReadOnlyList<string> Arguments);
public sealed record QuestScript(string Raw, IReadOnlyList<QuestInstruction> Instructions, string? Error);

public sealed record QuestDefinition(uint Id, string Name, IReadOnlyDictionary<QuestPhase, QuestScript> Scripts)
{
    // Server supplemental rewards; canonical client script/Raw remains unchanged.
    public IReadOnlyList<string> FeatureRewards { get; init; } = [];
    public uint? FlagsRaw { get; init; } = 0;
    public uint StartNpcId { get; init; }
    // Current column17 is the turn-in NPC reference, observed for 3227/3261/3234.
    // Used only by the candidate NPCTalk consumer; it is not a network actor ID.
    public uint FinishNpcId { get; init; }
    public QuestScript CompletionItemCleanup { get; init; } = new("", [], null);
    // Impact .58 Mission row parser 0x141215740 -> 0x14120BEA0.
    // Parsing preserves empty slots; it does not assign semantics to macro arguments.
    public static QuestDefinition Parse(IReadOnlyList<string> fields)
    {
        if (fields.Count != QuestSourceColumns.Count || !uint.TryParse(fields[0], NumberStyles.None,
            CultureInfo.InvariantCulture, out var id) || id == 0)
            throw new InvalidDataException("Expected a 30-field Impact mission with a nonzero client ID.");
        var scripts = new Dictionary<QuestPhase, QuestScript>();
        foreach (var (phase, index) in new[] { (QuestPhase.AcceptCondition, QuestSourceColumns.AcceptCondition),
            (QuestPhase.AcceptAction, QuestSourceColumns.AcceptCommand), (QuestPhase.Objective, QuestSourceColumns.FinishCondition),
            (QuestPhase.RewardAction, QuestSourceColumns.RewardCommand) })
            scripts.Add(phase, ParseScript(fields[index], phase));
        return new(id, fields[QuestSourceColumns.Name], new System.Collections.ObjectModel.ReadOnlyDictionary<QuestPhase, QuestScript>(scripts))
        {
            FlagsRaw = uint.TryParse(fields[QuestSourceColumns.Flags], NumberStyles.None, CultureInfo.InvariantCulture, out var flags) ? flags : null,
            StartNpcId = uint.TryParse(fields[QuestSourceColumns.AcceptNpc], NumberStyles.None, CultureInfo.InvariantCulture, out var startNpc) ? startNpc : 0,
            FinishNpcId = uint.TryParse(fields[QuestSourceColumns.TurnInNpc], NumberStyles.None, CultureInfo.InvariantCulture, out var npcId) ? npcId : 0,
            CompletionItemCleanup = ParseCompletionItemCleanup(fields[QuestSourceColumns.CompletionItemCleanupCandidate])
        };
    }

    private static QuestScript ParseCompletionItemCleanup(string raw)
    {
        var pairs = ParseScript(raw, QuestPhase.RewardAction);
        return new(raw, pairs.Instructions.Select(pair => new QuestInstruction(pair.Slot, "RecycleItem",
            Array.AsReadOnly(new[] { pair.Name }.Concat(pair.Arguments).ToArray()))).ToArray(), pairs.Error);
    }

    public static QuestScript ParseScript(string raw, QuestPhase phase)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return new(raw, [], phase is QuestPhase.AcceptAction or QuestPhase.RewardAction
                ? null : "Missing condition/goal section.");
        var parts = raw.Split('#');
        if (parts.Length != 2 || parts[0].Length != 0)
            return new(raw, [], "Unsupported script header or section count.");
        var instructions = new List<QuestInstruction>();
        var slots = parts[1].Split(':');
        for (var slot = 0; slot < slots.Length; slot++)
        {
            var tokens = slots[slot].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length != 0)
                instructions.Add(new(slot, tokens[0], Array.AsReadOnly(tokens[1..])));
        }
        return new(raw, instructions.AsReadOnly(), phase == QuestPhase.Objective && instructions.Count == 0
            ? "Empty goals require an explicit completion policy." : null);
    }
}
