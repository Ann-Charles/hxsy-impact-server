using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

namespace Impact.Map.Runtime;

public sealed partial class MapRuntime
{
    private void InitializeActorGameplay(ActorEntry actor, bool restorePersistentBuffs = true)
    {
        if (gameplay is null) throw new InvalidDataException("Map gameplay catalogs are required before actor admission.");
        var world = actor.Scene.Definition.World;
        var skill = gameplay.TargetSkills;
        var profile = actor.AssetView.Profile;
        if (PlayerSkillExecutionAdapter.TryPrepareRuntime(world, actor.Lease, skill, out var runtime, out var keys))
        {
            if (!world.RegisterPlayerEquipmentEffects(actor.Lease, runtime!))
                throw new InvalidDataException("Map equipment event owner is unavailable.");
            var self = new CombatEffectEntity(actor.Lease.ActorId, actor.Lease.Token);
            foreach (var restored in restorePersistentBuffs ? actor.Seed.PersistentSceneBuffs : [])
            {
                var now = world.ReadSceneElapsed();
                var duration = restored.DurationTenths < 0 ? restored.DurationTenths : actor.Seed.CapturedUtcMs > 0
                    ? checked((int)Math.Max(0, (actor.Seed.CapturedUtcMs + restored.DurationTenths * 100L
                        - DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()) / 100L)) : restored.DurationTenths;
                if (duration == 0) continue;
                var proposal = runtime!.PrepareBatch([new(restored.EffectId, self, self, restored.Level, restored.Stack, duration)
                    { RestoreWithoutOnce = restored.RestoreWithoutOnce, PersistSelfEffect = true }], now);
                var bindings = CurrentOrdinaryEffectBuffBindings.Resolve(proposal.Result,
                    transition => keys!.GetValueOrDefault((transition.Change.After ?? transition.Change.Before).Caster),
                    "Impact Map timed self-effect restore; common source owner");
                if (!world.TryCommitCombatEffectState(proposal, bindings, () => { }))
                    throw new InvalidDataException($"Map timed effect restore rejected: effect={restored.EffectId}.");
            }
            // Every admitted profession owns the ordinary spell graph. This
            // identity also distinguishes player-triggered damage from biology
            // effects; it is not restricted to classes with a resource meter.
            if (!world.RegisterPlayerProfession(actor.Lease, runtime!, profile.ClassMask | profile.SecondaryClassMask))
                throw new InvalidDataException("Map profession effect owner is unavailable.");
            if (profile.ClassMask == 16 && !world.ConfigurePlayerDualPistolMagazine(actor.Lease, runtime!, skill.Variables.DualPistol.Definition))
                throw new InvalidDataException("Map dual-pistol magazine owner is unavailable.");
        }
        else throw new InvalidDataException("Map spell/effect participant initialization is unavailable.");
        ReconcileQuestTransportBenefit(actor, profile);
        if (((profile.ClassMask | profile.SecondaryClassMask) & 4096) != 0)
            world.RegisterPlayerHolySword(actor.Lease, skill.Variables.HolySwordChargeStep);
        if (((profile.ClassMask | profile.SecondaryClassMask) & 8192) != 0)
            world.RegisterPlayerShuriken(actor.Lease, checked(skill.Variables.ShurikenRechargeTenths * (profile.ClassMask == 8192 ? 1 : 3)));
        if (profile.ClassMask == 4 && skill.Fury.TryGetDefinition(out var fury, out _))
        {
            var policy = new CandidateFuryPolicy(6, fury!.Tiers.Select(tier => tier.EffectId).ToArray(),
                "V15 P384=6 candidate; current own S8034 tick observations", fury.Provenance);
            world.RegisterPlayerFury(actor.Lease, new(fury, policy,
                () => world.ReadMapCommittedEnchants(actor.Lease), percent =>
                {
                    // Fury owns a pure attribute recalculation under its
                    // guarded scene turn. Its actual committer rebinds the
                    // latest living HP after this callback, before publication.
                    var projected = ProjectEquipment(actor, activePercent: percent, currentHp: 0);
                    var p = projected.Profile;
                    var attacker = projected.Capability is { CanResolveOutgoingCombat: true } equipped
                        ? ClientMainWeaponCatalog.ComposeSkillAttacker(equipped)
                        : new CandidatePlayerSkillAttacker(checked((byte)p.Level), checked((short)p.Level),
                            checked((int)p.DerivedField72), checked((int)p.DerivedField32), checked((int)p.DerivedField48), checked((int)p.DerivedField52), 0);
                    return new ScenePlayerFuryProfile(p, attacker);
                }, actor.Scene.Definition.FuryTargets, request =>
                {
                    if (!world.TryReadPlayerState(actor.Lease, out var player, out _)
                        || !skill.Fury.TryGetDamageInputs(request.Definition.Damage, player.Level, out var inputs, out _)) return false;
                    return world.ExecutePlayerFuryArea(actor.Lease, request, inputs!, () => actor.Active && !actor.Retiring);
                }));
        }
    }

