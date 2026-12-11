using Impact.Server.Protocol;

namespace Impact.Server.Domain;

public sealed record ScenePlayerSkillPreparation(ushort SkillId, int Tenths);
public sealed record ScenePlayerSkillChargeSource(CandidateCombatEffectRuntime Runtime,
    IReadOnlyList<uint> HalfEffects, IReadOnlyList<uint> FullEffects, ushort Level)
{
    public IReadOnlyList<uint> OrdinaryReleaseEffects { get; init; } = [];
    public IReadOnlyList<uint> FullTargetEffects { get; init; } = [];
    public IReadOnlyList<uint> OrdinarySelfReleaseEffects { get; init; } = [];
    public IReadOnlyList<uint> FullSelfReleaseEffects { get; init; } = [];
    public Func<int, TimeSpan, CandidateEffectBatchProposal>? PrepareReleaseSelfEffects { get; init; }
    public IReadOnlyDictionary<uint, CandidateCombatEffectProgram> SelfReleaseCommonPrograms { get; init; }
        = new Dictionary<uint, CandidateCombatEffectProgram>();
    public bool ReplaceSelfReleaseRoots { get; init; }
    public Guid ScopeId { get; init; }
    public bool UsedPreparation { get; init; }
    public int AreaModifierAtAdmission { get; init; }
    public string Provenance { get; init; } = "";
    public IReadOnlyList<uint> ReleaseEffects(int stage)
        => stage == 2 ? FullTargetEffects : OrdinaryReleaseEffects;
    public IReadOnlyList<uint> ResolveSelfRoots(CurrentTargetedSkillDefinition definition, int stage)
        => ReplaceSelfReleaseRoots && ReleaseEffects(stage) is { Count: > 0 } selected ? selected
            : definition.EffectIds.Concat(ReleaseEffects(stage)).ToArray();
}
// A qualified C_Spell original66..68 secondary root owned by the caster. The
// adapter fixes the runtime/effect/level/duration once; cast admission commits
// exactly this one caster->caster application before the main root exists.
public sealed record ScenePlayerSkillAdditionalRootSource(CandidateCombatEffectRuntime Runtime,
    uint EffectId, ushort Level, int DurationTenths, string Provenance)
{
    public bool AllowSuppressed { get; init; }
}

public sealed record ScenePlayerTargetSkillProfile(CurrentTargetedSkillDefinition Definition,
    CandidatePlayerSkillAttacker Attacker, PlayerOffensiveCacheSnapshot SourceCache,
    IReadOnlyList<TimeSpan> HitOffsets, int CooldownTenths, int CastGateTenths,
    float MaximumRange, string Provenance)
{
    public PlayerSkillDamageAllocation DamageAllocation { get; init; }
    public IReadOnlyList<CurrentSkillResultPresentation>? CutPresentations { get; init; }
    public ScenePlayerTargetSkillAreaPolicy? Area { get; init; }
    public ScenePlayerSkillElementSource? Elements { get; init; }
    public ScenePlayerSkillBaseDamageSource? BaseDamage { get; init; }
    public IReadOnlyList<bool>? EffectKeys { get; init; }
    public ScenePlayerSkillEffectSource? Effects { get; init; }
    public ScenePlayerSkillOrderedEffectSource? OrderedEffects { get; init; }
    public ScenePlayerSkillMovementSource? Movement { get; init; }
    public ScenePlayerSkillCasterResourceSource? CasterResources { get; init; }
    public ScenePlayerSkillControlQualification? ControlQualification { get; init; }
    public SceneKnownEnchantState? FormulaSourceState { get; init; }
    public ScenePlayerSkillBuffSource? BuffNotifications { get; init; }
    public Func<TimeSpan, CandidateEffectBatchProposal>? SelfEffects { get; init; }
    public Func<ScenePlayerTargetSkillPlan, TimeSpan, CandidateEffectBatchProposal>? PlannedSelfEffects { get; init; }
    public CombatEffectEntity? FriendlyTarget { get; init; }
    public ScenePlayerBusinessVisibility? FriendlyBusinessVisibility { get; init; }
    public ScenePlayerTargetCommandSource? TargetCommands { get; init; }
    public ScenePlayerAirSkillSource? ActiveAirSkill { get; init; }
    public ScenePlayerTraceSkillSource? TraceAirSkill { get; init; }
    public ushort? CooldownOwnerSkillId { get; init; }
    public bool ConsumesHolySword { get; init; }
    public int GrudgeDelta { get; init; }
    public CandidateBookVoidCast? BookVoidCast { get; init; }
    public CandidateLanceCast? LanceCast { get; init; }
    public CandidateDragonStaffCast? DragonStaffCast { get; init; }
    public CandidateResonanceCast? ResonanceCast { get; init; }
    public CandidateDragonPuppetCast? DragonPuppetCast { get; init; }
    public CandidateCasterEffectCast? CasterEffectCast { get; init; }
    public CandidateDualPistolCast? DualPistolCast { get; init; }
    public CandidatePlayerSkillRepeatWindow? RepeatWindow { get; init; }
    public ScenePlayerSkillTransientEffectScope? TransientEffects { get; init; }
    public CandidateBloodEnergySpell? BloodEnergySpell { get; init; }
    public CandidateStarballCast? StarballCast { get; init; }
    public bool RequiresBloodEnergy { get; init; }
    public bool RequiresBloodSouls { get; init; }
    public int ShurikenCost { get; init; }
    public uint ShurikenPartnerEffect { get; init; }
    public int ShurikenPartnerDuration { get; init; } = -1;
    public bool ShurikenPartnerOriginalCaster { get; init; }
    public CandidateCombatEffectRuntime? ProfessionRuntime { get; init; }
    public bool RequiresGrudge { get; init; }
    public bool RequiresGrudgeBurst { get; init; }
    public ushort RequiredFormMask { get; init; }
    public bool EarlyReleaseFallbackQualified { get; init; }
    public CandidateLimitedSkillSource? LimitedSkillSource { get; init; }
    public ScenePlayerSkillPreparation? Preparation { get; init; }
    public ScenePlayerSkillChargeSource? Charge { get; init; }
    public ScenePlayerSkillAdditionalRootSource? AdditionalRoots { get; init; }
    public TimeSpan? KeepingInterval { get; init; }
    public TimeSpan? KeepingMaximumDuration { get; init; }
    public ScenePlayerTargetSkillAreaPolicy? KeepingTargets { get; init; }
    public bool KeepingArea { get; init; }
    public ScenePlayerLinkedSkillProfile? LinkedSkill { get; init; }
    public SceneEidolonComboSource? EidolonCombo { get; init; }
    public TimeSpan AnimationDuration { get; init; }
}

public sealed record ScenePlayerSkillResourceCommit(bool Accepted, CharacterInitialProfile? Profile = null,
    CandidatePlayerSkillAttacker? Attacker = null, PlayerOffensiveCacheSnapshot? SourceCache = null,
    string? Detail = null, PlayerWeaponResourceReceipt? WeaponReceipt = null);

// Captured under the scene gate at this actual first-impact phase, before the
// resource callback leaves it. A callback must not rediscover live scene data.
public sealed record ScenePlayerImpactResourceInputs(ScenePlayerLease Source, uint CastId,
    CombatEffectEntity Target, PlayerOffensiveCacheSnapshot SourceCache, float FuryAttackPercent, uint CurrentHp);

public enum ScenePlayerTargetSkillError
{
    SourceLeaseInvalid, SourceDead, SourceProfileChanged, TargetUnknown, TargetProfileChanged,
    TargetNotOffensive, TargetDead, SkillPending, Cooldown, CastGate, OutOfRange, ResourceRejected, SourceControlled,
    ShurikenUnavailable, BookVoidUnavailable, LanceUnavailable, CasterEffectsUnavailable, StarballUnavailable, ResonanceUnavailable,
    GrudgeUnavailable, BloodGainUnavailable, BloodResourceUnavailable, RequiredFormUnavailable,
    EffectQualificationUnavailable, FuryUpdatePending, HolySwordUnavailable, TargetCommandsUnavailable, MovementUnavailable,
    EidolonComboUnavailable, TraceTargetUnavailable
}

public sealed record ScenePlayerTargetSkillPlan(ScenePlayerLease Source, uint TargetActorId,
    Guid TargetIncarnation, long SourceOffensiveRevision, uint CastId, ScenePoint SourcePosition,
    ScenePlayerTargetSkillProfile Profile, CandidatePlayerTargetSkillDamageResult? Result,
    IReadOnlyList<int> DamageSlices, TimeSpan StartedAt)
{
    public IReadOnlyList<ScenePlayerSkillChainTarget> ChainTargets { get; init; } = Array.Empty<ScenePlayerSkillChainTarget>();
    public ScenePlayerSkillChainTarget? ChainPrevious { get; init; }
    public ScenePoint? ActionPosition { get; init; }
    public ScenePoint? DirectionalVisualEnd { get; init; }
    public ScenePlayerRadialPresentation? RadialPresentation { get; init; }
    public int KeepingCycle { get; init; }
    public int ChargeStage { get; init; }
    public bool TriggeredAction { get; init; }
    public bool TriggeredProjectile { get; init; }
    public int OutgoingProcDepth { get; init; }
    public CandidateEffectSkillOrigin? SkillOrigin { get; init; }
}

public sealed record ScenePlayerSkillChainTarget(uint ActorId, Guid Incarnation, ScenePoint Position);

public sealed record ScenePlayerTargetSkillEvent(long Sequence, TimeSpan At,
    SceneOrdinaryCombatEventKind Kind, ScenePlayerTargetSkillPlan Plan, int SliceIndex,
    int PresentationAmount, SceneHealthChange? HealthChange, PlayerWeaponResourceReceipt? WeaponResources = null,
    CandidateEffectBatchResult? Effects = null)
{
    public IReadOnlyList<CurrentEffectBuffNotification> BuffNotifications { get; init; } = Array.Empty<CurrentEffectBuffNotification>();
}

public sealed record ScenePlayerTargetSkillFault(long Sequence, TimeSpan At, ScenePlayerLease Source,
    uint CastId, ushort SkillId, uint TargetActorId, string Reason);

// The generic cast plan owns timing, target capability and authoritative HP.
// Learned/weapon qualifications and special-resource/effect handlers remain
// explicit adapters. Neither the C59811 request nor the transport supplies damage.
public sealed partial class SharedSceneInstance
{
    private sealed class PendingPlayerTargetSkill(ScenePlayerTargetSkillPlan plan, TimeSpan due,
        CandidatePlayerMeleeTarget? targetAttributes,
        Func<PlayerOffensiveCacheSnapshot, float, ScenePlayerSkillResourceCommit>? impactCommit,
        Func<ScenePlayerImpactResourceInputs, ScenePlayerSkillResourceCommit>? impactObservationCommit = null)
    {
        public ScenePlayerTargetSkillPlan Plan { get; set; } = plan;
        public ScenePlayerAirSkillAdmission? AirAdmission { get; init; }
        public ScenePlayerTraceSkillAdmission? TraceAdmission { get; init; }
        public TimeSpan Due { get; set; } = due;
        public int NextSlice { get; set; }
        public bool ActionStarted { get; set; } = plan.Profile.Preparation is null;
        public bool MovementApplied { get; set; }
        public bool AdditionalRootsApplied { get; set; } = plan.Profile.Preparation is null;
        public bool StartPublished { get; set; }
        public bool ImpactResourcesCommitted { get; set; }
        public bool TemporarySkillUseCommitted { get; set; }
        public HashSet<CombatEffectEntity> ChainVisited { get; } = new();
        public CandidatePlayerMeleeTarget? TargetAttributes { get; set; } = targetAttributes;
        public uint RequestedTargetActorId { get; } = plan.TargetActorId;
        public TimeSpan? KeepingUntil { get; } = plan.Profile.KeepingMaximumDuration is { } maximum
            ? plan.StartedAt + maximum : null;
        public Func<PlayerOffensiveCacheSnapshot, float, ScenePlayerSkillResourceCommit>? ImpactCommit { get; } = impactCommit;
        public Func<ScenePlayerImpactResourceInputs, ScenePlayerSkillResourceCommit>? ImpactObservationCommit { get; } = impactObservationCommit;
        public PlayerWeaponResourceReceipt? WeaponReceipt { get; set; }
        public bool LinkedScheduled { get; set; }
        public bool AttackEffectsProcessed { get; set; }
        public int ChargeStage { get; set; }
        public bool ChargeReleaseSelfEffectsApplied { get; set; }
        public bool KeepingReleased { get; set; }
        public int KeepingCycle { get; set; }
        public TimeSpan? KeepingCycleEndAt { get; set; }
        public Guid TriggerToken { get; } = Guid.NewGuid();
        public IReadOnlyList<ScenePlayerTargetSkillPlan>? ResolvedTargets { get; set; }
        public CandidateEffectRandomReplay? OrderedRandomReplay { get; set; }
        public Dictionary<CombatEffectEntity, ScenePlayerTargetSkillPlan> KeepingAreaPlans { get; } = new();
    }

    private readonly Dictionary<ScenePlayerLease, PendingPlayerTargetSkill> playerTargetSkills = new();
    private readonly Dictionary<(ScenePlayerLease Source, ushort SkillId), TimeSpan> playerSkillCooldowns = new();
    private readonly Dictionary<ScenePlayerLease, TimeSpan> playerSkillGates = new();
    public uint ReadPlayerSkillRemainingCooldown(ScenePlayerLease source, ushort skillId)
    {
        lock (gate)
        {
            if (!TryPlayer(source, out _)) return 0;
            var remaining = playerSkillCooldowns.GetValueOrDefault((source, ResolvePlayerSkillCooldownOwner(source, skillId))) - elapsed;
            return remaining <= TimeSpan.Zero ? 0 : checked((uint)Math.Ceiling(remaining.TotalMilliseconds / 100));
        }
    }
    private readonly Queue<ScenePlayerTargetSkillEvent> playerSkillEvents = new();
    private long playerSkillSequence;
    private uint playerSkillCastId;
    private readonly Queue<ScenePlayerTargetSkillFault> playerSkillFaults = new();
    private long playerSkillFaultSequence;

