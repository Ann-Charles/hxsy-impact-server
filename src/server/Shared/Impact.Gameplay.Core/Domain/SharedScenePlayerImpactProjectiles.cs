namespace Impact.Server.Domain;

public sealed partial class SharedSceneInstance
{
    private void LaunchLinkedImpactProjectile(LinkedField seed)
    {
        if (!TryPlayer(seed.Parent.Source, out var source) || !source.Actor.IsAlive) return;
        var origin = source.Actor.Position;
        var aim = seed.Position;
        var dx = aim.X - origin.X; var dy = aim.Y - origin.Y;
        if (dx == 0 && dy == 0)
        {
            dx = source.FacingDirection.X; dy = source.FacingDirection.Y;
            aim = new(origin.X + dx, origin.Y + dy);
        }
        var length = MathF.Sqrt(dx * dx + dy * dy);
        if (!float.IsFinite(length) || length <= 0)
            throw new InvalidDataException("linked-impact-projectile-direction-unavailable");
        var definition = seed.Profile.Definition;
        var action = seed.Parent with
        {
            CastId = checked(++playerSkillCastId), TriggeredAction = true, TriggeredProjectile = true,
            RadialPresentation = null, SourcePosition = origin, ActionPosition = origin,
            DirectionalVisualEnd = new(origin.X + dx / length * definition.MaximumRange,
                origin.Y + dy / length * definition.MaximumRange),
            SkillOrigin = seed.Parent.SkillOrigin ?? CandidateEffectSkillOrigin.From(seed.Parent.Profile.Definition),
            Profile = seed.Parent.Profile with { Definition = definition, CooldownTenths = 0, LinkedSkill = null,
                CutPresentations = null, Preparation = null, Movement = null, KeepingInterval = null,
                KeepingMaximumDuration = null, KeepingTargets = null, KeepingArea = false, CasterResources = null },
            Result = null, DamageSlices = []
        };
        linkedFields.Add(seed with { Parent = action, ExpiresAt = TimeSpan.MaxValue,
            DirectionSource = origin, DirectionAim = aim, LaunchedAt = elapsed });
        RecordPlayerSkillEvent(action, SceneOrdinaryCombatEventKind.Started, -1, 0, null);
        Console.WriteLine($"[{DateTimeOffset.Now:O}] local linked impact projectile launched: skill={definition.SkillId}, "
            + $"parentCast={seed.Parent.CastId}, cast={action.CastId}, target=0x{seed.Parent.TargetActorId:X8}, "
            + $"speed={seed.Profile.ProjectileSpeed}, range={definition.MaximumRange}, width={definition.AreaShapeExtent}, "
            + "candidate=committed-parent-effect-hit");
    }
}
