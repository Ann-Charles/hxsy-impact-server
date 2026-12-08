namespace Impact.Server.Domain.Quests;

public enum QuestItemTransferKind { Receive = 3, Give = 4, Talk = 9 }

// Detached option created from a qualified active mission, never decoded from a client packet.
// Revision binds the menu to the mission state observed when it was opened.
public sealed record QuestItemTransfer(uint MissionId, int Slot, QuestItemTransferKind Kind,
    uint NpcId, uint DialogueId, uint ItemId, ushort Quantity, long Revision);

public static class QuestItemTransfers
{
    public static bool IsTransfer(QuestInstruction instruction) => instruction.Name is "ItemGiven" or "ItemGot"
        || instruction.Name == "NPCTalk" && instruction.Arguments.Count == 2;

    public static QuestItemTransfer From(QuestDefinition definition, QuestInstruction instruction, long revision) =>
        new(definition.Id, instruction.Slot, instruction.Name == "NPCTalk" ? QuestItemTransferKind.Talk
            : instruction.Name == "ItemGiven" ? QuestItemTransferKind.Give : QuestItemTransferKind.Receive,
            QuestNativeRules.U(instruction.Arguments[0]), QuestNativeRules.U(instruction.Arguments[1]),
            instruction.Name == "NPCTalk" ? 0 : QuestNativeRules.U(instruction.Arguments[2]),
            instruction.Name == "NPCTalk" ? (ushort)0 : checked((ushort)QuestNativeRules.U(instruction.Arguments[3])), revision);
}