    public ScenePlayerTargetSkillError? TryBeginPlayerTargetSkill(ScenePlayerLease source,
        SceneBiologyCombatTarget target, CandidatePlayerMeleeTarget targetAttributes,
        ScenePlayerTargetSkillProfile profile, Func<ScenePlayerSkillResourceCommit> resourceCommit,
        out ScenePlayerTargetSkillPlan? plan, int furyDelta = 0,
        Func<PlayerOffensiveCacheSnapshot, float, ScenePlayerSkillResourceCommit>? impactCommit = null,
        Func<ScenePlayerImpactResourceInputs, ScenePlayerSkillResourceCommit>? impactObservationCommit = null)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(targetAttributes);
        return TryBeginPlayerSkillCore(source, target, targetAttributes, profile, resourceCommit, out plan, furyDelta, impactCommit, impactObservationCommit);
    }

    public ScenePlayerTargetSkillError? TryBeginPlayerCenteredSkill(ScenePlayerLease source,
        ScenePlayerTargetSkillProfile profile, Func<ScenePlayerSkillResourceCommit> resourceCommit,
        out ScenePlayerTargetSkillPlan? plan, int furyDelta = 0,
        Func<PlayerOffensiveCacheSnapshot, float, ScenePlayerSkillResourceCommit>? impactCommit = null,
        Func<ScenePlayerImpactResourceInputs, ScenePlayerSkillResourceCommit>? impactObservationCommit = null)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (profile.Definition.TargetMode > 3 && !(profile.Definition.IsFriendlyTargetEffectCast && profile.FriendlyTarget is not null))
            throw new ArgumentException("Centered or exact friendly effect cast requires its current target category.");
        return TryBeginPlayerSkillCore(source, null, null, profile, resourceCommit, out plan, furyDelta, impactCommit, impactObservationCommit);
    }

    internal bool IsPlayerSkillResourceActionCurrent(ScenePlayerLease source, uint castId)
    {
        lock (gate)
        {
            if (!TryPlayer(source, out var player) || !player.Actor.IsAlive
                || !playerTargetSkills.TryGetValue(source, out var pending) || pending.Plan.CastId != castId) return false;
            var plan = pending.Plan;
            return plan.Profile.KeepingArea || actors.TryGetValue(plan.TargetActorId, out var target) && target.Actor.IsAlive
                && (target.Token ?? target.Incarnation) == plan.TargetIncarnation;
        }
    }

    private ScenePlayerTargetSkillError? TryBeginPlayerSkillCore(ScenePlayerLease source,
        SceneBiologyCombatTarget? target, CandidatePlayerMeleeTarget? targetAttributes,
        ScenePlayerTargetSkillProfile profile, Func<ScenePlayerSkillResourceCommit> resourceCommit,
        out ScenePlayerTargetSkillPlan? plan, int furyDelta,
        Func<PlayerOffensiveCacheSnapshot, float, ScenePlayerSkillResourceCommit>? impactCommit,
        Func<ScenePlayerImpactResourceInputs, ScenePlayerSkillResourceCommit>? impactObservationCommit)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(resourceCommit);
        if (impactCommit is not null && impactObservationCommit is not null)
            throw new ArgumentException("One impact phase cannot own two resource callbacks.");
        ValidatePlayerTargetSkill(profile, targetAttributes);
        profile = profile with
        {
            FormulaSourceState = profile.FormulaSourceState?.Freeze(),
            Definition = profile.Definition with { EffectIds = Array.AsReadOnly(profile.Definition.EffectIds.ToArray()) },
            HitOffsets = Array.AsReadOnly(profile.HitOffsets.ToArray()),
            Movement = profile.Movement is { } movement
                ? movement with { EffectIds = Array.AsReadOnly(movement.EffectIds.ToArray()) } : null,
            CasterResources = profile.CasterResources is { } casterResources
                ? casterResources with { EffectIds = Array.AsReadOnly(casterResources.EffectIds.ToArray()) } : null,
            CutPresentations = profile.CutPresentations is { } presentations
                ? Array.AsReadOnly(presentations.ToArray()) : null,
            EffectKeys = profile.EffectKeys is { } effectKeys ? Array.AsReadOnly(effectKeys.ToArray()) : null,
            Charge = profile.Charge is { } capturedCharge ? capturedCharge with
            {
                HalfEffects = Array.AsReadOnly(capturedCharge.HalfEffects.ToArray()),
                FullEffects = Array.AsReadOnly(capturedCharge.FullEffects.ToArray()),
                OrdinaryReleaseEffects = Array.AsReadOnly(capturedCharge.OrdinaryReleaseEffects.ToArray()),
                FullTargetEffects = Array.AsReadOnly(capturedCharge.FullTargetEffects.ToArray()),
                OrdinarySelfReleaseEffects = Array.AsReadOnly(capturedCharge.OrdinarySelfReleaseEffects.ToArray()),
                FullSelfReleaseEffects = Array.AsReadOnly(capturedCharge.FullSelfReleaseEffects.ToArray()),
                SelfReleaseCommonPrograms = new System.Collections.ObjectModel.ReadOnlyDictionary<uint, CandidateCombatEffectProgram>(
                    capturedCharge.SelfReleaseCommonPrograms.ToDictionary())
            } : null,
            BloodEnergySpell = profile.BloodEnergySpell is { } capturedBloodSpell ? capturedBloodSpell with
                { HitEffects = Array.AsReadOnly(capturedBloodSpell.HitEffects.ToArray()) } : null,
            EidolonCombo = profile.EidolonCombo is { } capturedCombo ? capturedCombo with
                { CooldownSkills = Array.AsReadOnly(capturedCombo.CooldownSkills.ToArray()) } : null,
            BookVoidCast = profile.BookVoidCast is { } capturedBookCast ? capturedBookCast with
                { Definition = capturedBookCast.Definition with
                    { GeneratedSkills = Array.AsReadOnly(capturedBookCast.Definition.GeneratedSkills.ToArray()) } } : null,
            Area = profile.Area is { } area ? area with
            { BiologyTargets = new System.Collections.ObjectModel.ReadOnlyDictionary<uint, CandidatePlayerMeleeTarget>(area.BiologyTargets.ToDictionary()) } : null,
            KeepingTargets = profile.KeepingTargets is { } keepingTargets ? keepingTargets with
            { BiologyTargets = new System.Collections.ObjectModel.ReadOnlyDictionary<uint, CandidatePlayerMeleeTarget>(keepingTargets.BiologyTargets.ToDictionary()) } : null
        };
        lock (gate)
        {
            RequireNoHealthTransaction();
            UpdateActors();
            PrunePlayerTargetSkills();
            plan = null;
            if (!TryPlayer(source, out var player)) return ScenePlayerTargetSkillError.SourceLeaseInvalid;
            if (PlayerResourcesPending(source)) return ScenePlayerTargetSkillError.SkillPending;
            if (!CanAcceptLinkedPlayerSkill(source, profile.LinkedSkill)) return ScenePlayerTargetSkillError.SkillPending;
            if (!player.Actor.IsAlive) return ScenePlayerTargetSkillError.SourceDead;
            if (profile.EidolonCombo is { } combo && !CanUseEidolonCombo(source, combo, true, out var comboFailure))
            {
                Console.WriteLine($"[{DateTimeOffset.Now:O}] eidolon combo refused: owner={source.ActorId}, "
                    + $"skill={profile.Definition.SkillId}, partner={combo.Binding.PartnerClientId}, reason={comboFailure}");
                return ScenePlayerTargetSkillError.EidolonComboUnavailable;
            }
            if (profile.LimitedSkillSource is { } limited
                && (limited.Owner != new CombatEffectEntity(source.ActorId, source.Token)
                    || limited.SkillId != profile.Definition.SkillId
                    || !combatEffectOwners.TryGetValue(limited.Owner, out var limitedRuntime)
                    || !limitedRuntime.ValidateTemporarySkillSource(limited, LimitedSkillQualificationClock(limited))))
                return ScenePlayerTargetSkillError.ResourceRejected;
            if (profile.ShurikenCost != 0 && !CanConsumePlayerShuriken(source, profile.ShurikenCost))
                return ScenePlayerTargetSkillError.ShurikenUnavailable;
            if (profile.BookVoidCast is { } bookVoid && (profile.ProfessionRuntime is null
                || !profile.ProfessionRuntime.CanCastBookVoid(new(source.ActorId, source.Token), bookVoid)))
                return ScenePlayerTargetSkillError.BookVoidUnavailable;
            if (profile.LanceCast is { } lance && (profile.ProfessionRuntime is null
                || !profile.ProfessionRuntime.CanCastLance(new(source.ActorId, source.Token), lance)))
                return ScenePlayerTargetSkillError.LanceUnavailable;
            if (profile.ResonanceCast is { } resonance && (profile.ProfessionRuntime is null
                || !profile.ProfessionRuntime.CanCastResonance(new(source.ActorId, source.Token), resonance)))
                return ScenePlayerTargetSkillError.ResonanceUnavailable;
            if (profile.DragonPuppetCast is { } puppet && (profile.ProfessionRuntime is null
                || !profile.ProfessionRuntime.CanCastDragonPuppet(new(source.ActorId, source.Token), puppet)))
                return ScenePlayerTargetSkillError.ResourceRejected;
            if (profile.DragonStaffCast is { } dragon && (profile.ProfessionRuntime is null
                || !profile.ProfessionRuntime.CanCastDragonStaff(new(source.ActorId, source.Token), dragon)))
                return ScenePlayerTargetSkillError.ResourceRejected;
            if (profile.CasterEffectCast is { } casterEffects && (profile.ProfessionRuntime is null
                || !profile.ProfessionRuntime.CanCastCasterEffects(new(source.ActorId, source.Token), casterEffects)))
                return ScenePlayerTargetSkillError.CasterEffectsUnavailable;
            if (profile.DualPistolCast is { } pistol && (profile.ProfessionRuntime is null
                || !profile.ProfessionRuntime.CanCastDualPistol(new(source.ActorId, source.Token), pistol)))
                return ScenePlayerTargetSkillError.ResourceRejected;
            if (profile.StarballCast is { } starball && (profile.ProfessionRuntime is null
                || !profile.ProfessionRuntime.CanCastStarball(new(source.ActorId, source.Token), starball, elapsed)))
                return ScenePlayerTargetSkillError.StarballUnavailable;
            if (profile.GrudgeDelta != 0 && (profile.ProfessionRuntime is null
                || !profile.ProfessionRuntime.CanAddCastGrudge(new(source.ActorId, source.Token))))
                return ScenePlayerTargetSkillError.GrudgeUnavailable;
            if (profile.BloodEnergySpell is not null && (profile.ProfessionRuntime is null
                || !profile.ProfessionRuntime.CanGainCastBloodEnergy(new(source.ActorId, source.Token))))
                return ScenePlayerTargetSkillError.BloodGainUnavailable;
            if ((profile.RequiresBloodEnergy || profile.RequiresBloodSouls)
                && (profile.ProfessionRuntime?.ProfessionResource(new(source.ActorId, source.Token)) is not { } blood
                    || (blood.ClassMask & 131072) == 0
                    || profile.RequiresBloodEnergy && blood.BloodEnergy == 0 && (blood.Forms & 128) == 0
                    || profile.RequiresBloodSouls && (blood.BloodEnergy < 2 || (blood.Forms & 128) != 0)))
                return ScenePlayerTargetSkillError.BloodResourceUnavailable;
            if (profile.RequiredFormMask != 0 && (profile.ProfessionRuntime?.ProfessionResource(new(source.ActorId, source.Token))
                is not { } formState || (formState.Forms & profile.RequiredFormMask) == 0))
                return ScenePlayerTargetSkillError.RequiredFormUnavailable;
            if ((profile.RequiresGrudge || profile.RequiresGrudgeBurst)
                && (profile.ProfessionRuntime?.ProfessionResource(new(source.ActorId, source.Token)) is not { } tachi
                    || profile.RequiresGrudge && tachi.Grudge == 0 && (tachi.Forms & 4) == 0
                    || profile.RequiresGrudgeBurst && (tachi.Forms & 4) == 0))
                return ScenePlayerTargetSkillError.GrudgeUnavailable;
            if (PlayerSkillControlBlocked(player, profile)) return ScenePlayerTargetSkillError.SourceControlled;
            ScenePlayerAirSkillAdmission? airAdmission = null;
            if (profile.ActiveAirSkill is { } airSkill && !TryPreparePlayerAirSkill(player, airSkill, out airAdmission))
                return ScenePlayerTargetSkillError.SourceControlled;
            ScenePlayerTraceSkillAdmission? traceAdmission = null;
            if (profile.TraceAirSkill is { } traceSkill && !TryPreparePlayerTraceSkill(player, traceSkill, out traceAdmission, out var traceReason))
            {
                Console.WriteLine($"[{DateTimeOffset.Now:O}] trace skill admission refused: source=0x{source.ActorId:X8}/{source.Token:N}; "
                    + $"skill={profile.Definition.SkillId}; target={traceSkill.Capture.Selection.Target}; reason={traceReason}");
                return ScenePlayerTargetSkillError.TraceTargetUnavailable;
            }
            if (!EvaluateCombatQualification(player.CombatAuthority?.EffectsQualified))
                return ScenePlayerTargetSkillError.EffectQualificationUnavailable;
            if (playerFury.TryGetValue(source, out var furyOwner)
                && (furyOwner.PendingUpdate is not null || furyOwner.Faulted))
                return ScenePlayerTargetSkillError.FuryUpdatePending;
            if (player.Actor.OffensiveCache != profile.SourceCache || player.Actor.Level != profile.Attacker.Level)
                return ScenePlayerTargetSkillError.SourceProfileChanged;
            if (profile.FormulaSourceState is { } formulaSourceState
                && (player.KnownEnchants.IsComplete != formulaSourceState.IsComplete
                    || player.KnownEnchants.Stacks.Count != formulaSourceState.Stacks.Count
                    || formulaSourceState.Stacks.Any(pair => !player.KnownEnchants.Stacks.TryGetValue(pair.Key, out var count)
                        || count != pair.Value)))
                return ScenePlayerTargetSkillError.SourceProfileChanged;
            var victim = player;
            if (profile.FriendlyTarget is { } friendly)
            {
                if (!profile.Definition.IsFriendlyTargetEffectCast || !TryControlOwner(friendly, out var recipient)
                    || recipient!.Token != friendly.Incarnation || MapActorRetiring(recipient)
                    || !FriendlyPlayers(player, recipient)) return ScenePlayerTargetSkillError.TargetNotOffensive;
                victim = recipient;
                if (ActorReserved(victim)) return ScenePlayerTargetSkillError.SkillPending;
            }
            if (target is not null)
            {
                if (!actors.TryGetValue(target.Actor.ActorId, out victim)) return ScenePlayerTargetSkillError.TargetUnknown;
                if (ActorReserved(victim)) return ScenePlayerTargetSkillError.SkillPending;
                if (victim.Incarnation != target.Incarnation || victim.Actor.BiologyId != target.Actor.BiologyId
                    || victim.Actor.Level != targetAttributes!.Level) return ScenePlayerTargetSkillError.TargetProfileChanged;
                if (victim.Actor.Kind != SceneActorKind.Biology || !victim.Actor.IsOffensiveTarget || victim.IsMovingInvulnerable)
                    return ScenePlayerTargetSkillError.TargetNotOffensive;
            }
            if (!victim.Actor.IsAlive) return ScenePlayerTargetSkillError.TargetDead;
            if (playerTargetSkills.ContainsKey(source) || playerGathering.ContainsKey(source)) return ScenePlayerTargetSkillError.SkillPending;
            var key = (source, profile.CooldownOwnerSkillId ?? profile.Definition.SkillId);
            if (!CanUsePlayerSkillRepeatWindow(source, profile)) return ScenePlayerTargetSkillError.Cooldown;
            if (profile.ConsumesHolySword && (!playerHolySword.TryGetValue(source, out var holy) || holy.Value != 1000))
                return ScenePlayerTargetSkillError.HolySwordUnavailable;
            // V15 master cooldown expires at equality; the distinct actor gate
            // requires strictly later time. Do not merge the two comparisons.
            if ((profile.CooldownTenths != 0 || profile.RepeatWindow is not null)
                && playerSkillCooldowns.TryGetValue(key, out var cooldown) && elapsed < cooldown)
                return ScenePlayerTargetSkillError.Cooldown;
            if (playerSkillGates.TryGetValue(source, out var castGate) && elapsed <= castGate)
                return ScenePlayerTargetSkillError.CastGate;
            if (LocalScenePatrolPosition.DistanceSquared(player.Actor.Position, victim.Actor.Position)
                > (double)profile.MaximumRange * profile.MaximumRange) return ScenePlayerTargetSkillError.OutOfRange;
            if (profile.TargetCommands is { } targetCommands && !CanExecutePlayerTargetCommands(source, targetCommands))
                return ScenePlayerTargetSkillError.TargetCommandsUnavailable;
            if (profile.Movement is { } movementSource && !CanExecuteSpellMovement(movementSource.Runtime,
                movementSource.EffectIds, new(source.ActorId, source.Token),
                new(victim.Actor.ActorId, victim.Token ?? victim.Incarnation)))
                return ScenePlayerTargetSkillError.MovementUnavailable;
            // Compute every time/sequence reservation before a resource adapter
            // can commit, so malformed inputs cannot fail after a transaction.
            var firstOffset = profile.LinkedSkill is { DirectionalAttack: true } launch
                ? TimeSpan.FromTicks(Math.Min(launch.LaunchOffset.Ticks, profile.HitOffsets[0].Ticks)) : profile.HitOffsets[0];
            var firstDue = elapsed + firstOffset;
            var preparationTime = TimeSpan.FromMilliseconds((profile.Preparation?.Tenths ?? 0) * 100L);
            var nextCooldown = elapsed + preparationTime + TimeSpan.FromMilliseconds(profile.CooldownTenths * 100L);
            var nextGate = elapsed + preparationTime + TimeSpan.FromMilliseconds(profile.CastGateTenths * 100L);
            var nextCastId = checked(++playerSkillCastId);

            ScenePlayerSkillResourceCommit resources;
            try { resources = RunPlayerResourceCommit(source, player, resourceCommit, combatResource: true); }
            catch (Exception error) when (error is InvalidDataException or Impact.Server.Persistence.CharacterAssetUnavailableException)
                { return ScenePlayerTargetSkillError.ResourceRejected; }
            if (!StillOwnsResourcePlayer(source, player)) return ScenePlayerTargetSkillError.SourceLeaseInvalid;
            if (resources is null || !resources.Accepted) return ScenePlayerTargetSkillError.ResourceRejected;
            var resolved = profile;
            if (resources.Attacker is not null || resources.SourceCache is not null)
            {
                if (resources.Attacker is null || resources.SourceCache is null || resources.Profile is null
                    || !PlayerOffensiveCacheSnapshot.TryCreate(resources.Profile, out var committed)
                    || committed != resources.SourceCache) return ScenePlayerTargetSkillError.ResourceRejected;
                resolved = profile with { Attacker = resources.Attacker, SourceCache = resources.SourceCache };
                try { ValidatePlayerTargetSkill(resolved, targetAttributes); }
                catch (ArgumentException) { return ScenePlayerTargetSkillError.ResourceRejected; }
            }
            if (resources.Profile is not null)
                ApplyPlayerResourceProfile(player, resources.Profile);
            if (player.Actor.OffensiveCache != resolved.SourceCache || player.Actor.Level != resolved.Attacker.Level)
                return ScenePlayerTargetSkillError.SourceProfileChanged;
            UpdateActors();
            if (!player.Actor.IsAlive) return ScenePlayerTargetSkillError.SourceDead;
            if (PlayerSkillControlBlocked(player, resolved)) return ScenePlayerTargetSkillError.SourceControlled;
            if (resolved.EidolonCombo is { } resolvedCombo && !CanUseEidolonCombo(source, resolvedCombo, true, out _))
                return ScenePlayerTargetSkillError.EidolonComboUnavailable;
            if (!actors.TryGetValue(victim.Actor.ActorId, out var currentVictim) || !ReferenceEquals(currentVictim, victim))
                return ScenePlayerTargetSkillError.TargetProfileChanged;
            if (!victim.Actor.IsAlive) return ScenePlayerTargetSkillError.TargetDead;
            if (victim.IsMovingInvulnerable) return ScenePlayerTargetSkillError.TargetNotOffensive;
            if (LocalScenePatrolPosition.DistanceSquared(player.Actor.Position, victim.Actor.Position)
                > (double)profile.MaximumRange * profile.MaximumRange) return ScenePlayerTargetSkillError.OutOfRange;
            // Other players can advance the scene during persistence. Start the
            // admitted action at publication, with its own unique cast identity.
            firstDue = elapsed + firstOffset;
            nextCooldown = elapsed + preparationTime + TimeSpan.FromMilliseconds(profile.CooldownTenths * 100L);
            nextGate = elapsed + preparationTime + TimeSpan.FromMilliseconds(profile.CastGateTenths * 100L);
            if (resolved.RepeatWindow is not null && (!CanUsePlayerSkillRepeatWindow(source, resolved)
                || playerSkillCooldowns.TryGetValue(key, out var repeatCooldown) && elapsed < repeatCooldown))
                return ScenePlayerTargetSkillError.Cooldown;
            var repeated = PreparePlayerSkillRepeatWindow(source, resolved);
            if (repeated is not null)
            {
                // Only a fully admitted input spends a window slot. Preserve
                // the raw full CD in its typed policy, while ordinary action
                // presentation publishes this actual short/final deadline.
                resolved = resolved with { CooldownTenths = repeated.PublishedCooldownTenths };
                nextCooldown = repeated.CooldownUntil;
            }
            // Native OnHitLife/HitMagicSkill calculates damage at the first
            // impact, after attack effects and first-hit weapon resources.
            // A start packet carries no resolved hit/damage result.
            var slices = new int[resolved.HitOffsets.Count];
            var admittedPlan = new ScenePlayerTargetSkillPlan(source, victim.Actor.ActorId,
                victim.Token ?? victim.Incarnation, player.Actor.OffensiveCacheRevision,
                nextCastId, player.Actor.Position, resolved, null, Array.AsReadOnly(slices), elapsed);
            // A qualified C_Spell original66..68 secondary root owns only the
            // caster and has no main-root victim. Commit it inside this same
            // admission cut, before forming the authoritative pending plan,
            // cooldown, caster resource, event or main-root effect is installed:
            // a gap, stale proposal or rejected commit refuses the complete cast
            // instead of leaving a partially executed definition.
            if (!TryCommitPlayerSkillAdditionalRoots(resolved, new(source.ActorId, source.Token),
                out var additionalRootReason))
            {
                RecordPlayerSkillFault(admittedPlan, additionalRootReason!);
                return ScenePlayerTargetSkillError.ResourceRejected;
            }
            // A caster-owned resource/secondary root publishes its complete
            // Buff attribute frame synchronously. There is no pending action
            // yet for PublishBuffAttributeSnapshot to rebase; capturing a plan
            // before that publication gives it a stale source revision before
            // its first clock cut. Keep the qualified profile/cache unchanged
            // and anchor the new plan to the actual post-commit actor frame.
            // First-impact resolution still obtains all damage/effect inputs
            // from its own complete current participant reservation.
            plan = admittedPlan with { SourceOffensiveRevision = player.Actor.OffensiveCacheRevision };
            playerOrdinaryAttacks.Remove(source);
            playerSkillCooldowns[key] = nextCooldown;
            CommitPlayerSkillRepeatWindow(source, resolved, repeated);
            playerSkillGates[source] = nextGate;
            var pending = new PendingPlayerTargetSkill(plan, firstDue, targetAttributes, impactCommit, impactObservationCommit)
            { AirAdmission = airAdmission, TraceAdmission = traceAdmission };
            if (airAdmission is not null) player.AirHeightReportedAt = null;
            if (pending.ActionStarted) PinPlayerSkillChain(pending, victim);
            plan = pending.Plan;
            playerTargetSkills[source] = pending;
            BeginEidolonCombo(plan);
            if (victim.Actor.Kind == SceneActorKind.Biology) SetPlayerSummonTarget(source, victim.Actor.ActorId);
            var facingX = victim.Actor.Position.X - player.Actor.Position.X;
            var facingY = victim.Actor.Position.Y - player.Actor.Position.Y;
            var facingLength = MathF.Sqrt(facingX * facingX + facingY * facingY);
            if (facingLength > 0) player.FacingDirection = new(facingX / facingLength, facingY / facingLength);
            if (resolved.Area is { ShapeMode: 1 } line)
            {
                pending.Plan = pending.Plan with { DirectionalVisualEnd = new(
                    player.Actor.Position.X + player.FacingDirection.X * line.ForwardRange,
                    player.Actor.Position.Y + player.FacingDirection.Y * line.ForwardRange) };
                plan = pending.Plan;
            }
            CommitPlayerFuryCast(source, player, furyDelta);
            if (resolved.BookVoidCast is { } bookCast)
            { resolved.ProfessionRuntime!.CommitBookVoidCast(new(source.ActorId, source.Token), bookCast); version++; }
            if (resolved.GrudgeDelta != 0)
            { resolved.ProfessionRuntime!.AddCastGrudge(new(source.ActorId, source.Token), resolved.GrudgeDelta); version++; }
            if (resolved.BloodEnergySpell is { } bloodSpell)
            { resolved.ProfessionRuntime!.GainCastBloodEnergy(new(source.ActorId, source.Token), bloodSpell.CastGain); version++; }
            if (resolved.ShurikenCost != 0) ChangePlayerShuriken(source, -resolved.ShurikenCost);
            if (resolved.StarballCast is { Selector: 33 or 34 } starballCast)
            { resolved.ProfessionRuntime!.CommitStarballCast(new(source.ActorId, source.Token), starballCast, elapsed); version++; }
            if (resolved.ShurikenPartnerEffect != 0) ApplyPlayerSummonPartnerEffect(source, resolved);
            if (resolved.ConsumesHolySword && resolved.Preparation is null) ConsumePlayerHolySword(source);
            if (resolved.Preparation is not null)
                RecordPlayerSkillEvent(plan, SceneOrdinaryCombatEventKind.Preparing, -1, 0, null);
            else
            {
                if (!CommitPlayerSkillCasterResources(plan))
                {
                    RecordPlayerSkillFault(plan, "skill-caster-resource-proposal-unavailable");
                    return ScenePlayerTargetSkillError.ResourceRejected;
                }
                if (resolved.Movement is { } instantMovement)
                {
                    if (!TryExecuteSpellMovement(instantMovement.Runtime, instantMovement.EffectIds,
                        new(source.ActorId, source.Token), new(plan.TargetActorId, plan.TargetIncarnation),
                        animationSelector: instantMovement.RunsDuringSkillAction ? resolved.Definition.AnimationSelector : null,
                        playerSkillCastId: plan.CastId, actionVisual: instantMovement.ConcurrentActionVisual))
                    {
                        RecordPlayerSkillFault(plan, "skill-movement-effect-proposal-unavailable");
                        CancelPlayerTargetSkill(source);
                        return ScenePlayerTargetSkillError.ResourceRejected;
                    }
                    pending.MovementApplied = true;
                    pending.Plan = pending.Plan with { ActionPosition = instantMovement.RunsDuringSkillAction ? null : player.Actor.Position };
                    plan = pending.Plan;
                }
                if (!TryConsumeTemporarySkillUse(pending))
                {
                    RecordPlayerSkillFault(plan, "limited-skill-original-source-unavailable-at-start");
                    CancelPlayerTargetSkill(source); return ScenePlayerTargetSkillError.ResourceRejected;
                }
                RecordPlayerSkillEvent(plan, SceneOrdinaryCombatEventKind.Started, -1, 0, null);
                pending.StartPublished = true;
            }
            return null;
        }
    }

    public int DispatchPlayerTargetSkills()
    {
        lock (gate)
        {
            RequireNoHealthTransaction();
            UpdateActors();
            PrunePlayerTargetSkills();
            var committed = 0;
            foreach (var (source, pending) in playerTargetSkills.OrderBy(pair => pair.Key.ActorId).ToArray())
            {
                if (pending.Plan.Profile.EidolonCombo is { } combo
                    && TryControlOwner(new(combo.Eidolon.ActorId, combo.Eidolon.Incarnation), out var companion)
                    && ActorClockReserved(companion!)) continue;
                if (!pending.Plan.Profile.KeepingArea && actors.TryGetValue(pending.Plan.TargetActorId, out var reservedTarget) && ActorClockReserved(reservedTarget)) continue;
                // A trace's selected victim remains a real read dependency
                // after the self cast's admission reservation has ended. Do
                // not sample another operation's installed private image.
                if (pending.TraceAdmission is { } traceRead
                    && TryControlOwner(traceRead.Source.Capture.Selection.Target, out var traceTarget)
                    && (ActorClockReserved(traceTarget!) || targetHealthReservations.ContainsKey(Entity(traceTarget!)))) continue;
                if (CandidateEffectSkillOrigin.IsExclusivePartyBuff(pending.Plan.Profile.Definition)
                    && PartyBuffEffectParticipants(source, pending.Plan.Profile.Definition)
                        .Concat(SelectCenteredFriendlySpellTargets(source, pending.Plan.Profile.Definition))
                        .Any(entity => TryControlOwner(entity, out var recipient) && ActorClockReserved(recipient!))) continue;
                if (PlayerResourcesPending(source)
                    || !playerTargetSkills.TryGetValue(source, out var active) || !ReferenceEquals(active, pending)) continue;
                var catchUpCuts = 0;
            DispatchScheduledCut:
                if (pending.KeepingUntil is { } deadline && elapsed >= deadline)
                {
                    AwaitPlayerKeepingCycleEnd(source, pending);
                    if (pending.KeepingCycleEndAt is { } cappedEnd && elapsed >= cappedEnd) RemovePlayerTargetSkill(source);
                    continue;
                }
                if (pending.KeepingCycleEndAt is { } cycleEnd)
                {
                    if (elapsed < cycleEnd) continue;
                    pending.KeepingCycleEndAt = null;
                    if (!TryAdvancePlayerSkillKeeping(source, pending))
                    { RemovePlayerTargetSkill(source); continue; }
                    // The next action starts at its scheduled boundary. No
                    // hit/resource phase runs while the previous clip tails.
                }
                if (pending.ActionStarted && elapsed < pending.Plan.StartedAt) continue;
                if (!pending.ActionStarted)
                {
                    if (pending.Plan.Profile.Charge is not null && !AdvancePlayerSkillCharge(source, pending))
                    { RecordPlayerSkillFault(pending.Plan, "skill-charge-effects-unavailable"); CancelPlayerTargetSkill(source); continue; }
                    if (elapsed < pending.Plan.StartedAt + TimeSpan.FromMilliseconds(pending.Plan.Profile.Preparation!.Tenths * 100L))
                        continue;
                    if (pending.Plan.Profile.ConsumesHolySword)
                    {
                        if (!playerHolySword.TryGetValue(source, out var holy) || holy.Value != 1000)
                        {
                            RecordPlayerSkillFault(pending.Plan, "holy-sword-charge-resource-no-longer-full");
                            CancelPlayerTargetSkill(source);
                            continue;
                        }
                        ConsumePlayerHolySword(source);
                    }
                    if (pending.Plan.Profile.Charge is not null)
                    {
                        if (!TryResolvePlayerSkillChargeReleaseProfile(source, pending.Plan.Profile, out var releaseProfile))
                        { CancelPlayerTargetSkill(source, "held-skill-release-area-unqualified"); continue; }
                        pending.Plan = pending.Plan with { Profile = releaseProfile };
                    }
                    pending.ActionStarted = true;
                    PinPlayerSkillChain(pending, actors[pending.Plan.TargetActorId]);
                }
                if (!pending.ChargeReleaseSelfEffectsApplied)
                {
                    if (!TryCommitPlayerSkillChargeReleaseSelfEffects(source, pending))
                    { CancelPlayerTargetSkill(source, "held-skill-self-release-commit-rejected"); continue; }
                    pending.ChargeReleaseSelfEffectsApplied = true;
                }
                if (!pending.AdditionalRootsApplied)
                {
                    if (!TryCommitPlayerSkillAdditionalRoots(pending.Plan.Profile with
                        { Preparation = null, LanceCast = null, CasterEffectCast = null }, new(source.ActorId, source.Token), out var riderReason))
                    {
                        RecordPlayerSkillFault(pending.Plan, riderReason ?? "prepared-additional-root-commit-rejected");
                        CancelPlayerTargetSkill(source); continue;
                    }
                    pending.AdditionalRootsApplied = true;
                }
                if (!pending.MovementApplied)
                {
                    if (pending.Plan.Profile.Movement is { } movement && !TryExecuteSpellMovement(movement.Runtime,
                        movement.EffectIds, new(source.ActorId, source.Token),
                        new(pending.Plan.TargetActorId, pending.Plan.TargetIncarnation),
                        animationSelector: movement.RunsDuringSkillAction ? pending.Plan.Profile.Definition.AnimationSelector : null,
                        playerSkillCastId: pending.Plan.CastId, actionVisual: movement.ConcurrentActionVisual))
                    {
                        RecordPlayerSkillFault(pending.Plan, "skill-movement-effect-proposal-unavailable");
                        CancelPlayerTargetSkill(source);
                        continue;
                    }
                    pending.MovementApplied = true;
                    if (pending.Plan.Profile.Movement is { RunsDuringSkillAction: false })
                        pending.Plan = pending.Plan with { ActionPosition = actors[source.ActorId].Actor.Position };
                }
                if (!pending.StartPublished)
                {
                    if (!TryConsumeTemporarySkillUse(pending))
                    {
                        RecordPlayerSkillFault(pending.Plan, "limited-skill-original-source-unavailable-at-start");
                        CancelPlayerTargetSkill(source); continue;
                    }
                    RecordPlayerSkillEvent(pending.Plan, SceneOrdinaryCombatEventKind.Started, -1, 0, null);
                    pending.StartPublished = true;
                }
                if (elapsed < pending.Due) continue;
                var plan = pending.Plan;
                if (pending.ResolvedTargets is null)
                {
                    var player = actors[source.ActorId];
                    var victim = plan.Profile.KeepingArea ? player : actors[plan.TargetActorId];
                    if (playerFury.TryGetValue(source, out var pendingFury))
                    {
                        if (pendingFury.Faulted) { CancelPlayerTargetSkill(source); continue; }
                        if (pendingFury.PendingUpdate is not null) continue;
                    }
                    if (!pending.AttackEffectsProcessed)
                    {
                        // Recovery and owner/friendly effects share cast
                        // scheduling but do not produce an attacking hit.
                        try { if (plan.Profile.ActiveAirSkill is null && !plan.Profile.Definition.IsSelfEffectCast)
                            ExecutePlayerFuryAttack(source, pending.TriggerToken); }
                        catch (Exception error) when (Impact.Server.Persistence.StorageFailure.IsBusy(error)) { continue; }
                        pending.AttackEffectsProcessed = true;
                    }
                    if (!victim.Actor.IsAlive) { CancelPlayerTargetSkill(source); continue; }
                    var resolvedProfile = plan.Profile;
                    if (playerFury.TryGetValue(source, out var owner) && owner.Profile is { } dynamicProfile)
                        resolvedProfile = resolvedProfile with
                        {
                            Attacker = dynamicProfile.EffectAttacker,
                            SourceCache = player.Actor.OffensiveCache!
                        };
                    if (!pending.ImpactResourcesCommitted && (pending.ImpactCommit is not null || pending.ImpactObservationCommit is not null))
                    {
                        ScenePlayerSkillResourceCommit resources;
                        try
                        {
                            var cacheBefore = player.Actor.OffensiveCache!;
                            var percentBefore = playerFury.TryGetValue(source, out var fury) ? fury.CommittedAttackPercent : 0;
                            var inputs = new ScenePlayerImpactResourceInputs(source, plan.CastId,
                                new(plan.TargetActorId, plan.TargetIncarnation), cacheBefore, percentBefore, player.Actor.CurrentHp);
                            resources = RunPlayerResourceCommit(source, player, () => pending.ImpactObservationCommit is { } observation
                                ? observation(inputs) : pending.ImpactCommit!(cacheBefore, percentBefore), combatResource: true);
                        }
                        catch (SceneAssetDependencyPendingException) { continue; }
                        catch (Exception error) when (Impact.Server.Persistence.StorageFailure.IsBusy(error)) { continue; }
                        catch (Exception error) when (Impact.Server.Persistence.StorageFailure.IsDatabase(error) || error is InvalidDataException or ArgumentException or Impact.Server.Persistence.CharacterAssetUnavailableException)
                        { CancelPlayerTargetSkill(source, "skill-impact-resource-preparation-rejected: " + error.Message); continue; }
                        if (!resources.Accepted || resources.Profile is null || resources.Attacker is null
                            || resources.SourceCache is null || !PlayerOffensiveCacheSnapshot.TryCreate(resources.Profile, out var cache)
                            || cache != resources.SourceCache)
                        { CancelPlayerTargetSkill(source, "skill-impact-resource-profile-unqualified: " + resources.Detail); continue; }
                        if (!StillOwnsResourcePlayer(source, player)) continue;
                        ApplyPlayerResourceProfile(player, resources.Profile);
                        pending.WeaponReceipt = resources.WeaponReceipt;
                        pending.ImpactResourcesCommitted = true;
                        resolvedProfile = resolvedProfile with { Attacker = resources.Attacker, SourceCache = resources.SourceCache };
                        UpdateActors();
                        if (!playerTargetSkills.TryGetValue(source, out active) || !ReferenceEquals(active, pending))
                        {
                            RecordPlayerSkillEvent(plan, SceneOrdinaryCombatEventKind.ResourcesCommitted, -1, 0, null, pending.WeaponReceipt);
                            continue;
                        }
                        if (!player.Actor.IsAlive || PlayerSkillControlBlocked(player, resolvedProfile)
                            // Keeping areas resolve around the caster, while
                            // resource inputs retain the admitted enemy identity.
                            // Revalidate the actual resolution anchor captured
                            // before the callback, rather than mixing the two.
                            || !actors.TryGetValue(victim.Actor.ActorId, out var currentTarget) || !ReferenceEquals(currentTarget, victim)
                            || !victim.Actor.IsAlive || victim.IsMovingInvulnerable)
                        {
                            RecordPlayerSkillEvent(plan, SceneOrdinaryCombatEventKind.ResourcesCommitted, -1, 0, null, pending.WeaponReceipt);
                            CancelPlayerTargetSkill(source, "skill-impact-resolution-anchor-no-longer-qualified"); continue;
                        }
                    }
                    plan = plan with
                    {
                        Profile = resolvedProfile,
                        SourceOffensiveRevision = player.Actor.OffensiveCacheRevision
                    };
                    pending.Plan = plan;
                    if (plan.Profile.LinkedSkill is { DirectionalAttack: true })
                    {
                        // The launch and parent damage have separate deadlines.
                        // First-impact costs settle once before the early waves;
                        // the parent's actual hit keys retain their damage budget.
                        LaunchLinkedDirectionalSkills(pending, victim);
                    }
                    if (resolvedProfile.TargetCommands is { } commandSource)
                    {
                        CandidateEffectBatchProposal command;
                        IReadOnlyList<CurrentEffectBuffBinding> bindings;
                        try
                        {
                            command = commandSource.Prepare(new(victim.Actor.ActorId, victim.Token ?? victim.Incarnation), elapsed);
                            bindings = resolvedProfile.BuffNotifications!.Resolve(command.Result, elapsed)
                                ?? throw new InvalidDataException("No command metadata bindings.");
                        }
                        catch (Exception error) when (error is ArgumentException or InvalidDataException or InvalidOperationException)
                        { RecordPlayerSkillFault(plan, "target-command-preparation: " + error.Message); RemovePlayerTargetSkill(source); continue; }
                        if (!TryCommitPlayerSelfSkillEffects(pending, command, bindings))
                        { RecordPlayerSkillFault(plan, "target-command-commit-rejected"); RemovePlayerTargetSkill(source); continue; }
                        var pets = commandSource.Commands.SelectMany(item => PlayerCommandSummons(new(source.ActorId, source.Token), item))
                            .Select(entry => entry.Actor.ActorId).Distinct().Order().ToArray();
                        Console.WriteLine($"[{DateTimeOffset.Now:O}] targeted command committed: actor={source.ActorId}, skill={resolvedProfile.Definition.SkillId}, "
                            + $"cast={plan.CastId}, target=0x{victim.Actor.ActorId:X8}, pets={string.Join(',', pets.Select(id => $"0x{id:X8}"))}");
                        RecordPlayerSkillEvent(plan, SceneOrdinaryCombatEventKind.CutCommitted, 0, 0, null, pending.WeaponReceipt, command.Result);
                        RemovePlayerTargetSkill(source); committed++; continue;
                    }
                    if (resolvedProfile.SelfEffects is { } selfEffects)
                    {
                        using var teamAdmission = resolvedProfile.Definition.TargetMode == 3 || resolvedProfile.FriendlyTarget is not null
                            ? teamMemberships.EnterAdmission() : null;
                        CandidateEffectBatchProposal self;
                        IReadOnlyList<CurrentEffectBuffBinding> bindings;
                        try
                        {
                            self = resolvedProfile.PlannedSelfEffects is { } plannedSelfEffects
                                ? plannedSelfEffects(plan, elapsed) : selfEffects(elapsed);
                            bindings = resolvedProfile.BuffNotifications!.Resolve(self.Result, elapsed)
                                ?? throw new InvalidDataException("No native buff metadata bindings.");
                        }
                        catch (Exception error) when (error is ArgumentException or InvalidDataException or InvalidOperationException)
                        { RecordPlayerSkillFault(plan, "self-skill-effect-preparation: " + error.Message); RemovePlayerTargetSkill(source); continue; }
                        if (!TryCommitPlayerSelfSkillEffects(pending, self, bindings))
                        { RecordPlayerSkillFault(plan, "self-skill-effect-commit-rejected"); RemovePlayerTargetSkill(source); continue; }
                        RecordPlayerSkillEvent(plan, SceneOrdinaryCombatEventKind.CutCommitted, 0, 0, null, pending.WeaponReceipt, self.Result);
                        RemovePlayerTargetSkill(source); committed++; continue;
                    }
                    var targets = new List<ScenePlayerTargetSkillPlan>();
                    var qualifiedTargets = new List<(Entry Entry, CandidatePlayerMeleeTarget Attributes, CandidatePlayerSkillDamageInputs Damage)>();
                    string? damageOwnerFailure = null;
                    foreach (var (entry, attributes) in SelectPlayerSkillVictims(pending, victim))
                    {
                        if (resolvedProfile.OrderedEffects is not null)
                        {
                            targets.Add(plan with
                            {
                                TargetActorId = entry.Actor.ActorId,
                                TargetIncarnation = entry.Incarnation
                            });
                            continue;
                        }
                        if (!TryResolvePlayerSkillDamageOwners(source, resolvedProfile, entry, out var damageInputs, out damageOwnerFailure))
                            break;
                        qualifiedTargets.Add((entry, attributes, damageInputs!));
                    }
                    // Resolve every target before RNG or HP mutation. A later
                    // unknown damage owner must not leave a partial area hit.
                    if (damageOwnerFailure is not null)
                    { RecordPlayerSkillFault(plan, damageOwnerFailure); RemovePlayerTargetSkill(source); continue; }
                    try
                    {
                        foreach (var (entry, attributes, damageInputs) in qualifiedTargets)
                        {
                            var result = CombatDamageCalculator.Resolve(new PlayerSkillDamageRequest(resolvedProfile.Attacker, attributes,
                                damageInputs, damageInputs.ElementModifiers is not null
                                    ? CandidatePlayerTargetSkillBranch.NormalPlayerToOrdinaryBiologyQualifiedElementEffects
                                    : damageInputs.BaseDamageModifiers is not null
                                        ? CandidatePlayerTargetSkillBranch.NormalPlayerToOrdinaryBiologyQualifiedBaseDamage
                                        : CandidatePlayerTargetSkillBranch.NormalPlayerToOrdinaryBiologyEmptyCombatEffects,
                                CandidatePlayerMeleeParameters.V15Defaults), combatRandom);
                            var count = result.Outcome == CandidateOrdinaryMeleeOutcome.Miss ? 1 : resolvedProfile.HitOffsets.Count;
                            var slices = CombatDamageCalculator.AllocateSkillHits(result.ResolvedDamage, count, resolvedProfile.DamageAllocation);
                            targets.Add(plan with
                            {
                                Profile = resolvedProfile with { Definition = resolvedProfile.Definition with { Damage = damageInputs } },
                                TargetActorId = entry.Actor.ActorId,
                                TargetIncarnation = entry.Incarnation,
                                Result = result,
                                DamageSlices = Array.AsReadOnly(slices)
                            });
                        }
                    }
                    catch (Exception error) when (error is ArgumentException or InvalidDataException or InvalidOperationException or OverflowException)
                    { RecordPlayerSkillFault(plan, "skill-damage-calculation-failed: " + error.Message); RemovePlayerTargetSkill(source); continue; }
                    pending.ResolvedTargets = targets.AsReadOnly();
                }
                if (plan.Profile.LinkedSkill is { DirectionalAttack: true }
                    && elapsed < plan.StartedAt + plan.Profile.HitOffsets[pending.NextSlice])
                {
                    pending.Due = plan.StartedAt + plan.Profile.HitOffsets[pending.NextSlice];
                    continue;
                }
                if (plan.Profile.OrderedEffects is not null)
                {
                    if (plan.Profile.KeepingArea && !RefreshKeepingAreaTargets(pending))
                    { RecordPlayerSkillFault(plan, "keeping-area-target-owner-unavailable"); RemovePlayerTargetSkill(source); continue; }
                    if (!TryDispatchOrderedPlayerSkill(pending, out var cuts, out var reason))
                    {
                        if (reason is "reward-admission-deferred" or "effect-participant-reservation-deferred") continue;
                        RecordPlayerSkillFault(plan, reason!);
                        RemovePlayerTargetSkill(source);
                        continue;
                    }
                    committed += cuts;
                    AdvancePendingPlayerSkill(source, pending);
                    continue;
                }
                if (!TryReadPlayerLineBarrier(pending, out var lineBarrier, out var lineReason))
                {
                    if (lineReason == "effect-participant-reservation-deferred") continue;
                    RecordPlayerSkillFault(plan, lineReason!); RemovePlayerTargetSkill(source); continue;
                }
                var lineExcluded = pending.ResolvedTargets.Where(targetPlan => actors.TryGetValue(targetPlan.TargetActorId, out var target)
                    && target.Incarnation == targetPlan.TargetIncarnation && IsBehindLinearBarrier(lineBarrier, target))
                    .Select(targetPlan => targetPlan.TargetActorId).ToHashSet();
                var cutTargets = pending.ResolvedTargets.Where(targetPlan => !lineExcluded.Contains(targetPlan.TargetActorId) &&
                    pending.NextSlice < targetPlan.DamageSlices.Count
                    && actors.TryGetValue(targetPlan.TargetActorId, out var entry)
                    && entry.Incarnation == targetPlan.TargetIncarnation && entry.Actor.IsAlive
                    && !entry.IsMovingInvulnerable).ToArray();
                if (cutTargets.Any(targetPlan => DamageTransferParticipantsBlocked(actors[targetPlan.TargetActorId]))) continue;
                CandidateEffectBatchProposal? effects = null;
                IReadOnlyList<CurrentEffectBuffNotification> buffNotifications = Array.Empty<CurrentEffectBuffNotification>();
                if (plan.Profile.Effects is { } effectSource && plan.Profile.EffectKeys![pending.NextSlice])
                {
                    var contexts = cutTargets.Where(targetPlan => targetPlan.Result!.Outcome != CandidateOrdinaryMeleeOutcome.Miss)
                        .Select(targetPlan =>
                        {
                            var entry = actors[targetPlan.TargetActorId];
                            var damage = targetPlan.DamageSlices[pending.NextSlice];
                            return new ScenePlayerSkillEffectContext(targetPlan, pending.NextSlice, elapsed,
                                entry.Actor.CurrentHp, PreviewCombatDamage(entry, checked((uint)damage)).CurrentHp);
                        }).ToArray();
                    if (contexts.Length != 0)
                    {
                        try
                        {
                            healthTransactionInProgress = true;
                            try { effects = effectSource.Prepare(Array.AsReadOnly(contexts)); }
                            finally { healthTransactionInProgress = false; }
                        }
                        catch (Exception error) when (error is ArgumentException or InvalidOperationException or InvalidDataException)
                        { RecordPlayerSkillFault(plan, "skill-effect-adapter-error: " + error.GetType().Name); RemovePlayerTargetSkill(source); continue; }
                        var reason = effects is null ? "skill-effect-adapter-returned-no-proposal"
                            : !effects.Result.Accepted ? effects.Result.Reason ?? "skill-effect-graph-unavailable"
                            : !effects.CanCommit ? "skill-effect-proposal-stale"
                            : !MatchesPlayerSkillEffectRoots(contexts, effects.Result) ? "skill-effect-spell-root-mismatch" : null;
                        if (reason is not null)
                        { RecordPlayerSkillFault(plan, reason); RemovePlayerTargetSkill(source); continue; }
                        if (!ValidateCombatEffectControlProposal(effects!))
                        { RecordPlayerSkillFault(plan, "skill-effect-control-owner-state-mismatch"); RemovePlayerTargetSkill(source); continue; }
                        if (plan.Profile.BuffNotifications is { } buffSource)
                        {
                            try
                            {
                                healthTransactionInProgress = true;
                                try
                                {
                                    var bindings = buffSource.Resolve(effects!.Result, elapsed)
                                        ?? throw new InvalidDataException("No native buff metadata bindings.");
                                    buffNotifications = CombatEffectBuffNotifications.Prepare(effects.Result, elapsed, bindings);
                                }
                                finally { healthTransactionInProgress = false; }
                            }
                            catch (Exception error) when (error is ArgumentException or InvalidOperationException or InvalidDataException or OverflowException)
                            { RecordPlayerSkillFault(plan, "skill-buff-notification-adapter-error: " + error.GetType().Name); RemovePlayerTargetSkill(source); continue; }
                        }
                        try
                        {
                            buffNotifications = PrepareCombatBuffPublication(effects!,
                                plan.Profile.BuffNotifications is null ? null : buffNotifications);
                        }
                        catch (Exception error) when (error is ArgumentException or InvalidDataException or OverflowException)
                        { RecordPlayerSkillFault(plan, "skill-buff-notification-adapter-error: " + error.GetType().Name); RemovePlayerTargetSkill(source); continue; }
                    }
                }
                var firstReceipt = pending.NextSlice == 0 ? pending.WeaponReceipt : null;
                var preparedCuts = new Dictionary<ScenePlayerTargetSkillPlan, HealthAmount>();
                try
                {
                    foreach (var targetPlan in cutTargets)
                        preparedCuts[targetPlan] = PrepareCombatDamage(actors[targetPlan.TargetActorId],
                            checked((uint)targetPlan.DamageSlices[pending.NextSlice]), ref effects, new(new(source.ActorId, source.Token), plan.Profile.Definition.SkillId));
                    if (effects is not null) buffNotifications = PrepareCombatBuffPublication(effects,
                        buffNotifications.Count == 0 ? null : buffNotifications);
                }
                catch (DamageTransferDeferredException) { continue; }
                catch (Exception error) when (error is ArgumentException or InvalidDataException or InvalidOperationException or OverflowException)
                { RecordPlayerSkillFault(plan, "skill-shield-preparation-rejected: " + error.Message); RemovePlayerTargetSkill(source); continue; }
                var committedCuts = new List<(ScenePlayerTargetSkillPlan Plan, int Damage, SceneHealthChange Change, PlayerWeaponResourceReceipt? Receipt)>();
                void CommitCuts()
                {
                    foreach (var targetPlan in cutTargets)
                    {
                        var victim = actors[targetPlan.TargetActorId];
                        var damage = targetPlan.DamageSlices[pending.NextSlice];
                        var hp = preparedCuts[targetPlan].CurrentHp;
                        var change = CommitHealth(victim, hp, victim.Actor.MaxHp, source.ActorId,
                            resolvedIncomingDamage: preparedCuts[targetPlan].PreparedDamage, healthResolution: preparedCuts[targetPlan].Resolution);
                        if (change.ActualDamage > 0 && victim.Actor.IsAlive && victim.Ai is not null)
                        {
                            var identity = new SceneOrdinaryAiTargetIdentity(source.ActorId, source.Token);
                            AddCombatThreat(victim, identity, change.ActualDamage);
                        }
                        committedCuts.Add((targetPlan, damage, change, firstReceipt));
                        firstReceipt = null;
                    }
                }
                if (effects is not null)
                {
                    if (!TryCommitCombatEffects(effects, CommitCuts, rewardHealth: cutTargets.Select(p =>
                        (p.TargetActorId, preparedCuts[p].CurrentHp, (uint?)source.ActorId)).ToArray()))
                    {
                        if (rewardAdmissionDeferred || damageTransferAdmissionDeferred) continue;
                        RecordPlayerSkillFault(plan, "skill-effect-proposal-stale-at-commit"); RemovePlayerTargetSkill(source); continue;
                    }
                    foreach (var effectOwner in effects.ProposedKnownStates.Keys)
                        if (effects.CommittedKnownStates!.TryGetValue(effectOwner, out var known)
                            && actors.TryGetValue(effectOwner.ActorId, out var entry)
                            && (entry.Token ?? entry.Incarnation) == effectOwner.Incarnation)
                            entry.KnownEnchants = known;
                    ApplyCommittedCombatEffectControls(effects);
                    ApplyCommittedCombatBuffs(buffNotifications);
                }
                else
                {
                    if (!TryReserveRewardDeaths(cutTargets.Select(p =>
                        (p.TargetActorId, preparedCuts[p].CurrentHp, (uint?)source.ActorId)),
                        out var rewardReservation)) continue;
                    using var rewardScope = rewardReservation;
                    CommitCuts();
                }
                RecordLinearBlock(lineBarrier, plan.Profile.Definition.SkillId, plan.CastId, pending.NextSlice, lineExcluded);
                var effectReceipt = effects?.Result;
                foreach (var cut in committedCuts)
                {
                    RecordPlayerSkillEvent(cut.Plan, SceneOrdinaryCombatEventKind.CutCommitted,
                        pending.NextSlice, cut.Damage, cut.Change, cut.Receipt, effectReceipt, buffNotifications);
                    effectReceipt = null;
                    buffNotifications = Array.Empty<CurrentEffectBuffNotification>();
                    committed++;
                }
                ScheduleLinkedPlayerSkills(pending, committedCuts.Select(c => c.Plan).ToArray());
                AdvancePendingPlayerSkill(source, pending);
                // Drain overdue cuts of an admitted keeping cast in this tick.
                // One-cut-per-tick adds an entire tick at every cycle boundary.
                // Bound catch-up to one cycle and retain all normal qualification
                // and transaction checks on each cut.
                if (pending.Plan.Profile.KeepingInterval is not null
                    && ++catchUpCuts < pending.Plan.Profile.HitOffsets.Count
                    && playerTargetSkills.TryGetValue(source, out var continuing) && ReferenceEquals(continuing, pending)
                    && pending.Plan.StartedAt <= elapsed && pending.Due <= elapsed && !PlayerResourcesPending(source))
                    goto DispatchScheduledCut;
            }
            UpdateActors();
            return committed;
        }
    }

    private void AdvancePendingPlayerSkill(ScenePlayerLease source, PendingPlayerTargetSkill pending)
    {
        pending.OrderedRandomReplay = null;
        pending.NextSlice++;
        if (pending.NextSlice == pending.Plan.Profile.HitOffsets.Count
            || !pending.Plan.Profile.KeepingArea && pending.ResolvedTargets!.All(target => pending.NextSlice >= target.DamageSlices.Count
                || !actors.TryGetValue(target.TargetActorId, out var victim)
                || victim.Incarnation != target.TargetIncarnation || !victim.Actor.IsAlive))
        {
            if (pending.Plan.Profile.KeepingInterval is not null)
                AwaitPlayerKeepingCycleEnd(source, pending);
            else if (!TryAdvancePlayerSkillChain(source, pending))
                RemovePlayerTargetSkill(source);
        }
        else
            // V15 D0DF90 advances to the next key relative to the actual
            // execution instant. That assumes a fine frame loop: at the local
            // 100ms combat tick every late dispatch is added to the next key's
            // deadline, so the cuts of one cycle drift from 0.400s to ~0.84s
            // (measured 2026-10-13) and the cadence settles near 1.0s. Anchor
            // the key schedule to this cycle's own start instead; it is the
            // same value whenever a dispatch is prompt.
            pending.Due = pending.Plan.StartedAt + pending.Plan.Profile.HitOffsets[pending.NextSlice];
    }

    public IReadOnlyList<ScenePlayerTargetSkillFault> ReadPlayerTargetSkillFaults(long afterSequence = 0)
    {
        if (afterSequence < 0) throw new ArgumentOutOfRangeException(nameof(afterSequence));
        lock (gate)
        {
            RequireNoHealthTransaction();
            return Array.AsReadOnly(playerSkillFaults.Where(fault => fault.Sequence > afterSequence).ToArray());
        }
    }

    private void RecordPlayerSkillFault(ScenePlayerTargetSkillPlan plan, string reason)
    {
        var fault = new ScenePlayerTargetSkillFault(++playerSkillFaultSequence, elapsed, plan.Source,
            plan.CastId, plan.Profile.Definition.SkillId, plan.TargetActorId, reason);
        playerSkillFaults.Enqueue(fault);
        while (playerSkillFaults.Count > CombatJournalLimit) playerSkillFaults.Dequeue();
        Console.WriteLine($"[{DateTimeOffset.Now:O}] local targeted skill aborted: skill={fault.SkillId}, "
            + $"cast={fault.CastId}, source=0x{fault.Source.ActorId:X8}, target=0x{fault.TargetActorId:X8}, reason={reason}");
        // A fault is a terminal cast outcome. Preserve the exact source lease
        // and cast identity; a stale failure must never cancel a newer action.
        // The shared cancellation journal also closes already-started instant
        // actions, without inventing a result or applying any damage.
        if (playerTargetSkills.TryGetValue(plan.Source, out var pending) && pending.Plan.CastId == plan.CastId)
            CancelPlayerTargetSkill(plan.Source, recordReason: false);
    }

    // Current C_Spell original66..68 secondary root. The data mapping and the
    // program-shape qualification belong to the catalog/adapter; this cut only
    // commits the fixed caster->caster application through the common runtime
    // owner, with no HP, victim or resource authority.
    private bool TryCommitPlayerSkillAdditionalRoots(ScenePlayerTargetSkillProfile profile,
        CombatEffectEntity caster, out string? reason)
    {
        if (!TryPreparePlayerSkillAdditionalRoots(profile, caster, out var proposal, out reason)) return false;
        if (proposal is null) return true;
        if (!TryCommitCombatEffectStateCore(proposal, null, null, false, advanceActors: false))
        { reason = "additional-root-effect-commit-rejected"; return false; }
        return true;
    }

    // The modern Map prepare phase must qualify the same complete detached
    // profession/rider proposal before any fixed installation or asset cost.
    // Map previews retain their RNG decisions under the actual operation;
    // installation replays them rather than drawing the same choice twice.
    // Legacy and delayed prepared-action phases keep their original RNG path.
    private bool TryPreparePlayerSkillAdditionalRoots(ScenePlayerTargetSkillProfile profile,
        CombatEffectEntity caster, out CandidateEffectBatchProposal? prepared, out string? reason)
    {
        prepared = null;
        reason = null;
        var additional = profile.AdditionalRoots;
        if (profile.Preparation is not null && additional is not null)
        {
            // A prepared cast installs its qualified owner rider when the
            // action actually begins, including a legitimate early release.
            // Caster resources retain their separate existing admission cut.
            return TryPreparePlayerSkillAdditionalRoots(profile with { AdditionalRoots = null }, caster, out prepared, out reason);
        }
        if (additional is null && profile.LanceCast is null && profile.CasterEffectCast is null && profile.ResonanceCast is null
            && profile.DragonStaffCast is null && profile.DragonPuppetCast is null && profile.DualPistolCast is null) return true;
        // A prepared cast has no committed main-root phase yet; applying the
        // secondary root at preparation start would outlive an interrupted cast.
        if (profile.Preparation is not null && (additional is not null || profile.LanceCast is not null || profile.DragonStaffCast is not null
            || profile.DragonPuppetCast is not null))
        { reason = "additional-root-effect-preparation-phase-unqualified"; return false; }
        if (additional is not null && (additional.Level == 0 || additional.DurationTenths < 0))
        { reason = "additional-root-effect-level-or-duration-unqualified"; return false; }
        var runtime = additional?.Runtime ?? profile.ProfessionRuntime;
        if (runtime is null || !runtime.CanPublishToScene(this) || !runtime.RegisteredOwners.Contains(caster)
            || (profile.LanceCast is not null || profile.ResonanceCast is not null || profile.DragonStaffCast is not null
                || profile.DragonPuppetCast is not null || profile.DualPistolCast is not null) && profile.ProfessionRuntime != runtime)
        { reason = "additional-root-effect-runtime-owner-unavailable"; return false; }
        CandidateCombatEffectApplication[] applications = additional is null ? [] : [new(
            additional.EffectId, caster, caster, additional.Level, 1, additional.DurationTenths)];
        using var randomReplay = ReplayMapSkillAdditionalRandom(runtime, caster);
        var proposal = profile.CasterEffectCast is { } casterEffectCast
            ? runtime.PrepareCasterEffectCast(applications, elapsed, caster, casterEffectCast, profile.Definition)
            : profile.DualPistolCast is { } pistolCast
            ? runtime.PrepareDualPistolCast(applications, elapsed, caster, pistolCast, profile.Definition)
            : profile.DragonStaffCast is { } dragonCast
            ? runtime.PrepareDragonStaffCast(applications, elapsed, caster, dragonCast, profile.Definition)
            : profile.DragonPuppetCast is { } puppetCast
            ? runtime.PrepareDragonPuppetCast(applications, elapsed, caster, puppetCast, profile.Definition)
            : profile.LanceCast is { } lanceCast
            ? runtime.PrepareLanceCast(applications, elapsed, caster, lanceCast)
            : profile.ResonanceCast is { } resonanceCast
            ? runtime.PrepareResonanceCast(applications, elapsed, caster, resonanceCast)
            : runtime.PrepareBatch(applications, elapsed);
        // Star release selector35/36 riders are conditional self programs (current
        // 11133): a condition that does not hold is a legitimate no-op rider, not
        // a failure of the main release root. Every other additional root keeps
        // the strict all-accepted/non-suppressed contract below.
        var releaseRider = profile.Definition.Kind == 2 && profile.Definition.RawFields.Count == 87
            && int.TryParse(profile.Definition.RawFields[31], System.Globalization.NumberStyles.Integer,
                System.Globalization.CultureInfo.InvariantCulture, out var selector)
                && (selector is 35 or 36 || selector == 27 && profile.Definition.WeaponMask == 16384)
                || additional?.AllowSuppressed == true;
        var foreignTransition = proposal.Result.Transitions.FirstOrDefault(change => change.Owner != caster);
        var refusedOutcome = proposal.Result.Outcomes.FirstOrDefault(outcome => !outcome.Accepted
            || !releaseRider && outcome.Suppressed || outcome.Application.Caster != caster
            || outcome.Application.Target != caster);
        string? controlDiagnostic = null;
        var failedPhase = !proposal.Result.Accepted ? "proposal-result"
            : !proposal.CanCommit ? "proposal-stale-or-reserved"
            : foreignTransition is not null ? "transition-owner"
            : refusedOutcome is not null ? "application-outcome"
            : !ValidateCombatEffectControlProposal(proposal, out controlDiagnostic) ? "control-proposal" : null;
        if (failedPhase is not null)
        {
            static string Identity(CombatEffectEntity entity) => $"0x{entity.ActorId:X8}/{entity.Incarnation:N}";
            var transitionInstance = foreignTransition?.Change.After ?? foreignTransition?.Change.Before;
            reason = $"additional-root-effect-proposal-unavailable: phase={failedPhase}; skill={profile.Definition.SkillId}; "
                + $"effect={additional?.EffectId ?? 0}; owner={Identity(caster)}; proposalReason={proposal.Result.Reason ?? "none"}; "
                + $"transitionEffect={transitionInstance?.Definition.EffectId}; transitionOwner="
                + (foreignTransition is null ? "none" : Identity(foreignTransition.Owner))
                + "; transitionSource=" + (transitionInstance is null ? "none" : Identity(transitionInstance.Caster))
                + "; outcome=" + (refusedOutcome is null ? "none"
                    : $"effect{refusedOutcome.Application.EffectId}/accepted{refusedOutcome.Accepted}/suppressed{refusedOutcome.Suppressed}"
                        + $"/caster{Identity(refusedOutcome.Application.Caster)}/target{Identity(refusedOutcome.Application.Target)}"
                        + $"/reason{refusedOutcome.Reason ?? "none"}")
                + $"; control={controlDiagnostic ?? "none"}";
            return false;
        }
        if (proposal.Result.Outcomes.Count != 0 && proposal.Result.Outcomes.All(outcome => outcome.Suppressed)
            && profile.LanceCast is null && profile.CasterEffectCast is null && profile.ResonanceCast is null
            && profile.DragonStaffCast is null && profile.DragonPuppetCast is null && profile.DualPistolCast is null) return true;
        prepared = proposal;
        return true;
    }

    private static bool MatchesPlayerSkillEffectRoots(IReadOnlyList<ScenePlayerSkillEffectContext> contexts,
        CandidateEffectBatchResult result)
    {
        var index = 0;
        foreach (var context in contexts)
        {
            var definition = context.Plan.Profile.Definition;
            var ids = definition.EffectIds.Count != 0 ? definition.EffectIds
                : definition.EnchantId != 0 ? new[] { definition.EnchantId } : Array.Empty<uint>();
            if (context.Plan.Profile.Charge is { } charge)
                ids = ids.Concat(charge.ReleaseEffects(context.Plan.ChargeStage)).ToArray();
            foreach (var id in ids)
            {
                if (id == 0) continue;
                if (index >= result.Outcomes.Count) return false;
                var application = result.Outcomes[index++].Application;
                if (application.EffectId != id || application.StackDelta != 1
                    || application.Caster != new CombatEffectEntity(context.Plan.Source.ActorId, context.Plan.Source.Token)
                    || application.Target != new CombatEffectEntity(context.Plan.TargetActorId, context.Plan.TargetIncarnation)) return false;
                if (definition.RegisteredFormulaSelection is { } selection && application.Level != selection.FormulaKey)
                    return false;
                if (definition.RootEffects is { } fields && (application.RootAdmission is not { } admission
                    || admission.ProbabilityPercent != fields.CandidateProbabilityPercent
                    || application.DurationTenths != fields.CandidateDurationTenths
                    || admission.DurationModifiers is null)) return false;
            }
            if (context.Plan.Profile.DualPistolCast is { Bullet: { } bullet } pistol
                && pistol.IsHitPhase(context.SliceIndex, context.Plan.Profile.EffectKeys))
            {
                if (index >= result.Outcomes.Count) return false;
                var application = result.Outcomes[index++].Application;
                if (application.EffectId != bullet.HitEffectId || application.Level != pistol.Level
                    || application.DurationTenths != -1 || application.StackDelta != 1
                    || application.Caster != new CombatEffectEntity(context.Plan.Source.ActorId, context.Plan.Source.Token)
                    || application.Target != new CombatEffectEntity(context.Plan.TargetActorId, context.Plan.TargetIncarnation)
                    || application.RootAdmission is not { ProbabilityPercent: 100 }) return false;
            }
        }
        return index == result.Outcomes.Count;
    }

    private void PinPlayerSkillChain(PendingPlayerTargetSkill pending, Entry primary)
    {
        if (pending.Plan.Profile.Area?.ShapeMode != 9) return;
        pending.ChainVisited.Add(new(primary.Actor.ActorId, primary.Incarnation));
        pending.Plan = pending.Plan with
        {
            ChainTargets = [new(primary.Actor.ActorId, primary.Incarnation, primary.Actor.Position)]
        };
        Console.WriteLine($"[{DateTimeOffset.Now:O}] local skill chain pinned: skill={pending.Plan.Profile.Definition.SkillId}, "
            + $"cast={pending.Plan.CastId}, source=0x{pending.Plan.Source.ActorId:X8}, radius={pending.Plan.Profile.Area.Radius}, "
            + $"links={pending.Plan.Profile.Area.ChainLinks}, targets=[{string.Join(',', pending.Plan.ChainTargets.Select(t => $"0x{t.ActorId:X8}@({t.Position.X:F3},{t.Position.Y:F3})"))}]");
    }

    private bool TryAdvancePlayerSkillChain(ScenePlayerLease source, PendingPlayerTargetSkill pending)
    {
        if (pending.Plan.Profile.Area is not { ShapeMode: 9 } area
            || pending.ChainVisited.Count >= area.ChainLinks) return false;
        if (!actors.TryGetValue(pending.Plan.TargetActorId, out var previous)
            || previous.Incarnation != pending.Plan.TargetIncarnation) return false;
        if (area.ChainTravel is null && (!float.IsFinite(area.ChainSpeed) || area.ChainSpeed <= 0))
        { RecordPlayerSkillFault(pending.Plan, "skill-chain-travel-speed-unqualified"); return false; }
        if (area.ChainTravel is { } sourceTravel && (sourceTravel.Speed != area.ChainSpeed
            || !sourceTravel.TryDelay(pending.Plan.Profile.Definition, 0, out _)))
        { RecordPlayerSkillFault(pending.Plan, "skill-chain-travel-policy-source-stale-or-unqualified"); return false; }
        // Reuse ordinary victim eligibility, centered on the previous victim.
        // Select at the actual hop boundary; never preload a batch of victims.
        var probe = new PendingPlayerTargetSkill(pending.Plan with
        { Profile = pending.Plan.Profile with { Area = area with { ShapeMode = 0, Center = previous.Actor.Position } } },
            elapsed, null, null);
        var next = SelectPlayerSkillVictims(probe, previous)
            .Where(v => !pending.ChainVisited.Contains(new(v.Entry.Actor.ActorId, v.Entry.Incarnation)))
            .OrderBy(v => DistanceSquared(previous.Actor.Position, v.Entry.Actor.Position))
            .ThenBy(v => v.Entry.Actor.ActorId).FirstOrDefault();
        if (next.Entry is null)
        {
            var nearest = actors.Values.Where(v => v.Actor.Kind == SceneActorKind.Biology && v.Actor.IsAlive
                && !pending.ChainVisited.Contains(new(v.Actor.ActorId, v.Incarnation)))
                .OrderBy(v => DistanceSquared(previous.Actor.Position, v.Actor.Position)).FirstOrDefault();
            Console.WriteLine($"[{DateTimeOffset.Now:O}] local skill chain stopped: cast={pending.Plan.CastId}, "
                + $"reason=no-qualified-next-target, visited={pending.ChainVisited.Count}, limit={area.ChainLinks}, "
                + $"radius={area.Radius}, previous=0x{previous.Actor.ActorId:X8}, "
                + (nearest is null ? "nearest=none" : $"nearest=0x{nearest.Actor.ActorId:X8}, "
                    + $"distance={Math.Sqrt(DistanceSquared(previous.Actor.Position, nearest.Actor.Position)):F3}, "
                    + $"bodyRadius={nearest.Placement?.BodyRadius}, offensive={nearest.Actor.IsOffensiveTarget}, "
                    + $"invulnerable={nearest.IsMovingInvulnerable}, knownEffects={nearest.KnownEnchants.IsComplete}, "
                    + $"catalogTarget={area.BiologyTargets.ContainsKey(nearest.Actor.BiologyId)}"));
            return false;
        }
        var distance = Math.Sqrt(DistanceSquared(previous.Actor.Position, next.Entry.Actor.Position));
        TimeSpan travel;
        if (area.ChainTravel is { } qualifiedTravel)
        {
            if (qualifiedTravel.Speed != area.ChainSpeed
                || !qualifiedTravel.TryDelay(pending.Plan.Profile.Definition, distance, out travel))
            { RecordPlayerSkillFault(pending.Plan, "skill-chain-travel-policy-source-stale-or-unqualified"); return false; }
        }
        else
        {
            // Preserve the existing explicit positive-speed policy for older callers.
            var seconds = distance / area.ChainSpeed;
            if (!double.IsFinite(seconds) || seconds < 0 || seconds > TimeSpan.MaxValue.TotalSeconds - 1)
            { RecordPlayerSkillFault(pending.Plan, "skill-chain-travel-duration-unqualified"); return false; }
            travel = TimeSpan.FromSeconds(seconds);
        }
        var actionBoundary = area.ChainTravel?.Kind == CandidatePlayerSkillChainTravelKind.ActionBoundary;
        var nextDelay = actionBoundary ? pending.Plan.Profile.HitOffsets[0] : travel;
        if (elapsed < TimeSpan.Zero || nextDelay < TimeSpan.Zero || nextDelay > TimeSpan.MaxValue - elapsed)
        { RecordPlayerSkillFault(pending.Plan, "skill-chain-travel-duration-unqualified"); return false; }
        pending.ChainVisited.Add(new(next.Entry.Actor.ActorId, next.Entry.Incarnation));
        pending.Plan = pending.Plan with
        {
            TargetActorId = next.Entry.Actor.ActorId, TargetIncarnation = next.Entry.Incarnation,
            ChainPrevious = new(previous.Actor.ActorId, previous.Incarnation, previous.Actor.Position),
            ChainTargets = [new(next.Entry.Actor.ActorId, next.Entry.Incarnation, next.Entry.Actor.Position)],
            Result = null, DamageSlices = new int[pending.Plan.Profile.HitOffsets.Count],
            SourceOffensiveRevision = actors[source.ActorId].Actor.OffensiveCacheRevision,
            StartedAt = actionBoundary ? elapsed : pending.Plan.StartedAt
        };
        pending.ResolvedTargets = null;
        pending.OrderedRandomReplay = null;
        pending.NextSlice = 0;
        pending.WeaponReceipt = null;
        pending.Due = elapsed + nextDelay;
        RecordPlayerSkillEvent(pending.Plan, SceneOrdinaryCombatEventKind.Started, -1, 0, null);
        Console.WriteLine($"[{DateTimeOffset.Now:O}] local skill chain advanced: cast={pending.Plan.CastId}, "
            + $"hop={pending.ChainVisited.Count - 1}, previous=0x{previous.Actor.ActorId:X8}, "
            + $"next=0x{next.Entry.Actor.ActorId:X8}, travelSeconds={travel.TotalSeconds:F3}, "
            + $"nextCutDelaySeconds={nextDelay.TotalSeconds:F3}, "
            + $"travelPolicy={area.ChainTravel?.Kind.ToString() ?? "legacy-positive-visual-speed-candidate"}");
        return true;
    }

    private IEnumerable<(Entry Entry, CandidatePlayerMeleeTarget Attributes)> SelectPlayerSkillVictims(
        PendingPlayerTargetSkill pending, Entry primary)
    {
        var area = pending.Plan.Profile.KeepingArea
            ? pending.Plan.Profile.KeepingTargets! with { Center = actors[pending.Plan.Source.ActorId].Actor.Position }
            : pending.Plan.Profile.Area;
        if (area is null)
        {
            if (pending.TargetAttributes is not null) yield return (primary, pending.TargetAttributes);
            yield break;
        }
        // Native HitTest chooses this set before NotifyHitToOthers. Pin each
        // incarnation and per-victim damage queue for the complete action.
        var qualifiedVictims = new List<(Entry Entry, CandidatePlayerMeleeTarget Attributes)>();
        foreach (var victim in actors.Values.OrderBy(entry => entry.Actor.ActorId == primary.Actor.ActorId ? 0 : 1)
            .ThenBy(entry => entry.Actor.ActorId))
        {
            if (victim.Actor.Kind != SceneActorKind.Biology || !victim.Actor.IsAlive
                || !victim.Actor.IsOffensiveTarget || victim.Placement?.BodyRadius is not { } bodyRadius
                || victim.IsMovingInvulnerable || !victim.KnownEnchants.IsComplete
                || !area.BiologyTargets.TryGetValue(victim.Actor.BiologyId, out var attributes)
                || victim.Actor.Level != attributes.Level
                || area.ShapeMode != 9 && !area.Contains(pending.Plan.SourcePosition,
                    area.ShapeMode == 1 ? pending.Plan.DirectionalVisualEnd ?? primary.Actor.Position : primary.Actor.Position,
                    victim.Actor.Position, bodyRadius)) continue;
            var owner = new CombatEffectEntity(victim.Actor.ActorId, victim.Incarnation);
            EnsureBiologyAttributeFactory(victim, owner);
            var snapshot = victim.AttributeFactory?.ReadSnapshot(epochUtc + elapsed);
            string? diagnostic = null;
            if (!EvaluateCombatQualification(() =>
            {
                var accepted = area.TargetAttributesQualified is { } qualified
                    ? qualified(victim.KnownEnchants, snapshot) : area.TargetEffectsQualified(victim.KnownEnchants);
                if (!accepted) diagnostic = area.TargetAttributesDiagnostic?.Invoke(victim.KnownEnchants, snapshot);
                return accepted;
            }))
            {
                if (ReferenceEquals(victim, primary))
                    Console.WriteLine($"[{DateTimeOffset.Now:O}] local targeted skill primary excluded: "
                        + $"skill={pending.Plan.Profile.Definition.SkillId}, cast={pending.Plan.CastId}, "
                        + $"source=0x{pending.Plan.Source.ActorId:X8}, target=0x{victim.Actor.ActorId:X8}, "
                        + $"reason={diagnostic ?? "area-target-attribute-qualification-rejected"}");
                continue;
            }
            qualifiedVictims.Add((victim, attributes));
        }
        if (area.ShapeMode != 9)
        {
            foreach (var victim in qualifiedVictims) yield return victim;
            yield break;
        }
        if (pending.Plan.ChainTargets.Count != 0)
        {
            // Presentation and damage share the action-start chain. A vanished
            // or replaced intermediate victim terminates it; never silently
            // substitute a different monster after the client saw the path.
            foreach (var pinned in pending.Plan.ChainTargets)
            {
                var selected = qualifiedVictims.FirstOrDefault(v => v.Entry.Actor.ActorId == pinned.ActorId
                    && v.Entry.Incarnation == pinned.Incarnation);
                if (selected.Entry is null) yield break;
                yield return selected;
            }
            yield break;
        }
        var first = qualifiedVictims.FindIndex(v => ReferenceEquals(v.Entry, primary));
        if (first < 0) yield break;
        var previous = qualifiedVictims[first]; qualifiedVictims.RemoveAt(first);
        yield return previous;
        for (int link = 1; link < area.ChainLinks; link++)
        {
            var next = qualifiedVictims.Where(v => ScenePlayerTargetSkillAreaPolicy.Contains(previous.Entry.Actor.Position,
                    v.Entry.Actor.Position, area.Radius, v.Entry.Placement!.BodyRadius!.Value))
                .OrderBy(v => DistanceSquared(previous.Entry.Actor.Position, v.Entry.Actor.Position))
                .ThenBy(v => v.Entry.Actor.ActorId).FirstOrDefault();
            if (next.Entry is null) yield break;
            qualifiedVictims.Remove(next); yield return next; previous = next;
        }
    }

    private static float DistanceSquared(ScenePoint a, ScenePoint b)
        => (a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y);

    private bool TryResolvePlayerSkillDamageOwners(ScenePlayerLease source, ScenePlayerTargetSkillProfile profile,
        Entry target, out CandidatePlayerSkillDamageInputs? inputs, out string? reason)
    {
        inputs = profile.Definition.Damage;
        inputs = inputs with { BackAttack = CandidateBackAttack.Qualify(profile.Definition,
            actors[source.ActorId].Actor.Position, target.Actor.Position, HeadingDirection(target, target.Actor.Position)) };
        var targetOwner = new CombatEffectEntity(target.Actor.ActorId, target.Incarnation);
        EnsureBiologyAttributeFactory(target, targetOwner);
        reason = null;
        try
        {
            healthTransactionInProgress = true;
            try
            {
                var victim = new SceneBiologyCombatTarget(target.Actor, target.Incarnation, target.Placement!);
                if (profile.Elements is { } provider)
                {
                    reason = "skill-element-owner-qualification-failed";
                    var elements = provider.Resolve(new(source, victim, inputs.Attribute, profile.SourceCache, elapsed));
                    if (elements is null) return false;
                    CandidatePlayerSkillElementDamage.Validate(inputs.Attribute, elements);
                    inputs = inputs with { ElementModifiers = elements };
                }
                if (profile.BaseDamage is { } baseProvider)
                {
                    reason = "skill-base-damage-owner-qualification-failed";
                    var modifiers = baseProvider.Resolve(new(source, victim, inputs, profile.Attacker, profile.SourceCache, elapsed));
                    if (modifiers is null) return false;
                    CandidatePlayerSkillBaseDamage.Validate(inputs, modifiers);
                    inputs = inputs with { BaseDamageModifiers = modifiers };
                }
            }
            finally { healthTransactionInProgress = false; }
            reason = "skill-attribute-snapshot-qualification-failed";
            var elementInputs = CombatDamageCalculator.PrepareAdditionalElementInputs(inputs,
                new(actors[source.ActorId].Actor.Attributes!, new(SkillElement: inputs.Attribute,
                    SkillGroup: profile.Definition.SpellGroup,
                    SkillWeaponMask: profile.Definition.WeaponMask,
                    TargetCategory: target.Placement?.CombatClassification?.Category,
                    TargetAttribute: target.Placement?.AgainstTargetAttribute), epochUtc + elapsed),
                new(target.AttributeFactory!.ReadSnapshot(epochUtc + elapsed),
                    new(SkillElement: inputs.Attribute, SkillGroup: profile.Definition.SpellGroup, AttackerCategory: "hostile-player"), epochUtc + elapsed));
            inputs = CombatDamageCalculator.PrepareSpell(elementInputs.Inputs, elementInputs.Source);
            inputs = CombatDamageCalculator.PrepareTargetSpell(inputs, elementInputs.Target);
            reason = null;
            return true;
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or InvalidDataException or OverflowException)
        {
            inputs = null;
            reason = reason == "skill-attribute-snapshot-qualification-failed"
                ? reason + ": " + error.Message : reason ?? "skill-damage-owner-qualification-failed";
            return false;
        }
    }

    public bool OwnsPlayerTargetSkillTarget(ScenePlayerTargetSkillEvent item)
    {
        lock (gate)
        {
            RequireNoHealthTransaction();
            return actors.TryGetValue(item.Plan.TargetActorId, out var target)
                ? (target.Token ?? target.Incarnation) == item.Plan.TargetIncarnation
                : retiredBiology.ContainsKey(item.Plan.TargetActorId)
                    && biologyDeaths.TryGetValue(item.Plan.TargetActorId, out var death)
                    && death.Incarnation == item.Plan.TargetIncarnation;
        }
    }

    public bool TryReleaseHolySwordPreparation(ScenePlayerLease source, out ScenePlayerTargetSkillPlan? fallback)
    {
        lock (gate)
        {
            RequireNoHealthTransaction(); UpdateActors(); PrunePlayerTargetSkills();
            fallback = null;
            if (!TryPlayer(source, out var player) || !player.Actor.IsAlive
                || !playerTargetSkills.TryGetValue(source, out var pending) || pending.ActionStarted
                || !pending.Plan.Profile.ConsumesHolySword || !pending.Plan.Profile.EarlyReleaseFallbackQualified
                || pending.Plan.Profile.Preparation is not { } preparation
                || elapsed >= pending.Plan.StartedAt + TimeSpan.FromMilliseconds(preparation.Tenths * 100L)) return false;
            // These qualified roots have no start consumption. Holy energy is
            // still reserved, not spent. Transfer admission to the normal master
            // action, which clears the native bar itself; no interrupt packet.
            fallback = pending.Plan;
            playerTargetSkills.Remove(source);
            playerSkillCooldowns.Remove((source, pending.Plan.Profile.CooldownOwnerSkillId ?? preparation.SkillId));
            playerSkillGates.Remove(source);
            return true;
        }
    }

    private void CancelPlayerTargetSkill(ScenePlayerLease source, string? reason = null, bool recordReason = true)
    {
        if (playerTargetSkills.Remove(source, out var pending))
        {
            ClearPlayerSkillCharge(source, pending);
            ClearPlayerSkillTransientEffects(source, pending);
            // Float/movement publication can cancel before the next Prune.
            // Read the same guard rather than guessing a reason from the
            // packet. An already recorded fault keeps its original cause.
            if (recordReason)
            {
                if (reason is null && TryPlayer(source, out var player))
                    PlayerSkillControlBlocked(player, pending.Plan.Profile, out reason);
                // A terminal native clear must remain diagnosable even when
                // the caller has not yet supplied its typed cancellation cause.
                // This explicit gap is not proof of a lawful control effect.
                RecordPlayerSkillFault(pending.Plan, reason ?? "skill-cancellation-cause-unclassified");
            }
            RecordPlayerSkillEvent(pending.Plan, SceneOrdinaryCombatEventKind.Cancelled, -1, 0, null);
        }
    }

    private void RemovePlayerTargetSkill(ScenePlayerLease source)
    {
        if (playerTargetSkills.Remove(source, out var pending))
        {
            ClearPlayerSkillCharge(source, pending);
            ClearPlayerSkillTransientEffects(source, pending);
            // Keep normal bit36 completion distinct from a real interruption.
            // The native reason10 path clears the active keeping context without
            // the reason0 cancellation text; unqualified legacy actions retain
            // their existing terminal codec.
            if (pending.ActionStarted && pending.Plan.Profile.KeepingInterval is not null)
            {
                var kind = (pending.Plan.Profile.Definition.DefinitionFlags & (1UL << 36)) != 0
                    ? SceneOrdinaryCombatEventKind.Completed : SceneOrdinaryCombatEventKind.Cancelled;
                RecordPlayerSkillEvent(pending.Plan, kind, -1, 0, null);
                Console.WriteLine($"[{DateTimeOffset.Now:O}] local keeping completed: actor={source.ActorId}, "
                    + $"skill={pending.Plan.Profile.Definition.SkillId}, cast={pending.Plan.CastId}, "
                    + $"cycle={pending.KeepingCycle}, reason={(pending.KeepingReleased ? "release" : pending.KeepingUntil is { } deadline && elapsed >= deadline ? "deadline" : "cycle-ended")}, "
                    + $"elapsed={elapsed.TotalSeconds:F7}, startedAt={pending.Plan.StartedAt.TotalSeconds:F7}, "
                    + $"lastHit={pending.Plan.Profile.HitOffsets[^1].TotalSeconds:F7}, "
                    + $"motionEnd={pending.Plan.Profile.AnimationDuration.TotalSeconds:F7}, "
                    + $"endAt={PlayerKeepingCycleEndAt(pending.Plan).TotalSeconds:F7}");
            }
        }
    }

    private void PrunePlayerTargetSkills()
    {
        foreach (var (source, pending) in playerTargetSkills.ToArray())
        {
            string? reason = null;
            if (!TryPlayer(source, out var player)) reason = "skill-source-lease-no-longer-current";
            else if (!player.Actor.IsAlive) reason = "skill-source-no-longer-alive";
            else if (pending.Plan.Profile.EidolonCombo is { } combo && !CanUseEidolonCombo(source, combo, false, out var comboReason))
                reason = comboReason;
            else if (PlayerSkillControlBlocked(player, pending.Plan.Profile, out var controlReason)) reason = controlReason;
            else if (!EvaluateCombatQualification(player.CombatAuthority?.EffectsQualified)) reason = "skill-source-effect-qualification-no-longer-current";
            else if (player.Actor.OffensiveCacheRevision != pending.Plan.SourceOffensiveRevision)
                reason = $"skill-source-attribute-revision-changed/current{player.Actor.OffensiveCacheRevision}/planned{pending.Plan.SourceOffensiveRevision}";
            else if (!pending.Plan.Profile.KeepingArea && pending.ResolvedTargets is null)
            {
                // Keep the current clip tail even if its primary vanished
                // before the first impact. Retarget only at the same End
                // boundary; source death/control/lease checks above win.
                if (pending.Plan.Profile.KeepingTargets is not null
                    && (!actors.TryGetValue(pending.Plan.TargetActorId, out var current)
                        || !current.Actor.IsAlive || (current.Token ?? current.Incarnation) != pending.Plan.TargetIncarnation))
                {
                    AwaitPlayerKeepingCycleEnd(source, pending);
                    if (pending.KeepingCycleEndAt is { } targetEnd && elapsed >= targetEnd
                        && !TryAdvancePlayerSkillKeeping(source, pending)) RemovePlayerTargetSkill(source);
                    continue;
                }
                if (!actors.TryGetValue(pending.Plan.TargetActorId, out var victim)) reason = "skill-target-no-longer-present";
                else if ((victim.Token ?? victim.Incarnation) != pending.Plan.TargetIncarnation) reason = "skill-target-incarnation-changed";
                else if (!victim.Actor.IsAlive) reason = "skill-target-no-longer-alive";
                else if (victim.Actor.Kind == SceneActorKind.Biology && (!victim.Actor.IsOffensiveTarget || victim.IsMovingInvulnerable))
                    reason = "skill-target-no-longer-offensive";
            }
            if (reason is not null) CancelPlayerTargetSkill(source, reason);
            else if (pending.KeepingUntil is { } until && elapsed >= until)
            {
                // The cap stops further cuts/re-arming, while an already
                // started clip keeps its complete Motion End. Real source
                // death/control/lease loss above still cancels immediately.
                AwaitPlayerKeepingCycleEnd(source, pending);
                if (pending.KeepingCycleEndAt is { } cappedEnd && elapsed >= cappedEnd) RemovePlayerTargetSkill(source);
            }
        }
        foreach (var key in playerSkillCooldowns.Keys.Where(key => !TryPlayer(key.Source, out _)).ToArray())
            playerSkillCooldowns.Remove(key);
        foreach (var source in playerSkillGates.Keys.Where(source => !TryPlayer(source, out _)).ToArray())
            playerSkillGates.Remove(source);
    }

    private void RecordPlayerSkillEvent(ScenePlayerTargetSkillPlan plan, SceneOrdinaryCombatEventKind kind,
        int index, int damage, SceneHealthChange? health, PlayerWeaponResourceReceipt? resources = null,
        CandidateEffectBatchResult? effects = null, IReadOnlyList<CurrentEffectBuffNotification>? buffNotifications = null)
    {
        if (plan.Profile.HitOffsets.Count > 1)
            Console.WriteLine($"Multi-hit event: actor={plan.Source.ActorId}; skill={plan.Profile.Definition.SkillId}; cast={plan.CastId}; target={plan.TargetActorId}; kind={kind}; slice={index + 1}/{plan.Profile.HitOffsets.Count}; damage={damage}; hp={health?.BeforeHp}->{health?.AfterHp}");
        if (kind == SceneOrdinaryCombatEventKind.Cancelled) CancelEidolonCombo(plan);
        if (kind == SceneOrdinaryCombatEventKind.Started) RecordStartedPlayerActivity(plan.Source);
        if (kind == SceneOrdinaryCombatEventKind.Started) QueueSkillCastEffects(plan);
        if (kind == SceneOrdinaryCombatEventKind.CutCommitted && index == 0 && plan.Result is { } resolved)
            QueueAttackMacros(new(plan.Source.ActorId, plan.Source.Token), new(plan.TargetActorId, plan.TargetIncarnation),
                resolved.ResolvedDamage, resolved.Outcome, health,
                new(new(plan.Source.ActorId, plan.Source.Token), new(plan.TargetActorId, plan.TargetIncarnation),
                    resolved.ResolvedDamage, resolved.Outcome, health?.AfterHp ?? 0)
                { SpellSource = plan.Profile.Definition, SkillOrigin = plan.SkillOrigin ?? CandidateEffectSkillOrigin.From(plan.Profile.Definition),
                    ReferenceLevel = plan.Profile.Definition.FormulaKey, OutgoingProcDepth = plan.OutgoingProcDepth });
        if (kind == SceneOrdinaryCombatEventKind.CutCommitted && plan.Result?.Outcome == CandidateOrdinaryMeleeOutcome.Critical
            && (health?.ResolvedIncomingDamage ?? health?.ActualDamage ?? 0) > 0)
            QueueEquipmentCritical(new(plan.Source.ActorId, plan.Source.Token), new(plan.TargetActorId, plan.TargetIncarnation),
                (plan.Result.Inputs ?? plan.Profile.Definition.Damage).Attribute == 0);
        if (plan.Profile.Area?.ShapeMode == 9 && kind == SceneOrdinaryCombatEventKind.CutCommitted)
            Console.WriteLine($"[{DateTimeOffset.Now:O}] local skill chain damage committed: cast={plan.CastId}, "
                + $"skill={plan.Profile.Definition.SkillId}, target=0x{plan.TargetActorId:X8}, slice={index}, "
                + $"requestedDamage={damage}, actualDamage={health?.ActualDamage}, outcome={plan.Result?.Outcome}");
        if (plan.Profile.LinkedSkill is { DirectionalAttack: true } && kind == SceneOrdinaryCombatEventKind.CutCommitted)
            Console.WriteLine($"[{DateTimeOffset.Now:O}] local linked parent damage committed: skill={plan.Profile.Definition.SkillId}, "
                + $"cast={plan.CastId}, target=0x{plan.TargetActorId:X8}, slice={index}, "
                + $"requestedDamage={damage}, actualDamage={health?.ActualDamage}, elapsed={elapsed.TotalSeconds:F3}");
        if (effects is not null)
            foreach (var diagnostic in effects.DeferredChildDiagnostics.Distinct())
                Console.WriteLine($"[{DateTimeOffset.Now:O}] local targeted skill child deferred: "
                    + $"skill={plan.Profile.Definition.SkillId}, source=0x{plan.Source.ActorId:X8}, reason={diagnostic}");
        playerSkillEvents.Enqueue(new(++playerSkillSequence, elapsed, kind, plan, index,
            checked((int)(health?.ResolvedIncomingDamage ?? (uint)damage)), health, resources, effects)
        { BuffNotifications = buffNotifications ?? Array.Empty<CurrentEffectBuffNotification>() });
        while (playerSkillEvents.Count > CombatJournalLimit) playerSkillEvents.Dequeue();
        if (plan.Profile.KeepingInterval is not null)
            KeepingPresentationAvailable?.Invoke(plan.Source);
    }

    private static void ValidatePlayerTargetSkill(ScenePlayerTargetSkillProfile profile, CandidatePlayerMeleeTarget? target,
        bool resolvedOrderedDamage = false)
    {
        if (profile.Definition is { Kind: 4 } && profile.EidolonCombo is null)
            throw new ArgumentException("Kind4 requires a qualified current partner combo source.", nameof(profile));
        if (profile.EidolonCombo is { } combo && (profile.Definition is not { Kind: 4 }
            || profile.Definition.EidolonCombo != combo.Binding || combo.Binding.SkillId != profile.Definition.SkillId
            || combo.Eidolon.PartnerClientId != combo.Binding.PartnerClientId || combo.Eidolon.Incarnation == Guid.Empty
            || profile.AnimationDuration <= TimeSpan.Zero || profile.AnimationDuration < profile.HitOffsets.LastOrDefault()
            || combo.CooldownSkills.Count is < 1 or > 2 || combo.CooldownSkills.Any(skill => skill == 0)
            || !combo.CooldownSkills.Contains(combo.Binding.SkillId)))
            throw new ArgumentException("Combo requires its exact active partner source and complete current animation timeline.", nameof(profile));
        if (profile.KeepingArea && (profile.KeepingMaximumDuration is null || profile.KeepingTargets is null
            || profile.KeepingTargets.ShapeMode != 0 || profile.OrderedEffects is null || profile.Preparation is not null))
            throw new ArgumentException("A continuous area requires bounded instant keeping and its qualified target/effect source.", nameof(profile));
        if (profile.CasterResources is { } casterResources && (profile.KeepingMaximumDuration is null
            || profile.Preparation is not null || profile.OrderedEffects?.Runtime != casterResources.Runtime
            || casterResources.EffectIds.Count == 0 || casterResources.EffectIds.Any(id => !profile.Definition.EffectIds.Contains(id))
            || string.IsNullOrWhiteSpace(casterResources.Provenance)))
            throw new ArgumentException("Caster resources require the same qualified bounded keeping runtime and roots.", nameof(profile));
        if (profile.KeepingMaximumDuration is { } maximum && (maximum <= TimeSpan.Zero
            || profile.KeepingInterval is not { } interval || interval <= profile.HitOffsets[^1]
            || profile.KeepingTargets is null || profile.OrderedEffects is null))
            throw new ArgumentException("Continuous pursuit requires a complete timeline, bounded lifetime and qualified target source.", nameof(profile));
        if (profile.KeepingTargets is { } pursuit && (!float.IsFinite(pursuit.Radius) || pursuit.Radius <= 0
            || pursuit.BiologyTargets is null || pursuit.TargetEffectsQualified is null || string.IsNullOrWhiteSpace(pursuit.Provenance)))
            throw new ArgumentException("Continuous pursuit requires qualified finite target inputs.", nameof(profile));
        if (profile.Movement is { } movement && (movement.Runtime is null || movement.EffectIds is null
            || movement.EffectIds.Count == 0 || movement.EffectIds.Any(id => !profile.Definition.EffectIds.Contains(id))
            || string.IsNullOrWhiteSpace(movement.Provenance)))
            throw new ArgumentException("Cast movement requires a qualified runtime and current spell root IDs.", nameof(profile));
        if (profile.Movement is { ConcurrentActionVisual: { } visual } concurrent
            && (!concurrent.RunsDuringSkillAction || visual is 0 or > 0xFFFFFF || profile.Preparation is not null))
            throw new ArgumentException("Concurrent movement action requires an instant owned dash and a qualified single visual.", nameof(profile));
        if (profile.Preparation is { } preparation && (preparation.SkillId < 0x930D
            || preparation.Tenths is <= 0 or > short.MaxValue || profile.HitOffsets is null || profile.HitOffsets.Count == 0
            || profile.HitOffsets[0] < TimeSpan.FromMilliseconds(preparation.Tenths * 100L)))
            throw new ArgumentException("A preparation requires its current master skill, positive tenths and delayed impacts.", nameof(profile));
        if (profile.Charge is { } charge && (charge.Runtime is null || charge.ScopeId == Guid.Empty || charge.Level == 0
            || string.IsNullOrWhiteSpace(charge.Provenance)
            || charge.HalfEffects.Concat(charge.FullEffects).Concat(charge.OrdinaryReleaseEffects).Concat(charge.FullTargetEffects)
                .Concat(charge.OrdinarySelfReleaseEffects).Concat(charge.FullSelfReleaseEffects)
                .Any(id => id == 0)))
            throw new ArgumentException("Held skills require complete staged/release roots and an exact temporary-instance scope.", nameof(profile));
        if (profile.PlannedSelfEffects is not null && profile.SelfEffects is null)
            throw new ArgumentException("A plan-aware self graph requires the ordinary self effect owner.", nameof(profile));
        if (profile.BuffNotifications is { } buffSource && (buffSource.Resolve is null
            || string.IsNullOrWhiteSpace(buffSource.Provenance) || profile.Effects is null && profile.OrderedEffects is null && profile.SelfEffects is null && profile.TargetCommands is null))
            throw new ArgumentException("Native buff notifications require a qualified effect adapter.", nameof(profile));
        if (profile.FormulaSourceState is { } formulaSource && (!formulaSource.IsComplete || formulaSource.Stacks is null))
            throw new ArgumentException("The captured Formula source effect state must be complete.", nameof(profile));
        if (profile.Definition?.RegisteredFormulaSelection is { } selection
            && (selection.SkillId != profile.Definition.SkillId || selection.SkillKind != profile.Definition.Kind
                || selection.FormulaKey != profile.Definition.FormulaKey))
            throw new ArgumentException("The registered Formula selection differs from the cast definition.", nameof(profile));
        if (profile.ActiveAirSkill is { } air && (profile.Definition is not { IsSelfMovementUtility: true }
            || profile.SelfEffects is null || air.Runtime is null || !Enum.IsDefined(air.Kind)))
            throw new ArgumentException("Active-air execution requires a qualified self utility/effect source.", nameof(profile));
        if (profile.TraceAirSkill is { } trace && (profile.Definition is not { IsSelfEffectCast: true, TargetMode: 1 }
            || profile.SelfEffects is null || trace.Runtime is null || trace.Capture is null
            || profile.ActiveAirSkill is not null || profile.FriendlyTarget is not null))
            throw new ArgumentException("Trace execution requires a qualified self graph and its exact selected-victim capture.", nameof(profile));
        if (profile.ControlQualification is { } qualification
            && (!Enum.IsDefined(qualification.Kind) || string.IsNullOrWhiteSpace(qualification.Provenance)))
            throw new ArgumentException("An explicit spell control classification requires provenance.");
        if (profile.Definition is null || profile.Definition.Presentation is null || profile.Definition.EffectIds is null
            || profile.Definition.SkillId < 0x930D
            || profile.Definition.AnimationSelector == uint.MaxValue
            || profile.Definition.AnimationSelector == 0 && !profile.Definition.IsActionlessSelfEffect && !profile.Definition.IsActionlessTargetCommand
            || profile.Attacker is null || profile.SourceCache is null
            || profile.HitOffsets is null || profile.HitOffsets.Count == 0
            || profile.HitOffsets.Any(offset => offset < TimeSpan.Zero
                || offset > TimeSpan.FromMilliseconds(int.MaxValue * 100L))
            || profile.HitOffsets.Zip(profile.HitOffsets.Skip(1)).Any(pair => pair.First > pair.Second)
            || profile.CooldownTenths is < 0 or > short.MaxValue || profile.CastGateTenths is < 0 or > short.MaxValue
            || !float.IsFinite(profile.MaximumRange) || profile.MaximumRange < 0
            || string.IsNullOrWhiteSpace(profile.Provenance)
            || profile.CutPresentations is { } cuts && cuts.Count != profile.HitOffsets.Count)
            throw new ArgumentException("Explicit current spell, timing, source cache and range are required.", nameof(profile));
        if (profile.Area is { } area)
        {
            if (!float.IsFinite(area.Radius) || area.Radius <= 0 || area.BiologyTargets is null
                || area.TargetEffectsQualified is null || string.IsNullOrWhiteSpace(area.Provenance))
                throw new ArgumentException("Explicit finite type4 target-circle inputs and qualifications are required.", nameof(profile));
            foreach (var attributes in area.BiologyTargets.Values) ValidatePlayerOrdinaryTarget(attributes);
        }
        if (target is not null) ValidatePlayerOrdinaryTarget(target);
        var a = profile.Attacker;
        var s = profile.Definition.Damage;
        if (profile.TargetCommands is { } command && (!profile.Definition.IsActionlessTargetCommand || command.Runtime is null
            || command.Commands.Count == 0 || command.Prepare is null || string.IsNullOrWhiteSpace(command.Provenance)
            || profile.SelfEffects is not null || profile.OrderedEffects is not null || profile.Effects is not null
            || profile.Area is not null || profile.Movement is not null || profile.Preparation is not null
            || profile.HitOffsets.Count != 1 || profile.HitOffsets[0] != TimeSpan.Zero))
            throw new ArgumentException("Target commands require a complete immediate command-only source.", nameof(profile));
        if (profile.Elements is { } provider && (provider.Resolve is null || string.IsNullOrWhiteSpace(provider.Provenance)))
            throw new ArgumentException("Explicit current per-target element source provenance is required.", nameof(profile));
        if (profile.BaseDamage is { } baseProvider && (baseProvider.Resolve is null || string.IsNullOrWhiteSpace(baseProvider.Provenance)))
            throw new ArgumentException("Explicit current per-target base damage source provenance is required.", nameof(profile));
        if (s.BaseDamageModifiers is { } baseModifiers) CandidatePlayerSkillBaseDamage.Validate(s, baseModifiers);
        if (profile.EffectKeys is { } keys && keys.Count != profile.HitOffsets.Count
            || profile.Effects is { } effects && (profile.EffectKeys is null || effects.Prepare is null
                || string.IsNullOrWhiteSpace(effects.Provenance)
                || profile.Area is not null && !effects.AreaBatchQualified))
            throw new ArgumentException("Mapped per-cut exact-hit flags and an explicit effect adapter are required.", nameof(profile));
        if (s.ElementModifiers is { } elements) CandidatePlayerSkillElementDamage.Validate(s.Attribute, elements);
        if (profile.OrderedEffects is { } ordered && (ordered.Runtime is null || ordered.ResolveDamage is null
            || ordered.ResolveApplications is null || string.IsNullOrWhiteSpace(ordered.Provenance)
            || profile.EffectKeys is null || profile.Elements is not null || profile.BaseDamage is not null || profile.Effects is not null
            || !resolvedOrderedDamage && (s.ElementModifiers is not null || s.BaseDamageModifiers is not null)))
            throw new ArgumentException("Ordered damage and effects require a single staged source and mapped hit keys.", nameof(profile));
        if (a.Level is < 1 or > 100 || a.ValidLevel is < 1 or > 100
            || a.FinalMagicDamage is < 0 or > 99999999 || a.FinalCritical is < 0 or > 99999
            || a.FinalCriticalDamagePercent is < 0 or > 300
            || a.FinalHitRatePercent is < -50 or > CandidateHitRatePolicy.MaximumFinalHitRate
            || profile.TargetCommands is null && ((profile.SelfEffects is not null ? !profile.Definition.IsSelfEffectCast
                : s.ElementModifiers is null && profile.Elements is null && profile.OrderedEffects is null ? s.Attribute != 0 : s.Attribute is < 0 or > 6)
            || (s.BaseDamageModifiers is null && profile.BaseDamage is null && profile.OrderedEffects is null
                && s.AttrPlusRate != 0) || s.AttrPlusRate != 0 && s.AttrPlus > 6 || s.InaccuracyRate is < 0 or > 100
            || s.Damage > 10000 || s.AttackOffset is < 0 or > 10000 || s.OnceDamage < 0))
            throw new ArgumentException("The skill damage branch must be qualified before resource commit.", nameof(profile));
    }
}
