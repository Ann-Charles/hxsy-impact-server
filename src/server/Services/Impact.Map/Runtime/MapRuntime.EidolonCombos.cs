using Impact.Server.Domain;

namespace Impact.Map.Runtime;

public sealed partial class MapRuntime
{
    private sealed partial class ActorCombatContext
    {
        private bool TryAssessEidolonComboLearning(ushort skill, ref PlayerSkillLearningAssessment learning,
            out SceneEidolonComboSource? combo, out string? reason)
        {
            combo = null; reason = null;
            if (learning.Definition is not { Kind: 4 } definition) return true;
            reason = "eidolon-combo-requires-current-active-partner";
            var active = sharedScene.ReadMapEidolon(sceneLease);
            if (active is null) return false;
            try
            {
                var available = new[] { profile.ClassMask, profile.SecondaryClassMask }.Where(mask => mask != 0).Distinct()
                    .Select(mask => skillCatalog.EidolonCombos.GetBase(active.PartnerClientId, mask, out _))
                    .Where(binding => binding is not null).ToArray();
                var binding = available.FirstOrDefault(binding => binding!.SkillId == skill);
                reason = $"eidolon-combo-not-current-partner-weapon-base/partner{active.PartnerClientId}/skill{skill}";
                if (binding is null) return false;
                if (profile.Level < definition.MainRequiredLevel) { reason = "eidolon-combo-below-required-level"; return false; }
                // Current tooltip1407E14F0 uses the owner's level when no
                // permanent registration exists. Availability is a transient
                // current-partner source; it is never added to Game learned data.
                learning = new(definition with { EidolonCombo = binding }, profile.Level,
                    binding.WeaponClassMask == profile.ClassMask ? PlayerSkillWeaponSeat.Main : PlayerSkillWeaponSeat.Sub,
                    definition.MainRequiredLevel, PlayerSkillLearningStatus.KnownConditionsMet);
                combo = new(active, binding, Array.AsReadOnly(available.Select(value => value!.SkillId).Distinct().ToArray()));
                reason = null;
                return true;
            }
            catch (InvalidDataException error)
            { reason = "eidolon-combo-resource-gap/" + error.Message; return false; }
        }
    }
}
