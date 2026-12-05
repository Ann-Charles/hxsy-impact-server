using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace Impact.Server.Domain;

// Current parser 14120FF29 stores original C_Biology column23 as DWORD+280.
// Dodge is the separately established V15 template meaning (94ACA0/94AF10),
// used here as an explicit empty-effects candidate, never a missing-value zero.
public sealed record SceneBiologyPlayerCombatProfile(CandidatePlayerMeleeTarget Attributes,
    uint DodgeRaw, bool DodgeWasEmpty, uint BiologyClientId, string SourceSha256)
{
    public float? BodyRadius { get; init; }
    public CandidateBiologyAttributes? TemplateAttributes { get; init; }

    public static float? GetBodyRadius(SceneBiologyDefinition definition) =>
        definition.CandidateModelBounds is { Kind: ModelBoundsKind.Biology } bounds
        && float.IsFinite(bounds.CandidateRadius) && bounds.CandidateRadius >= 0
            ? bounds.CandidateRadius : null;

    public static bool TryCreate(SceneBiologyDefinition definition,
        [NotNullWhen(true)] out SceneBiologyPlayerCombatProfile? profile, out string? reason)
    {
        ArgumentNullException.ThrowIfNull(definition);
        profile = null;
        reason = "Current ordinary biology combat inputs are unavailable.";
        if (LocalSceneInteraction.FromDefinition(definition).Type is not (4 or 5)
            || definition.TemplateLevel is not (>= 1 and <= 100)
            || definition.CandidateCombat is not { SupportsOrdinaryTemplate: true } source
            || source.BiologyClientId != definition.ClientId || definition.RawFields.Count != 71)
            return false;
        var raw = definition.RawFields[22];
        uint dodge = 0;
        if (raw.Length != 0 && (!uint.TryParse(raw, NumberStyles.None,
                CultureInfo.InvariantCulture, out dodge) || dodge > int.MaxValue))
        {
            reason = "Current C_Biology original column23 does not provide a supported signed nonnegative Dodge candidate.";
            return false;
        }
        try
        {
            var attributes = CandidateBiologyAttributeCalculator.Calculate(source,
                definition.TemplateLevel.Value,
                CandidateBiologyAttributeBranch.OrdinaryLowLevelEmptyCombatEffects,
                CandidateBiologyAttributeParameters.V15Defaults);
            // V15 Dodge@9810B0 clamps an actual template input to 0..99999.
            // The native current parser's exact empty token is separately known
            // to produce zero; whitespace/bad/missing fields never reach here.
            var target = new CandidatePlayerMeleeTarget(definition.TemplateLevel.Value,
                definition.TemplateLevel.Value, attributes.FinalDefence,
                Math.Clamp(checked((int)dodge), 0, 99999));
            profile = new(target, dodge, raw.Length == 0, definition.ClientId, source.SourceSha256)
            {
                BodyRadius = GetBodyRadius(definition), TemplateAttributes = attributes
            };
            reason = null;
            return true;
        }
        catch (ArgumentException error) { reason = error.Message; return false; }
        catch (InvalidOperationException error) { reason = error.Message; return false; }
    }
}
