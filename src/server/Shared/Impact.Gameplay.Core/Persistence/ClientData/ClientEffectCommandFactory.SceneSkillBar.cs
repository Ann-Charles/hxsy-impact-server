using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

public sealed partial class ClientEffectCommandFactory
{
    // V18 scene examples expose the same six numeric skill arguments. This
    // maps a resource family; no scene, quest or spell ID grants an exception.
    private void DecodeSceneSkillBar(CurrentCombatEffectDefinition definition, CurrentCombatEffectMacro macro, Emission plan)
    {
        var parameters = macro.Command?.Parameters;
        if (parameters is not { Count: 6 } || parameters.Any(value => value != decimal.Truncate(value)
            || value < 0 || value > ushort.MaxValue) || parameters.All(value => value == 0))
            throw new InvalidDataException("scene-skill-bar-input-unqualified");
        var bar = parameters.Select(value => checked((ushort)value)).ToArray();
        if (bar.Where(value => value != 0).Any(value => !definitions.HasCurrentSpell(value)))
            throw new InvalidDataException("scene-skill-bar-definition-unavailable");
        plan.SceneSkillBar.AddRange(bar);
        plan.GrantedSkills.AddRange(bar.Where(value => value != 0));
    }
}
