namespace Impact.Server.Domain;

public sealed class SceneMapGmDamage
{
    internal SharedSceneInstance Scene { get; }
    internal Guid Root { get; }
    internal Action Install { get; }
    internal bool Installed;
    internal SceneMapGmDamage(SharedSceneInstance scene, Guid root, Action install)
        { Scene = scene; Root = root; Install = install; }
}

public sealed partial class SharedSceneInstance
{
    private readonly HashSet<CombatEffectEntity> mapBusinessUnpublishedBirths = [];
    private void RevealMapBusinessBirths(Guid root, IReadOnlyList<SharedSceneActor> births)
    {
        lock (gate)
            foreach (var birth in births)
            {
                if (!actors.TryGetValue(birth.ActorId, out var entry))
                    throw new InvalidDataException("A jointly installed unpublished birth disappeared before release.");
                var entity = Entity(entry);
                if (mapActorReservations.GetValueOrDefault(entity) != root || !mapBusinessUnpublishedBirths.Remove(entity))
                    throw new InvalidDataException("A jointly installed birth changed its original release owner.");
                mapActorReservations.Remove(entity);
            }
    }

    public Guid CurrentMapReservationRoot => executingMapReservation;

    public uint ReadMapSelectedTarget(ScenePlayerLease owner)
    {
        lock (gate) return TryResolvePlayerSelectedTargetCore(owner, out var selection, out _, out _)
            ? selection.Target.ActorId : 0;
    }

    public CombatEffectEntity? ReadMapGmBiologyTarget(ScenePlayerLease source, uint actorId)
    {
        lock (gate)
        {
            if (!TryPlayer(source, out var player) || !player.Actor.IsAlive || !actors.TryGetValue(actorId, out var target)
                || !target.Actor.IsAlive || target.Actor.Kind != SceneActorKind.Biology || !target.Actor.IsOffensiveTarget)
                return null;
            return new(actorId, target.Incarnation);
        }
    }

    public void ValidateMapGmSpawn(ScenePlayerLease source, LocalScenePlacement prototype, int count)
    {
        lock (gate)
        {
            if (executingMapReservation == Guid.Empty || !TryPlayer(source, out var player) || !player.Actor.IsAlive
                || mapActorReservations.GetValueOrDefault(new(source.ActorId, source.Token)) != executingMapReservation
                || count is < 1 or > 20 || prototype.BiologyId is 0 or > ushort.MaxValue
                || prototype.InitialMaxHp is null or 0 || prototype.InitialLevel is null or 0
                || prototype.DeathCleanupProfile is null || !prototype.IsOffensiveTarget
                || nextBiologyActorId + (ulong)count > (ulong)uint.MaxValue + 1 || nextTemporaryPlacementId < (uint)count)
                throw new InvalidDataException("GM spawn has no qualified live owner, monster definition or allocator capacity.");
        }
    }

    public bool ValidateMapPlayerSceneEvents(ScenePlayerLease lease, IEnumerable<SceneEventProgram> programs)
    {
        lock (gate)
        {
            if (executingMapReservation == Guid.Empty || !TryPlayer(lease, out var player) || !player.Actor.IsAlive
                || mapActorReservations.GetValueOrDefault(new(lease.ActorId, lease.Token)) != executingMapReservation) return false;
            foreach (var program in programs)
            {
                if (program.SceneKey != Key.MapId) return false;
                foreach (var branch in program.Branches)
                    if (!SceneEventDependenciesAvailable(branch))
                        return false;
            }
            return true;
        }
    }

    // The existing GM damage cut is prepared once under the actual source and
    // target reservation. Its shield and natural reward capacity stay retained
    // until joint completion or an explicit pre-commit Abort.
    public SceneMapGmDamage PrepareMapGmDamage(SceneMapActionReservation reservation,
        uint targetId, Guid incarnation, uint amount, float maximumRange)
        => reservation.Inspect(() =>
        {
            lock (gate)
            {
                RequireNoHealthTransaction();
                if (!TryPlayer(reservation.Source, out var player) || !player.Actor.IsAlive
                    || !actors.TryGetValue(targetId, out var target) || target.Incarnation != incarnation
                    || target.Actor.Kind != SceneActorKind.Biology || !target.Actor.IsOffensiveTarget
                    || !target.Actor.IsAlive || target.IsMovingInvulnerable
                    || !reservation.Participants.Contains(new(targetId, incarnation))
                    || !float.IsFinite(maximumRange) || maximumRange < 0
                    || LocalScenePatrolPosition.DistanceSquared(player.Actor.Position, target.Actor.Position)
                        > (double)maximumRange * maximumRange)
                    throw new InvalidDataException("GM target requires its exact live visible nearby biology reservation.");
                CandidateEffectBatchProposal? shield = null;
                if (DamageTransferParticipantsBlocked(target)) throw new IOException("GM damage transfer participant is temporarily reserved.");
                var damage = PrepareCombatDamage(target, amount, ref shield, new(new(reservation.Source.ActorId, reservation.Source.Token)));
                if (shield is { CanCommit: false }) throw new InvalidDataException("GM target shield cut is unqualified.");
                var heldShield = shield?.ReserveStorage?.Invoke();
                if (shield is not null && heldShield is null)
                    throw new IOException("GM target fixed shield owners are temporarily unavailable.");
                if (heldShield is not null && heldShield.Participants.Any(owner => !reservation.Participants.Contains(owner)))
                {
                    heldShield.Dispose();
                    throw new InvalidDataException("GM target effect cut requires an unreserved additional participant.");
                }
                if (heldShield is not null) reservation.RetainUntilRelease(heldShield.Dispose);
                RetainMapCombatEffectProduction(reservation, shield);
                if (!TryReserveRewardDeaths([(targetId, damage.CurrentHp, reservation.Source.ActorId)], out var rewards))
                    throw new IOException("GM target natural reward capacity is temporarily unavailable.");
                if (rewards is not null) reservation.RetainUntilRelease(rewards.Dispose);
                return new SceneMapGmDamage(this, reservation.OperationId, () =>
                {
                    var fixedShield = heldShield is null ? shield : heldShield.Rebase()
                        ?? throw new InvalidDataException("GM target original shield owners changed before installation.");
                    SceneHealthChange? change = null;
                    if (!TryCommitPreparedDamage(fixedShield, () =>
                        change = CommitHealth(target, damage.CurrentHp, target.Actor.MaxHp, reservation.Source.ActorId,
                            resolvedIncomingDamage: damage.PreparedDamage, healthResolution: damage.Resolution),
                        rewardHealth: [(targetId, damage.CurrentHp, reservation.Source.ActorId)]))
                        throw new InvalidDataException("The original prepared GM damage cut remains unresolved.");
                    if (change!.ActualDamage > 0 && target.Actor.IsAlive && target.Ai is not null)
                        AddCombatThreat(target, new(reservation.Source.ActorId, reservation.Source.Token), change.ActualDamage);
                });
            }
        });

    public void InstallMapGmDamage(SceneMapGmDamage cut)
    {
        lock (gate)
        {
            if (cut.Scene != this || cut.Root != executingMapReservation || cut.Installed)
                throw new InvalidDataException("GM damage installation changed its actual retained common root.");
            cut.Installed = true; cut.Install();
        }
    }
}
