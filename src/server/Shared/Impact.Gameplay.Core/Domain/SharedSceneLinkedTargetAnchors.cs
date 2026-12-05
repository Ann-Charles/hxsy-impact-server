using System.Collections.Frozen;

namespace Impact.Server.Domain;

public sealed partial class SharedSceneInstance
{
    private sealed class PreparedLinkedTargetAnchorCut(SceneMapActionReservation reservation)
    {
        internal SceneMapActionReservation Reservation { get; } = reservation;
        internal CandidateEffectBatchProposal? Original;
        internal CandidateEffectCommitReservation? Storage;
        internal IReadOnlyList<LinkedDamageCut> Cuts = [];
        internal bool Installed;
    }

    public CombatEffectEntity? ReadPublishedActorIdentity(ScenePlayerLease observer, uint actorId)
    {
        lock (gate)
            return TryPlayer(observer, out var player) && PublishedActor(player) is { IsAlive: true }
                && actors.TryGetValue(actorId, out var entry) && PublishedActor(entry) is { IsAlive: true }
                && !MapActorRetiring(entry) ? Entity(entry) : null;
    }

    private bool AnchorEnemy(Entry entry) => entry.Actor is { Kind: SceneActorKind.Biology, IsAlive: true, IsOffensiveTarget: true }
        && PublishedActor(entry) is { IsAlive: true } && !entry.IsMovingInvulnerable && !MapActorRetiring(entry)
        && entry.Placement?.CombatClassification is not null && entry.Placement.BodyRadius is { } body
        && body >= 0 && float.IsFinite(body) && FriendlyPlayerOwner(entry) is null
        && (!charmedBiology.TryGetValue(Entity(entry), out var charms) || !charms.Any(IsCurrentCharm));

    private bool AnchorOriginCurrent(LinkedField field)
        => TryPlayer(field.Parent.Source, out var caster) && caster.Actor.IsAlive && !MapActorRetiring(caster)
            && field.Profile.PublishedActors is { } visible && visible().Contains(new(field.Parent.TargetActorId, field.Parent.TargetIncarnation))
            && TryControlOwner(new(field.Parent.TargetActorId, field.Parent.TargetIncarnation), out var origin) && AnchorEnemy(origin!);

    internal bool ValidateLinkedTargetAnchor(CandidateLinkedTargetAnchorScope scope, CombatEffectEntity caster,
        CombatEffectEntity? recipient = null)
        => caster == scope.Caster && elapsed < scope.Deadline && scope.Deadline > TimeSpan.Zero
            && float.IsFinite(scope.Position.X) && float.IsFinite(scope.Position.Y)
            && TryPlayer(new(caster.ActorId, caster.Incarnation), out var source) && source.Actor.IsAlive && !MapActorRetiring(source)
            && TryControlOwner(scope.Origin, out var origin) && AnchorEnemy(origin!) && scope.PublishedActors().Contains(scope.Origin)
            && (recipient is null || scope.Recipients.Contains(recipient.Value)
                && scope.PublishedActors().Contains(recipient.Value) && TryControlOwner(recipient.Value, out var victim) && AnchorEnemy(victim!));

    internal IReadOnlyList<CombatEffectEntity>? SelectLinkedTargetAnchorRecipients(CandidateLinkedTargetAnchorScope scope,
        CandidateEffectTargetChildCommand command, CombatEffectEntity caster, CombatEffectEntity target)
    {
        if (target != scope.Origin || !ValidateLinkedTargetAnchor(scope, caster)) return null;
        var selected = scope.Recipients.OrderBy(entity => entity.ActorId).ThenBy(entity => entity.Incarnation).ToArray();
        return selected.All(entity => ValidateLinkedTargetAnchor(scope, caster, entity)
            && ScenePlayerTargetSkillAreaPolicy.Contains(scope.Position, actors[entity.ActorId].Actor.Position,
                command.Radius, actors[entity.ActorId].Placement!.BodyRadius!.Value)) ? selected : null;
    }

    private void LaunchLinkedTargetAnchor(LinkedField seed)
    {
        // The committed non-Miss hit supplied both the exact origin and this
        // point. Neither an actor nor a replacement caster is manufactured.
        if (!AnchorOriginCurrent(seed)) return;
        linkedFields.Add(seed with { AnchorOperation = Guid.NewGuid() });
        Console.WriteLine($"[{DateTimeOffset.Now:O}] linked target anchor queued: source={seed.Parent.Source.ActorId}, "
            + $"origin=0x{seed.Parent.TargetActorId:X8}/{seed.Parent.TargetIncarnation:N}, skill={seed.Profile.Definition.SkillId}, "
            + $"center=({seed.Position.X:F3},{seed.Position.Y:F3}), deadline={seed.ExpiresAt.TotalSeconds:F6}, candidate=target-anchor-relay-v1");
    }

