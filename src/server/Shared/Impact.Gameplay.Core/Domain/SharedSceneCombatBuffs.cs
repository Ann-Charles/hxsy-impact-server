using System.Collections.Frozen;
using Impact.Server.Protocol;

namespace Impact.Server.Domain;

public sealed record SceneCombatBuffSnapshot(IReadOnlyList<CurrentEffectBuffNotification> Active,
    IReadOnlySet<CombatEffectEntity> Owners);

public sealed partial class SharedSceneInstance
{
    private readonly Dictionary<(CombatEffectEntity Owner, Guid Instance), CurrentEffectBuffBinding> combatBuffBindings = new();

    // Validate against a detached copy before HP/effects commit. An existing
    // removal must use its last wire source discriminator. A newly qualified
    // refresh may change it; transport removes the old source before adding it.
    // Removals can use captured metadata; refreshes need explicit input.
    private IReadOnlyList<CurrentEffectBuffNotification> PrepareCombatBuffPublication(CandidateEffectBatchProposal proposal,
        IReadOnlyList<CurrentEffectBuffNotification>? supplied = null)
    {
        try { _ = PreparePeriodicHealth(proposal, mayCommitHealth: false); }
        catch { proposal.AbortPreparation(); throw; }
        if (supplied is not null && supplied.Count < proposal.Result.Transitions.Count
            && proposal.ShieldTransitionsStart is { } baseline && supplied.Count >= baseline)
        {
            var suffix = proposal.Result with { Transitions = proposal.Result.Transitions.Skip(supplied.Count).ToArray() };
            var metadata = CurrentOrdinaryEffectBuffBindings.Resolve(suffix,
                transition => spellBuffSourceKeys.GetValueOrDefault((transition.Change.After ?? transition.Change.Before).Caster),
                "Current shield rollback; common source discriminator and resource metadata");
            supplied = supplied.Concat(CombatEffectBuffNotifications.Prepare(suffix, elapsed, metadata)).ToArray();
        }
        if (supplied is null && ordinarySpellMetadataRuntimes.Contains(proposal.Runtime))
        {
            var native = CurrentOrdinaryEffectBuffBindings.Resolve(proposal.Result,
                transition => spellBuffSourceKeys.GetValueOrDefault((transition.Change.After ?? transition.Change.Before).Caster),
                "Current ordinary runtime tick; common exact-incarnation source discriminator");
            supplied = CombatEffectBuffNotifications.Prepare(proposal.Result, elapsed, native);
        }
        if (supplied is not null && supplied.Count != proposal.Result.Transitions.Count)
            throw new InvalidDataException("Every supplied buff transition requires a notification.");
        var bindings = combatBuffBindings.ToDictionary();
        var result = new List<CurrentEffectBuffNotification>();
        for (var i = 0; i < proposal.Result.Transitions.Count; i++)
        {
            var transition = proposal.Result.Transitions[i];
            var key = (transition.Owner, transition.Change.Before.InstanceId);
            bindings.TryGetValue(key, out var previous);
            var frame = supplied?[i];
            if (frame is not null && (frame.Owner != transition.Owner || frame.Instance.InstanceId != key.Item2
                || frame.Removal && previous is not null && frame.Binding.SourceKey != previous.SourceKey))
                throw new InvalidDataException("A buff transition changed its owner or removed the wrong wire source discriminator.");
            if (frame is null && previous is not null)
            {
                if (transition.Change.Kind is not (CandidateEffectChangeKind.Removed or CandidateEffectChangeKind.Expired))
                    throw new InvalidDataException("A tracked buff refresh requires newly qualified native metadata.");
                var binding = previous with { Presentation = previous.Presentation with { StackCount = transition.Change.Before.Stack } };
                frame = CombatEffectBuffNotifications.Prepare(new(true, [], [transition]), elapsed, [binding]).Single();
            }
            if (frame is null) continue; // Existing unqualified graphs acquire no guessed presentation.
            if (frame.Removal) bindings.Remove(key);
            else bindings[key] = frame.Binding;
            result.Add(frame);
        }
        return Array.AsReadOnly(result.ToArray());
    }

    private void ApplyCommittedCombatBuffs(IReadOnlyList<CurrentEffectBuffNotification> notifications)
    {
        foreach (var frame in notifications)
        {
            var key = (frame.Owner, frame.Instance.InstanceId);
            if (frame.Removal) combatBuffBindings.Remove(key);
            else combatBuffBindings[key] = frame.Binding;
        }
        foreach (var key in combatBuffBindings.Keys.Where(key => !TryControlOwner(key.Owner, out _)).ToArray())
            combatBuffBindings.Remove(key);
    }

    // Capture the exact runtime instance, including deadline changes caused by
    // delayed periodic dispatch, with its previously qualified wire binding.
    // The transport receives state from this same scene snapshot, never a
    // second world read that might advance time or replace an actor identity.
    private SceneCombatBuffSnapshot CurrentCombatBuffSnapshot() => new(CurrentCombatBuffFrames(),
        actors.Values.Select(entry => new CombatEffectEntity(entry.Actor.ActorId, entry.Token ?? entry.Incarnation)).ToFrozenSet());

    // Reservation capture needs only its real participants. Full observer
    // snapshots use the same reader and preserve reserved before-images.
    private IReadOnlyList<CurrentEffectBuffNotification> CurrentCombatBuffFrames(
        IReadOnlySet<CombatEffectEntity>? selectedOwners = null)
    {
        var frames = new List<CurrentEffectBuffNotification>();
        foreach (var (key, binding) in combatBuffBindings)
        {
            if (selectedOwners is not null && !selectedOwners.Contains(key.Owner) || mapBeforeBuffs.ContainsKey(key.Owner)) continue;
            if (!TryControlOwner(key.Owner, out _) || !combatEffectOwners.TryGetValue(key.Owner, out var runtime)) continue;
            if (!runtime.TryReadEffectInstance(key.Owner, key.Instance, out var instance)
                || instance.ExpiresAt is { } deadline && deadline <= elapsed) continue;
            frames.Add(new(key.Owner, instance, false, binding, elapsed));
        }
        foreach (var (owner, before) in mapBeforeBuffs)
            if (selectedOwners is null || selectedOwners.Contains(owner)) frames.AddRange(before);
        return Array.AsReadOnly(frames.OrderBy(frame => frame.Owner.ActorId).ThenBy(frame => frame.Instance.Definition.EffectId)
            .ThenBy(frame => frame.Binding.SourceKey).ThenBy(frame => frame.Instance.InstanceId).ToArray());
    }
}
