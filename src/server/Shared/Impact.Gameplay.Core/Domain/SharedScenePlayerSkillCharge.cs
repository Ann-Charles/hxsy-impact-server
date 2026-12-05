namespace Impact.Server.Domain;

public sealed partial class SharedSceneInstance
{
    private readonly Dictionary<ScenePlayerLease, (ScenePlayerSkillChargeSource Charge, TimeSpan Next)> pendingChargeCleanups = new();
    private bool advancingChargeCleanups;
    // Current descriptions distinguish half/full bonuses; key2 then key3 are
    // an explicit cumulative local mapping. Exact instance scopes own cleanup.
    private bool AdvancePlayerSkillCharge(ScenePlayerLease source, PendingPlayerTargetSkill pending)
    {
        var charge = pending.Plan.Profile.Charge!;
        var full = TimeSpan.FromMilliseconds(pending.Plan.Profile.Preparation!.Tenths * 100L);
        var age = elapsed - pending.Plan.StartedAt;
        int desired = age >= full ? 2 : age >= full / 2 ? 1 : 0;
        while (pending.ChargeStage < desired)
        {
            var effects = pending.ChargeStage == 0 ? charge.HalfEffects : charge.FullEffects;
            var self = new CombatEffectEntity(source.ActorId, source.Token);
            if (effects.Count != 0)
            {
                var proposal = charge.Runtime.PrepareTransientSelfEffectStage(self, charge.ScopeId,
                    effects, charge.Level, pending.Plan.Profile.Definition, elapsed);
                if (!TryCommitCombatEffectStateCore(proposal, null, null, false, advanceActors: false)) return false;
            }
            pending.ChargeStage++;
            pending.Plan = pending.Plan with { ChargeStage = pending.ChargeStage };
        }
        return true;
    }

    private void ClearPlayerSkillCharge(ScenePlayerLease source, PendingPlayerTargetSkill pending)
    {
        if (pending.Plan.Profile.Charge is not { } charge || pending.ChargeStage == 0) return;
        if (charge.HalfEffects.Count == 0 && charge.FullEffects.Count == 0) { pending.ChargeStage = 0; return; }
        var proposal = charge.Runtime.PrepareTransientEffectScopeRemoval(new(source.ActorId, source.Token), charge.ScopeId, elapsed);
        if (!TryCommitCombatEffectStateCore(proposal, null, null, false, advanceActors: false))
        {
            RecordPlayerSkillFault(pending.Plan, "skill-charge-cleanup-rejected");
            pendingChargeCleanups[source] = (charge, elapsed + TimeSpan.FromMilliseconds(250));
        }
        pending.ChargeStage = 0;
    }

    private void AdvancePlayerSkillChargeCleanups()
    {
        if (advancingChargeCleanups) return;
        advancingChargeCleanups = true;
        try
        {
            foreach (var (source, pending) in pendingChargeCleanups.ToArray())
            {
                if (!TryPlayer(source, out _)) { pendingChargeCleanups.Remove(source); continue; }
                if (elapsed < pending.Next || PlayerEffectsReserved(source)) continue;
                var proposal = pending.Charge.Runtime.PrepareTransientEffectScopeRemoval(new(source.ActorId, source.Token), pending.Charge.ScopeId, elapsed);
                if (TryCommitCombatEffectStateCore(proposal, null, null, false, advanceActors: false)) pendingChargeCleanups.Remove(source);
                else pendingChargeCleanups[source] = pending with { Next = elapsed + TimeSpan.FromMilliseconds(250) };
            }
        }
        finally { advancingChargeCleanups = false; }
    }

    public bool TryReleasePlayerSkillCharge(ScenePlayerLease source)
    {
        lock (gate)
        {
            RequireNoHealthTransaction(); UpdateActors(); PrunePlayerTargetSkills();
            if (!TryPlayer(source, out var player) || !player.Actor.IsAlive
                || !playerTargetSkills.TryGetValue(source, out var pending) || pending.ActionStarted
                || pending.Plan.Profile.Charge is null || pending.Plan.Profile.Preparation is not { } preparation) return false;
            if (!AdvancePlayerSkillCharge(source, pending)) { CancelPlayerTargetSkill(source); return false; }
            var delay = TimeSpan.FromMilliseconds(preparation.Tenths * 100L);
            if (!TryResolvePlayerSkillChargeReleaseProfile(source, pending.Plan.Profile, out var releaseProfile))
            { CancelPlayerTargetSkill(source, "held-skill-release-area-unqualified"); return false; }
            var profile = releaseProfile with
            {
                HitOffsets = pending.Plan.Profile.HitOffsets.Select(t => t - delay).ToArray(), Preparation = null
            };
            pending.Plan = pending.Plan with { Profile = profile, StartedAt = elapsed, SourcePosition = player.Actor.Position };
            pending.Due = elapsed + profile.HitOffsets[0];
            pending.ActionStarted = true;
            playerSkillCooldowns[(source, profile.CooldownOwnerSkillId ?? profile.Definition.SkillId)]
                = elapsed + TimeSpan.FromMilliseconds(profile.CooldownTenths * 100L);
            playerSkillGates[source] = elapsed + TimeSpan.FromMilliseconds(profile.CastGateTenths * 100L);
            PinPlayerSkillChain(pending, actors[pending.Plan.TargetActorId]);
            RecordPlayerSkillEvent(pending.Plan, SceneOrdinaryCombatEventKind.Started, -1, 0, null);
            pending.StartPublished = true;
            Console.WriteLine($"[{DateTimeOffset.Now:O}] skill charge released: actor={source.ActorId}, "
                + $"skill={profile.Definition.SkillId}, cast={pending.Plan.CastId}, stage={pending.ChargeStage}");
            return true;
        }
    }

    private bool TryResolvePlayerSkillChargeReleaseProfile(ScenePlayerLease source,
        ScenePlayerTargetSkillProfile profile, out ScenePlayerTargetSkillProfile result)
    {
        result = profile;
        if (profile is not { Charge: { } charge, Area: { } area }) return true;
        if (ReadPlayerAttributes(source, advanceActors: false) is not { } attributes) return false;
        var current = attributes.Modifiers.SpellModifier(12, profile.Definition.SpellGroup);
        var radius = Math.Max(0, area.Radius + current - charge.AreaModifierAtAdmission);
        if (!float.IsFinite(radius) || radius <= 0) return false;
        result = profile with { Area = area with { Radius = radius } }; return true;
    }

    private bool TryCommitPlayerSkillChargeReleaseSelfEffects(ScenePlayerLease source, PendingPlayerTargetSkill pending)
    {
        if (pending.Plan.Profile.Charge is not { } charge) return true;
        var effects = pending.ChargeStage == 2 ? charge.FullSelfReleaseEffects : charge.OrdinarySelfReleaseEffects;
        if (effects.Count == 0) return true;
        if (charge.PrepareReleaseSelfEffects is null) return false;
        try
        {
            var proposal = charge.PrepareReleaseSelfEffects(pending.ChargeStage, elapsed);
            return TryCommitCombatEffectStateCore(proposal, null, null, false, advanceActors: false);
        }
        catch (Exception error) when (error is InvalidDataException or ArgumentException or InvalidOperationException)
        {
            RecordPlayerSkillFault(pending.Plan, "held-skill-self-release-preparation: " + error.Message);
            return false;
        }
    }
}
