namespace Impact.Server.Domain.Quests;

// Impact .58 C63028 and S18443 F. Types 1/2 are accepted/available
// missions; 3/4 remain native preference identities, not gameplay authority.
public sealed record QuestTrackingSlot(uint Id, byte Kind);

public static class QuestTracking
{
    public const int MaximumSlots = 10;

    public static IReadOnlyList<QuestTrackingSlot> Freeze(IReadOnlyList<QuestTrackingSlot> slots)
    {
        if (slots.Count > MaximumSlots || slots.Any(slot => slot.Kind > 4
            || (slot.Id == 0) != (slot.Kind == 0)
            || slot.Kind is 1 or 2 && slot.Id >= ushort.MaxValue))
            throw new InvalidDataException("Invalid current quest tracking slots.");
        var occupied = slots.Where(slot => slot.Id != 0).ToArray();
        if (occupied.Distinct().Count() != occupied.Length)
            throw new InvalidDataException("Duplicate current quest tracking slot.");
        return Array.AsReadOnly(occupied);
    }

    public static IReadOnlyList<QuestTrackingSlot> Project(IReadOnlyList<QuestTrackingSlot>? saved,
        IReadOnlyList<QuestProgress> progress, IReadOnlyList<uint> disabled)
    {
        var states = progress.ToDictionary(value => value.MissionId, value => value.Status);
        // A legacy profile has no stored preference yet. Restore its actual
        // active missions; a deliberately saved empty selection stays empty.
        var source = saved is null ? progress.Where(value => value.Status is QuestStatus.Active or QuestStatus.Ready)
            .OrderBy(value => value.MissionId).Take(MaximumSlots).Select(value => new QuestTrackingSlot(value.MissionId, 1)).ToArray()
            : Freeze(saved);
        return Freeze(source.Where(slot => slot.Kind is not (1 or 2)
                || !disabled.Contains(slot.Id) && states.GetValueOrDefault(slot.Id) != QuestStatus.Completed
                    && (slot.Kind == 2 || states.GetValueOrDefault(slot.Id) is QuestStatus.Active or QuestStatus.Ready))
            .Select(slot => slot.Kind == 2 && states.GetValueOrDefault(slot.Id) is QuestStatus.Active or QuestStatus.Ready
                ? slot with { Kind = 1 } : slot).Distinct().ToArray());
    }
}
