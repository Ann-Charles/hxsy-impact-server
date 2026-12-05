using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;

namespace Impact.Server.Hosting;

// Current selector5 is the complete empty-variable dual-pistol cast shape.
// It identifies a magazine-consuming cast; it never supplies a learned rank,
// damage amount, target override, or an exception for a particular skill ID.
public sealed class PlayerSkillDualPistolHook : IPlayerSkillProfessionHook
{
    public uint Selector => 5;

    public bool TryPrepare(CharacterInitialProfile profile, ClientSpellVariableData variables,
        bool furyOwnerQualified, out int furyDelta)
    {
        furyDelta = 0;
        return ((profile.ClassMask | profile.SecondaryClassMask) & 16) != 0
            && variables.WeaponClassMask == 16 && variables.DefinitionSelectorRaw == Selector
            && variables.Variables.Count == 0;
    }
}

public static partial class PlayerSkillExecutionAdapter
{
    public static bool TryAttachDualPistol(SharedSceneInstance scene, ScenePlayerLease source,
        CharacterInitialProfile character, PlayerTargetSkillServices services, ScenePlayerTargetSkillProfile profile,
        out ScenePlayerTargetSkillProfile result, out string? reason)
    {
        result = profile; reason = null;
        var variables = services.Variables.GetForDefinition(profile.Definition);
        if (variables is not { WeaponClassMask: 16, DefinitionSelectorRaw: 5 }) return true;
        if (!new PlayerSkillDualPistolHook().TryPrepare(character, variables, false, out _))
        { reason = "dual-pistol-current-cast-shape-unavailable"; return false; }
        if (character.ClassMask != 16) return true;
        try
        {
            var definition = services.Variables.DualPistol.Definition;
            if (!TryPrepareRuntime(scene, source, services, out var runtime, out _)
                || scene.ReadPlayerDualPistolMagazine(source) is not { Definition: not null } state
                || state.Definition != definition)
            { reason = "dual-pistol-magazine-runtime-owner-unavailable"; return false; }
            var bullet = state.Loaded.Count == 0 ? null : definition.Bullets.Single(b => b.LoadedEffectId == state.Loaded[0]);
            if (bullet is not null)
                foreach (var id in new[] { bullet.LoadedEffectId, bullet.HitEffectId, bullet.ConsumptionChildId })
                    if (services.Effects.Programs.Get(id).Program is not { Gaps.Count: 0 })
                    { reason = $"dual-pistol-bullet-program-unavailable/{id}"; return false; }
            var scope = Guid.NewGuid();
            result = profile with { ProfessionRuntime = runtime, DualPistolCast = new(state, bullet, profile.Definition.FormulaKey, scope),
                TransientEffects = bullet is null ? null : new(runtime!, scope) };
            return true;
        }
        catch (Exception error) when (error is InvalidDataException or InvalidOperationException or FormatException or OverflowException)
        { reason = "dual-pistol-definition-unavailable: " + error.Message; return false; }
    }
}
