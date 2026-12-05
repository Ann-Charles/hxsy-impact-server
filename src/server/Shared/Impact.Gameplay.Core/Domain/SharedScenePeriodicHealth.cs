using System.Runtime.CompilerServices;
using Impact.Server.Protocol;

namespace Impact.Server.Domain;

public sealed partial class SharedSceneInstance
{
    private bool IsOwnedPetRecovery(CandidateEffectWorldAction action, Entry source, Entry target)
    {
        if (action.Command is not CandidateEffectPeriodicHealthAction health || health.EffectKind != 1 || health.FixedDamageAmount is not null
            || health.CasterRecoveryRate is not null || health.MinimumRate < 0 || health.MaximumRate < 0
            || health.MinimumAttackRate < 0 || health.MaximumAttackRate < 0) return false;
        return target.Summon?.Owner == new ScenePlayerLease(action.Caster.ActorId, action.Caster.Incarnation)
            || source.Summon?.Owner == new ScenePlayerLease(action.Target.ActorId, action.Target.Incarnation)
            || (source.Summon is not null || target.Summon is not null) && FriendlyPlayers(source, target);
    }
    private static bool IsOwnedPetMaxHpCost(CandidateEffectWorldAction action, Entry source, Entry target)
        => action.Command is CandidateEffectPeriodicHealthAction { EffectKind: 1, UsesTargetMaxHp: true,
            MinimumRate: < 0, MaximumRate: <= 0, MinimumAttackRate: 0, MaximumAttackRate: 0,
            CasterRecoveryRate: null, FixedDamageAmount: null, FixedHealthAmount: null }
            && source.Actor.Kind == SceneActorKind.Player
            && target.Summon?.Owner == new ScenePlayerLease(action.Caster.ActorId, action.Caster.Incarnation);
    private sealed record PreparedPeriodicHealth(CandidateEffectWorldAction Action, int Change,
        PlayerBattleAttributeSnapshot SourceAttributes, CurrentEffectDamagePresentation Presentation)
    {
        public PlayerBattleAttributeSnapshot? TargetAttributes { get; init; }
        // The preview is the formula input; the live baseline is the
        // optimistic ownership fence. They are intentionally different frames.
        public PlayerBattleAttributeSnapshot? SourceBaseline { get; init; }
        public PlayerBattleAttributeSnapshot? TargetBaseline { get; init; }
        public CandidateEffectHealthResolution? Resolution { get; init; }
        public uint? TargetMaximum => TargetAttributes?.Core?.MaxHp;
    }
    private sealed class PeriodicHealthPreparation(IReadOnlyList<PreparedPeriodicHealth> values, int processedActions)
    {
        public IReadOnlyList<PreparedPeriodicHealth> Values { get; } = values;
        public int ProcessedActions { get; } = processedActions;
    }
    private readonly ConditionalWeakTable<CandidateEffectBatchProposal, PeriodicHealthPreparation> periodicHealthPreparations = new();

    private bool TryRebasePeriodicHealthPreparation(CandidateEffectBatchProposal frozen, CandidateEffectBatchProposal rebased)
    {
        if (!periodicHealthPreparations.TryGetValue(frozen, out var captured)) return true;
        // Preserve the already drawn amount. Reservations fence participating
        // effect state; live HP and unrelated owners may have advanced while
        // this clock waited for persistence/reward admission.
        var values = new List<PreparedPeriodicHealth>();
        foreach (var value in captured.Values)
        {
            if (!TryReadPeriodicHealthSource(value.Action, out var source, out var retiredSource)
                || !TryControlOwner(value.Action.Target, out var target)) return false;
            var baseline = retiredSource?.Attributes
                ?? source!.AttributeFactory?.ReadSnapshot(epochUtc + elapsed) ?? source!.Actor.Attributes;
            if (baseline is null) return false;
            var frame = retiredSource?.Attributes ?? (rebased.ProposedAttributeSources.TryGetValue(value.Action.Caster, out var sourceStates)
                ? PreviewCombatAttributes(value.Action.Caster, sourceStates) : baseline);
            if (frame is null) return false;
            var targetFrame = target!.Actor.Kind != SceneActorKind.Player ? null
                : rebased.ProposedAttributeSources.TryGetValue(value.Action.Target, out var states)
                    ? PreviewCombatAttributes(value.Action.Target, states) : target.Actor.Attributes;
            if (target!.Actor.Kind == SceneActorKind.Player && targetFrame?.Core?.MaxHp is null or 0) return false;
            values.Add(value with { SourceAttributes = frame, TargetAttributes = targetFrame,
                SourceBaseline = baseline,
                TargetBaseline = target.AttributeFactory?.ReadSnapshot(epochUtc + elapsed) ?? target.Actor.Attributes });
        }
        periodicHealthPreparations.Add(rebased, new(values.AsReadOnly(), captured.ProcessedActions));
        return true;
    }