    private void AdvanceLinkedTargetAnchor(LinkedField field, HashSet<ScenePlayerLease> blocked)
    {
        if (field.AnchorCut is { Installed: true }) return;
        if (elapsed >= field.ExpiresAt || !AnchorOriginCurrent(field)) { RemoveLinkedField(field); return; }
        if (blocked.Contains(field.Parent.Source)) return;
        try
        {
            if (field.AnchorCut is null && !PrepareLinkedTargetAnchor(field)) { blocked.Add(field.Parent.Source); return; }
            if (!CommitLinkedTargetAnchor(field)) { blocked.Add(field.Parent.Source); return; }
            linkedFields.Remove(field);
        }
        catch (Exception error) when (error is InvalidDataException or InvalidOperationException or ArgumentException or OverflowException)
        { RecordPlayerSkillFault(field.Parent, "linked-target-anchor: " + error.Message); RemoveLinkedField(field); }
    }

    private bool PrepareLinkedTargetAnchor(LinkedField field)
    {
        var capability = field.Profile.TargetAnchor!;
        var caster = new CombatEffectEntity(field.Parent.Source.ActorId, field.Parent.Source.Token);
        var visible = field.Profile.PublishedActors!();
        var recipients = actors.Values.Where(entry => AnchorEnemy(entry) && visible.Contains(Entity(entry))
            && ScenePlayerTargetSkillAreaPolicy.Contains(field.Position, entry.Actor.Position, capability.Radius,
                entry.Placement!.BodyRadius!.Value)).Select(Entity).Distinct().OrderBy(entity => entity.ActorId).ToArray();
        if (recipients.Length > 126 || (long)(recipients.Length + 1) * capability.Roots.Count > 128)
            throw new InvalidDataException("linked-target-anchor-recipient-or-graph-budget-exceeded");
        var origin = new CombatEffectEntity(field.Parent.TargetActorId, field.Parent.TargetIncarnation);
        var participants = recipients.Append(caster).Append(origin).Distinct().ToArray();
        if (!TryEnsureCombatEffectOwners(field.Profile.Runtime, participants, advanceActors: false)) return false;
        foreach (var entity in participants)
            if (!spellBuffSourceKeys.ContainsKey(entity)) spellBuffSourceKeys.Add(entity, checked(++nextSpellBuffSourceKey));
        var reservation = TryReserveMapAction(field.AnchorOperation, field.Parent.Source, participants);
        if (reservation is null) return false;
        field.AnchorScope = new(capability, caster, origin, field.Position, field.ExpiresAt, recipients.ToFrozenSet(), field.Profile.PublishedActors!);
        var held = new PreparedLinkedTargetAnchorCut(reservation); field.AnchorCut = held;
        var prepared = reservation.Inspect(() =>
        {
            using var replay = ReplayMapSkillAdditionalRandom(field.Profile.Runtime, caster);
            return ExecuteLinkedField(field, capture: (proposal, cuts) =>
            {
                _ = PreparePeriodicHealth(proposal, mayCommitHealth: true);
                var storage = proposal.ReserveStorage?.Invoke() ?? throw new InvalidDataException("linked-target-anchor-storage-unavailable");
                reservation.RetainUntilRelease(storage.Dispose);
                if (storage.Participants.Any(owner => !reservation.Participants.Contains(owner)))
                    throw new InvalidDataException("linked-target-anchor-unreserved-participant");
                held.Original = proposal; held.Storage = storage; held.Cuts = cuts;
            });
        });
        if (prepared) return true;
        reservation.AbortBeforeCommit(); field.AnchorCut = null; field.AnchorScope = null;
        if (rewardAdmissionDeferred || damageTransferAdmissionDeferred) return false;
        throw new InvalidDataException("linked-target-anchor-original-preparation-rejected");
    }

    private bool CommitLinkedTargetAnchor(LinkedField field)
    {
        var held = field.AnchorCut!;
        var completed = held.Reservation.Inspect(() =>
        {
            if (field.AnchorScope is not { } scope || !ValidateLinkedTargetAnchor(scope, scope.Caster)
                || scope.Recipients.Any(recipient => !ValidateLinkedTargetAnchor(scope, scope.Caster, recipient)))
                throw new InvalidDataException("linked-target-anchor-source-or-recipient-changed-before-install");
            var proposal = held.Storage!.Rebase() ?? throw new InvalidDataException("linked-target-anchor-original-owner-baseline-changed");
            if (!TryRebasePeriodicHealthPreparation(held.Original!, proposal))
                throw new InvalidDataException("linked-target-anchor-original-health-preparation-changed");
            held.Installed = true;
            return held.Reservation.Install(() => CommitLinkedFieldCut(field, proposal, held.Cuts)
                ? true : throw new InvalidDataException("linked-target-anchor-installed-original-cut-unresolved"));
        });
        if (!completed) return false;
        held.Reservation.ConfirmCompletion(); field.AnchorCut = null;
        Console.WriteLine($"[{DateTimeOffset.Now:O}] linked target anchor committed: source={field.Parent.Source.ActorId}, "
            + $"origin=0x{field.Parent.TargetActorId:X8}, skill={field.Profile.Definition.SkillId}, recipients={field.AnchorScope!.Recipients.Count}, candidate=target-anchor-relay-v1");
        return true;
    }
}
