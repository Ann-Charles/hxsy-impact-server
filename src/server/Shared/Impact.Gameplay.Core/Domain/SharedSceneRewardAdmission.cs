namespace Impact.Server.Domain;

// This authority only reserves bounded memory. It must never do file or database
// I/O, acquire another scene gate, or publish a reward before Commit is called.
internal interface ISceneDeathRewardAdmission
{
    ISceneDeathRewardReservation? TryReserve(SceneInstanceKey scene,
        IReadOnlyList<SceneBiologyDeathRecord> deaths, TimeSpan elapsed, int delayMilliseconds);
    void CompleteMapOperation(Guid operation) { }
}

internal interface ISceneDeathRewardReservation : IDisposable
{
    void Commit(SceneBiologyDeathRecord death, long sceneVersion);
}

public sealed partial class SharedSceneInstance
{
    private ISceneDeathRewardAdmission? deathRewardAdmission;
    private readonly List<RewardReservation> rewardReservations = new();
    private readonly Dictionary<Guid, ScenePlayerLease?> rewardKillerOverrides = new();
    private bool rewardAdmissionDeferred;

    internal void SetDeathRewardAdmission(ISceneDeathRewardAdmission admission)
    {
        lock (gate)
        {
            if (deathRewardAdmission is not null && !ReferenceEquals(deathRewardAdmission, admission))
                throw new InvalidOperationException("A scene already has a different death reward authority.");
            deathRewardAdmission = admission;
        }
    }

    private sealed class RewardReservation(SharedSceneInstance scene,
        ISceneDeathRewardReservation? reservation, IReadOnlyList<SceneBiologyDeathRecord> records,
        MapDeathEventReservation? sceneEvents) : IDisposable
    {
        internal Guid MapOperation { get; } = executingMapReservation;
        internal IReadOnlySet<long> Owners { get; } = records.Where(value => value.RewardOwnerCharacterId.HasValue)
            .Select(value => value.RewardOwnerCharacterId!.Value).ToHashSet();
        internal bool Includes(Guid incarnation) => records.Any(value => value.Incarnation == incarnation);
        internal void Commit(SceneBiologyDeathRecord death)
        { reservation?.Commit(death, scene.version); sceneEvents?.Commit(death); }
        public void Dispose()
        {
            scene.rewardReservations.Remove(this);
            reservation?.Dispose(); sceneEvents?.Dispose();
        }
    }

    // Reserve the whole ordered HP cut before any target changes. Failed admission
    // leaves every HP/Buff result untouched; the caller keeps its pending action.
    private bool TryReserveRewardDeaths(IEnumerable<(uint ActorId, uint Hp, uint? Killer)> health,
        out IDisposable? reservation)
    {
        reservation = null;
        if (deathRewardAdmission is null && !mapSceneEventProduction) return true;
        var shadow = new Dictionary<uint, (uint Hp, long? Owner)>();
        var deaths = new List<SceneBiologyDeathRecord>();
        foreach (var cut in health)
        {
            if (!actors.TryGetValue(cut.ActorId, out var target) || target.Actor.Kind != SceneActorKind.Biology) continue;
            var previous = shadow.GetValueOrDefault(cut.ActorId, (Hp: target.Actor.CurrentHp, Owner: target.RewardOwnerCharacterId));
            var owner = previous.Owner;
            if (cut.Hp < previous.Hp && owner is null && cut.Killer is { } attacker
                && actors.TryGetValue(attacker, out var source) && source.Actor.Kind == SceneActorKind.Player)
                owner = source.CharacterId;
            if (previous.Hp > 0 && cut.Hp == 0 && !rewardReservations.Any(r => r.Includes(target.Incarnation)))
                deaths.Add(BiologyDeathRecord(target, new(deathSequence + deaths.Count + 1, cut.ActorId, cut.Killer))
                    with { RewardOwnerCharacterId = owner,
                        RewardSourceEnchants = FreezeRewardEnchantFacts(owner, cut.Killer is { } killer
                            ? actors.GetValueOrDefault(killer) : null) });
            shadow[cut.ActorId] = (cut.Hp, owner);
        }
        if (deaths.Count == 0) return true;
        if (!TryReserveMapDeathSceneEvents(deaths, out var sceneEvents))
        { rewardAdmissionDeferred = true; return false; }
        var admitted = deathRewardAdmission?.TryReserve(Key, deaths, elapsed, policy.BiologyDeathDelayMilliseconds);
        if (deathRewardAdmission is not null && admitted is null)
        { sceneEvents?.Dispose(); rewardAdmissionDeferred = true; return false; }
        var scope = new RewardReservation(this, admitted, deaths, sceneEvents);
        rewardReservations.Add(scope); reservation = scope;
        return true;
    }

    private void CommitDeathRewardAdmission(SceneBiologyDeathRecord death)
    {
        var reservation = rewardReservations.LastOrDefault(r => r.Includes(death.Incarnation));
        reservation?.Commit(death);
    }
}
