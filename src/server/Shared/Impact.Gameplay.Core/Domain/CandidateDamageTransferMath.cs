namespace Impact.Server.Domain;

internal static class CandidateDamageTransferMath
{
    // Current P1 is a percentage. Integer share is removed once from the
    // primary amount; applying source protection is a separate HP operation.
    internal static uint Share(uint damage, ushort percentage)
    {
        if (percentage is < 1 or > 100) throw new InvalidDataException("damage-transfer-percentage-unqualified");
        return checked((uint)((ulong)damage * percentage / 100));
    }

    // Validate the whole ordered journal before any HP owner is installed.
    // Absolute After values include earlier transfer cuts targeting that same
    // actor; adding the transfer delta after a later direct hit would double it.
    internal static IReadOnlyDictionary<CombatEffectEntity, uint> ValidateSequence(IReadOnlyList<CandidatePreparedHealthCut> cuts)
    {
        var staged = new Dictionary<CombatEffectEntity, uint>();
        var steps = new HashSet<Guid>();
        foreach (var cut in cuts)
        {
            if (cut.Resolution.StepId == Guid.Empty || !steps.Add(cut.Resolution.StepId) || cut.Maximum == 0
                || cut.Resolution.After > cut.Maximum
                || staged.GetValueOrDefault(cut.Target, cut.BaselineHp) != cut.Resolution.Before
                || cut.Resolution.Before == 0 && cut.Resolution.After != 0)
                throw new InvalidDataException("damage-transfer-joint-health-sequence-unqualified");
            staged[cut.Target] = cut.Resolution.After;
        }
        return staged;
    }
}
