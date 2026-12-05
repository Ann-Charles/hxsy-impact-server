namespace Impact.Server.Domain;

public sealed record CurrentCombatEffectMacro(int SourceSlot, uint Kind,
    IReadOnlyList<string> RawParameters, CurrentEnchantMacro? Command);

// Current C_Enchant fields and provenance. Command execution/phase mapping is
// separate; an unknown macro must not remove its definition or later commands.
public sealed record CurrentCombatEffectDefinition(uint EffectId, string ClientKey, int SourceRow,
    uint Kind, uint Flags, uint PeriodTenths, uint ConflictGroup, byte Priority,
    ushort RawMaximumStack, IReadOnlyList<CurrentCombatEffectMacro> Macros,
    IReadOnlyList<int> EventMacroSlots, uint EventKind, byte EventProbability,
    string SourceSha256, string ResourceHash, IReadOnlyList<string> RawFields)
{
    // A qualified event or execution-phase view keeps the original identity
    // and raw row. Instances pin its program for expiry/rollback; never restore
    // a specialized instance as the parent's complete command program.
    internal CandidateCombatEffectProgram? RuntimeProgram { get; init; }
    internal bool IsEventProjection { get; init; }
    // V15 signed-word cap semantics are a candidate policy; preserve the
    // current raw WORD independently, including native negative encodings.
    public ushort MaximumStack => unchecked((short)RawMaximumStack) <= 1 ? (ushort)1 : RawMaximumStack;
    public bool MultipleSources => (Flags & 0x100000) != 0;
    // The candidate native instance stores a signed WORD period; zero in
    // the current definition selects the no-period sentinel.
    public int CandidatePeriodTenths => PeriodTenths == 0 ? -1 : unchecked((short)PeriodTenths);
    public IEnumerable<CurrentCombatEffectMacro> OrdinaryMacros => Macros.Where(m => !EventMacroSlots.Contains(m.SourceSlot));
    public IEnumerable<CurrentCombatEffectMacro> EventMacros => Macros.Where(m => EventMacroSlots.Contains(m.SourceSlot));
}

public sealed record CurrentCombatEffectLookup(CurrentCombatEffectDefinition? Definition, string? Reason);