    private IReadOnlyList<(uint ActorId, uint Hp, uint? Killer)> PreviewPeriodicRewardHealth(
        IReadOnlyList<PreparedPeriodicHealth> values, IReadOnlyList<(uint ActorId, uint Hp, uint? Killer)> leading)
    {
        var result = new List<(uint ActorId, uint Hp, uint? Killer)>(leading);
        var health = new Dictionary<uint, uint>();
        foreach (var value in leading) health[value.ActorId] = value.Hp;
        foreach (var value in values)
        {
            var target = actors[value.Action.Target.ActorId];
            var hp = PeriodicHp(health.GetValueOrDefault(target.Actor.ActorId, target.Actor.CurrentHp),
                value.TargetMaximum ?? target.Actor.MaxHp, value.Change, target.Actor.GmGodMode);
            health[target.Actor.ActorId] = hp;
            if (!TryReadPeriodicHealthSource(value.Action, out var source, out var retiredSource))
                throw new InvalidDataException("periodic-reward-exact-source-unavailable");
            var killer = retiredSource?.Owner.ActorId ?? source!.Summon?.Owner.ActorId ?? value.Action.Caster.ActorId;
            result.Add((target.Actor.ActorId, hp, killer));
        }
        return result.AsReadOnly();
    }

    private IReadOnlyList<PreparedPeriodicHealth> PreparePeriodicHealth(CandidateEffectBatchProposal proposal, bool mayCommitHealth)
    {
        periodicHealthPreparations.TryGetValue(proposal, out var captured);
        if (captured is not null && captured.ProcessedActions == proposal.Result.WorldActions.Count) return captured.Values;
        var values = captured?.Values.ToList() ?? [];
        void Add(PreparedPeriodicHealth value)
        {
            var target = actors[value.Action.Target.ActorId];
            if (!TryReadPeriodicHealthSource(value.Action, out var source, out var retiredSource))
                throw new InvalidDataException("periodic-preparation-exact-source-unavailable");
            var targetFrame = target.Actor.Kind != SceneActorKind.Player ? null
                : proposal.ProposedAttributeSources.TryGetValue(value.Action.Target, out var states)
                    ? PreviewCombatAttributes(value.Action.Target, states) : target.Actor.Attributes;
            if (target.Actor.Kind == SceneActorKind.Player && (targetFrame?.Core?.MaxHp is null or 0
                || targetFrame.Core.MaxHp != target.Actor.MaxHp && target.CombatAuthority?.MemoryOwnedHealth != true))
                throw new InvalidDataException("effect-health-staged-limit-requires-memory-owner");
            values.Add(value with { TargetAttributes = targetFrame,
                SourceBaseline = retiredSource?.Attributes
                    ?? source!.AttributeFactory?.ReadSnapshot(epochUtc + elapsed) ?? source!.Actor.Attributes,
                TargetBaseline = target.AttributeFactory?.ReadSnapshot(epochUtc + elapsed) ?? target.Actor.Attributes });
        }
        // Shield rollback can append another qualified health action. Prepare
        // the complete evolving graph before storage, metadata or HP publication.
        for (var actionIndex = captured?.ProcessedActions ?? 0; actionIndex < proposal.Result.WorldActions.Count; actionIndex++)
        {
            var action = proposal.Result.WorldActions[actionIndex];
            if (action.Command is not (CandidateEffectPeriodicHealthAction or CandidateEffectDamageOnceCommand or CandidateEffectMultiStrokeHit
                or CandidateEffectResolvedHealthChange or CandidateEffectTransferredHealthChange)) continue;
            if (action.Command is CandidateEffectTransferredHealthChange transferred)
            {
                if (!proposal.TransferredHealth.Any(value => ReferenceEquals(value, transferred))
                    || action.Caster != transferred.Protected || action.Target != transferred.Protector
                    || !TryControlOwner(transferred.Protected, out var protectedEntry)
                    || !TryControlOwner(transferred.Protector, out var protector)
                    || protector!.Actor.CurrentHp != transferred.BaselineHp)
                    throw new InvalidDataException("damage-transfer-prepared-source-proof-unavailable");
                var transferFrame = protectedEntry!.AttributeFactory?.ReadSnapshot(epochUtc + elapsed) ?? protectedEntry.Actor.Attributes
                    ?? throw new InvalidDataException("damage-transfer-protected-attribute-baseline-unavailable");
                Add(new(action, checked((int)((long)transferred.Resolution.After - transferred.Resolution.Before)), transferFrame,
                    new(checked((int)(transferred.Resolution.ProtectionEffectId == 0 ? transferred.EffectId
                        : transferred.Resolution.ProtectionEffectId)), ActorStatePackets.CurrentHpProperty, 0))
                    { Resolution = transferred.Resolution });
                continue;
            }
            // A removed caster does not attach its tick to a replacement actor.
            if (!TryReadPeriodicHealthSource(action, out var source, out var retiredSource)
                || !TryControlOwner(action.Target, out var target)
                || retiredSource is null && !source!.Actor.IsAlive || !target!.Actor.IsAlive) continue;
            var command = action.Command as CandidateEffectPeriodicHealthAction;
            if ((action.Command is CandidateEffectDamageOnceCommand || command is { EffectKind: 2 }
                && (command.MinimumRate < 0 || command.MinimumAttackRate < 0 || command.FixedDamageAmount is not null))
                && DamageTransferParticipantsBlocked(target))
                throw new DamageTransferDeferredException("damage-transfer-periodic-participant-reservation-deferred");
            var friendlyPetRecovery = IsOwnedPetRecovery(action, source, target);
            var ownedPetHealth = friendlyPetRecovery || IsOwnedPetMaxHpCost(action, source, target);
            if (retiredSource is null && source!.Actor.Kind == SceneActorKind.Biology) EnsureBiologyAttributeFactory(source, action.Caster);
            var sourceFrame = retiredSource?.Attributes ?? (proposal.ProposedAttributeSources.TryGetValue(action.Caster, out var sourceStates)
                ? PreviewCombatAttributes(action.Caster, sourceStates)
                : source!.AttributeFactory?.ReadSnapshot(epochUtc + elapsed) ?? source!.Actor.Attributes);
            var ownedSource = source!.Summon is not null && source.Actor.Kind == SceneActorKind.Biology;
            var biologySource = !ownedSource && source.Actor.Kind == SceneActorKind.Biology && source.Placement?.TargetCombatProfile is not null;
            if (ownedSource && (!TryPlayer(source.Summon!.Owner, out var liveOwner) || !liveOwner.Actor.IsAlive)) continue;
            if (sourceFrame is not { CanCalculateCombat: true }
                || (biologySource ? sourceFrame.Core?.Biology is null || target.Actor.Kind == SceneActorKind.Biology && action.Caster != action.Target
                    : ownedSource ? sourceFrame.Core?.Biology is null || target.Actor.Kind != SceneActorKind.Biology && !ownedPetHealth
                    : source.Actor.Kind != SceneActorKind.Player || sourceFrame.Core?.Offensive is null
                        || source.Actor.Attributes?.Core is null && !(source.OwnsAttributeCore && source.AttributeBuildPlan is not null))
                || source.Actor.Kind == SceneActorKind.Player && target.Actor.Kind == SceneActorKind.Player && action.Caster != action.Target
                    && !FriendlyPlayerHealthAction(action, source, target)
                || target.Actor.Kind == SceneActorKind.Biology && action.Caster != action.Target
                    && !target.Actor.IsOffensiveTarget && !ownedPetHealth)
                throw new InvalidDataException("effect-health-source-or-target-qualification-unavailable");
            if (target.Actor.Kind == SceneActorKind.Player && (target.CombatAuthority is null || target.CharacterId is null
                || mayCommitHealth && target.CombatAuthority.MemoryOwnedHealth != true))
                throw new InvalidDataException("periodic-health-durable-owner-unavailable-for-combined-commit");
            // Biology self recovery and hostile-player damage use the same
            // prepared HP batch. Unknown source ledgers remain a hard gap.
            if (retiredSource is null && source.Actor.Kind == SceneActorKind.Biology && !BiologyCombatEffectsQualified(source, out var sourceQualification))
                throw new InvalidDataException("periodic-health-biology-effect-sources-unqualified: "
                    + $"source=0x{action.Caster.ActorId:X8}/{action.Caster.Incarnation:N}; {sourceQualification}");
            if (!EvaluateCombatQualification(source.CombatAuthority?.EffectsQualified))
                throw new InvalidDataException("periodic-health-source-modifier-state-unavailable");
            if (target.IsMovingInvulnerable) continue;
            if (command?.SiphonBudget is { } budget)
            {
                if (budget < 0 || command.SiphonHit is not { ActualDamage: >= 0 } hit
                    || hit.Caster != action.Caster || hit.Target != action.Target
                    || hit.HpAfter != command.SiphonTargetHpCeiling)
                    throw new InvalidDataException("siphon-exact-hit-receipt-unavailable");
                var playerToBiology = !ownedSource && source.Actor.Kind == SceneActorKind.Player
                    && target.Actor.Kind == SceneActorKind.Biology
                    && source.CombatAuthority?.MemoryOwnedHealth == true && source.CharacterId is not null;
                var biologyToPlayer = biologySource && source.Actor.IsAlive && target.Actor.IsAlive
                    && target.Actor.Kind == SceneActorKind.Player
                    && target.CombatAuthority?.MemoryOwnedHealth == true && target.CharacterId is not null;
                if (!playerToBiology && !biologyToPlayer)
                    throw new InvalidDataException("siphon-health-direction-or-memory-owner-unavailable");
                // The admitted hit owns the target damage. Siphon adds only
                // caster recovery to this same prepared scene HP batch. The
                // ordinary biology direction retains its exact source core,
                // known effects and recipient memory authority checks above.
                uint StagedHp(Entry entry)
                {
                    var hp = entry.Actor.CurrentHp;
                    foreach (var prior in values.Where(value => value.Action.Target.ActorId == entry.Actor.ActorId))
                        hp = PeriodicHp(hp, prior.TargetMaximum ?? entry.Actor.MaxHp, prior.Change, entry.Actor.GmGodMode);
                    return hp;
                }
                var casterMaximum = proposal.ProposedAttributeSources.TryGetValue(action.Caster, out var casterStates)
                    ? PreviewCombatAttributes(action.Caster, casterStates)?.Core?.MaxHp ?? source.Actor.MaxHp : source.Actor.MaxHp;
                var missing = casterMaximum - Math.Min(casterMaximum, StagedHp(source));
                var available = Math.Min(command.SiphonTargetHpCeiling, StagedHp(target));
                var requested = Math.Min(checked((uint)budget), Math.Min(missing, available));
                if (requested == 0) continue;
                var recovered = target.Actor.GmGodMode ? 0u : requested;
                if (recovered != 0)
                {
                    var presentation = new CurrentEffectDamagePresentation(checked((int)command.EffectId), ActorStatePackets.CurrentHpProperty, 0);
                    var healing = proposal.ResolveHealthChange(action.Caster, source.Actor.CurrentHp, casterMaximum, recovered);
                    Add(new(action with { Target = action.Caster }, checked((int)healing.Healing), sourceFrame, presentation)
                        { Resolution = healing });
                }
                continue;
            }
            if (action.Command is CandidateEffectResolvedHealthChange frozenHealth)
            {
                Add(new(action, target.Actor.GmGodMode && frozenHealth.Change < 0 ? 0 : frozenHealth.Change, sourceFrame,
                    new(checked((int)frozenHealth.EffectId), ActorStatePackets.CurrentHpProperty, 0)
                    { ResolvedOutcome = frozenHealth.CommittedAttack?.Outcome,
                        SpellSource = frozenHealth.CommittedAttack?.SpellSource }) { Resolution = frozenHealth.Resolution });
                continue;
            }
            if (action.Command is CandidateEffectMultiStrokeHit multi)
            {
                Add(new(action, target.Actor.GmGodMode ? 0 : -multi.Damage, sourceFrame,
                    new(checked((int)multi.EffectId), ActorStatePackets.CurrentHpProperty, 0)));
                continue;
            }
            if (action.Command is CandidateEffectDamageOnceCommand once)
            {
                CandidateDamageOnceCapabilities.Validate(once);
                var victim = target.Placement?.TargetCombatProfile;
                var template = target.Placement?.TargetTemplateAttribute;
                if (target.Actor.Kind == SceneActorKind.Biology && (victim is null || template is not { NativeCode: <= 6 })
                    || target.Actor.Kind == SceneActorKind.Player && target.Actor.Attributes?.Defensive is null)
                    throw new InvalidDataException($"damage-once-target-profile-or-element-owner-unavailable: "
                        + $"actor=0x{target.Actor.ActorId:X8}, biology={target.Actor.BiologyId}, effect={once.EffectId}, "
                        + $"slot={once.SourceSlot}, hasProfile={target.Placement?.TargetCombatProfile is not null}, "
                        + $"element={target.Placement?.TargetTemplateAttribute?.NativeCode}");
                if (target.Actor.Kind == SceneActorKind.Biology) EnsureBiologyAttributeFactory(target, action.Target);
                var native = combatEffectOwners.TryGetValue(action.Target, out var effectOwner)
                    ? effectOwner.AttributeState(action.Target) : CandidateEffectAttributeSnapshot.Unknown;
                var code = template is null ? (ushort?)null : native.Qualified
                    ? native.Resolve(new(ushort.MaxValue, false, null, true, template.NativeCode)).Code : template.NativeCode;
                var basis = once.FormulaBasis(once.UseEffectLevel ? once.EffectLevel : source.Actor.Level);
                var damageElement = CandidateDamageOnceCapabilities.ResolveElement(once, sourceFrame.Core?.MainWeaponElement);
                var damage = new CandidatePlayerSkillDamageInputs(once.AttackOffset, once.FormulaCoefficient, basis,
                    once.Inaccuracy, damageElement, 0, 0, 0, 0)
                {
                    ElementModifiers = new(false, 0, 0, 0, 300, 0, 0, 0, damageElement != 0 && code == damageElement,
                        25, 0, 0, "Current DamageOnce inputs; local ordinary biology element baseline, V15 candidate")
                };
                var core = sourceFrame.Core!;
                var resolved = CombatDamageCalculator.Resolve(new EffectDamageRequest(
                    new(checked((byte)source.Actor.Level), checked((short)source.Actor.Level), core.Biology?.Attack ?? core.MainSkillAttack
                        ?? throw new InvalidDataException("damage-once-source-attack-owner-unavailable"),
                        core.Biology?.Critical ?? core.Offensive!.Critical,
                        core.Biology?.CriticalDamage ?? checked((int)core.CriticalDamagePercent!),
                        core.Biology?.HitRate ?? checked((int)core.HitRatePercent!), 0),
                    victim?.Attributes ?? new CandidatePlayerMeleeTarget(checked((byte)target.Actor.Level), checked((short)target.Actor.Level),
                        target.Actor.Attributes!.Defensive!.Defence, target.Actor.Attributes.Defensive.Dodge),
                    damage, CandidatePlayerTargetSkillBranch.NormalPlayerToOrdinaryBiologyQualifiedElementEffects,
                    CandidatePlayerMeleeParameters.V15Defaults,
                    new(sourceFrame, new(SkillElement: damageElement, SkillGroup: 0,
                        WeaponType: biologySource || ownedSource ? 0 : null,
                        TargetCategory: target.Actor.Kind == SceneActorKind.Player ? "hostile-player" : target.Placement!.CombatClassification?.Category,
                        TargetAttribute: template?.NativeCode ?? 0), epochUtc + elapsed))
                {
                    TargetAttributes = new(proposal.ProposedAttributeSources.TryGetValue(action.Target, out var onceTargetSources)
                            ? PreviewCombatAttributes(action.Target, onceTargetSources)!
                            : target.AttributeFactory!.ReadSnapshot(epochUtc + elapsed),
                        new(SkillElement: damageElement, SkillGroup: 0, AttackerCategory: source.Actor.Kind == SceneActorKind.Player || ownedSource
                            ? "hostile-player" : source.Placement!.CombatClassification?.Category), epochUtc + elapsed)
                }, combatRandom);
                var health = proposal.ResolveHealthChange(action.Target, target.Actor.CurrentHp, target.Actor.MaxHp,
                    target.Actor.GmGodMode ? 0 : -(long)resolved.ResolvedDamage,
                    new(action.Caster, once.EffectId, once.SourceSlot, once.HitTrigger));
                Add(new(action, checked((int)((long)health.After - health.Before)), sourceFrame,
                    new(checked((int)(health.ProtectionEffectId == 0 ? once.EffectId : health.ProtectionEffectId)), ActorStatePackets.CurrentHpProperty, 0))
                    { Resolution = health });
                continue;
            }
            if (command is null) throw new InvalidDataException("health-command-kind-unavailable");
            if (command.CasterRecoveryRate is not null && (ownedSource || target.Actor.Kind != SceneActorKind.Biology
                || source.CombatAuthority?.MemoryOwnedHealth != true || source.CharacterId is null))
                throw new InvalidDataException("periodic-siphon-player-memory-health-owner-unavailable");
            var element = command.Spell?.Damage.Attribute ?? 0;
            if (target.Actor.Kind == SceneActorKind.Biology) EnsureBiologyAttributeFactory(target, action.Target);
            var result = CombatDamageCalculator.Resolve(new PeriodicHealthDamageRequest(command,
                checked((short)target.Actor.Level), new(sourceFrame, new(SkillElement: element,
                    SkillGroup: command.Spell?.SpellGroup ?? 0, WeaponType: biologySource || ownedSource ? 0 : null,
                    TargetCategory: target.Placement?.CombatClassification?.Category ?? "hostile-player",
                    TargetAttribute: target.Placement?.AgainstTargetAttribute,
                    SkillWeaponMask: command.Spell?.WeaponMask), retiredSource?.CapturedAt ?? epochUtc + elapsed),
                new(proposal.ProposedAttributeSources.TryGetValue(action.Target, out var recipientStates)
                    ? PreviewCombatAttributes(action.Target, recipientStates)!
                    : target.AttributeFactory!.ReadSnapshot(epochUtc + elapsed), new(SkillElement: element,
                    SkillGroup: command.Spell?.SpellGroup ?? 0,
                    AttackerCategory: source.Actor.Kind == SceneActorKind.Player || ownedSource ? "hostile-player"
                        : source.Placement?.CombatClassification?.Category), epochUtc + elapsed))
                { TargetMaxHp = command.TargetMaxHpAtExecution ?? target.Actor.MaxHp,
                    TargetCombat = target.Actor.Kind == SceneActorKind.Player && target.Actor.Attributes?.Defensive is { } defense
                    ? new(checked((byte)target.Actor.Level), checked((short)target.Actor.Level), defense.Defence, defense.Dodge)
                    : target.Placement?.TargetCombatProfile is { } combat && combat.BiologyClientId == target.Actor.BiologyId
                        && combat.Attributes.Level == target.Actor.Level ? combat.Attributes : null }, combatRandom);
            // Current protocol flags semantics are not promoted from V15.
            var healthResult = proposal.ResolveHealthChange(action.Target, target.Actor.CurrentHp,
                command.TargetMaxHpAtExecution ?? target.Actor.MaxHp,
                target.Actor.GmGodMode && result.SignedChange < 0 ? 0 : result.SignedChange,
                result.SignedChange < 0 && command.EffectKind == 2 ? new(action.Caster, command.EffectId, command.SourceSlot, false)
                    { RetiredOwnedSource = retiredSource } : null);
            var change = checked((int)((long)healthResult.After - healthResult.Before));
            Add(new(action, change, sourceFrame, new(checked((int)command.EffectId),
                ActorStatePackets.CurrentHpProperty, 0)) { Resolution = healthResult });
            if (result.SignedChange < 0 && result.CasterRecovery is > 0 && !target.Actor.GmGodMode)
            {
                // Both operations belong to this prepared effect proposal.
                // Validate the sole memory HP owner before any target damage;
                // then use the common commit and S53742/S219 healing publication.
                var recoveryAction = action with { Target = action.Caster };
                var recovery = proposal.ResolveHealthChange(action.Caster, source.Actor.CurrentHp, source.Actor.MaxHp,
                    result.CasterRecovery.Value);
                Add(new(recoveryAction, checked((int)recovery.Healing), sourceFrame,
                    new(checked((int)command.EffectId), ActorStatePackets.CurrentHpProperty, 0)) { Resolution = recovery });
            }
        }
        var players = values.Select(v => actors[v.Action.Target.ActorId])
            .Where(entry => entry.Actor.Kind == SceneActorKind.Player).Distinct().ToArray();
        // Buffered authorities validate only: they cannot persist or change HP
        // before the whole effect proposal commits. Several such owners can
        // therefore share one atomic scene batch. Independent durable callbacks
        // still cannot stand in for a multi-character database transaction.
        if (players.Length > 1 && players.Any(player => player.CombatAuthority?.MemoryOwnedHealth != true))
            throw new InvalidDataException("periodic-health-multiple-durable-owners-require-batch-storage");
        foreach (var player in players.Where(player => player.CombatAuthority!.MemoryOwnedHealth))
            _ = PlayerRuntimeHealth.FromActor(player.Actor);
        var frozen = Array.AsReadOnly(values.ToArray());
        periodicHealthPreparations.Remove(proposal);
        periodicHealthPreparations.Add(proposal, new(frozen, proposal.Result.WorldActions.Count));
        return frozen;
    }

