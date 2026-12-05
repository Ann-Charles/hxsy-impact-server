using Impact.Server.Protocol;

namespace Impact.Server.Domain;

public sealed record ScenePlayerLinkedSkillProfile(CurrentTargetedSkillDefinition Definition, ushort MaximumTriggers,
    CandidateCombatEffectRuntime Runtime,
    Func<SceneKnownEnchantState, PlayerBattleAttributeSnapshot, CurrentUnmodifiedSpellSourceQualification?> QualifySource)
{
    public TimeSpan FieldLifetime { get; init; }
    public TimeSpan FieldPeriod { get; init; }
    public string? GroundEffect { get; init; }
    public CandidateBloodEnergySpell? BloodEnergySpell { get; init; }
    public bool EffectOnlyTarget { get; init; }
    public bool EffectOnlySelf { get; init; }
    public bool DirectionalAttack { get; init; }
    public CandidateLinkedImpactProjectile? ImpactProjectile { get; init; }
    public float ProjectileSpeed { get; init; }
    public TimeSpan LaunchOffset { get; init; }
    public CandidateOrbitSkillPattern? Orbit { get; init; }
    public CandidateLinkedRadialSpellPattern? Radial { get; init; }
    public CandidateLinkedTargetAnchor? TargetAnchor { get; init; }
    public Func<IReadOnlySet<CombatEffectEntity>>? PublishedActors { get; init; }
}

public sealed record SceneGroundFieldPresentation(uint Key, string Effect, ScenePoint Position, TimeSpan ExpiresAt)
{
    public ushort SkillId { get; init; }
    public uint SourceActorId { get; init; }
    public ScenePoint SourcePosition { get; init; }
}

public sealed partial class SharedSceneInstance
{
    // Current col43 is visual spacing, never a damage period/lifetime.
    // Qualified shape14 parameters come from the catalog adapter's candidate policy.
    private sealed record LinkedField(ScenePlayerTargetSkillPlan Parent, ScenePlayerLinkedSkillProfile Profile,
        ScenePoint Position, TimeSpan ExpiresAt, TimeSpan NextAt, uint VisualKey)
    {
        public bool AwaitingAdmission { get; init; }
        public ScenePoint? DirectionSource { get; init; }
        public ScenePoint? DirectionAim { get; init; }
        public TimeSpan? LaunchedAt { get; init; }
        public float FlightDistance { get; init; }
        public IReadOnlySet<CombatEffectEntity> FlightHits { get; init; } = new HashSet<CombatEffectEntity>();
        // One accurate recipient budget across the rays of a single child cast.
        public HashSet<CombatEffectEntity>? SharedFlightHits { get; init; }
        public HashSet<CombatEffectEntity> UnqualifiedTargets { get; } = [];
        public CandidateOrbitContactPlan? OrbitContacts { get; init; }
        public TimeSpan OrbitBornAt { get; init; }
        public PlayerOffensiveCacheSnapshot? OrbitSourceCache { get; init; }
        public PreparedLinkedOrbitCut? OrbitCut { get; set; }
        public Guid AnchorOperation { get; init; }
        public CandidateLinkedTargetAnchorScope? AnchorScope { get; set; }
        public PreparedLinkedTargetAnchorCut? AnchorCut { get; set; }
    }
    private const int MaximumLinkedFieldsPerPlayer = 64;
    private readonly List<LinkedField> linkedFields = new();
    private static int nextLinkedFieldVisual;

