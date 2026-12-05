namespace Impact.Server.Domain;

// Impact .58 C_Biology parser 0x14120F780 independently confirms original
// column 14 -> DWORD+248, column 17 -> word+260,
// columns 18/19/20 -> DWORD+264/+268/+272,
// column 22 -> DWORD+276 and columns 25/26 -> word+288/+290.
// Stat names and interval tenths are V15 business candidates; the raw
// interval still needs recovery/effect corrections before any attack deadline.
public sealed record CandidateBiologyCombatDefinition(uint BiologyClientId,
    ushort AttackIntervalRaw, bool AttackIntervalWasEmpty,
    uint AttackBaseRaw, bool AttackBaseWasEmpty, uint DefenceBaseRaw, bool DefenceBaseWasEmpty,
    string ClientKey, int SourceRow, string SourceTable, string SourceVersion,
    string SourceSha256, string ResourceHash, IReadOnlyList<string> RawFields,
    uint CriticalRaw = 0, bool CriticalWasEmpty = true,
    uint RecoverRaw = 0, bool RecoverWasEmpty = true,
    ushort CriticalDamageRaw = 0, bool CriticalDamageWasEmpty = true,
    ushort HitRaw = 0, bool HitWasEmpty = true,
    uint WaveRaw = 0, bool WaveWasEmpty = true)
{
    public string Interpretation =>
        "Current C_Biology columns 14/17/18/19/20/22/25/26 layout confirmed; interval units, wave and stat names are V15 business candidates. Current column24 remains unknown.";

    // Current 0x14045E080 has distinct initialization for these templates.
    // Keep source inputs, but do not claim ordinary combat support for them.
    public bool SupportsOrdinaryTemplate => BiologyClientId is not (63499 or 63500);
}
