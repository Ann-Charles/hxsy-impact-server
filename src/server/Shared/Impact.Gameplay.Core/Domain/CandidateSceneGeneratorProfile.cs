using System.Globalization;

namespace Impact.Server.Domain;

// Current .58 V5 patrol source columns 2/3/5 are float32 XY/range inputs.
// Range is a MissionServer V15 business candidate, not a confirmed Impact
// collision radius. Keep it separate from source column7's event candidate.
public sealed record CandidateSceneGeneratorPoint(int SourceSlot, ScenePoint Position, float RangeRaw);

public static class CandidateSceneGeneratorProfile
{
    // Fixed source centers are an explicit local policy for all valid nonnegative
    // ranges. Retain range inputs without inventing random offsets or claiming
    // terrain/collision validation, which is also required for range0 in V15.
    public static SceneGeneratorProfile? Create(SceneBiologyPlacement source, bool allowToolTargets = false,
        SceneGeneratorLifecycle? lifecycle = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        var fields = source.RawFields;
        var spawn = source.SpawnDefinition;
        if (spawn is null || !spawn.SupportsLayout || fields.Count != spawn.SourceFieldCount
            || !(ScenePlacementPolicy.Evaluate(source).SpawnEligible || lifecycle is not null
                && spawn.UnsupportedEligibilityColumns.All(column => column == 30 && lifecycle.BirthEffects.Count > 0
                    || column is 17 or 18 && lifecycle.BirthPresentation is not null) || lifecycle is not null
                && ScenePlacementPolicy.Evaluate(source).SpawnDisposition is SceneSpawnDisposition.InitiallyInactive or SceneSpawnDisposition.TimedLifetimeUnimplemented)
            || !SupportedInteraction(LocalSceneInteraction.FromDefinition(source.Definition).Type, allowToolTargets)
            || !SceneBiologyDefinition.SupportsTemplateLevel(source.BiologyClientId)
            || source.Definition.ClientId != source.BiologyClientId
            || !UInt(fields[0], out var placementId) || placementId == 0 || source.ClientId != placementId
            || source.ClientKey != fields[0]
            || !UInt(fields[1], out var biologyId) || biologyId != source.BiologyClientId
            || fields[2] != source.PatrolClientKey
            || !UInt(fields[3], out var maximum) || maximum is 0 or > (uint)short.MaxValue
            || !UInt(fields[4], out var reborn) || reborn > int.MaxValue
            || spawn.MaximumAmount != (int)maximum || spawn.RebornSeconds != (int)reborn
            || !UInt(fields[13], out var activation) || activation > 1 || lifecycle is null && activation != 1
            || !WirePosition(new(source.X, source.Y))) return null;

        // Calendar/eligibility and unknown columns23..26 remain strict. Known
        // hook references may be retained as unqualified event sources; they
        // do not erase an independently qualified population controller.
        int[] unsupported = fields.Count == 30
            ? [10, 11, 12, 13, 17, 18, 19, 20, 21, 22, 23, 24, 25, 26, 27, 28, 29, 30]
            : [10, 11, 12, 13, 17, 18, 19, 20, 21, 22, 23, 24, 25, 26, 27, 28, 29];
        if (unsupported.Any(column => !(lifecycle is not null && (column is 10 or 13 || lifecycle.Hooks.ContainsKey(column) || lifecycle.DeferredHooks.ContainsKey(column)
                || column is 28 or 29 && (lifecycle.IdleMotion is not null || lifecycle.DeferredHooks.ContainsKey(28))
                || column is 17 or 18 && lifecycle.BirthPresentation is not null
                || column == 30 && lifecycle.BirthEffects.Count > 0)) && !EmptyZero(fields[column - 1]))) return null;
        if (lifecycle is not null && (!allowToolTargets || !UInt(fields[9], out var deathEvent) || deathEvent != lifecycle.DeathEventRaw
            || !UInt(fields[12], out var lifetime) || lifetime != lifecycle.LifetimeSeconds)) return null;

        var patrol = source.Patrol;
        if (patrol is null)
        {
            if (source.PatrolClientKey is not ("" or "0" or "-1") || maximum != 1) return null;
            return new(1, (int)reborn, activation == 1,
                Array.AsReadOnly(new[] { new SceneGeneratorSlot(0, new(source.X, source.Y)) }));
        }
        if (patrol.ClientKey != source.PatrolClientKey
            || !UInt(patrol.ClientKey, out var patrolId) || patrol.ClientId != patrolId
            || patrol.RawFields.Count != 115 || patrol.RawFields[0] != patrol.ClientKey
            || !UInt(patrol.RawFields[113], out var mode) || mode > 6
            || patrol.RawFields[114].Length != 0) return null;
        if (lifecycle?.NonCombatScriptActor == true)
        {
            // Explicit script actors retain birth XY; map-lookup route points
            // cannot opt them into autonomous initial movement.
            var scriptRoute = LocalScenePatrol.ReadRoute(patrol);
            if (maximum != 1 || LocalSceneInteraction.FromDefinition(source.Definition) is not { Type: 3 or 4, IsOffensiveTarget: false }
                || !LocalScenePatrol.SupportsPatrol(scriptRoute)
                || scriptRoute!.Slots.Any(slot => !WirePosition(slot.Position) || slot.WalkRunMode is not (0 or 1))) return null;
            return new(1, (int)reborn, activation == 1, [new SceneGeneratorSlot(0, new(source.X, source.Y))]);
        }
        // Mode2 selects a random birth point with replacement; mode3 selects
        // a free point. These Mission responsibilities are separate from Zone
        // route movement. Other modes retain the qualified local fixed policy.
        // A qualified
        // single ordinary actor respawns at placement XY; do not interpret its
        // patrol targets as additional population slots. NPC mode4 still needs
        // the existing complete event/lifetime qualification.
        if (mode is not (2 or 3))
        {
            var route = LocalScenePatrol.ReadRoute(patrol);
            var ordinary = LocalSceneInteraction.FromDefinition(source.Definition).Type == 5;
            if (maximum != 1 || !LocalScenePatrol.SupportsPatrol(route)
                || !(ordinary && ReadPoints(patrol) is { Count: > 0 }
                    || mode == 4 && lifecycle?.Patrol is { } qualified && route!.Slots.SequenceEqual(qualified.Slots))
                || route!.Slots.Any(slot => !WirePosition(slot.Position) || slot.WalkRunMode is not (0 or 1))) return null;
            return new(1, (int)reborn, activation == 1,
                Array.AsReadOnly(new[] { new SceneGeneratorSlot(0, new(source.X, source.Y)) }));
        }
        var points = ReadPoints(patrol);
        // V15 mode3 stops on no free point. Capacity larger than the point vector
        // is valid: birth at available points, then refill a released point after
        // the configured death-report delay. Do not reject the entire generator.
        if (points is null || points.Count == 0) return null;

        var slots = points.Select(point => new SceneGeneratorSlot(point.SourceSlot, point.Position, point.RangeRaw)).ToArray();
        return new((int)maximum, (int)reborn, activation == 1, Array.AsReadOnly(slots)) { BirthPointMode = (int)mode };
    }