    private LinkedField? PrepareTriggeredGroundField(CombatEffectEntity caster, CombatEffectEntity target,
        ScenePoint sourcePosition, ScenePoint position, CandidateEffectGroundFieldCommand command, int staged)
    {
        var definition = command.Definition;
        if (!TryPlayer(new(caster.ActorId, caster.Incarnation), out var source)
            || definition is not { TargetMode: 4, AreaShapeMode: 14, GroundField: { } field, RegisteredFormulaSelection: not null }
            || field.Period <= TimeSpan.Zero || field.Lifetime < field.Period
            || command.SourceFrame.Core is not { PanelProfile: { } panel, MainSkillAttack: { } attack,
                Offensive: { } offensive, CriticalDamagePercent: { } critical, HitRatePercent: { } hit }
            || !PlayerOffensiveCacheSnapshot.TryCreate(panel, out var cache)) return null;
        var lease = new ScenePlayerLease(caster.ActorId, caster.Incarnation);
        var linked = new ScenePlayerLinkedSkillProfile(definition, 1, command.Runtime,
            (state, frame) => command.QualifySource(state, frame))
            { FieldLifetime = field.Lifetime, FieldPeriod = field.Period, GroundEffect = field.Effect };
        if (!CanAcceptLinkedPlayerSkill(lease, linked)
            || linkedFields.Count(item => item.Parent.Source == lease) + staged >= MaximumLinkedFieldsPerPlayer) return null;
        var profile = new ScenePlayerTargetSkillProfile(definition,
            new(checked((byte)source!.Actor.Level), checked((short)source.Actor.Level), attack, offensive.Critical,
                checked((int)critical), checked((int)hit), 0), cache!, [TimeSpan.Zero], 0, 0,
            definition.MaximumRange, "Current1999 shape14 source; shared linked-field lifetime candidate");
        var parent = new ScenePlayerTargetSkillPlan(lease, target.ActorId, target.Incarnation, source.Actor.OffensiveCacheRevision,
            0, sourcePosition, profile, null, [], elapsed)
            { OutgoingProcDepth = command.TriggeringAttack?.OutgoingProcDepth ?? 0,
                SkillOrigin = command.TriggeringAttack?.SkillOrigin };
        return new(parent, linked, position, elapsed + field.Lifetime, elapsed, 0);
    }

    // Reserve enough headroom for this cast's complete trigger set before any
    // resource commit. One active player skill owns that headroom until it has
    // scheduled its children; a blocked child also fences later linked casts.
    private bool CanAcceptLinkedPlayerSkill(ScenePlayerLease source, ScenePlayerLinkedSkillProfile? profile)
    {
        if (profile is null) return true;
        var owned = linkedFields.Where(field => field.Parent.Source == source).ToArray();
        var required = (long)profile.MaximumTriggers * (profile.Radial?.RayCount ?? 1);
        return required <= MaximumLinkedFieldsPerPlayer
            && !owned.Any(field => field.AwaitingAdmission)
            && owned.Length <= MaximumLinkedFieldsPerPlayer - required;
    }

    private IReadOnlyList<SceneGroundFieldPresentation> ReadGroundFieldPresentations() => linkedFields
        .Where(f => f.Profile.GroundEffect is not null && f.ExpiresAt > elapsed)
        .Select(f => new SceneGroundFieldPresentation(f.VisualKey, f.Profile.GroundEffect!, f.Position, f.ExpiresAt)
        {
            SkillId = f.Profile.Definition.SkillId,
            SourceActorId = f.Parent.Source.ActorId,
            SourcePosition = f.Parent.SourcePosition
        }).ToArray();

