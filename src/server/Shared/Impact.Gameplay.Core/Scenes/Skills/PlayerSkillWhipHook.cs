using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;

namespace Impact.Server.Hosting;

public sealed class PlayerSkillWhipHook : IPlayerSkillProfessionHook
{
    public uint Selector => 29;
    public bool TryPrepare(CharacterInitialProfile profile, ClientSpellVariableData variables,
        bool furyOwnerQualified, out int furyDelta)
    {
        furyDelta = 0;
        if (((profile.ClassMask | profile.SecondaryClassMask) & 131072) == 0) return false;
        try { _ = Read(variables); return true; }
        catch (InvalidDataException) { return false; }
    }
    public static CandidateBloodEnergySpell Read(ClientSpellVariableData data)
    {
        if (data.DefinitionSelectorRaw != 29 || (data.WeaponClassMask & 131072) == 0
            || data.Variables.Keys.Any(k => k > 2)) throw new InvalidDataException("blood-energy-spell-selector-unqualified");
        var gains = data.Variables.GetValueOrDefault((ushort)0) ?? [];
        if (gains.Any(v => v is < 0 or > 10)) throw new InvalidDataException("blood-energy-cast-gain-unqualified");
        var effects = data.Variables.GetValueOrDefault((ushort)1) ?? [];
        var times = data.Variables.GetValueOrDefault((ushort)2) ?? [];
        if (effects.Count == 0 || effects.Any(v => v <= 0)
            || times.Count > effects.Count || times.Any(v => v < -2))
            throw new InvalidDataException("blood-energy-hit-effect-or-duration-unqualified");
        // A9DC20 uses the FIRST key0 value; A9F980 preserves ordered key1
        // and pads shorter key2 with literal zero, not -1 or a tooltip duration.
        return new(gains.FirstOrDefault(), Array.AsReadOnly(effects.Select((id, i) =>
            new CandidateBloodSoulChoice((uint)id, i < times.Count ? times[i] : 0)).ToArray()));
    }
}
