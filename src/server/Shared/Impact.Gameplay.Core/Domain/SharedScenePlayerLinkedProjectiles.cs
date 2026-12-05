namespace Impact.Server.Domain;

public sealed partial class SharedSceneInstance
{
    private void LaunchLinkedDirectionalSkills(PendingPlayerTargetSkill pending, Entry primary)
    {
        if (pending.LinkedScheduled) return;
        var profile = pending.Plan.Profile.LinkedSkill!;
        var origin = actors[pending.Plan.Source.ActorId].Actor.Position;
        var seeds = SelectPlayerSkillVictims(pending, primary).Take(profile.MaximumTriggers).ToArray();
        // Reserve every presentation identity before publishing any launch.
        var next = checked(playerSkillCastId + (uint)seeds.Length);
        var fields = new List<LinkedField>();
        foreach (var seed in seeds)
        {
            var aim = seed.Entry.Actor.Position;
            var dx = aim.X - origin.X; var dy = aim.Y - origin.Y;
            if (dx == 0 && dy == 0)
            {
                var facing = actors[pending.Plan.Source.ActorId].FacingDirection;
                aim = new(origin.X + facing.X, origin.Y + facing.Y);
                dx = aim.X - origin.X; dy = aim.Y - origin.Y;
            }
            var length = MathF.Sqrt(dx * dx + dy * dy);
            if (!float.IsFinite(length) || length <= 0) throw new InvalidDataException("linked-projectile-direction-unavailable");
            var definition = profile.Definition;
            var action = pending.Plan with
            {
                CastId = checked(playerSkillCastId + (uint)fields.Count + 1),
                TargetActorId = seed.Entry.Actor.ActorId, TargetIncarnation = seed.Entry.Incarnation,
                TriggeredAction = true, TriggeredProjectile = true, SourcePosition = origin, ActionPosition = origin,
                DirectionalVisualEnd = new(origin.X + dx / length * definition.MaximumRange,
                    origin.Y + dy / length * definition.MaximumRange),
                Profile = pending.Plan.Profile with { Definition = definition, CooldownTenths = 0,
                    LinkedSkill = null, CutPresentations = null, Preparation = null, Movement = null,
                    KeepingInterval = null, KeepingMaximumDuration = null, KeepingTargets = null, KeepingArea = false,
                    CasterResources = null }, Result = null, DamageSlices = []
            };
            fields.Add(new(action, profile, aim, TimeSpan.MaxValue, elapsed, 0)
                { DirectionSource = origin, DirectionAim = aim, LaunchedAt = elapsed });
        }
        playerSkillCastId = next;
        pending.LinkedScheduled = true;
        linkedFields.AddRange(fields);
        foreach (var field in fields)
            RecordPlayerSkillEvent(field.Parent, SceneOrdinaryCombatEventKind.Started, -1, 0, null);
        Console.WriteLine($"[{DateTimeOffset.Now:O}] local linked projectiles launched: skill={profile.Definition.SkillId}, "
            + $"parentCast={pending.Plan.CastId}, waves={fields.Count}, speed={profile.ProjectileSpeed}, "
            + $"range={profile.Definition.MaximumRange}, width={profile.Definition.AreaShapeExtent}, "
            + $"cut={pending.NextSlice}, scheduled={pending.Due.TotalSeconds:F3}, observed={elapsed.TotalSeconds:F3}");
    }

    private void AdvanceLinkedDirectionalFlight(LinkedField field, HashSet<ScenePlayerLease> blockedOwners)
    {
        var origin = field.DirectionSource!.Value; var aim = field.DirectionAim!.Value;
        var dx = aim.X - origin.X; var dy = aim.Y - origin.Y;
        var length = MathF.Sqrt(dx * dx + dy * dy);
        var front = Math.Min(field.Profile.Definition.MaximumRange,
            (float)(elapsed - field.LaunchedAt!.Value).TotalSeconds * field.Profile.ProjectileSpeed);
        if (!TryPlayer(field.Parent.Source, out var source)) { linkedFields.Remove(field); return; }
        if (!TryReadLinearBarrier(source, origin, aim, field.Profile.Definition.AreaShapeExtent,
            field.Profile.Definition.MaximumRange, out var lineBarrier, out var lineReason,
            minimumDistance: field.FlightDistance, maximumDistance: front))
        {
            if (lineReason == "effect-participant-reservation-deferred")
            {
                var index = linkedFields.IndexOf(field);
                if (index >= 0) linkedFields[index] = field with { AwaitingAdmission = true };
                blockedOwners.Add(field.Parent.Source);
            }
            else { RecordPlayerSkillFault(field.Parent, lineReason!); linkedFields.Remove(field); }
            return;
        }
        var recipients = actors.Values.Where(v => v.Actor.Kind == SceneActorKind.Biology && v.Actor.IsAlive
            && v.Actor.IsOffensiveTarget && !v.IsMovingInvulnerable && v.Placement?.BodyRadius is { } radius
            && !(field.SharedFlightHits ?? field.FlightHits).Contains(new(v.Actor.ActorId, v.Incarnation))
            && ScenePlayerTargetSkillAreaPolicy.ContainsLine(origin, aim, v.Actor.Position,
                field.Profile.Definition.AreaShapeExtent, field.Profile.Definition.MaximumRange, radius)
            && ((v.Actor.Position.X - origin.X) * dx + (v.Actor.Position.Y - origin.Y) * dy) / length >= field.FlightDistance - radius
            && ((v.Actor.Position.X - origin.X) * dx + (v.Actor.Position.Y - origin.Y) * dy) / length <= front + radius)
            .Select(v => new CombatEffectEntity(v.Actor.ActorId, v.Incarnation)).ToHashSet();
        var excluded = recipients.Where(entity => IsBehindLinearBarrier(lineBarrier, actors[entity.ActorId]))
            .Select(entity => entity.ActorId).ToArray();
        recipients.RemoveWhere(entity => excluded.Contains(entity.ActorId));
        if (recipients.Count != 0)
        {
            if (!TryEnsureCombatEffectOwners(field.Profile.Runtime, recipients, advanceActors: false))
            { RecordPlayerSkillFault(field.Parent, "linked-projectile-recipient-owner-unavailable"); linkedFields.Remove(field); return; }
            if (!ExecuteLinkedField(field, recipients))
            {
                if (rewardAdmissionDeferred || damageTransferAdmissionDeferred)
                {
                    var index = linkedFields.IndexOf(field);
                    if (index >= 0) linkedFields[index] = field with { AwaitingAdmission = true };
                    blockedOwners.Add(field.Parent.Source);
                }
                else linkedFields.Remove(field);
                return;
            }
            Console.WriteLine($"[{DateTimeOffset.Now:O}] local linked projectile impacts: skill={field.Profile.Definition.SkillId}, "
                + $"cast={field.Parent.CastId}, victims={recipients.Count}, distance={front:F3}");
            // Commit succeeds before spending the common radial recipient
            // budget. Deferred or rejected cuts leave every ray retryable.
            field.SharedFlightHits?.UnionWith(recipients);
        }
        RecordLinearBlock(lineBarrier, field.Profile.Definition.SkillId, field.Parent.CastId, 0, excluded, lineBarrier is not null);
        if (lineBarrier is not null || front >= field.Profile.Definition.MaximumRange) { linkedFields.Remove(field); return; }
        var active = linkedFields.IndexOf(field);
        if (active >= 0) linkedFields[active] = field with { FlightDistance = front,
            FlightHits = field.FlightHits.Concat(recipients).ToHashSet(), AwaitingAdmission = false };
    }
}