    private void ScheduleLinkedPlayerSkills(PendingPlayerTargetSkill pending, IReadOnlyList<ScenePlayerTargetSkillPlan> hits)
    {
        if (pending.LinkedScheduled || pending.Plan.Profile.LinkedSkill is not { } profile
            || profile.DirectionalAttack
            || !pending.Plan.Profile.EffectKeys![pending.NextSlice]) return;
        pending.LinkedScheduled = true;
        var linkedHits = hits.Where(p => p.Result?.Outcome != CandidateOrdinaryMeleeOutcome.Miss);
        if (profile.TargetAnchor is not null)
            linkedHits = linkedHits.Where(hit => hit.TargetActorId == pending.Plan.TargetActorId
                && hit.TargetIncarnation == pending.Plan.TargetIncarnation);
        foreach (var hit in linkedHits.Take(profile.MaximumTriggers))
        {
            if (!actors.TryGetValue(hit.TargetActorId, out var victim) || (victim.Token ?? victim.Incarnation) != hit.TargetIncarnation) continue;
            var field = new LinkedField(hit, profile, victim.Actor.Position,
                elapsed + profile.FieldLifetime, elapsed,
                profile.GroundEffect is null ? 0 : checked(0x70000000u + (uint)Interlocked.Increment(ref nextLinkedFieldVisual)));
            if (profile.Orbit is not null)
            { LaunchLinkedOrbit(field); continue; }
            if (profile.TargetAnchor is not null)
            { LaunchLinkedTargetAnchor(field); continue; }
            if (profile.Radial is not null)
            { LaunchLinkedRadial(field); continue; }
            if (profile.ImpactProjectile is not null)
            { LaunchLinkedImpactProjectile(field); continue; }
            if (profile.Definition.AreaShapeMode == 14)
            {
                linkedFields.Add(field);
                TraceLinkedGroundField(field, "created");
                Console.WriteLine($"[{DateTimeOffset.Now:O}] local ground field created: skill={profile.Definition.SkillId}, "
                    + $"cast={hit.CastId}, key={field.VisualKey}, effect={profile.GroundEffect}, "
                    + $"position=({field.Position.X:F3},{field.Position.Y:F3}), lifetime={profile.FieldLifetime.TotalSeconds:F3}");
            }
            else if (linkedFields.Any(existing => existing.Parent.Source == hit.Source && existing.AwaitingAdmission)
                || !ExecuteLinkedField(field) && (rewardAdmissionDeferred || damageTransferAdmissionDeferred))
                linkedFields.Add(field with { ExpiresAt = TimeSpan.MaxValue, AwaitingAdmission = true });
        }
    }

    private void AdvanceLinkedFields()
    {
        var blockedOwners = new HashSet<ScenePlayerLease>();
        foreach (var field in linkedFields.ToArray())
        {
            if (field.Profile.TargetAnchor is not null) { AdvanceLinkedTargetAnchor(field, blockedOwners); continue; }
            if (field.Profile.Orbit is not null) { AdvanceLinkedOrbit(field, blockedOwners); continue; }
            if (elapsed >= field.ExpiresAt || !TryPlayer(field.Parent.Source, out var source) || !source.Actor.IsAlive)
            {
                TraceLinkedGroundField(field, "retired", elapsed >= field.ExpiresAt ? "expired" : "source-unavailable-or-dead");
                linkedFields.Remove(field); continue;
            }
            if (MapActorRetiring(source))
            { TraceLinkedGroundField(field, "retired", "source-retiring"); linkedFields.Remove(field); continue; }
            if (ActorClockReserved(source)) continue;
            if (blockedOwners.Contains(field.Parent.Source)) continue;
            if (elapsed < field.NextAt) continue;
            if (field.LaunchedAt is not null)
            {
                AdvanceLinkedDirectionalFlight(field, blockedOwners);
                continue;
            }
            if (!ExecuteLinkedField(field))
            {
                if (rewardAdmissionDeferred || damageTransferAdmissionDeferred)
                {
                    var pendingIndex = linkedFields.IndexOf(field);
                    if (pendingIndex >= 0) linkedFields[pendingIndex] = field with { AwaitingAdmission = true };
                    blockedOwners.Add(field.Parent.Source);
                    continue;
                }
                TraceLinkedGroundField(field, "retired", "execution-failed");
                linkedFields.Remove(field); continue;
            }
            if (field.Profile.Definition.AreaShapeMode != 14) { linkedFields.Remove(field); continue; }
            var index = linkedFields.IndexOf(field);
            if (index >= 0) linkedFields[index] = field with
                { NextAt = elapsed + field.Profile.FieldPeriod, AwaitingAdmission = false };
        }
    }

    private sealed record LinkedDamageCut(Entry Target, ScenePlayerTargetSkillPlan Plan, uint Hp, int Damage,
        CandidateEffectHealthResolution? Resolution);

