using Impact.Server.Protocol;

namespace Impact.Server.Domain;

public sealed partial class SharedSceneInstance
{
    // Capture, role admission, storage and publication share one protocol.
    // The prepared RNG/Once outcomes survive unrelated owners' graph revisions.
    private bool TryCommitDurableCombatEffects(CandidateEffectBatchProposal original,
        IReadOnlyList<CurrentEffectBuffBinding>? bindings, Action persist, bool sceneEventsPersisted,
        ScenePlayerLease? explicitSource = null, Func<SharedSceneActor, Action>? capturePersist = null)
    {
        ArgumentNullException.ThrowIfNull(original);
        lock (gate)
        {
            RequireNoHealthTransaction();
            if (original.DurableAccepted) return true; // Same intent never repeats storage/Once.
            UpdateActors();
            var sources = original.Result.Outcomes.Select(a => a.Application.Caster).Distinct().ToArray();
            var source = explicitSource is { } lease ? new CombatEffectEntity(lease.ActorId, lease.Token)
                : sources.Length == 1 ? sources[0] : default;
            var ownerLease = new ScenePlayerLease(source.ActorId, source.Incarnation);
            if (PlayerResourcesPending(ownerLease) || !TryPlayer(ownerLease, out var player) || !player.Actor.IsAlive
                || !original.CanCommit || !ValidateCombatEffectControlProposal(original)) return false;
            var supplied = bindings is null ? null : CombatEffectBuffNotifications.Prepare(original.Result, elapsed, bindings);
            _ = PrepareCombatBuffPublication(original, supplied);
            if (!TryPrepareWorldEffects(original.Result.WorldActions.Where(a => a.Command is not
                (CandidateEffectPeriodicHealthAction or CandidateEffectDamageOnceCommand or CandidateEffectMultiStrokeHit)).ToArray(), out _, sceneEventsPersisted, effectProposal: original)) return false;
            var health = PreparePeriodicHealth(original, mayCommitHealth: false);
            if (health.Any(h => actors[h.Action.Target.ActorId].Actor.Kind == SceneActorKind.Player
                && actors[h.Action.Target.ActorId].CombatAuthority?.MemoryOwnedHealth != true))
                throw new InvalidDataException("Durable effect publication requires an in-memory health authority.");
            var persistCaptured = capturePersist?.Invoke(player.Actor) ?? persist;
            var reservation = original.ReserveStorage?.Invoke();
            if (reservation is null) return false;
            if (reservation.Participants.Any(entity => playerResourceScopes.ContainsKey(new(entity.ActorId, entity.Incarnation))
                || pendingDurablePublications.ContainsKey(new(entity.ActorId, entity.Incarnation))))
            { reservation.Dispose(); return false; }
            try
            {
                RunPlayerResourceCommit(ownerLease, player, () => { persistCaptured(); return true; },
                    ownsEffectReservation: true);
            }
            catch { reservation.Dispose(); throw; }
            original.DurableAccepted = true;
            if (!StillOwnsResourcePlayer(ownerLease, player)) { reservation.Dispose(); return true; }
            bool Publish()
            {
                // Death/detach does not grant an old incarnation new actions.
                // Its durable receipt remains accepted and is never re-consumed.
                if (!player.Actor.IsAlive || reservation.Participants.Any(entity => !TryControlOwner(entity, out _))) return true;
                var proposal = reservation.Rebase();
                if (proposal is null || !proposal.CanCommit || !ValidateCombatEffectControlProposal(proposal)) return false;
                // Preserve the already drawn damage; validate the latest frame
                // reference without rerolling an accepted Once/periodic outcome.
                var currentHealth = health.Select(h =>
                {
                    if (!TryReadPeriodicHealthSource(h.Action, out var sourceEntry, out var retiredSource))
                        throw new InvalidDataException("effect-health-original-source-proof-unavailable");
                    return h with { SourceAttributes = retiredSource?.Attributes
                        ?? sourceEntry!.AttributeFactory?.ReadSnapshot(epochUtc + elapsed) ?? sourceEntry!.Actor.Attributes! };
                }).ToArray();
                periodicHealthPreparations.Add(proposal, new(Array.AsReadOnly(currentHealth), proposal.Result.WorldActions.Count));
                var notifications = PrepareCombatBuffPublication(proposal, supplied);
                if (!TryCommitCombatEffects(proposal, () => { }, sceneEventsPersisted, mayCommitHealth: false)) return false;
                foreach (var entity in proposal.ProposedKnownStates.Keys)
                    if (TryControlOwner(entity, out var entry)) entry!.KnownEnchants = proposal.CommittedKnownStates![entity];
                ApplyCommittedCombatEffectControls(proposal);
                ApplyCommittedCombatBuffs(notifications);
                return true;
            }
            _ = PublishDurablePlayerReceipt(ownerLease, player, Publish, reservation);
            return true;
        }
    }
}
