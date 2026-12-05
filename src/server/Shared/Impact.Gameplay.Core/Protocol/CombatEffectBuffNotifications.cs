using Impact.Server.Domain;

namespace Impact.Server.Protocol;

// Auxiliary words and source keys stay explicit. No potion/Fury defaults.
public sealed record CurrentEffectBuffBinding(Guid InstanceId, CombatEffectEntity Owner,
    CurrentBuffPresentation Presentation, uint SourceKey, string Provenance);

public sealed class CurrentEffectBuffNotification
{
    internal CurrentEffectBuffNotification(CombatEffectEntity owner, CandidateCombatEffectInstance instance,
        bool removal, CurrentEffectBuffBinding binding, TimeSpan preparedAt)
    { Owner = owner; Instance = instance; Removal = removal; Binding = binding; PreparedAt = preparedAt; }

    public CombatEffectEntity Owner { get; }
    public CandidateCombatEffectInstance Instance { get; }
    public bool Removal { get; }
    public CurrentEffectBuffBinding Binding { get; }
    public TimeSpan PreparedAt { get; }
    public uint WireEffectId => Instance.Definition.IsEventProjection
        ? BuffPackets.EventEffectId(Instance.Definition.EffectId) : Instance.Definition.EffectId;

    public IReadOnlyList<byte[]> RenderWithPresentationRefresh(TimeSpan now, byte revision)
    {
        if (now < PreparedAt) throw new ArgumentOutOfRangeException(nameof(now));
        if (Removal || Instance.ExpiresAt is { } expires && expires <= now)
            return BuffPackets.RemoveWithPresentationRefresh(Owner.ActorId, WireEffectId,
                Binding.SourceKey, revision);
        return [Render(now, revision)];
    }

    public byte[] Render(TimeSpan now, byte revision)
    {
        if (now < PreparedAt) throw new ArgumentOutOfRangeException(nameof(now));
        var id = WireEffectId;
        if (Removal || Instance.ExpiresAt is { } expires && expires <= now)
            return BuffPackets.Remove(Owner.ActorId, id, Binding.SourceKey, revision);
        if (Instance.ExpiresAt is not { } deadline)
            return BuffPackets.AddPermanent(Owner.ActorId, id, Binding.SourceKey, Binding.Presentation, revision);
        var ticks = (deadline - now).Ticks;
        var milliseconds = ticks / TimeSpan.TicksPerMillisecond
            + (ticks % TimeSpan.TicksPerMillisecond == 0 ? 0 : 1);
        return BuffPackets.AddFinite(Owner.ActorId, id, milliseconds, Binding.SourceKey, Binding.Presentation, revision);
    }
}

public static class CombatEffectBuffNotifications
{
    // Build the entire batch before HP/effects commit. Returned frames capture
    // instance, owner, source key and metadata; later rendering only ages TTL.
    public static IReadOnlyList<CurrentEffectBuffNotification> Prepare(CandidateEffectBatchResult result,
        TimeSpan at, IReadOnlyList<CurrentEffectBuffBinding> bindings)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(bindings);
        if (!result.Accepted || bindings.Count != result.Transitions.Count)
            throw new ArgumentException("An accepted graph and one explicit binding per transition are required.");
        var frames = new List<CurrentEffectBuffNotification>();
        for (var i = 0; i < result.Transitions.Count; i++)
        {
            var transition = result.Transitions[i];
            var change = transition.Change;
            var removal = change.Kind is CandidateEffectChangeKind.Removed or CandidateEffectChangeKind.Expired;
            if (!Enum.IsDefined(change.Kind) || change.Kind != CandidateEffectChangeKind.Refreshed && change.After is not null
                || change.Kind == CandidateEffectChangeKind.Refreshed && change.After is null)
                throw new ArgumentException("The effect transition shape differs from the native notification phase.");
            var instance = change.Kind == CandidateEffectChangeKind.Refreshed ? change.After! : change.Before;
            var binding = bindings[i];
            if (transition.Owner.ActorId == 0 || transition.Owner.Incarnation == Guid.Empty
                || binding is null || binding.InstanceId != instance.InstanceId || binding.Owner != transition.Owner
                || binding.Presentation is null || binding.Presentation.Group != 0
                || binding.Presentation.StackCount != instance.Stack || string.IsNullOrWhiteSpace(binding.Provenance)
                || change.Before.InstanceId != instance.InstanceId
                || change.Before.Definition.EffectId != instance.Definition.EffectId)
                throw new ArgumentException("Current ordinary buff metadata must match the exact committed owner and instance.");
            if (!removal && instance.ExpiresAt is { } deadline && deadline < at)
                throw new ArgumentException("A past-due finite addition needs its separately mapped native duration branch. "
                    + $"effect={instance.Definition.EffectId}; event={instance.Definition.IsEventProjection}; "
                    + $"instance={instance.InstanceId:N}; applied={instance.AppliedAt}; deadline={deadline}; "
                    + $"prepared={at}; transition={change.Kind}");
            // Zero-duration roots still execute their Start/Once commands, but
            // own no visible lifetime. Clear the native source instead of
            // constructing an invalid zero-TTL addition or rejecting the hit.
            if (!removal && instance.ExpiresAt == at) removal = true;
            var frame = new CurrentEffectBuffNotification(transition.Owner, instance, removal, binding, at);
            _ = frame.Render(at, 0); // Validate every codec input before publishing any frame.
            frames.Add(frame);
        }
        return Array.AsReadOnly(frames.ToArray());
    }
}