    private bool ExecuteLinkedField(LinkedField field, IReadOnlySet<CombatEffectEntity>? recipients = null,
        Action<CandidateEffectBatchProposal, IReadOnlyList<LinkedDamageCut>>? capture = null)
    {
        rewardAdmissionDeferred = false;
        damageTransferAdmissionDeferred = false;
        var sourceLease = field.Parent.Source;
        if (!TryPlayer(sourceLease, out var source) || !source.Actor.IsAlive) return false;
        if (ActorReserved(source) || MapActorRetiring(source)) return false;
        var profile = field.Profile; var definition = profile.Definition;
        var caster = new CombatEffectEntity(sourceLease.ActorId, sourceLease.Token);
        var cuts = new List<LinkedDamageCut>();
        try
        {
            if (profile.Orbit is null && !TryPrepareSpellParticipants(sourceLease, profile.Runtime, out _, advanceActors: false,
                selfRoots: profile.EffectOnlySelf ? definition.EffectIds : null))
                throw new InvalidDataException("linked-field-participants-unavailable");
            var execution = profile.Runtime.BeginExecution(elapsed, PreviewCombatAttributes);
            var sourceFrame = execution.ReadPlayerAttributes(caster) ?? throw new InvalidDataException("linked-source-snapshot-unavailable");
            var qualified = profile.QualifySource(execution.KnownState(caster), sourceFrame)
                ?? throw new InvalidDataException("linked-source-modifier-unavailable");
            IEnumerable<Entry> victims = profile.EffectOnlySelf ? new[] { source }
                : profile.EffectOnlyTarget
                ? actors.TryGetValue(field.Parent.TargetActorId, out var original)
                    && (original.Token ?? original.Incarnation) == field.Parent.TargetIncarnation
                    ? new[] { original } : Array.Empty<Entry>()
                : definition.Damage.Attribute == 7
                ? definition.AreaShapeMode != 14 || ScenePlayerTargetSkillAreaPolicy.Contains(field.Position, source.Actor.Position,
                    definition.AreaShapeExtent, 0) ? new[] { source } : Array.Empty<Entry>()
                : actors.Values.Where(v => v.Actor.Kind == SceneActorKind.Biology && v.Actor.IsAlive
                    && v.Actor.IsOffensiveTarget && !v.IsMovingInvulnerable && v.Placement?.BodyRadius is { } bodyRadius
                    && (profile.Orbit is not null && recipients is not null || (profile.DirectionalAttack || profile.Radial is not null || profile.ImpactProjectile is not null
                        ? field.DirectionSource is { } origin && field.DirectionAim is { } aim
                            && ScenePlayerTargetSkillAreaPolicy.ContainsLine(origin, aim, v.Actor.Position,
                                definition.AreaShapeExtent, definition.MaximumRange, bodyRadius)
                        : ScenePlayerTargetSkillAreaPolicy.Contains(field.Position, v.Actor.Position, definition.AreaShapeExtent, bodyRadius))))
                    .OrderBy(v => v.Actor.ActorId).ToArray();
            var selected = victims.Where(victim => recipients is null || recipients.Contains(Entity(victim))).ToArray();
            if (selected.Any(DamageTransferParticipantsBlocked)) { damageTransferAdmissionDeferred = true; return false; }
            foreach (var victim in selected)
            {
                CandidateEffectHealthResolution? healthResolution = null;
                if (ActorReserved(victim) || MapActorRetiring(victim)) { rewardAdmissionDeferred = true; return false; }
                var target = new CombatEffectEntity(victim.Actor.ActorId, victim.Token ?? victim.Incarnation);
                if (recipients is not null && !recipients.Contains(target)) continue;
                CandidatePlayerTargetSkillDamageResult? damageResult = null;
                var attackBasis = 0;
                var hp = victim.Actor.CurrentHp;
                if (!profile.EffectOnlySelf && !profile.EffectOnlyTarget && definition.Damage.Attribute != 7)
                {
                    if (victim.Placement?.TargetCombatProfile is not { } combat
                        || victim.Placement.TargetTemplateAttribute is not { NativeCode: <= 6 } template)
                    {
                        // Match ordinary area admission: an unqualified actor
                        // is not a victim and cannot abort qualified neighbours.
                        // Keep one precise diagnostic per field/incarnation.
                        if (field.UnqualifiedTargets.Add(target))
                            Console.WriteLine($"linked target skipped: skill={definition.SkillId}, cast={field.Parent.CastId}, "
                                + $"actor=0x{target.ActorId:X8}, biology={victim.Actor.BiologyId}, reason=linked-target-profile-unavailable");
                        continue;
                    }
                    EnsureBiologyAttributeFactory(victim, target);
                    var native = execution.AttributeState(target);
                    var code = native.Qualified ? native.Resolve(new(ushort.MaxValue, false, null, true, template.NativeCode)).Code : template.NativeCode;
                    var core = sourceFrame.Core!;
                    var weaponMatches = core.MainWeaponType is >= 7 and <= 27
                        && (definition.WeaponMask & (1u << (core.MainWeaponType.Value - 7))) != 0;
                    var inputs = definition.Damage with { BackAttack = CandidateBackAttack.Qualify(definition,
                        source.Actor.Position, victim.Actor.Position, HeadingDirection(victim, victim.Actor.Position)),
                        ElementModifiers = new(false, 20, 0, 0, 300,
                        0, 0, 0, code == definition.Damage.Attribute, 25, 0, 0,
                        "Current linked spell coefficients and native target; local ordinary element policy") };
                    damageResult = CombatDamageCalculator.Resolve(new PlayerSkillDamageRequest(
                        field.Parent.Profile.Attacker, combat.Attributes, inputs,
                        CandidatePlayerTargetSkillBranch.NormalPlayerToOrdinaryBiologyQualifiedElementEffects,
                        CandidatePlayerMeleeParameters.V15Defaults,
                        new(sourceFrame, new(SkillElement: inputs.Attribute, SkillGroup: definition.SpellGroup,
                            SkillWeaponMask: weaponMatches ? definition.WeaponMask : 0,
                            TargetAttribute: template.NativeCode, TargetCategory: victim.Placement.CombatClassification?.Category), epochUtc + elapsed),
                        new(execution.ReadPlayerAttributes(target)!, new(SkillElement: inputs.Attribute,
                            SkillGroup: definition.SpellGroup, AttackerCategory: "hostile-player"), epochUtc + elapsed)), execution);
                    attackBasis = damageResult.ResolvedDamage;
                    var incoming = PrepareCombatDamage(victim, (uint)damageResult.ResolvedDamage, execution, new(caster, definition.SkillId));
                    healthResolution = incoming.Resolution;
                    hp = incoming.CurrentHp;
                    damageResult = damageResult with { ResolvedDamage = checked((int)(incoming.PreparedDamage ?? (uint)damageResult.ResolvedDamage)) };
                }
                if (damageResult?.Outcome != CandidateOrdinaryMeleeOutcome.Miss)
                {
                    // Extra casts run their own CastTest movement before root
                    // effects. Stage both in one scene proposal; a rejected
                    // movement cannot publish gas or a partial teleport.
                    execution.ApplyMovement(definition.EffectIds, caster, target);
                    var origin = field.Parent.SkillOrigin ?? CandidateEffectSkillOrigin.From(field.Parent.Profile.Definition);
                    var fieldAttack = new CandidateEffectAttackContext(caster, target, attackBasis,
                        damageResult?.Outcome ?? CandidateOrdinaryMeleeOutcome.Hit, hp)
                    { CanReceiveDamage = !victim.Actor.GmGodMode, SpellSource = definition, SkillOrigin = origin,
                        ReferenceLevel = definition.FormulaKey, OutgoingProcDepth = field.Parent.OutgoingProcDepth };
                    var roots = CandidatePlayerSpellEffectRoots.CreateRegistered(definition, caster, target, qualified.Duration,
                        definition.EffectIds.ToDictionary(id => id, _ => new CandidateSpellRootEffectEligibility(hp > 0, true,
                            "Current linked child; owned scene recipients")),
                        fieldAttack).Select(application => application with { SkillOrigin = origin,
                            CommandOrigin = new(field.Parent.Profile.Definition.SkillId, field.Parent.CastId,
                                definition.SkillId, application.EffectId),
                            ProgramOverride = field.AnchorScope?.ProjectRoot(application.EffectId) }).ToArray();
                    var step = execution.ApplyBatch(roots);
                    if (!step.Accepted) throw new InvalidDataException(step.Reason ?? "linked-effect-rejected");
                    ApplyPlayerBloodEnergyHits(execution, definition, profile.BloodEnergySpell, caster, target, fieldAttack);
                }
                var childPlan = field.Parent with { TargetActorId = victim.Actor.ActorId, TargetIncarnation = target.Incarnation,
                    Result = damageResult, Profile = field.Parent.Profile with { Definition = definition,
                        CutPresentations = null, LinkedSkill = null }, DamageSlices = [damageResult?.ResolvedDamage ?? 0],
                    SkillOrigin = field.Parent.SkillOrigin ?? CandidateEffectSkillOrigin.From(field.Parent.Profile.Definition) };
                cuts.Add(new(victim, childPlan, hp, damageResult?.ResolvedDamage ?? 0, healthResolution));
            }
            var proposal = execution.Seal();
            if (!proposal.CanCommit || !ValidateCombatEffectControlProposal(proposal))
                throw new InvalidDataException(proposal.Result.Reason ?? "linked-effect-proposal-unavailable");
            if (capture is not null) { capture(proposal, cuts); return true; }
            return CommitLinkedFieldCut(field, proposal, cuts);
        }
        catch (DamageTransferDeferredException) { damageTransferAdmissionDeferred = true; return false; }
        catch (Exception error) when (error is ArgumentException or InvalidDataException or InvalidOperationException or OverflowException)
        { RecordPlayerSkillFault(field.Parent, "linked-skill-failed: " + error.Message); return false; }
    }

