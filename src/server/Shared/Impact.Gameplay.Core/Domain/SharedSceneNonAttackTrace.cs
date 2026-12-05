namespace Impact.Server.Domain;

public sealed partial class SharedSceneInstance
{
    // Diagnostic output only: caller labels committed solely after the same
    // existing common proposal committed. No new draw, operation or mutation.
    private void TraceNonAttack(NonAttackEffect captured, string status, CandidateEffectBatchProposal? proposal = null,
        Guid? proposalTrace = null, int? roll = null)
    {
        object Instance(CandidateCombatEffectInstance instance) => new { instance.InstanceId,
            Effect = instance.Definition.EffectId, instance.Caster, instance.Level, instance.Stack,
            instance.AppliedAt, instance.ExpiresAt, SourceKey = spellBuffSourceKeys.GetValueOrDefault(instance.Caster) };
        var payload = new { Schema = 1, captured.TraceId, Status = status, At = elapsed,
            captured.Owner, captured.Caster, captured.Kill, Trigger = captured.Event.Trigger,
            Effect = captured.Event.EffectId, Probability = captured.Event.Probability,
            Roll = roll, RollObserved = roll is not null, captured.InstanceId,
            CapturedSource = captured.SourceInstance is { } source ? Instance(source) : null,
            ProposalTraceId = proposalTrace, ProposalAttributeRevision = proposal?.AttributeRevision,
            ProposalAccepted = proposal?.Result.Accepted, ProposalReason = proposal?.Result.Reason,
            // Queued/captured/prepared output is never described as committed.
            MutationsCommitted = status == "committed",
            Mutations = proposal?.Result.Transitions.Select(transition => new { transition.Owner,
                Kind = transition.Change.Kind.ToString(), Before = Instance(transition.Change.Before),
                After = transition.Change.After is { } after ? Instance(after) : null }).ToArray(),
            Outcomes = proposal?.Result.Outcomes.Select(outcome => new { outcome.Application.EffectId,
                outcome.Application.Caster, outcome.Application.Target, outcome.Application.Level,
                outcome.Application.DurationTenths, outcome.Accepted, outcome.Suppressed, outcome.Reason }).ToArray(),
            ExecutedSpells = proposal?.Result.ExecutedSpells,
            // An End-only event is not missing its child at admission. Keep
            // the actual projected instance/deadline and command visible in
            // the same committed proposal, without executing or drawing here.
            DeferredEndPhases = proposal?.Result.Transitions
                .Where(transition => transition.Change.Kind is CandidateEffectChangeKind.Added or CandidateEffectChangeKind.Refreshed)
                .Select(transition => (transition.Owner, Instance: transition.Change.After ?? transition.Change.Before))
                .Where(item => item.Instance.Definition.IsEventProjection
                    && item.Instance.Definition.RuntimeProgram is { End.Count: > 0 })
                .Select(item => new { item.Owner, Instance = Instance(item.Instance),
                    NativeViewRequired = CombatBuffPresentationPolicy.RequiresNativeView(item.Instance),
                    EndCommands = item.Instance.Definition.RuntimeProgram!.End.Select(command => new
                    {
                        command.SourceSlot, Command = command.GetType().Name,
                        Child = command is CandidateEffectTargetChildCommand child ? (uint?)child.ChildId : null,
                        DurationTenths = command is CandidateEffectTargetChildCommand timed ? (int?)timed.DurationTenths : null
                    }).ToArray() }).ToArray(),
            DeferredChildDiagnostics = proposal?.Result.DeferredChildDiagnostics };
        Console.WriteLine($"[{DateTimeOffset.Now:O}] nonattack event trace: " + System.Text.Json.JsonSerializer.Serialize(payload));
    }

    private void TraceDeferredEventEndsCommitted(CandidateEffectBatchProposal proposal)
    {
        // Called only after the existing clock proposal and its common
        // controls/Buff state committed. This observes, never executes End,
        // draws RNG, repairs an owner, or changes the clock proposal.
        var ended = proposal.Result.Transitions.Where(transition => transition.Change.Kind == CandidateEffectChangeKind.Expired
            && transition.Change.Before.Definition.IsEventProjection
            && transition.Change.Before.Definition.RuntimeProgram is { End.Count: > 0 }).ToArray();
        if (ended.Length == 0) return;
        object Instance(CandidateCombatEffectInstance instance) => new { instance.InstanceId,
            Effect = instance.Definition.EffectId, instance.Caster, instance.Level, instance.Stack,
            instance.AppliedAt, instance.ExpiresAt, SourceKey = spellBuffSourceKeys.GetValueOrDefault(instance.Caster) };
        var commitTrace = Guid.NewGuid();
        foreach (var end in ended)
        {
            var payload = new { Schema = 1, Status = "end-committed", At = elapsed,
                ProposalTraceId = commitTrace, ProposalAttributeRevision = proposal.AttributeRevision,
                ProposalAccepted = proposal.Result.Accepted, MutationsCommitted = true,
                end.Owner, Projection = Instance(end.Change.Before), ExpiredEventEndCount = ended.Length,
                Mutations = proposal.Result.Transitions.Select(transition => new { transition.Owner,
                    Kind = transition.Change.Kind.ToString(), Before = Instance(transition.Change.Before),
                    After = transition.Change.After is { } after ? Instance(after) : null }).ToArray(),
                ExecutedSpells = proposal.Result.ExecutedSpells,
                DeferredChildDiagnostics = proposal.Result.DeferredChildDiagnostics };
            Console.WriteLine($"[{DateTimeOffset.Now:O}] deferred event end trace: " + System.Text.Json.JsonSerializer.Serialize(payload));
        }
    }
}
