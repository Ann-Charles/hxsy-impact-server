using Impact.Server.Domain;

internal static class CandidateSceneGeneratorProfileTests
{
    public static void Run()
    {
        var source = Placement();
        var profile = CandidateSceneGeneratorProfile.Create(source);
        Require(profile is { MaxAmount: 2, RebornSeconds: 3, InitiallyEnabled: true }
            && profile.Slots.Select(slot => slot.SourceSlot).SequenceEqual([0, 2, 4])
            && profile.Slots[0].Position == profile.Slots[1].Position,
            "Fixed generation lost source identity, duplicate points or population inputs.");
        var typed = CandidateSceneGeneratorProfile.ReadPoints(source.Patrol!);
        Require(typed is { Count: 3 } && typed.All(point => point.RangeRaw == 0),
            "Current float range was not retained independently of event data.");

        foreach (var column in new[] { 10, 11, 12, 13, 17, 18, 19, 20, 21, 22, 23, 24, 25, 26, 27, 28, 29, 30 })
        {
            Require(CandidateSceneGeneratorProfile.Create(Change(source, column, "1")) is null,
                $"Unimplemented source column{column} became an unconditional generator.");
        }
        foreach (var value in new[] { "", "0", "-1", "2147483648", "1.5", " 2 " })
            Require(CandidateSceneGeneratorProfile.Create(Change(source, 4, value)) is null,
                "Invalid population maximum was accepted or truncated.");
        var abovePoints = CandidateSceneGeneratorProfile.Create(Change(source, 4, "4"));
        Require(abovePoints is { MaxAmount: 4, Slots.Count: 3 },
            "A configured maximum above point capacity rejected the entire mode3 generator.");
        var bounded = new CandidateSceneGenerator(abovePoints!, TimeSpan.Zero);
        var initial = bounded.Advance(TimeSpan.Zero, _ => true);
        Require(initial.Count == 3 && bounded.State is { CurrentAmount: 3, NextDueAt: null },
            "Mode3 exceeded available points or retained a full-point initial event.");
        Require(bounded.Complete(initial[0], SceneGeneratorCompletionReason.Death, TimeSpan.FromSeconds(1))
            && bounded.State.NextDueAt == TimeSpan.FromSeconds(4)
            && bounded.Advance(TimeSpan.FromSeconds(3), _ => true).Count == 0
            && bounded.Advance(TimeSpan.FromSeconds(4), _ => true).Count == 1,
            "Released point did not refill once after the configured death-report delay.");
        Require(CandidateSceneGeneratorProfile.Create(Change(source, 4, "3"))?.MaxAmount == 3,
            "Maximum equal to retained point capacity was rejected.");
        foreach (var value in new[] { "-1", "2147483648", "1.5", "" })
            Require(CandidateSceneGeneratorProfile.Create(Change(source, 5, value)) is null,
                "Invalid rebirth delay became a local timer.");
        Require(CandidateSceneGeneratorProfile.Create(Change(source, 5, "0"))?.RebornSeconds == 0,
            "Native zero rebirth input was silently replaced with a positive delay.");

        foreach (var (column, value) in new[] { (5, "-1"), (5, "NaN"),
                     (7, "1"), (8, "2"), (4, "1"), (2, "NaN"), (3, "Infinity"), (2, "4096") })
            Require(CandidateSceneGeneratorProfile.Create(PatrolChange(source, column, value)) is null,
                $"Unsupported/invalid patrol source column{column} was used for fixed generation.");
        var positiveRange = CandidateSceneGeneratorProfile.ReadPoints(PatrolChange(source, 5, "0.5").Patrol!);
        Require(positiveRange is { Count: 3 } && positiveRange[0].RangeRaw == .5f,
            "A fractional current range was truncated to the old Mission short layout.");
        foreach (var range in new[] { "0.5", "2", "13" })
        {
            var ranged = CandidateSceneGeneratorProfile.Create(PatrolChange(source, 5, range));
            Require(ranged is { MaxAmount: 2 } && ranged.Slots[0].Position == profile!.Slots[0].Position
                && ranged.Slots[0].RangeRaw == float.Parse(range, System.Globalization.CultureInfo.InvariantCulture),
                "A nonnegative range suppressed population or lost its source center/raw range.");
        }
        Require(CandidateSceneGeneratorProfile.Create(PatrolChange(source, 6, "0")) is not null,
            "The player map lookup gate was incorrectly applied to generator permission.");
        Require(CandidateSceneGeneratorProfile.Create(PatrolChange(source, 5, "")) is not null,
            "An exact empty current float did not preserve native zero.");
        foreach (var value in new[] { "0", "1", "4", "bad" })
            Require(CandidateSceneGeneratorProfile.Create(PatrolChange(source, 114, value)) is null,
                "An unsupported mode entered the mode3 population state machine.");
        var single = PatrolChange(Change(source, 4, "1"), 114, "2");
        Require(CandidateSceneGeneratorProfile.Create(single) is { MaxAmount: 1, Slots.Count: 3, BirthPointMode: 2 },
            "Mode2 lost the current source point vector.");
        Require(CandidateSceneGeneratorProfile.Create(Change(single, 4, "4")) is { MaxAmount: 4, BirthPointMode: 2 },
            "Mode2 incorrectly limited population to distinct point count.");
        foreach (var type in new[] { "2", "3" })
        {
            var fields = single.Definition.RawFields.ToArray(); fields[10] = type;
            var tool = single with { Definition = single.Definition with { RawFields = fields } };
            Require(CandidateSceneGeneratorProfile.Create(tool, allowToolTargets: true) is { BirthPointMode: 2, Slots.Count: 3 }
                && CandidateSceneGeneratorProfile.Create(tool) is null,
                "Mode2 tool objects lost the common source qualification or ordinary-only boundary.");
        }
        Require(CandidateSceneGeneratorProfile.Create(PatrolChange(single, 114, "0")) is { Slots.Count: 1 } atPlacement
            && atPlacement.Slots[0].Position == new ScenePoint(single.X, single.Y),
            "Other ordinary patrol modes lost the qualified fixed birth policy.");
        Require(CandidateSceneGeneratorProfile.Create(PatrolChange(single, 114, "7")) is null,
            "An unmapped patrol mode acquired a replenishment timer.");
        Require(CandidateSceneGeneratorProfile.Create(PatrolChange(source, 115, "unknown")) is null,
            "Unknown patrol tail behavior was silently discarded.");

        foreach (var type in new[] { "2", "3", "14", "bad" })
        {
            var fields = source.Definition.RawFields.ToArray(); fields[10] = type;
            Require(CandidateSceneGeneratorProfile.Create(source with
            { Definition = source.Definition with { RawFields = fields } }) is null,
                "A stationary object/NPC or unknown type entered ordinary population generation.");
        }
        Require(CandidateSceneGeneratorProfile.Create(source with { ClientId = 999 }) is null
            && CandidateSceneGeneratorProfile.Create(source with { PatrolClientKey = "999" }) is null
            && CandidateSceneGeneratorProfile.Create(source with { X = -1 }) is null
            && CandidateSceneGeneratorProfile.Create(source with { Patrol = null }) is null,
            "Source key, placement position or missing route mismatch was accepted.");
        Require(CandidateSceneGeneratorProfile.Create(source with
        { SpawnDefinition = SceneSpawnDefinition.FromSource(source.RawFields, 9) }) is null,
            "An unknown scene layout was guessed into the mapped source contract.");
        Require(CandidateSceneGeneratorProfile.Create(source with
        { SpawnDefinition = source.SpawnDefinition! with { MaximumAmount = 1 } }) is null,
            "A stale derived population record overrode current raw source data.");
        foreach (var version in new[] { 6, 7 })
        {
            var fields = source.RawFields.Take(29).ToArray();
            Require(CandidateSceneGeneratorProfile.Create(source with
            { RawFields = fields, SpawnDefinition = SceneSpawnDefinition.FromSource(fields, version) }) is not null,
                "A mapped V6/V7 layout required the V8-only last column.");
        }
    }