    private static bool SupportedInteraction(uint type, bool allowToolTargets) => type == 5 || allowToolTargets && type is 2 or 3 or 4;

    // Preserve all retained source slots and duplicate XY. The state machine's
    // compressed point index is its own list index, never a replacement source ID.
    public static IReadOnlyList<CandidateSceneGeneratorPoint>? ReadPoints(ScenePatrolDefinition patrol, bool allowEvents = false)
    {
        ArgumentNullException.ThrowIfNull(patrol);
        if (patrol.RawFields.Count != 115) return null;
        var result = new List<CandidateSceneGeneratorPoint>();
        for (var index = 0; index < 16; index++)
        {
            var start = 1 + 7 * index;
            if (!Float(patrol.RawFields[start], out var x) || !Float(patrol.RawFields[start + 1], out var y))
                return null;
            if (x <= 0 && y <= 0) continue; // Current native point-vector admission.
            var position = new ScenePoint(x, y);
            if (!WirePosition(position) || x <= 0 || y <= 0
                || !Float(patrol.RawFields[start + 2], out var field4) || field4 != 0
                || !Float(patrol.RawFields[start + 3], out var range) || range < 0
                || !Float(patrol.RawFields[start + 4], out _)
                || !Float(patrol.RawFields[start + 5], out var eventRaw)
                || (!allowEvents && eventRaw != 0) || eventRaw < 0 || eventRaw != MathF.Truncate(eventRaw) || eventRaw > uint.MaxValue
                || !UInt(patrol.RawFields[start + 6], out var walkRun) || walkRun > 1) return null;
            result.Add(new(index, position, range));
        }
        return result.AsReadOnly();
    }

    private static bool UInt(string raw, out uint value) => uint.TryParse(raw, NumberStyles.None,
        CultureInfo.InvariantCulture, out value);

    private static bool EmptyZero(string raw) => raw.Length == 0 || (UInt(raw, out var value) && value == 0);

    private static bool Float(string raw, out float value)
    {
        value = 0;
        // The current float reader maps an exact empty token to native zero.
        return raw.Length == 0 || (float.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture,
            out value) && float.IsFinite(value));
    }

    private static bool WirePosition(ScenePoint point) => float.IsFinite(point.X) && float.IsFinite(point.Y)
        && point.X >= 0 && point.Y >= 0 && point.X <= ushort.MaxValue / 16f && point.Y <= ushort.MaxValue / 16f;
}
