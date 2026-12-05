namespace Impact.Server.Domain;

public sealed partial class SharedSceneInstance
{
    private sealed class PreparedLinkedOrbitCut(SceneMapActionReservation reservation, CandidateOrbitContact contact)
    {
        internal SceneMapActionReservation Reservation { get; } = reservation;
        internal CandidateOrbitContact Contact { get; } = contact;
        internal CandidateEffectBatchProposal? Original;
        internal CandidateEffectCommitReservation? Storage;
        internal IReadOnlyList<LinkedDamageCut> Damage = [];
        internal bool Installed;
    }

    private void LaunchLinkedOrbit(LinkedField seed)
    {
        if (!TryPlayer(seed.Parent.Source, out var source)) return;
        var dx = seed.Position.X - source.Actor.Position.X; var dy = seed.Position.Y - source.Actor.Position.Y;
        var magnitude = MathF.Sqrt(dx * dx + dy * dy);
        var heading = magnitude > 0 ? new ScenePoint(dx / magnitude, dy / magnitude) : source.FacingDirection;
        var definition = seed.Profile.Definition;
        var action = seed.Parent with
        {
            CastId = checked(++playerSkillCastId), TriggeredAction = true, TriggeredProjectile = true,
            SourcePosition = seed.Position, ActionPosition = seed.Position,
            DirectionalVisualEnd = new(seed.Position.X + heading.X * definition.MaximumRange,
                seed.Position.Y + heading.Y * definition.MaximumRange),
            SkillOrigin = seed.Parent.SkillOrigin ?? CandidateEffectSkillOrigin.From(seed.Parent.Profile.Definition),
            Profile = seed.Parent.Profile with { Definition = definition, CooldownTenths = 0, LinkedSkill = null,
                CutPresentations = null, Preparation = null, Movement = null, KeepingInterval = null,
                KeepingMaximumDuration = null, KeepingTargets = null, KeepingArea = false, CasterResources = null },
            Result = null, DamageSlices = []
        };
        var field = seed with { Parent = action, OrbitBornAt = elapsed, OrbitSourceCache = source.Actor.OffensiveCache,
            OrbitContacts = new(seed.Profile.Orbit!, seed.Position, heading) };
        linkedFields.Add(field);
        RecordPlayerSkillEvent(action, SceneOrdinaryCombatEventKind.Started, -1, 0, null);
        Console.WriteLine($"[{DateTimeOffset.Now:O}] local linked orbit launched: skill={definition.SkillId}, cast={action.CastId}, "
            + $"orbs={seed.Profile.Orbit!.OrbCount}, turns={seed.Profile.Orbit.Turns}, "
            + $"period={seed.Profile.Orbit.PeriodSeconds:F3}, lifetime={seed.Profile.Orbit.Lifetime.TotalSeconds:F3}, "
            + $"center=({seed.Position.X:F3},{seed.Position.Y:F3}), candidate=continuous-orbit-v1");
        Console.WriteLine(FormattableString.Invariant($"[{DateTimeOffset.Now:O}] local linked orbit source: skill={definition.SkillId}, cast={action.CastId}, parentSkill={seed.Parent.Profile.Definition.SkillId}, parentCast={seed.Parent.CastId}, owner=0x{action.Source.ActorId:X8}/{action.Source.Token:N}, born={field.OrbitBornAt.TotalSeconds:F6}, expires={seed.ExpiresAt.TotalSeconds:F6}, qpc={System.Diagnostics.Stopwatch.GetTimestamp()}, frequency={System.Diagnostics.Stopwatch.Frequency}"));
    }

