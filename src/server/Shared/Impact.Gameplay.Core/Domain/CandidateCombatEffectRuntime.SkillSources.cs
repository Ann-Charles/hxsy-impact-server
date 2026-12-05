namespace Impact.Server.Domain;

public enum CandidatePartyBuffFamily { Profession, GrantedCommonFormation }

// Current C_Spell bit13 identifies the profession party-buff family. Behavior
// is a local adaptation; V15 replaceable-spell/weapon-change lifecycles are references.
public sealed record CandidateEffectSkillOrigin(ushort SkillId, ushort SpellGroup, uint WeaponMask, bool ExclusivePartyBuff)
{
    public CandidatePartyBuffFamily PartyBuffFamily { get; init; }
    internal CurrentTargetedSkillDefinition? Definition { get; init; }
    // Exact source of an admitted spell root, retained by the existing
    // per-instance origin lifetime. Participant-swapping children do not own
    // a new cast, and must not replace this identity with a party recipient.
    internal CombatEffectEntity? CastOwner { get; init; }
    public static bool IsExclusivePartyBuff(CurrentTargetedSkillDefinition spell)
        => spell.TargetMode == 3 && spell.WeaponMask != 0 && (spell.DefinitionFlags & (1UL << 13)) != 0
            || IsGrantedCommonFormation(spell);

    // Current granted common Kind18/bit16 rows share the explicit localized
    // "choose one formation" instruction. Treat their complete, finite
    // centered roots as a separate local source family. This is not a general
    // meaning for bit16, nor permission to grant/execute an unknown graph.
    public static bool IsGrantedCommonFormation(CurrentTargetedSkillDefinition spell)
        => spell.Kind == 18 && spell.WeaponMask == 0 && spell.TargetMode == 3 && spell.AreaShapeMode == 0
            && float.IsFinite(spell.AreaShapeExtent) && spell.AreaShapeExtent > 0
            && spell.Damage is { Attribute: 7, AttackOffset: 0, Damage: 0, AttrPlus: 0, AttrPlusRate: 0 }
            && (spell.DefinitionFlags & (1UL << 16)) != 0
            && spell.RawFields.Count == 87 && spell.RawFields[31] is "" or "0"
            && spell.EffectIds.Count > 0 && spell.RootEffects is { CandidateProbabilityPercent: 100, CandidateDurationTenths: > 0 }
            && spell.AdditionalRootEffects is null;
    internal static CandidateEffectSkillOrigin? From(CurrentTargetedSkillDefinition? spell)
        => spell is null ? null : new(spell.SkillId, spell.SpellGroup, spell.WeaponMask, IsExclusivePartyBuff(spell))
        {
            Definition = spell,
            PartyBuffFamily = IsGrantedCommonFormation(spell) ? CandidatePartyBuffFamily.GrantedCommonFormation : CandidatePartyBuffFamily.Profession
        };
    public static bool RemoveOnWeaponClassChange(CurrentCombatEffectDefinition effect) => (effect.Flags & (1u << 23)) != 0;
}

public sealed partial class CandidateCombatEffectRuntime
{
    // Current pure timed7001/mode8 relays return from a swapped child to the
    // original caster before enumerating that character's pets. Classify the
    // whole compiled capability, never a sampled spell/effect identity. Other
    // child programs keep their ordinary participant/source interpretation.
    private static bool IsOwnedSummonRelationshipRelay(CandidateCombatEffectProgram program)
        => program.Gaps.Count == 0 && program.Definition is
            { Kind: 1, CandidatePeriodTenths: > 0, EventMacroSlots.Count: 0, Macros.Count: > 0 }
            && program.Definition.Macros.All(macro => macro.Kind == 7001)
            && program.PeriodicCommands.Count == program.Definition.Macros.Count
            && program.PeriodicCommands.All(command => command is CandidateEffectTargetChildCommand { TargetMode: 8 });

    public IReadOnlyList<CombatEffectEntity> PartyBuffRecipients(CombatEffectEntity caster)
        => owners.Where(p => p.Value.Effects.Snapshot.Any(i => i.Caster == caster
            && p.Value.SkillOrigins.GetValueOrDefault(i.InstanceId)?.ExclusivePartyBuff == true)).Select(p => p.Key).ToArray();

