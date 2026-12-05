namespace Impact.Server.Domain;

// Diagnostic context only. It does not participate in root admission,
// probability, command ordering, cooldown calculation or repeat windows.
internal sealed record CandidateLinkedCommandOrigin(ushort ParentSkillId, uint ParentCastId,
    ushort ChildSkillId, uint RootEffectId);

public sealed record CandidateCooldownResetCommandSource(Guid Correlation, CombatEffectEntity Caster,
    CombatEffectEntity Target, ushort? SpellSkillId, uint? SourceEffectId, Guid? SourceInstanceId, int SourceSlot)
{
    public ushort? ParentSkillId { get; init; }
    public uint? ParentCastId { get; init; }
    public ushort? ChildSkillId { get; init; }
    public uint? RootEffectId { get; init; }
}

public sealed record ScenePlayerSkillCooldownResetDiagnostic(CandidateCooldownResetCommandSource? Source,
    TimeSpan AppliedAt, ushort RequestedSkillId, ushort CooldownGroup, TimeSpan? PreviousEndsAt,
    TimeSpan? PreviousRepeatUntil, TimeSpan? PreviousRepeatFullCooldownUntil)
{
    public long PublicationRevision { get; init; }
}

public sealed partial class CandidateCombatEffectRuntime
{
    private static CandidateEffectWorldAction CooldownResetWorldAction(Work work,
        CandidateEffectCooldownResetCommand command, CombatEffectEntity caster, CombatEffectEntity target,
        CandidateCombatEffectInstance? parent, CandidateLinkedCommandOrigin? origin)
        => new(caster, target, command)
        {
            CooldownResetSource = new(Guid.NewGuid(), caster, target, work.SpellSource?.SkillId,
                parent?.Definition.EffectId ?? work.DirectOnceProgram?.Definition.EffectId,
                parent?.InstanceId, command.SourceSlot)
            {
                ParentSkillId = origin?.ParentSkillId,
                ParentCastId = origin?.ParentCastId,
                ChildSkillId = origin?.ChildSkillId,
                RootEffectId = origin?.RootEffectId
            }
        };
}