    private void RemoveLinkedField(LinkedField field, string? orbitRetirementReason = null)
    {
        if (field.AnchorCut is { } anchor)
        {
            if (anchor.Installed) return;
            anchor.Reservation.AbortBeforeCommit(); field.AnchorCut = null; field.AnchorScope = null;
        }
        if (field.OrbitCut is { } held)
        {
            if (held.Installed) return; // Unknown post-install result remains a real unresolved Map root.
            held.Reservation.AbortBeforeCommit(); field.OrbitCut = null;
        }
        TraceLinkedGroundField(field, "retired", "source-or-scene-retirement");
        var removed = linkedFields.Remove(field);
        if (removed && field.Profile.Orbit is not null)
            Console.WriteLine(FormattableString.Invariant($"[{DateTimeOffset.Now:O}] local linked orbit retired: skill={field.Profile.Definition.SkillId}, cast={field.Parent.CastId}, owner=0x{field.Parent.Source.ActorId:X8}/{field.Parent.Source.Token:N}, born={field.OrbitBornAt.TotalSeconds:F6}, expires={field.ExpiresAt.TotalSeconds:F6}, at={elapsed.TotalSeconds:F6}, reason={orbitRetirementReason ?? "source-or-scene-retirement"}, qpc={System.Diagnostics.Stopwatch.GetTimestamp()}, frequency={System.Diagnostics.Stopwatch.Frequency}"));
    }

    private void AdvanceLinkedOrbit(LinkedField field, HashSet<ScenePlayerLease> blockedOwners)
    {
        if (field.OrbitCut is { Installed: true }) return;
        // Preserve the original short-circuit order; only report the exact
        // existing retirement guard, without changing its lifetime decision.
        if (elapsed >= field.ExpiresAt) { RemoveLinkedField(field, "expired"); return; }
        if (!TryPlayer(field.Parent.Source, out var source)) { RemoveLinkedField(field, "source-unavailable"); return; }
        if (!source.Actor.IsAlive) { RemoveLinkedField(field, "source-dead"); return; }
        if (MapActorRetiring(source)) { RemoveLinkedField(field, "source-retiring"); return; }
        if (!ReferenceEquals(field.OrbitSourceCache, source.Actor.OffensiveCache))
        { RemoveLinkedField(field, "source-cache-changed"); return; }
        if (blockedOwners.Contains(field.Parent.Source)) return;
        if (field.OrbitCut is null && ActorClockReserved(source)) return;
        var ledger = field.OrbitContacts!;
        if (!ledger.HasPending)
        {
            var pattern = field.Profile.Orbit!;
            var reach = pattern.FirstRadius + (pattern.Layers - 1) * pattern.RadiusPitch + pattern.OrbRadius;
            var targets = actors.Values.Where(entry => entry.Actor.Kind == SceneActorKind.Biology && entry.Actor.IsAlive
                && entry.Actor.IsOffensiveTarget && !entry.IsMovingInvulnerable && entry.Placement?.BodyRadius is { } body
                && float.IsFinite(body) && body >= 0
                && ScenePlayerTargetSkillAreaPolicy.Contains(field.Position, entry.Actor.Position, reach, body))
                .OrderBy(entry => entry.Actor.ActorId)
                .Select(entry => new CandidateOrbitTarget(Entity(entry), entry.Actor.Position, entry.Placement!.BodyRadius!.Value)).ToArray();
            try { ledger.Capture((elapsed - field.OrbitBornAt).TotalSeconds, targets); }
            catch (Exception error) when (error is InvalidDataException or ArgumentException or OverflowException)
            { RecordPlayerSkillFault(field.Parent, "linked-orbit-geometry: " + error.Message); RemoveLinkedField(field, "geometry-failed"); return; }
        }
        var budget = 128;
        while (ledger.Pending is { } contact && budget-- > 0)
        {
            if (!TryControlOwner(contact.Target, out var target) || !target!.Actor.IsAlive)
            { ledger.DiscardUnavailable(contact); continue; }
            try
            {
                if (field.OrbitCut is null && !PrepareLinkedOrbitCut(field, contact, target))
                { blockedOwners.Add(field.Parent.Source); return; }
                if (!CommitLinkedOrbitCut(field)) { blockedOwners.Add(field.Parent.Source); return; }
                ledger.SettleCommitted(contact);
            }
            catch (Exception error) when (error is InvalidDataException or InvalidOperationException or ArgumentException or OverflowException)
            {
                RecordPlayerSkillFault(field.Parent, "linked-orbit-failed: " + error.Message);
                RemoveLinkedField(field, "execution-failed"); return;
            }
        }
    }