    private IReadOnlyDictionary<uint, CharacterInitialProfile> PreparePeriodicHealthCommit(
        IReadOnlyList<PreparedPeriodicHealth> values, IReadOnlyList<(uint ActorId, uint Hp, uint? Killer)> leading)
    {
        // Run inside every staged Buff factory, but before the enclosing
        // proposal publishes even its leading damage. A later owner's failed
        // validation must not leave those earlier damage/death cuts committed.
        // Multiple owners are memory-only; the single durable authority keeps
        // its existing receipt-before-scene-publication contract.
        var playerGroups = values.Where(v => actors[v.Action.Target.ActorId].Actor.Kind == SceneActorKind.Player)
            .GroupBy(v => v.Action.Target).ToArray();
        var committedProfiles = new Dictionary<uint, CharacterInitialProfile>();
        foreach (var playerValues in playerGroups)
        {
            var player = actors[playerValues.Key.ActorId];
            var before = player.Actor;
            var targetFrame = playerValues.Last().TargetAttributes;
            var maximum = targetFrame?.Core?.MaxHp ?? before.MaxHp;
            if (maximum != before.MaxHp)
                before = before with { MaxHp = maximum, CurrentHp = Math.Min(before.CurrentHp, maximum), Attributes = targetFrame };
            uint hp = before.CurrentHp;
            foreach (var cut in leading.Where(cut => cut.ActorId == before.ActorId)) hp = cut.Hp;
            foreach (var value in playerValues) hp = PeriodicHp(hp, before.MaxHp, value.Change, before.GmGodMode);
            healthTransactionInProgress = true;
            ScenePersistedHealth<bool> persisted;
            try { persisted = player.CombatAuthority!.PersistForActor(player.CharacterId!.Value, before, hp); }
            finally { healthTransactionInProgress = false; }
            if (persisted.CurrentHp != hp || persisted.MaxHp != before.MaxHp)
                throw new InvalidDataException("periodic-health-persistence-mismatch");
            if (persisted.CommittedProfile is { } profile) committedProfiles.Add(player.Actor.ActorId, profile);
        }
        return committedProfiles;
    }