    private sealed partial class ActorCombatContext
    {
        private CharacterInitialProfile profile => actor.AssetView.Profile;
        private InventorySnapshot snapshot => actor.AssetView.EquipmentView;
        private ScenePlayerLease sceneLease => actor.Lease;
        private SharedSceneInstance sharedScene => actor.Scene.Definition.World;
        private ZoneSceneRuntime? scene => actor.View;
        private ClientSkillCatalog skillCatalog => owner.gameplay!.Skills;
        private ClientPlayerOrdinaryCombatCatalog playerCombatCatalog => owner.gameplay!.Ordinary;
        private PlayerTargetSkillServices targetSkills => owner.gameplay!.TargetSkills;
        private ClientMainWeaponCatalog mainWeaponCatalog => owner.gameplay!.Weapons;
        private float playerCombatRadius => actor.Scene.Definition.Policy.PlayerAiRadius;
        private byte[] characterAppearance => (actor.AssetView.Appearance ?? actor.Seed.Appearance).ToBytes();
        private IReadOnlyDictionary<ushort, ushort> registeredSkills
        {
            get
            {
                var permanent = actor.AssetView.RegisteredSkills ?? actor.Seed.RegisteredSkills;
                var temporary = sharedScene.ReadMapTemporarySkills(sceneLease, permanent);
                return temporary.Count == 0 ? permanent : CandidateTemporarySkillOverlay.Apply(permanent, temporary);
            }
        }
        private void Log(string message) => owner.log(message);
        private bool CombatEquipmentIsCurrent() => actor.Active && !actor.Retiring;
        private PlayerWeaponResourceReceipt ReadCombatEquipment(float percent) => owner.ProjectEquipment(actor, activePercent: percent);
        private bool TryGetBiologyProfile(uint id, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out SceneBiologyPlayerCombatProfile? profile)
            => actor.Scene.Definition.CombatProfiles.TryGetValue(id, out profile);
        private IReadOnlyDictionary<uint, SceneBiologyPlayerCombatProfile> ReadBiologyProfiles()
            => actor.Scene.Definition.CombatProfiles;
        private bool TryQualifyRegisteredSkillFormulaModifiers(PlayerSkillDefinition definition,
            out CurrentPlayerSkillFormulaModifiers? modifiers, out SceneKnownEnchantState? state,
            out CurrentUnmodifiedSpellSourceQualification? qualification, out string? reason)
        {
            modifiers = null; state = null; qualification = null; reason = "source-skill-level-modifiers-unavailable";
            if (!sharedScene.TryReadCombatEnchantState(new(sceneLease.ActorId, sceneLease.Token), out var source)
                || !targetSkills.Effects.TryQualifyUnmodifiedSpellSource(source!, out var qualified, out reason,
                    sharedScene.ReadPlayerAttributes(sceneLease))) return false;
            var attributes = sharedScene.ReadPlayerAttributes(sceneLease);
            if (attributes is null || !attributes.CanCalculateCombat) return false;
            modifiers = qualified!.Formula with
            {
                SkillKindLevel = unchecked((short)(qualified.Formula.SkillKindLevel!.Value + attributes.Skills.Level(definition.ClassMask))),
                Provenance = qualified.Formula.Provenance + $"; compiled Map passive snapshot {attributes.Generation:N}/{attributes.Revision}"
            };
            state = qualified.State; qualification = qualified with { Formula = modifiers }; reason = null; return true;
        }
        private bool TryQualifySkillResource(ClientSpellVariableData? variables, CurrentTargetedSkillDefinition definition,
            out int furyDelta, out string? reason)
        {
            if (variables is { DefinitionSelectorRaw: 0 } && variables.Variables.Count == 2
                && (definition.DefinitionFlags & 0x400000000UL) != 0 && variables.Variables.TryGetValue(2, out var half)
                && half.Count == 1 && variables.Variables.TryGetValue(3, out var full) && full.Count == 1
                && half[0] is > 0 and <= ushort.MaxValue && full[0] is > 0 and <= ushort.MaxValue)
            { furyDelta = 0; reason = null; return true; }
            return targetSkills.ProfessionHooks.TryPrepare(profile, variables, sharedScene.PlayerFuryQualified(sceneLease), out furyDelta, out reason);
        }
        private bool TryApplyPassiveSkillEffects(CurrentTargetedSkillDefinition definition,
            out CurrentTargetedSkillDefinition result, out string? reason)
        {
            result = definition; reason = null;
            var attributes = sharedScene.ReadPlayerAttributes(sceneLease);
            if (attributes is null) { reason = "passive-skill-snapshot-unavailable"; return false; }
            var expert = owner.gameplay!.WeaponExpert.Project(profile, new PlayerAttributeFactory(sceneLease.ActorId,
                PlayerAttributeMacroFactory.QualifiedDefinitions));
            if (expert.SwappedSkills.TryGetValue(definition.SkillId, out var swapped))
            {
                if (!registeredSkills.TryGetValue(swapped, out var learned) || learned == 0)
                { reason = "weapon-expert-swapped-skill-not-active"; return false; }
                var replacement = targetSkills.Definitions.GetTriggered(swapped, definition.FormulaKey, out reason);
                if (replacement is null) return false;
                result = replacement with { SkillId = definition.SkillId, RegisteredFormulaSelection = definition.RegisteredFormulaSelection };
            }
            if (attributes.Skills.EffectReplacements.TryGetValue(result.SharedCooldownKey, out var effect))
                result = result with { EnchantId = effect, EffectIds = Array.AsReadOnly(new[] { effect }) };
            result = result with { MaximumRange = Math.Max(0, result.MaximumRange + attributes.Modifiers.SpellModifier(11, result.SpellGroup)) };
            return true;
        }
        private bool TrySelectHolySwordVariant(ushort requested, ushort flags, CurrentTargetedSkillDefinition master,
            out CurrentTargetedSkillDefinition selected, out bool burst, out string? reason)
        {
            selected = master; burst = false; reason = null;
            var variables = targetSkills.Variables.GetByClientId(requested);
            if (variables?.DefinitionSelectorRaw != 8 || (flags & 1) != 0 || !sharedScene.PlayerHolySwordFull(sceneLease)) return true;
            if (variables.Variables.Count != 1 || !variables.Variables.TryGetValue(1, out var values) || values.Count != 1
                || values[0] is < 1 or > ushort.MaxValue || master.RegisteredFormulaSelection is not { } formula)
            { reason = "holy-sword-burst-variable-or-master-formula-unavailable"; return false; }
            var variant = targetSkills.Definitions.Get((ushort)values[0], master.FormulaKey, out reason);
            if (variant is null || variant.Kind != master.Kind || variant.WeaponMask != master.WeaponMask || variant.TargetMode != master.TargetMode)
            { reason ??= "holy-sword-burst-definition-lineage-mismatch"; return false; }
            selected = variant with { RegisteredFormulaSelection = formula with { SkillId = variant.SkillId }, CooldownTenths = master.CooldownTenths };
            burst = true; return true;
        }
        private Task HandleGatherAsync(TargetedSkillRequest request, SceneGatherSkill definition,
            IGameConnection output, CancellationToken cancellationToken)
            => owner.HandleGatherAsync(actor, request, definition, output, cancellationToken);
    }
}
