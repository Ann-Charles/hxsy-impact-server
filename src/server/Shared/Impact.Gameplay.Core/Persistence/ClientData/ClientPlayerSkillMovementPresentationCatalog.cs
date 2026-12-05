using System.Globalization;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

// Current .58 single-resource subset of Spell original9 -> vector+64.
// The native execution variant selector is confirmed; this movement adapter
// still admits only one unscaled resource. S44113
// tail5 resolves E<low24> and starts actor1404E2C20 immediately (1404224F2).
public static class ClientPlayerSkillMovementPresentationCatalog
{
    public static bool TryGetSingleActionVisual(CurrentTargetedSkillDefinition definition,
        out uint resource, out string? reason)
    {
        resource = 0;
        reason = $"skill/{definition.SkillId}: movement-action-current-source-unavailable";
        if (definition.SpellSha256 != ClientSpellRootFieldEvidence.SourceSha256
            || definition.RawFields.Count != 87) return false;
        var raw = definition.RawFields[ClientSpellFieldEvidence.ExecutionVisualVariantsIndex];
        if (raw.Length < 2 || raw[0] != 'E'
            || !uint.TryParse(raw.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out resource)
            || resource is 0 or > 0xFFFFFF)
        {
            resource = 0;
            reason = $"skill/{definition.SkillId}: C_Spell original9='{raw}', single unscaled E resource required for concurrent movement action";
            return false;
        }
        reason = null;
        return true;
    }
}