    private bool PrepareLinkedOrbitCut(LinkedField field, CandidateOrbitContact contact, Entry target)
    {
        var runtime = field.Profile.Runtime;
        var participants = new HashSet<CombatEffectEntity> { new(field.Parent.Source.ActorId, field.Parent.Source.Token), contact.Target };
        foreach (var relation in runtime.DamageTransferSnapshot(contact.Target, elapsed))
            if (TryControlOwner(relation.Instance.Caster, out var protector) && protector!.Actor.IsAlive)
                participants.Add(relation.Instance.Caster);
        if (!TryEnsureCombatEffectOwners(runtime, participants.ToArray(), advanceActors: false)) return false;
        foreach (var entity in participants)
            if (!spellBuffSourceKeys.ContainsKey(entity)) spellBuffSourceKeys.Add(entity, checked(++nextSpellBuffSourceKey));
        var reservation = TryReserveMapAction(Guid.NewGuid(), field.Parent.Source, participants.ToArray());
        if (reservation is null) return false;
        var held = new PreparedLinkedOrbitCut(reservation, contact);
        field.OrbitCut = held;
        var prepared = reservation.Inspect(() => ExecuteLinkedField(field, new HashSet<CombatEffectEntity> { contact.Target }, (proposal, cuts) =>
        {
            _ = PreparePeriodicHealth(proposal, mayCommitHealth: true);
            var storage = proposal.ReserveStorage?.Invoke() ?? throw new InvalidDataException("linked-orbit-fixed-effect-reservation-unavailable");
            reservation.RetainUntilRelease(storage.Dispose);
            if (storage.Participants.Any(owner => !reservation.Participants.Contains(owner)))
                throw new InvalidDataException("linked-orbit-unreserved-effect-participant");
            held.Original = proposal; held.Storage = storage; held.Damage = cuts;
        }));
        if (prepared) return true;
        reservation.AbortBeforeCommit(); field.OrbitCut = null;
        if (rewardAdmissionDeferred || damageTransferAdmissionDeferred) return false;
        throw new InvalidDataException("linked-orbit-original-cut-preparation-rejected");
    }

    private bool CommitLinkedOrbitCut(LinkedField field)
    {
        var held = field.OrbitCut!;
        var completed = held.Reservation.Inspect(() =>
        {
            var proposal = held.Storage!.Rebase() ?? throw new InvalidDataException("linked-orbit-original-owner-baseline-changed");
            if (!TryRebasePeriodicHealthPreparation(held.Original!, proposal))
                throw new InvalidDataException("linked-orbit-original-health-preparation-changed");
            var leading = held.Damage.Select(cut => (cut.Target.Actor.ActorId, cut.Hp, (uint?)field.Parent.Source.ActorId)).ToArray();
            var periodic = PreparePeriodicHealth(proposal, mayCommitHealth: true);
            var joint = PrepareJointHealth(proposal, periodic, leading);
            var deaths = joint is null ? PreviewPeriodicRewardHealth(periodic, leading)
                : joint.Select(item => (item.Target.Actor.ActorId, item.Cut.Resolution.After, IncomingDamageKiller(item.Cut.Incoming))).ToArray();
            if (!TryReserveRewardDeaths(deaths, out var rewards)) return false;
            if (rewards is not null) held.Reservation.RetainUntilRelease(rewards.Dispose);
            held.Installed = true;
            return held.Reservation.Install(() =>
            {
                if (!CommitLinkedFieldCut(field, proposal, held.Damage))
                    throw new InvalidDataException("linked-orbit-installed-original-cut-unresolved");
                return true;
            });
        });
        if (!completed) return false;
        held.Reservation.ConfirmCompletion(); field.OrbitCut = null;
        Console.WriteLine($"[{DateTimeOffset.Now:O}] local linked orbit cut committed: skill={field.Profile.Definition.SkillId}, "
            + $"cast={field.Parent.CastId}, orb={held.Contact.Orb}, lap={held.Contact.Lap}, "
            + $"target=0x{held.Contact.Target.ActorId:X8}/{held.Contact.Target.Incarnation:N}, contact={held.Contact.AtSeconds:F6}");
        return true;
    }
}