    private static SceneBiologyPlacement Placement()
    {
        var biology = Enumerable.Repeat("", 71).ToArray(); biology[0] = "95000"; biology[10] = "5";
        var definition = new SceneBiologyDefinition(95000, "Generator fixture", null, "2", biology);
        var raw = Enumerable.Repeat("0", 30).ToArray();
        raw[0] = "9001"; raw[1] = "95000"; raw[2] = "123"; raw[3] = "2"; raw[4] = "3";
        raw[5] = "321"; raw[6] = "456"; raw[13] = "1"; raw[14] = "M001"; raw[15] = ""; raw[27] = "";
        var patrol = Enumerable.Repeat("0", 115).ToArray(); patrol[0] = "123";
        foreach (var slot in new[] { 0, 2, 4 })
        { patrol[1 + 7 * slot] = slot == 4 ? "320" : "300"; patrol[2 + 7 * slot] = "400"; }
        patrol[113] = "3"; patrol[114] = "";
        return new("9001", 9001, 800, 95000, "123", 321, 456, definition,
            new("123", 123, 700, patrol, null), raw, null, SceneSpawnDefinition.FromSource(raw, 8));
    }

    private static SceneBiologyPlacement Change(SceneBiologyPlacement source, int column, string value)
    {
        var raw = source.RawFields.ToArray(); raw[column - 1] = value;
        return source with { RawFields = raw, SpawnDefinition = SceneSpawnDefinition.FromSource(raw, 8) };
    }

    private static SceneBiologyPlacement PatrolChange(SceneBiologyPlacement source, int column, string value)
    {
        var raw = source.Patrol!.RawFields.ToArray(); raw[column - 1] = value;
        return source with { Patrol = source.Patrol with { RawFields = raw } };
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
