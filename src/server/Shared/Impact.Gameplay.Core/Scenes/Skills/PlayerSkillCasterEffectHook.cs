using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;

namespace Impact.Server.Hosting;

public sealed class PlayerSkillCasterEffectHook(uint selector, uint classMask) : IPlayerSkillProfessionHook
{
    public uint Selector => selector;
    public bool TryPrepare(CharacterInitialProfile profile, ClientSpellVariableData variables,
        bool furyOwnerQualified, out int furyDelta)
    {
        furyDelta = 0;
        if (((profile.ClassMask | profile.SecondaryClassMask) & classMask) == 0
            || variables.WeaponClassMask != classMask || variables.DefinitionSelectorRaw != selector
            || variables.Variables.Any(pair => pair.Value.Count != 1)) return false;
        if (selector == 4)
            return variables.Variables.Count == 1 && variables.First(0) == 0
                || variables.Variables.Count == 4 && variables.First(0) is >= 1 and <= 4
                    && variables.First(1) is >= 1 and <= 100 && variables.First(2) is > 0
                    && variables.First(3) == 1;
        return selector == 6 && variables.Variables.Count is 2 or 3
            && variables.First(0) is > 0 && variables.First(1) is > 0 and <= short.MaxValue
            && (variables.Variables.Count == 2 || variables.First(2) is > 0)
            && variables.First(0) != variables.First(2);
    }
}

public static partial class PlayerSkillExecutionAdapter
{
    public static bool TryAttachCasterEffects(SharedSceneInstance scene, ScenePlayerLease source,
        CharacterInitialProfile character, PlayerTargetSkillServices services, ScenePlayerTargetSkillProfile profile,
        out ScenePlayerTargetSkillProfile result, out string? reason)
    {
        result = profile; reason = null;
        var variables = services.Variables.GetForDefinition(profile.Definition);
        if (variables?.DefinitionSelectorRaw is not (4 or 6)) return true;
        if (!new PlayerSkillCasterEffectHook(variables.DefinitionSelectorRaw, variables.DefinitionSelectorRaw == 4 ? 8u : 128u)
            .TryPrepare(character, variables, false, out _))
        { reason = "caster-effect-current-variable-shape-unavailable"; return false; }
        // Elemental release's current root already owns all1083 conversion
        // commands. It has no extra cast-time grant in its variable vector.
        if (variables.DefinitionSelectorRaw == 4 && variables.First(0) == 0) return true;
        // Current staff's main-weapon producer wrappers are explicitly named
        // as such. Secondary-weapon admission does not gain a main-only rune.
        if (variables.DefinitionSelectorRaw == 4 && character.ClassMask != variables.WeaponClassMask) return true;
        try
        {
            uint gain = checked((uint)variables.First(variables.DefinitionSelectorRaw == 4 ? (ushort)2 : (ushort)0)!.Value);
            uint remove = variables.DefinitionSelectorRaw == 6 && variables.First(2) is { } removed ? checked((uint)removed) : 0;
            QualifyCasterGraph(services, gain, new HashSet<uint>());
            if (remove != 0)
            {
                var removable = services.Effects.Programs.Get(remove).Program
                    ?? throw new InvalidDataException("caster-effect-decrement-definition-unavailable");
                QualifyCasterGraph(services, remove, new HashSet<uint>());
                if (removable.Definition is not { Kind: 1, MaximumStack: > 1 } || removable.Start.Count != 0
                    || removable.SpellGroups.Count != 0 || removable.Forms.Count != 0 || removable.PetModifiers.Count != 0)
                    throw new InvalidDataException("caster-effect-decrement-needs-stack-linear-source");
            }
            if (!TryPrepareRuntime(scene, source, services, out var runtime, out _))
                throw new InvalidDataException("caster-effect-runtime-owner-unavailable");
            var caster = new CombatEffectEntity(source.ActorId, source.Token);
            var cast = new CandidateCasterEffectCast(gain,
                variables.DefinitionSelectorRaw == 4 ? -1 : variables.First(1)!.Value,
                variables.DefinitionSelectorRaw == 4 ? checked((byte)variables.First(1)!.Value) : (byte)100,
                remove, profile.Definition.FormulaKey, runtime!.Snapshot(caster).ToArray(),
                "Current Impact selector4 main-weapon producer/selector6 add-remove descriptions; complete self graph and exact source snapshot");
            result = profile with { ProfessionRuntime = runtime, CasterEffectCast = cast };
            return true;
        }
        catch (Exception error) when (error is InvalidDataException or FormatException or OverflowException)
        { reason = "caster-effect-program-unavailable: " + error.Message; return false; }
    }

    private static void QualifyCasterGraph(PlayerTargetSkillServices services, uint id, HashSet<uint> path)
    {
        if (path.Count > 16 || !path.Add(id)) throw new InvalidDataException("caster-effect-graph-cycle/" + id);
        var program = services.Effects.Programs.Get(id).Program ?? throw new InvalidDataException("caster-effect-definition-missing/" + id);
        if (program.EventProgram is not null)
        {
            if (!CandidateEffectEventCapabilities.IsPureModifierEventCarrier(program))
                throw new InvalidDataException($"caster-effect-event-carrier-capability-unqualified/{id}/trigger{program.EventProgram.Trigger}"
                    + $"/gaps[{string.Join(';', program.Gaps)}]/eventGaps[{string.Join(';', program.EventProgram.Program.Gaps)}]");
            path.Remove(id);
            return;
        }
        if (program.Gaps.Count != 0 || program.Definition.PeriodTenths != 0 || program.PeriodicCommands.Count != 0
            || program.PeriodicHealth.Count != 0 || program.Controls.Count != 0 || program.Movement.Count != 0
            || program.Shields.Count != 0 || program.DeathProtections.Count != 0 || program.HealthFloors.Count != 0
            || program.DamageTransfers.Count != 0 || program.LinearBlocks.Count != 0 || program.SkillBlocks.Count != 0
            || program.AttributeOverrides.Count != 0 || program.GeneratedStart.Count != 0 || program.End.Count != 0
            || program.Forms.Count != 0 || program.Rides.Count != 0 || program.PetModifiers.Count != 0 || program.SpellHits.Count != 0)
            throw new InvalidDataException($"caster-effect-complete-self-graph-unqualified/{id}/gaps[{string.Join(';', program.Gaps)}]"
                + $"/period{program.Definition.PeriodTenths}/periodic{program.PeriodicCommands.Count + program.PeriodicHealth.Count}"
                + $"/controls{program.Controls.Count}/movement{program.Movement.Count}/shields{program.Shields.Count}"
                + $"/end{program.End.Count}/forms{program.Forms.Count}/spellHits{program.SpellHits.Count}");
        foreach (var command in program.Once)
        {
            var children = command switch
            {
                CandidateEffectChildCommand { SwapParticipants: false } child => child.ChildIds,
                CandidateEffectConditionalChildrenCommand child => child.ChildIds,
                _ => throw new InvalidDataException("caster-effect-command-participant-unqualified/" + id)
            };
            foreach (var child in children) QualifyCasterGraph(services, child, path);
        }
        path.Remove(id);
    }
}
