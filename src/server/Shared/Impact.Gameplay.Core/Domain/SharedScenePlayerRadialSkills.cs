namespace Impact.Server.Domain;

public sealed partial class SharedSceneInstance
{
    private void LaunchLinkedRadial(LinkedField seed)
    {
        if (!TryPlayer(seed.Parent.Source, out var source) || !source.Actor.IsAlive) return;
        var pattern = seed.Profile.Radial!;
        var center = seed.Position;
        var heading = new ScenePoint(center.X - source.Actor.Position.X, center.Y - source.Actor.Position.Y);
        if (heading.X == 0 && heading.Y == 0) heading = source.FacingDirection;
        var endpoints = pattern.Endpoints(center, heading);
        var definition = seed.Profile.Definition;
        var cast = checked(playerSkillCastId + 1);
        var action = seed.Parent with
        {
            CastId = cast, TriggeredAction = true, TriggeredProjectile = false,
            SourcePosition = center, ActionPosition = center, DirectionalVisualEnd = null,
            RadialPresentation = new(pattern, endpoints),
            SkillOrigin = seed.Parent.SkillOrigin ?? CandidateEffectSkillOrigin.From(seed.Parent.Profile.Definition),
            Profile = seed.Parent.Profile with { Definition = definition, CooldownTenths = 0, LinkedSkill = null,
                CutPresentations = null, Preparation = null, Movement = null, KeepingInterval = null,
                KeepingMaximumDuration = null, KeepingTargets = null, KeepingArea = false, CasterResources = null },
            Result = null, DamageSlices = []
        };
        var commonHits = new HashSet<CombatEffectEntity>();
        // All identities and endpoints are prepared before the first event.
        // Rays sweep by current visual speed to their range bound; original49
        // is not a lifetime. Shared hit de-duplication is a local server policy.
        var fields = endpoints.Select(end => new LinkedField(action, seed.Profile, center,
            TimeSpan.MaxValue, elapsed, 0) { DirectionSource = center, DirectionAim = end,
                LaunchedAt = elapsed, SharedFlightHits = commonHits }).ToArray();
        playerSkillCastId = cast;
        linkedFields.AddRange(fields);
        RecordPlayerSkillEvent(action, SceneOrdinaryCombatEventKind.Started, -1, 0, null);
        Console.WriteLine($"[{DateTimeOffset.Now:O}] local linked radial launched: skill={definition.SkillId}, cast={cast}, "
            + $"rays={pattern.RayCount}, range={pattern.Range}, width={pattern.Width}, speed={pattern.ProjectileSpeed}, "
            + $"spread={pattern.SpreadDegrees}, circular={pattern.CircularDistribution}, candidate=one-recipient-per-child-cast");
    }
}
