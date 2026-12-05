using System.Globalization;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

public sealed record ClientAiMovementLookup(CandidateAiMovementDefinition? Definition,
    SceneLoadIssueKind? IssueKind, string? Detail);

// Current source ordinals and IDs come from the existing hash-checked reference.
// .58 parser 0x141238660 confirms the prefix types. V15 supplies candidate
// business meanings, not a recovered Impact AI algorithm. No database writes.
public sealed class ClientAiMovementCatalog(ClientResourceCatalog resources)
{
    public ClientAiMovementLookup Get(uint aiClientId)
        => Get(aiClientId, stationaryOnly: false);

    // Static owned emitters have no walk/run timeline. Retain their complete
    // current AI row for phase/birth qualification without turning zero into a
    // fabricated movement speed or publishing it as an ordinary moving AI.
    internal ClientAiMovementLookup GetStationaryOwned(uint aiClientId)
        => Get(aiClientId, stationaryOnly: true);

    // A finite nonattacking effect emitter does not install movement AI. Its
    // current walk/run values still need explicit finite nonnegative parsing;
    // retaining nonzero template speeds does not create a moving controller.
    internal ClientAiMovementLookup GetFixedEmitter(uint aiClientId)
        => Get(aiClientId, stationaryOnly: false, fixedEmitter: true);

    private ClientAiMovementLookup Get(uint aiClientId, bool stationaryOnly, bool fixedEmitter = false)
    {
        var source = resources.GetSourceInfo("C_Ai.ini");
        if (source is null)
            return Missing(SceneLoadIssueKind.MissingAiMovementSource,
                "C_Ai.ini is absent; candidate movement parameters use the local policy fallback.");
        if (source.Version != "V.3" || source.ColumnCount != 48 || source.Sha256 != ClientAiFieldEvidence.SourceSha256)
            return Missing(SceneLoadIssueKind.UnsupportedAiMovementLayout,
                $"C_Ai.ini layout {source.Version}/{source.ColumnCount} is unsupported; expected the current V.3/48-column source.");
        var rows = resources.GetByClientId(source.Name, aiClientId);
        if (rows.Count == 0)
            return Missing(SceneLoadIssueKind.MissingAiMovementDefinition,
                $"C_Ai.ini has no row for original AI client ID {aiClientId}; candidate movement parameters use the local policy fallback.");
        if (rows.Count != 1)
            return Missing(SceneLoadIssueKind.AmbiguousAiMovementDefinition,
                $"C_Ai.ini original AI client ID {aiClientId} matches {rows.Count} rows; candidate movement parameters were omitted.");
        var row = rows[0];
        if (row.Fields.Length != 48 || row.ClientId != aiClientId || row.Fields[0] != row.ClientKey)
            return Missing(SceneLoadIssueKind.UnsupportedAiMovementLayout,
                $"C_Ai.ini client ID {aiClientId}, source row {row.SourceRow}, has a different record layout or source identity.");
        if (!(fixedEmitter ? ExplicitNonnegativeFloat(row.Fields[3], out var walk)
                : stationaryOnly ? ExplicitZeroFloat(row.Fields[3], out walk) : PositiveFloat(row.Fields[3], out walk))
            || !(fixedEmitter ? ExplicitNonnegativeFloat(row.Fields[6], out var run)
                : stationaryOnly ? ExplicitZeroFloat(row.Fields[6], out run) : PositiveFloat(row.Fields[6], out run)))
            return Missing(SceneLoadIssueKind.InvalidAiMovementSpeed,
                $"C_Ai.ini client ID {aiClientId}, source row {row.SourceRow}, requires {(fixedEmitter ? "explicit finite nonnegative retained emitter speeds" : stationaryOnly ? "explicit finite zero stationary speeds" : "positive finite candidate floats with finite current wire scaling (x100)")} in column 4 ('{row.Fields[3]}') and column 7 ('{row.Fields[6]}'); no movement speed is substituted.");
        var movement = new CandidateAiMovementDefinition(aiClientId, walk, run, row.ClientKey, row.SourceRow,
            source.Name, source.Version, source.Sha256, Array.AsReadOnly(row.Fields));
        var roamChanceOk = Byte(row.Fields[1], out var roamChance);
        var roamRangeOk = NonnegativeFloat(row.Fields[2], out var roamRange);
        var scanChanceOk = Byte(row.Fields[4], out var scanChance);
        var searchRadiusOk = NonnegativeFloat(row.Fields[5], out var searchRadius);
        var guardRadiusOk = NonnegativeFloat(row.Fields[7], out var guardRadius);
        var field9Ok = Byte(row.Fields[8], out var field9);
        var field10Ok = Byte(row.Fields[9], out var field10);
        if (!roamChanceOk || !roamRangeOk || !scanChanceOk || !searchRadiusOk || !guardRadiusOk || !field9Ok || !field10Ok)
            return new(movement, SceneLoadIssueKind.InvalidAiRuntimeDefinition,
                $"C_Ai.ini client ID {aiClientId}, client key '{row.ClientKey}', source row {row.SourceRow}, requires byte columns 2 ('{row.Fields[1]}'), 5 ('{row.Fields[4]}'), 9 ('{row.Fields[8]}'), 10 ('{row.Fields[9]}') and finite nonnegative float columns 3 ('{row.Fields[2]}'), 6 ('{row.Fields[5]}'), 8 ('{row.Fields[7]}'); exact empty floats retain native zero. Candidate runtime parameters were omitted; valid Walk/Run remains available.");
        var runtime = new CandidateAiRuntimeDefinition(aiClientId, roamChance, roamRange,
            row.Fields[2].Length == 0, scanChance, searchRadius, row.Fields[5].Length == 0,
            guardRadius, row.Fields[7].Length == 0, field9, field10, row.ClientKey, row.SourceRow,
            source.Name, source.Version, source.Sha256, movement.RawFields);
        var thresholds = new sbyte[3];
        for (var group = 0; group < thresholds.Length; group++)
        {
            if (!Byte(row.Fields[10 + group * 10], out var threshold))
                return new(movement with { Runtime = runtime }, SceneLoadIssueKind.InvalidAiRuntimeDefinition,
                    $"C_Ai.ini client ID {aiClientId}, source row {row.SourceRow}: invalid phase BYTE at original{11 + group * 10}; keep-distance phase qualification unavailable.");
            thresholds[group] = unchecked((sbyte)threshold);
        }
        runtime = runtime with { PhaseHpThresholds = Array.AsReadOnly(thresholds) };
        return new(movement with { Runtime = runtime }, null, null);
    }

