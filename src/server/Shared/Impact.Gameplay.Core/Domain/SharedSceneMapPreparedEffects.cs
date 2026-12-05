using Impact.Server.Protocol;

namespace Impact.Server.Domain;

public sealed partial class SharedSceneInstance
{
    public SceneMapPreparedEffects PrepareMapEffectBatch(SceneMapActionReservation reservation,
        CandidateEffectBatchProposal proposal, IReadOnlyList<CurrentEffectBuffBinding>? bindings = null, bool sceneEventsPersisted = true)
        => reservation.Inspect(() =>
        {
            lock (gate)
            {
                RequireNoHealthTransaction();
                RequireMapBusinessOwner(reservation.Source, out _);
                if (!proposal.CanCommit || !ValidateCombatEffectControlProposal(proposal))
                    throw new InvalidDataException("map-effect-complete-cut-unavailable");
                var supplied = bindings is null ? null : CombatEffectBuffNotifications.Prepare(proposal.Result, elapsed, bindings);
                _ = PrepareCombatBuffPublication(proposal, supplied);
                _ = PreparePeriodicHealth(proposal, mayCommitHealth: false);
                if (!TryPrepareWorldEffects(proposal.Result.WorldActions.Where(action => action.Command is not
                    (CandidateEffectPeriodicHealthAction or CandidateEffectDamageOnceCommand or CandidateEffectMultiStrokeHit or CandidateEffectResolvedHealthChange or CandidateEffectTransferredHealthChange)).ToArray(), out _, sceneEventsPersisted: true, effectProposal: proposal))
                    throw new InvalidDataException("map-effect-world-plan-unavailable");
                foreach (var owner in proposal.ProposedAttributeSources)
                    _ = PreviewCombatAttributes(owner.Key, owner.Value);
                var held = proposal.ReserveStorage?.Invoke()
                    ?? throw new InvalidDataException("map-effect-fixed-participants-unavailable");
                if (held.Participants.Any(owner => !reservation.Participants.Contains(owner)))
                { held.Dispose(); throw new InvalidDataException("map-effect-unreserved-participant"); }
                reservation.RetainUntilRelease(held.Dispose);
                return new SceneMapPreparedEffects(this, reservation.OperationId, proposal, held, bindings, elapsed)
                    { SceneEventsPersisted = sceneEventsPersisted };
            }
        });

    public void ValidateMapEffectBatch(SceneMapPreparedEffects cut)
    {
        lock (gate)
        {
            if (cut.Scene != this || cut.Root != executingMapReservation || cut.Installed)
                throw new InvalidDataException("map-effect-cut-changed-original-reservation");
            var current = cut.Storage.Rebase()
                ?? throw new InvalidDataException("map-effect-original-participants-changed");
            if (!current.CanCommit || !ValidateCombatEffectControlProposal(current)
                || !TryRebasePeriodicHealthPreparation(cut.Original, current))
                throw new InvalidDataException("map-effect-original-preparation-changed");
        }
    }

    public void InstallMapEffectBatch(SceneMapPreparedEffects cut)
    {
        lock (gate)
        {
            ValidateMapEffectBatch(cut);
            var current = cut.Storage.Rebase()
                ?? throw new InvalidDataException("map-effect-original-participants-changed");
            if (!TryRebasePeriodicHealthPreparation(cut.Original, current)
                || !TryCommitCombatEffectStateCore(current, cut.Bindings, null, sceneEventsPersisted: cut.SceneEventsPersisted, advanceActors: false))
                throw new InvalidDataException("map-effect-original-installation-unresolved");
            cut.Installed = true;
        }
    }
}
