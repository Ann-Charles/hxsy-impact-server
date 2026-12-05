using Impact.Server.Domain;
using Impact.Server.Hosting;

internal static class LocalSceneInteractionTests
{
    public static Task Run()
    {
        var monster = Definition(40325, "1", "5");
        var npc = Definition(15791, "2", "3");
        var interactable = Definition(40334, "5", "2");
        var unknown = Definition(23051, "1", "4");
        Require(LocalSceneInteraction.FromDefinition(monster) == new LocalSceneInteraction(5, 0x80000003),
            "Monster interaction came from presentation category rather than source column 11");
        Require(LocalSceneInteraction.FromDefinition(npc) == new LocalSceneInteraction(3, 0x80000002),
            "NPCs were marked as offensive targets by their presentation category");
        var objectInteraction = LocalSceneInteraction.FromDefinition(interactable);
        Require(objectInteraction.Type == 2 && objectInteraction.IsOffensiveTarget,
            "Attackable objects lost their distinct interaction type");
        Require(LocalSceneInteraction.FromDefinition(unknown) == new LocalSceneInteraction(4, 0),
            "Unverified type was changed into a monster or enabled for offensive targeting");
        foreach (var invalid in new[] { "", "-1", "NaN", "4294967296", "0x5" })
            Require(LocalSceneInteraction.FromDefinition(Definition(1, "2", invalid)) == default,
                "Invalid interaction source enabled an offensive target");
        Require(LocalSceneInteraction.FromDefinition(new(1, "", null, "2", ["1", "M025020"])) == default,
            "A short definition inferred hostility from its category");

        var map = new SceneMapData(2, "Synthetic", "S002",
            new[] { monster, npc, interactable, unknown }.Select((definition, index) =>
                SceneTestData.Placement((uint)(index + 1), definition, 10, 20)).ToArray(), [], []);
        var scene = ZoneSceneRuntime.CreateSharedScene(map);
        Require(scene.PlacementCount == 4 && scene.OffensiveTargetPlacementCount == 2,
            "Runtime failed to retain separate attackable and nonattackable placements");
        return MonsterRewardSourceTests.Run();
    }

    private static SceneBiologyDefinition Definition(uint id, string category, string type)
    {
        var fields = Enumerable.Repeat("", 71).ToArray();
        fields[0] = id.ToString(); fields[1] = "M025020";
        fields[6] = category; fields[10] = type;
        return new(id, "Synthetic", null, category, fields);
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }
}
