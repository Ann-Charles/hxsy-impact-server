namespace Impact.Server.Domain;

// Server business identities, never client enchant IDs. V15 AddSystemEffectData
// creates a hidden kind1 AntiStun definition; both immediate and snapshot native
// publication omit it. Its AttrAntiStunRate Execute/RollBack and NoDodge Execute
// are no-ops in that sample, not a proven 50% resistance formula for Impact.
public enum CandidateGeneratedSystemEffectKind { AntiStun }
public sealed record CandidateGeneratedSystemEffectCommand(int SourceSlot, CandidateGeneratedSystemEffectKind Kind);
public sealed record CandidateGeneratedSystemEffectQualification(bool CanExecute, string Provenance);
public sealed record CandidateGeneratedSystemEffectInstance(CandidateGeneratedSystemEffectKind Kind,
    CombatEffectEntity Caster, ushort Level, TimeSpan AppliedAt, TimeSpan ExpiresAt, ushort AttrAntiStunRate)
{
    public const int AntiStunDurationTenths = 120;
    public const ushort AntiStunCommandValue = 50;
}
