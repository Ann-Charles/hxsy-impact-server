using System.Globalization;

namespace Impact.Server.Domain;

public readonly record struct SceneModelAppearance(uint PictureId, float Scale);

public static class LocalSceneAppearance
{
    // .58 C_Biology reader 0x14120F780: column 2 is a semicolon-separated picture list.
    // 0x14120FA26 reads after the prefix; 0x14120FA41 adds 1,000,000 for prefix N.
    // Selecting the first understood entry is local policy, without variant randomization.
    public static uint? PictureId(SceneBiologyDefinition definition) => SelectModel(definition)?.PictureId;

    public static SceneModelAppearance? SelectModel(SceneBiologyDefinition definition)
    {
        if (definition.RawFields.Count < 2) return null;
        foreach (var token in definition.RawFields[1].Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            if (token.Length < 2 || token[0] is not ('M' or 'N')) continue;
            var suffix = token.IndexOf('$');
            ushort percent = 100;
            // Current reader splits '$' into a parallel WORD vector and uses
            //100 when absent. Percent-to-wire scale is the explicit local
            // mapping; keep it paired with the selected picture candidate.
            if (suffix >= 0 && (!ushort.TryParse(token.AsSpan(suffix + 1), NumberStyles.None,
                    CultureInfo.InvariantCulture, out percent) || percent == 0)) continue;
            var digits = token.AsSpan(1, (suffix < 0 ? token.Length : suffix) - 1);
            if (!uint.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var value)
                || value == 0) continue;
            var result = (ulong)value + (token[0] == 'N' ? 1_000_000UL : 0);
            if (result <= uint.MaxValue) return new((uint)result, percent / 100f);
        }
        return null;
    }
}