    private bool CommitLinkedFieldCut(LinkedField field, CandidateEffectBatchProposal proposal, IReadOnlyList<LinkedDamageCut> cuts)
    {
            var sourceLease = field.Parent.Source;
            var notifications = PrepareCombatBuffPublication(proposal);
            var changes = new List<SceneHealthChange>();
            if (!TryCommitCombatEffects(proposal, () =>
            {
                foreach (var cut in cuts)
                {
                    var change = CommitHealth(cut.Target, cut.Hp, cut.Target.Actor.MaxHp, sourceLease.ActorId,
                        resolvedIncomingDamage: checked((uint)cut.Damage), healthResolution: cut.Resolution);
                    changes.Add(change);
                    if (change.ActualDamage > 0 && cut.Target.Actor.IsAlive && cut.Target.Ai is not null)
                    {
                        var identity = new SceneOrdinaryAiTargetIdentity(sourceLease.ActorId, sourceLease.Token);
                        AddCombatThreat(cut.Target, identity, change.ActualDamage);
                    }
                }
            }, rewardHealth: cuts.Select(c => (c.Target.Actor.ActorId, c.Hp, (uint?)sourceLease.ActorId)).ToArray()))
            {
                if (rewardAdmissionDeferred || damageTransferAdmissionDeferred) return false;
                throw new InvalidDataException("linked-effect-commit-rejected");
            }
            foreach (var owner in proposal.ProposedKnownStates.Keys)
                if (TryControlOwner(owner, out var target) && proposal.CommittedKnownStates!.TryGetValue(owner, out var known))
                    target!.KnownEnchants = known;
            ApplyCommittedCombatEffectControls(proposal); ApplyCommittedCombatBuffs(notifications);
            for (var i = 0; i < cuts.Count; i++)
                RecordPlayerSkillEvent(cuts[i].Plan, SceneOrdinaryCombatEventKind.CutCommitted, 0,
                    cuts[i].Damage, changes[i], null, i == 0 ? proposal.Result : null, i == 0 ? notifications : null);
            TraceLinkedGroundField(field, "cut-committed", cuts: cuts, changes: changes);
            return true;
    }
}
