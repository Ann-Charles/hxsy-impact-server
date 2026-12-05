using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;

namespace Impact.Server.Hosting;

// Current full bit42 family: selector0, three single integers. The current
// expert descriptions establish key0 additional casts and key1 tenths window;
// key2 as short reentry cooldown is an explicit local business candidate.
public sealed class PlayerSkillRepeatWindowHook : IPlayerSkillProfessionHook
{
    public uint Selector => 0;
    public bool TryPrepare(CharacterInitialProfile profile, ClientSpellVariableData variables,
        bool furyOwnerQualified, out int furyDelta)
    {
        furyDelta = 0;
        return variables.DefinitionSelectorRaw == 0 && (variables.DefinitionFlagsRaw & (1UL << 42)) != 0
            && variables.WeaponClassMask != 0 && (variables.WeaponClassMask & (profile.ClassMask | profile.SecondaryClassMask)) != 0
            && variables.Variables.Count == 3 && variables.Variables.Keys.All(key => key <= 2)
            && variables.Variables.Values.All(values => values.Count == 1)
            && variables.First(0) is >= 1 and <= byte.MaxValue
            && variables.First(1) is >= 1 and <= short.MaxValue
            && variables.First(2) is >= 1 and <= short.MaxValue && variables.First(2) <= variables.First(1);
    }
}

public static partial class PlayerSkillExecutionAdapter
{
    public static bool TryAttachRepeatWindow(CharacterInitialProfile character, PlayerTargetSkillServices services,
        ScenePlayerTargetSkillProfile profile, out ScenePlayerTargetSkillProfile result, out string? reason)
    {
        result = profile; reason = null;
        var variables = services.Variables.GetForDefinition(profile.Definition);
        if (variables is null || (variables.DefinitionFlagsRaw & (1UL << 42)) == 0) return true;
        if (!new PlayerSkillRepeatWindowHook().TryPrepare(character, variables, false, out _)
            || profile.Definition.Kind is not (2 or 18) || profile.Definition.TargetMode != 4
            || profile.Definition.SpellGroup == 0 || profile.Definition.AdditionalRootEffects is not null
            || profile.Definition.RawFields[52].Length != 0 || profile.Definition.RawFields[36].Length != 0
            || profile.Preparation is not null || profile.KeepingInterval is not null || profile.CooldownTenths < 0)
        { reason = "current-repeat-window-complete-source-shape-unavailable"; return false; }
        result = profile with { CooldownOwnerSkillId = profile.Definition.SpellGroup,
            RepeatWindow = new(variables.SkillId, profile.Definition.SpellGroup,
                checked((byte)variables.First(0)!.Value), variables.First(1)!.Value, variables.First(2)!.Value,
                profile.CooldownTenths,
                "Current bit42 complete three-variable family and expert consecutive-cast descriptions; "
                + "key2 short reentry and full cooldown anchored at first accepted input are explicit local policies") };
        return true;
    }
}