    public IReadOnlyList<CombatEffectEntity> WeaponClassChangeRecipients(CombatEffectEntity caster)
        => owners.Where(p => p.Key == caster || p.Value.Effects.Snapshot.Any(i => i.Caster == caster
            && (CandidateEffectSkillOrigin.RemoveOnWeaponClassChange(i.Definition)
                || p.Value.SkillOrigins.GetValueOrDefault(i.InstanceId)?.ExclusivePartyBuff == true))).Select(p => p.Key).ToArray();

    // Only a successful application replaces the caster's previous party-buff
    // family. Include old recipients outside the new cast's radius/team.
    private void ReplacePartyBuffSources(Work work, CombatEffectEntity caster, CandidateEffectSkillOrigin origin)
        => RemovePartyBuffOrigins(work, caster, previous => previous.PartyBuffFamily == origin.PartyBuffFamily
            && (previous.SpellGroup != origin.SpellGroup || previous.WeaponMask != origin.WeaponMask));

    private void RemovePartyBuffOrigins(Work work, CombatEffectEntity caster, Func<CandidateEffectSkillOrigin, bool> matches)
    {
        foreach (var entity in work.Owners.Keys.ToArray())
        {
            var state = work.Owners[entity];
            var old = state.Effects.Snapshot.Where(i => i.Caster == caster
                && state.SkillOrigins.GetValueOrDefault(i.InstanceId) is { ExclusivePartyBuff: true } previous && matches(previous)).ToArray();
            if (old.Length == 0) continue;
            state = work.Write(entity);
            foreach (var instance in old) Cleanup(work, entity, state, state.Effects.RemoveInstance(instance.InstanceId));
        }
    }

    public CandidateEffectBatchProposal PreparePartyBuffSourceRemoval(CombatEffectEntity caster, TimeSpan now)
    {
        RequireNoBatchCommit();
        var work = Fork(); work.Now = now;
        if (!work.Owners.ContainsKey(caster)) return RejectedProposal("party-buff-source-incarnation-unavailable");
        try { RemovePartyBuffOrigins(work, caster, _ => true); return CreateProposal(work, revision, []); }
        catch (Gap error) { return RejectedProposal(error.Message); }
    }

    public CandidateEffectBatchProposal PrepareWeaponClassChange(CombatEffectEntity caster, uint previousMask,
        uint currentMask, TimeSpan now)
    {
        RequireNoBatchCommit();
        if (!owners.TryGetValue(caster, out var source) || currentMask == 0
            || source.ProfessionMask != 0 && source.ProfessionMask != previousMask)
            return RejectedProposal("weapon-class-effect-source-mask-mismatch");
        var work = Fork(); work.Now = now;
        try
        {
            if (!source.External.IsComplete) throw new Gap("weapon-class-external-effect-state-unknown");
            foreach (var external in source.External.Stacks.Where(p => p.Value != 0))
            {
                var effect = source.External.Program(external.Key, programs)?.Definition
                    ?? throw new Gap($"weapon-class-external-effect-definition-unavailable/{external.Key}");
                if (CandidateEffectSkillOrigin.RemoveOnWeaponClassChange(effect))
                    throw new Gap($"weapon-class-external-effect-owner-unavailable/{external.Key}");
            }
            foreach (var entity in work.Owners.Keys.ToArray())
            {
                var state = work.Owners[entity];
                var removals = state.Effects.Snapshot.Where(i => entity == caster
                        && CandidateEffectSkillOrigin.RemoveOnWeaponClassChange(i.Definition)
                    || i.Caster == caster && (CandidateEffectSkillOrigin.RemoveOnWeaponClassChange(i.Definition)
                        || state.SkillOrigins.GetValueOrDefault(i.InstanceId)?.ExclusivePartyBuff == true)).ToArray();
                if (removals.Length == 0) continue;
                state = work.Write(entity);
                foreach (var instance in removals) Cleanup(work, entity, state, state.Effects.RemoveInstance(instance.InstanceId));
            }
            work.Write(caster).ProfessionMask = currentMask;
            return CreateProposal(work, revision, []);
        }
        catch (Gap error) { return RejectedProposal(error.Message); }
    }
}
