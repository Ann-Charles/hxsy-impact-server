using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;

namespace Impact.Server.Hosting;

public sealed class PlayerSkillDragonStaffHook(uint selector) : IPlayerSkillProfessionHook
{
    public uint Selector => selector;
    public bool TryPrepare(CharacterInitialProfile profile, ClientSpellVariableData variables,
        bool furyOwnerQualified, out int furyDelta)
    {
        furyDelta = 0;
        return variables.DefinitionSelectorRaw == selector && selector is 30 or 31 or 32
            && variables.WeaponClassMask != 0 && (variables.WeaponClassMask & (profile.ClassMask | profile.SecondaryClassMask)) != 0
            && variables.Variables.Keys.All(key => key <= (selector == 30 ? 1 : 2));
        // Full vectors, referenced markers and owner state are qualified by the
        // current catalog and TryAttachDragonStaff before resource admission.
    }
}

public static partial class PlayerSkillExecutionAdapter
{
    public static bool TrySelectDragonStaffCooldown(PlayerTargetSkillServices services,
        CurrentTargetedSkillDefinition original, out CurrentTargetedSkillDefinition selected, out string? reason)
    {
        selected = original; reason = null;
        if (services.Variables.GetForDefinition(original) is not { DefinitionSelectorRaw: 32 } data) return true;
        try
        {
            var definition = services.Variables.DragonStaff.Get(data.SkillId);
            var basis = services.Definitions.Get(definition.BaseSkill, original.FormulaKey, out reason);
            if (basis is null || basis.WeaponMask != original.WeaponMask)
            { reason ??= "dragon-staff-hidden-base-cooldown-source-unavailable"; return false; }
            selected = original with { CooldownTenths = basis.CooldownTenths };
            return true;
        }
        catch (Exception error) when (error is InvalidDataException or FormatException or OverflowException)
        { reason = "dragon-staff-cooldown-source-unavailable: " + error.Message; return false; }
    }

    public static bool TryAssessDragonStaffLearning(SharedSceneInstance scene, ScenePlayerLease source,
        PlayerTargetSkillServices services, ClientSkillCatalog skills, ushort requested,
        PlayerSkillLearningContext context, ref PlayerSkillLearningAssessment learning, out string? reason)
    {
        reason = null;
        if (services.Variables.GetByClientId(requested)?.DefinitionSelectorRaw != 32) return true;
        try
        {
            var definition = services.Variables.DragonStaff.Get(requested);
            var basis = skills.AssessLearning(definition.BaseSkill, context);
            if (!basis.MeetsKnownConditions || basis.RegisteredRawValue is not { } rank
                || !TryPrepareRuntime(scene, source, services, out var runtime, out _)
                || !runtime!.Snapshot(new(source.ActorId, source.Token)).Any(instance =>
                    instance.Caster == new CombatEffectEntity(source.ActorId, source.Token)
                    && instance.Definition.EffectId == definition.RequiredEffect))
            { reason = "dragon-staff-hidden-variant-base-or-current-marker-unavailable"; return false; }
            var qualified = context.RegisteredValues.ToDictionary(); qualified[requested] = rank;
            learning = skills.AssessLearning(requested, context with { RegisteredValues = qualified });
            return learning.MeetsKnownConditions;
        }
        catch (Exception error) when (error is InvalidDataException or FormatException or OverflowException)
        { reason = "dragon-staff-learning-source-unavailable: " + error.Message; return false; }
    }

    public static bool TryAttachDragonStaff(SharedSceneInstance scene, ScenePlayerLease source,
        PlayerTargetSkillServices services, ScenePlayerTargetSkillProfile profile,
        out ScenePlayerTargetSkillProfile result, out string? reason)
    {
        result = profile; reason = null;
        var variables = services.Variables.GetForDefinition(profile.Definition);
        if (variables?.DefinitionSelectorRaw is not (30 or 31 or 32)) return true;
        try
        {
            var definition = services.Variables.DragonStaff.Get(variables.SkillId);
            if (!TryPrepareRuntime(scene, source, services, out var runtime, out _)
                || runtime!.ProfessionResource(new(source.ActorId, source.Token)) is not { } state
                || (state.ClassMask & definition.ClassMask) == 0)
            { reason = "dragon-staff-cast-runtime-owner-unavailable"; return false; }
            var balance = definition.Balances.Where(choice => Math.Sign(choice.Delta) == -Math.Sign(state.DragonPower)
                && Math.Abs((long)choice.Delta) <= Math.Abs((long)state.DragonPower))
                .OrderByDescending(choice => Math.Abs((long)choice.Delta)).FirstOrDefault();
            if (balance is not null && services.Effects.Programs.Get(balance.EffectId).Program is not { Gaps.Count: 0 })
            { reason = "dragon-staff-balance-complete-self-root-unavailable/" + balance.EffectId; return false; }
            if (balance is not null && !TryPrepareRuntime(scene, source, services, out runtime, out _,
                selfRoots: profile.Definition.EffectIds.Append(balance.EffectId).Distinct().ToArray()))
            { reason = "dragon-staff-balance-graph-participants-unavailable/" + balance.EffectId; return false; }
            result = profile with { ProfessionRuntime = runtime, DragonStaffCast = new(definition, state.DragonPower, balance),
                CooldownOwnerSkillId = definition.BaseSkill != 0 ? definition.BaseSkill
                    : profile.Definition.SpellGroup != 0 ? profile.Definition.SpellGroup : profile.Definition.SkillId };
            return true;
        }
        catch (Exception error) when (error is InvalidDataException or FormatException or OverflowException)
        { reason = "dragon-staff-cast-definition-unavailable: " + error.Message; return false; }
    }
}