    private static ClientAiMovementLookup Missing(SceneLoadIssueKind kind, string detail) => new(null, kind, detail);

    private static bool Byte(string value, out byte result)
    {
        // Current integer helper returns zero for empty input; the AI reader
        // stores the low BYTE of uint32. Do not discard a whole runtime for
        // empty optional slots or widen signed chance interpretation here.
        result = 0;
        if (value.Length == 0) return true;
        if (!uint.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var raw)) return false;
        result = unchecked((byte)raw);
        return true;
    }

    private static bool NonnegativeFloat(string value, out float result)
    {
        // Current helper 0x141291A30 -> CRT status7 -> 0x140204F8A stores
        // zero for an empty token. Nonempty malformed input remains a local rejection.
        if (value.Length == 0) { result = 0; return true; }
        return float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out result)
            && float.IsFinite(result) && result >= 0;
    }

    private static bool PositiveFloat(string value, out float result) =>
        float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out result)
        // Current S57191 key2 carries float speed x100; this is an encoding
        // bound, not a recovered V15 or Impact gameplay speed limit.
        && float.IsFinite(result) && result > 0 && float.IsFinite(result * 100);

    private static bool ExplicitZeroFloat(string value, out float result) =>
        float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out result)
        && float.IsFinite(result) && result == 0;

    private static bool ExplicitNonnegativeFloat(string value, out float result) =>
        float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out result)
        && float.IsFinite(result) && result >= 0 && float.IsFinite(result * 100);
}
