using System.Globalization;
using Impact.Server.Domain;

internal static class SceneTestData
{
    // Complete mapped source layout; empty/missing eligibility must not implicitly mean active.
    public static string[] ActiveFields(uint key, uint biologyId, string patrolKey, float x, float y)
    {
        var fields = Enumerable.Repeat("0", 30).ToArray();
        fields[0] = key.ToString(CultureInfo.InvariantCulture);
        fields[1] = biologyId.ToString(CultureInfo.InvariantCulture);
        fields[2] = patrolKey;
        fields[3] = "1";
        fields[5] = x.ToString(CultureInfo.InvariantCulture);
        fields[6] = y.ToString(CultureInfo.InvariantCulture);
        fields[13] = "1";
        fields[27] = "";
        return fields;
    }

    public static SceneBiologyPlacement Placement(uint key, SceneBiologyDefinition definition,
        float x, float y, ScenePatrolDefinition? patrol = null)
    {
        var fields = ActiveFields(key, definition.ClientId, patrol?.ClientKey ?? "-1", x, y);
        return new(fields[0], key, 0, definition.ClientId, fields[2], x, y, definition, patrol,
            fields, null, SceneSpawnDefinition.FromSource(fields, 8));
    }
}
