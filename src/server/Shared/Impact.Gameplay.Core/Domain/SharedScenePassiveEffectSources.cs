namespace Impact.Server.Domain;

public sealed partial class SharedSceneInstance
{
    private void AdvancePassiveEffectSources(ScenePlayerLease? retiringOwner)
    {
        const string prefix = "passive.root-effect.";
        foreach (var (owner, runtime) in equipmentEffectRuntimes.ToArray())
        {
            if (retiringOwner is { } retiring && (retiring.ActorId != owner.ActorId || retiring.Token != owner.Incarnation)) continue;
            if (!TryControlOwner(owner, out var player) || !player!.Actor.IsAlive
                || MapActorRetiring(player) || ActorClockReserved(player)) continue;
            if (player.Actor.Attributes is { CanCalculateCombat: true } attributes)
            {
                runtime.UpdatePassiveMarkers(owner, attributes);
                var removal = runtime.PrepareTemporarySwapMarkerRefresh(owner, elapsed);
                if (removal is not null && (!removal.Result.Accepted
                    || !TryCommitCombatEffectStateCore(removal, null, null, false, advanceActors: false)))
                    throw new InvalidDataException("committed-temporary-swap-marker-retirement-failed: " + removal.Result.Reason);
            }
            var desired = (player.AttributeBuildPlan?.Sources ?? []).SelectMany(s => s.Contributions)
                .Where(c => c.Source.Kind == AttributeSourceKind.Passive && c.Definition.Id.StartsWith(prefix, StringComparison.Ordinal))
                .GroupBy(c => uint.Parse(c.Definition.Id.AsSpan(prefix.Length), System.Globalization.CultureInfo.InvariantCulture))
                .ToDictionary(g => g.Key, g => checked((ushort)g.Max(c => c.Value)));
            if (runtime.PassiveRootsMatch(owner, desired)) continue;
            var proposal = runtime.PreparePassiveRoots(owner, desired, elapsed);
            if (!proposal.Result.Accepted || !TryCommitCombatEffectStateCore(proposal, null, null, false, advanceActors: false))
                throw new InvalidDataException("committed-passive-root-installation-failed: " + proposal.Result.Reason);
        }
    }
}
