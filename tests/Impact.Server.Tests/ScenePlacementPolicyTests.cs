using Impact.Server.Domain;

internal static class ScenePlacementPolicyTests
{
    public static void Run()
    {
        var definitionFields = Enumerable.Repeat("", 71).ToArray();
        definitionFields[0] = "95000"; definitionFields[10] = "5";
        var definition = new SceneBiologyDefinition(95000, "No gameplay name inference", null, "2", definitionFields);
        var source = Enumerable.Repeat("0", 30).ToArray();
        source[0] = "9001"; source[1] = "95000"; source[2] = "123"; source[3] = "4";
        source[5] = "321"; source[6] = "456"; source[13] = "1"; source[14] = "M001";
        source[15] = ""; source[27] = "";
        var routeFields = Enumerable.Repeat("0", 115).ToArray();
        routeFields[0] = "123"; routeFields[1] = "300"; routeFields[2] = "400";
        routeFields[8] = "320"; routeFields[9] = "420"; routeFields[113] = "3";
        var route = new ScenePatrolDefinition("123", 123, 700, routeFields, null);

        SceneBiologyPlacement Placement(string[] fields, SceneBiologyDefinition? template = null,
            ScenePatrolDefinition? patrol = null, int? version = 8) => new("9001", 9001, 800,
                95000, "123", 321, 456, template ?? definition, patrol ?? route, fields, null,
                SceneSpawnDefinition.FromSource(fields, version));
        var basic = Placement(source);
        var decision = ScenePlacementPolicy.Evaluate(basic);
        Require(decision.SpawnEligible && decision.PatrolEligible
            && decision.SpawnDisposition == SceneSpawnDisposition.BasicPlacement,
            "A valid ordinary initial monster placement did not enable the patrol candidate.");
        Require(basic.SpawnDefinition!.MaximumAmount == 4 && basic.SpawnDefinition.RebornSeconds == 0,
            "Source quantity and rebirth candidates were lost or replaced with one-actor policy values.");

        foreach (var type in new[] { "2", "3", "4", "6", "13", "bad", "14" })
        {
            var copy = (string[])definitionFields.Clone(); copy[10] = type;
            var template = definition with { RawFields = copy };
            var fixedDecision = ScenePlacementPolicy.Evaluate(Placement(source, template));
            Require(fixedDecision.SpawnEligible && !fixedDecision.PatrolEligible,
                "An object/NPC/unknown type started moving merely because it has a route or offensive-target bit.");
        }
        var npc = (string[])definitionFields.Clone(); npc[10] = "3";
        var hooks = (string[])source.Clone(); hooks[27] = "821;824"; hooks[28] = "1";
        Require(ScenePlacementPolicy.Evaluate(Placement(hooks, definition with { RawFields = npc })).SpawnEligible,
            "Interaction/event hooks were incorrectly treated as conditional birth and removed an ordinary NPC.");

        var inactive = (string[])source.Clone(); inactive[13] = "0";
        Require(ScenePlacementPolicy.Evaluate(Placement(inactive)).SpawnDisposition == SceneSpawnDisposition.InitiallyInactive,
            "An event-activated placement became a permanent initial actor.");
        foreach (var column in new[] { 17, 18, 19, 20, 21, 22, 30 })
        {
            var conditional = (string[])source.Clone(); conditional[column - 1] = "12345";
            var result = ScenePlacementPolicy.Evaluate(Placement(conditional));
            Require(!result.SpawnEligible && !result.PatrolEligible
                && result.SpawnDisposition == SceneSpawnDisposition.EligibilityConditionUnimplemented
                && Placement(conditional).SpawnDefinition!.UnsupportedEligibilityColumns.SequenceEqual([column]),
                "An unsupported eligibility condition silently became unconditional birth or lost its source ordinal.");
        }
        var timed = (string[])source.Clone(); timed[12] = "5";
        Require(ScenePlacementPolicy.Evaluate(Placement(timed)).SpawnDisposition == SceneSpawnDisposition.TimedLifetimeUnimplemented,
            "A timed actor became permanent when the lifetime consumer is unavailable.");
        foreach (var value in new[] { "", "2", "-1", " 1 ", "2147483648" })
        {
            var invalid = (string[])source.Clone(); invalid[13] = value;
            Require(!ScenePlacementPolicy.Evaluate(Placement(invalid)).SpawnEligible,
                "Malformed or unimplemented activation state was accepted.");
        }
        Require(!ScenePlacementPolicy.Evaluate(Placement(source, version: null)).SpawnEligible
            && !ScenePlacementPolicy.Evaluate(Placement(source[..7])).SpawnEligible
            && !ScenePlacementPolicy.Evaluate(Placement(source, version: 9)).SpawnEligible,
            "Missing, short or unknown scene layouts were guessed into the current birth contract.");
        Require(ScenePlacementPolicy.Evaluate(Placement(source[..29], version: 6)).SpawnEligible
            && ScenePlacementPolicy.Evaluate(Placement(source[..29], version: 7)).SpawnEligible,
            "Mapped V6/V7 rows were shifted or required the V8-only column 30.");
        foreach (var mode in Enumerable.Range(0, 7))
        {
            var supportedRoute = (string[])routeFields.Clone(); supportedRoute[113] = mode.ToString();
            Require(ScenePlacementPolicy.Evaluate(Placement(source, patrol: route with { RawFields = supportedRoute })).PatrolEligible,
                "A mapped patrol mode was withheld.");
        }
        var unsupportedRoute = (string[])routeFields.Clone(); unsupportedRoute[113] = "7";
        Require(!ScenePlacementPolicy.Evaluate(Placement(source, patrol: route with { RawFields = unsupportedRoute })).PatrolEligible,
            "An unsupported route mode started the local cyclic patrol.");
        var singleSlot = (string[])routeFields.Clone(); singleSlot[8] = singleSlot[9] = "0";
        Require(ScenePlacementPolicy.Evaluate(Placement(source, patrol: route with { RawFields = singleSlot })).PatrolEligible,
            "An ordinary single-slot route or a zero player lookup gate suppressed patrol permission.");
        foreach (var (columnIndex, value) in new[] { (6, "1"), (7, "2") })
        {
            var unsupportedConsumer = (string[])routeFields.Clone(); unsupportedConsumer[columnIndex] = value;
            var result = ScenePlacementPolicy.Evaluate(Placement(source, patrol: route with { RawFields = unsupportedConsumer }));
            Require(result.SpawnEligible && result.PatrolEligible,
                "Pending events or retained-speed selectors suppressed valid movement.");
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
