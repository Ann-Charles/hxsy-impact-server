namespace Impact.Server.Domain;

public sealed partial class CandidateCombatEffectRuntime
{
    private int ResolveEffectDuration(Owner source, CombatEffectEntity caster,
        CurrentCombatEffectDefinition definition, int duration, bool restoring)
    {
        // Permanent/direct sentinels and restored absolute lifetimes retain
        // their original meaning; an extension is captured once on admission.
        if (restoring || duration < 0 || definition.ConflictGroup == 0) return duration;
        var candidates = AttackDefinitions(source).Where(entry => entry.Definition.OrdinaryMacros.Any(m => m.Kind == 2100)).ToArray();
        if (candidates.Length == 0) return duration;
        long addition;
        if (publishingScene is SharedSceneInstance scene)
        {
            var frame = scene.PreviewCombatAttributes(caster, AttributeSources(source));
            if (frame is not { CanCalculateCombat: true }) throw new Gap("effect-duration-source-frame-unavailable");
            var value = frame.Totals.SingleOrDefault(total => total.Definition.Id
                == PlayerPassiveAttributeChannels.EffectDurationId(definition.ConflictGroup))?.Value ?? 0;
            if (!double.IsFinite(value) || value != Math.Truncate(value) || value < int.MinValue || value > int.MaxValue)
                throw new Gap("effect-duration-addition-domain-unqualified");
            addition = (long)value;
        }
        else
        {
            // Standalone runtime inspection has only its active lifecycle.
            // A passive marker requires the real scene's ranked source frame.
            if (candidates.Any(entry => entry.Instance is null)) throw new Gap("effect-duration-passive-frame-owner-unavailable");
            addition = 0;
            foreach (var (effect, instance) in candidates)
                foreach (var macro in effect.OrdinaryMacros.Where(m => m.Kind == 2100))
                {
                    var p = AttackParameters(macro);
                    for (var pair = 0; pair < 6; pair += 2)
                        if (p[pair] == definition.ConflictGroup)
                            addition = checked(addition + (long)p[pair + 1] * instance!.Stack);
                }
        }
        // -1/-2 are lifecycle sentinels, so finite reductions stop at zero.
        return checked((int)Math.Clamp((long)duration + addition, 0, int.MaxValue));
    }
}
