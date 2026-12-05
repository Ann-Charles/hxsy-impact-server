using Impact.Server.Domain;

namespace Impact.Server.Protocol;

// Current .58 BuffWnd hover 1407499B0 packs stack*1000 + Field58;
// type5 -> 1407C5710 -> 1407B7490 queries SpellFormula with Field58.
// 14055CDF0 uses positive Field60 as period tenths, otherwise the template.
// Instance level/period remain the qualified candidate effect inputs. Source
// discrimination is supplied independently, never inferred from the caster.
public static class CurrentOrdinaryEffectBuffBindings
{
    public static IReadOnlyList<CurrentEffectBuffBinding> Resolve(CandidateEffectBatchResult result,
        Func<CandidateEffectRuntimeTransition, uint?> qualifySourceKey, string provenance)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(qualifySourceKey);
        if (!result.Accepted)
            throw new InvalidDataException("ordinary-buff-batch-rejected: " + (result.Reason ?? "missing-runtime-reason"));
        if (string.IsNullOrWhiteSpace(provenance))
            throw new InvalidDataException("ordinary-buff-owner-qualification-unavailable");
        var bindings = new List<CurrentEffectBuffBinding>();
        foreach (var transition in result.Transitions)
        {
            var instance = transition.Change.After ?? transition.Change.Before;
            // Preserve native child level0. Levels >=1000 would spill into
            // the hover's separately encoded stack count, not remain a level.
            var period = instance.Definition.CandidatePeriodTenths;
            if (instance.Level >= 1000 || instance.Stack == 0 || instance.Stack > short.MaxValue
                || period != -1 && period <= 0)
                throw new InvalidDataException("ordinary-buff-instance-metadata-domain-unavailable");
            if (qualifySourceKey(transition) is not { } sourceKey || sourceKey == 0)
                throw new InvalidDataException("ordinary-buff-source-key-unavailable");
            bindings.Add(new(instance.InstanceId, transition.Owner,
                new(instance.Stack, 0, instance.Level, unchecked((ushort)period), 0), sourceKey,
                provenance + "; Impact .58 ordinary hover formula-level/period mapping; "
                    + instance.Definition.SourceSha256));
        }
        return Array.AsReadOnly(bindings.ToArray());
    }
}