    private void CommitPeriodicHealth(IReadOnlyList<PreparedPeriodicHealth> values,
        IReadOnlyDictionary<uint, CharacterInitialProfile> committedProfiles)
    {
        var generatedBiologyCasts = new Dictionary<CandidateGeneratedBiologySpellCast, uint>();
        // All owner callbacks were validated before the leading cuts. Publish
        // the captured periodic actions in their original order without any
        // new persistence callback interleaved with damage, healing or death.
        foreach (var value in values)
        {
            var target = actors[value.Action.Target.ActorId];
            // The graph's attribute factories publish after their owner callback.
            // Install the already validated final frame inside that callback,
            // so the common CommitHealth applies the new limit before recovery.
            if (target.Actor.Kind == SceneActorKind.Player && value.TargetAttributes is { } targetFrame)
                target.Actor = target.Actor with { Attributes = targetFrame };
            var hp = PeriodicHp(target.Actor.CurrentHp, value.TargetMaximum ?? target.Actor.MaxHp, value.Change, target.Actor.GmGodMode);
            var actualSource = value.Action.Command is CandidateEffectTransferredHealthChange transfer
                ? transfer.Incoming.Attacker : value.Action.Caster;
            var retiredSource = value.Action.Command is CandidateEffectTransferredHealthChange transferred
                ? transferred.Incoming.RetiredOwnedSource
                : (value.Action.Command as CandidateEffectPeriodicHealthAction)?.RetiredOwnedSource;
            var killer = IncomingDamageKiller(new(actualSource) { RetiredOwnedSource = retiredSource });
            var change = CommitHealth(target, hp, target.Actor.MaxHp, killer,
                triggerEquipment: value.Action.Command is CandidateEffectDamageOnceCommand { HitTrigger: true }
                    or CandidateEffectResolvedHealthChange { CommittedAttack: not null } or CandidateEffectTransferredHealthChange,
                healthResolution: value.Resolution);
            if (value.Action.Command is CandidateEffectPeriodicHealthAction
                { SiphonBudget: { } siphonBudget, SiphonHit: { } siphonHit } siphon)
                Console.WriteLine($"[{DateTimeOffset.Now:O}] siphon recovery committed: effect={siphon.EffectId}, "
                    + $"slot={siphon.SourceSlot}, source=0x{siphonHit.Caster.ActorId:X8}/{siphonHit.Caster.Incarnation:N}, "
                    + $"victim=0x{siphonHit.Target.ActorId:X8}/{siphonHit.Target.Incarnation:N}, "
                    + $"skill={siphonHit.SpellSource?.SkillId.ToString() ?? "unknown"}, "
                    + $"cast={siphonHit.CastId?.ToString() ?? "unknown"}, slice={siphonHit.SliceIndex?.ToString() ?? "unknown"}, "
                    + $"actualDamage={siphonHit.ActualDamage}, budget={siphonBudget}, victimAfter={siphonHit.HpAfter}, "
                    + $"sourceBefore={change.BeforeHp}, sourceAfter={change.AfterHp}, actualHealing={change.ActualHealing}");
            // A current received-damage state transition (e.g. sleep -> wake)
            // also observes real periodic HP loss. Do not turn that into an
            // outgoing attack, equipment proc or a second damage application.
            if (change.ActualDamage > 0 && value.Action.Command is CandidateEffectPeriodicHealthAction { EffectKind: 2 }
                && combatEffectOwners.TryGetValue(value.Action.Target, out var receivingRuntime)
                && receivingRuntime.HasIncomingSourceTransition(value.Action.Target, elapsed))
                attackMacroHits.Enqueue((new(actualSource, value.Action.Target, checked((int)change.ActualDamage),
                    CandidateOrdinaryMeleeOutcome.Hit, change.AfterHp) { ActualDamage = checked((int)change.ActualDamage),
                        CanReceiveDamage = true }, true, true));
            QueueSelfHealingEffects(value.Action.Caster, value.Action.Target, change);
            if (change.ActualDamage > 0 && value.Action.Command is CandidateEffectResolvedHealthChange { CommittedAttack: { } attack })
                QueueAttackMacros(value.Action.Caster, value.Action.Target, attack.ResolvedDamage, attack.Outcome, change, attack);
            if (change.ActualDamage > 0 && target.Actor.IsAlive && target.Ai is not null)
            {
                var threatSource = retiredSource is null ? actualSource
                    : new CombatEffectEntity(retiredSource.Owner.ActorId, retiredSource.Owner.Token);
                var identity = new SceneOrdinaryAiTargetIdentity(threatSource.ActorId, threatSource.Incarnation);
                AddCombatThreat(target, identity, change.ActualDamage);
            }
            if (value.Action.Command is CandidateEffectResolvedHealthChange
                { CommittedAttack: { GeneratedBiologySpell: { } generatedCast } generatedAttack })
            {
                if (!generatedBiologyCasts.TryGetValue(generatedCast, out var generatedCastId))
                    generatedBiologyCasts.Add(generatedCast, generatedCastId = checked(++nextMonsterCastId));
                RecordGeneratedBiologySpellCut(generatedCast, generatedAttack, change, generatedCastId);
                continue; // Normal monster S8941 plus common own-HP publication; no owner-only S45144 lane.
            }
            if (change.ActualDamage != 0 || change.ActualHealing != 0
                || value.Action.Command is CandidateEffectResolvedHealthChange { CommittedAttack.Outcome: CandidateOrdinaryMeleeOutcome.Miss })
            {
                playerEffectDamageEvents.Enqueue(new(++playerEffectDamageSequence, elapsed,
                    new(actualSource.ActorId, actualSource.Incarnation), target.Actor.ActorId,
                    value.Action.Target.Incarnation, change, value.Presentation)
                { SummonOwner = retiredSource?.Owner
                    ?? (TryControlOwner(actualSource, out var sourceEntry) ? sourceEntry!.Summon?.Owner : null),
                    RetiredOwnedSource = retiredSource });
                while (playerEffectDamageEvents.Count > CombatJournalLimit) playerEffectDamageEvents.Dequeue();
            }
        }
        // Defer factory/profile publication until the outer Buff batch unwinds.
        foreach (var (actorId, profile) in committedProfiles) pendingPeriodicProfiles[actorId] = profile;
    }

    private readonly Dictionary<uint, CharacterInitialProfile> pendingPeriodicProfiles = new();

    private bool FriendlyPlayerHealthAction(CandidateEffectWorldAction action, Entry source, Entry target)
    {
        if (action.Command is not CandidateEffectPeriodicHealthAction command || command.EffectKind != 1
            || command.FixedDamageAmount is not null || command.CasterRecoveryRate is not null
            || command.MinimumRate < 0 || command.MaximumRate < 0
            || command.MinimumAttackRate < 0 || command.MaximumAttackRate < 0) return false;
        if (FriendlyPlayers(source, target)) return true;
        // An admitted timed HOT retains its exact caster after a party change.
        // It never follows a reconnect or converts this branch to PVP damage.
        return combatEffectOwners.TryGetValue(action.Target, out var runtime)
            && runtime.Snapshot(action.Target).Any(instance => instance.Definition.EffectId == command.EffectId
                && instance.Caster == action.Caster && instance.Definition.Kind == 1);
    }
    private static uint PeriodicHp(uint hp, uint maximum, int delta, bool godMode)
        => hp == 0 ? 0 : checked((uint)Math.Clamp((long)hp + (godMode && delta < 0 ? 0 : delta), 0, maximum));
}
