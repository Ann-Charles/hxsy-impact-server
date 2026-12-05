namespace Impact.Server.Domain;

// Local presentation policy only. Execution instances, their clocks, event
// cooldowns and committed HP remain in the owning combat runtime unchanged.
public static class CombatBuffPresentationPolicy
{
    public static bool RequiresNativeView(CandidateCombatEffectInstance instance)
    {
        ArgumentNullException.ThrowIfNull(instance);
        var definition = instance.Definition;
        if (!definition.IsEventProjection || definition.Kind is not (1 or 2)
                && !(definition.Kind == 0 && definition.RuntimeProgram?.FiniteOwnerCleanupEvent == true)
            || definition.PeriodTenths != 0 || definition.EventKind != 0
            || definition.EventMacroSlots.Count != 0
            || instance.ExpiresAt is not { } deadline || deadline <= instance.AppliedAt
            || definition.RuntimeProgram is not { } program
            || !program.Definition.IsEventProjection
            || program.Definition.EffectId != definition.EffectId
            || program.Definition.Kind != definition.Kind
            || program.Definition.SourceSha256 != definition.SourceSha256
            || !program.Definition.RawFields.SequenceEqual(definition.RawFields)) return true;

        // Once alone does not imply a transient command: hurt counters,
        // taunts, motion and other commands can retain parent-owned state.
        // Admit only the fully qualified immediate HP capabilities or
        // an otherwise stateless finite self-child End phase. The latter is
        // still a real runtime instance/clock: its canonical End child must
        // execute at expiry, independently of the original event carrier.
        if (program is not
            {
                Gaps.Count: 0, DirectGaps: { Count: 0 }, MacroDiagnostics.Count: 0,
                Start.Count: 0, BasicAttributes.Count: 0,
                Controls.Count: 0, AttributeOverrides.Count: 0, SpellGroups.Count: 0,
                Forms.Count: 0, Rides.Count: 0, Shields.Count: 0,
                DeathProtections.Count: 0, HealthFloors.Count: 0, DamageTransfers.Count: 0, LinearBlocks.Count: 0, SkillBlocks.Count: 0, PetModifiers.Count: 0,
                SpellHits.Count: 0, GeneratedStart.Count: 0, Movement.Count: 0,
                PeriodicHealth.Count: 0, PeriodicCommands.Count: 0,
                PassiveSourceLifecycle: null, EventProgram: null,
                LevelAttributeBasis: null, PeriodicHealthBasis: null,
                AttributeDamageRateLimit: null, AttributeAgainstTargetRateLimit: null,
                PreventRepeat: false
            }) return true;

        // Conditions only decide whether these immediate commands execute;
        // they own no additional future state or native slot. Keep the real
        // runtime instance, predicate, event probability and cooldown intact.
        if (program.Once.Count > 0 && program.End.Count == 0)
            return !program.Once.All(command => IsImmediateHealth(command, definition));

        // A self-directed child gets its own independently qualified native
        // identity. Publishing the command-only parent projection as the
        // same effect/source as its still-live carrier would invent a second
        // native Buff slot and can disconnect the observer before End runs.
        // No raw flag, effect ID or duration is rewritten by this policy.
        return !(program.Conditions.Count == 0 && program.ActorConditions.Count == 0
            && program.Once.Count == 0 && program.End.Count > 0
            && program.End.All(command => command is CandidateEffectTargetChildCommand
                { TargetMode: 1 or 6, InclusiveProbability: >= 0 and <= 100, DurationTenths: > 0 }));
    }

    private static bool IsImmediateHealth(CandidateEffectOnceCommand command, CurrentCombatEffectDefinition definition)
        => command is CandidateEffectFormulaHealthCommand formula
            && formula.EffectId == definition.EffectId && formula.EffectKind == definition.Kind
            || definition.Kind == 1 && command is CandidateEffectPeriodicHealthAction
            {
                EffectKind: 1, FormulaBasis: 0, Stack: 1, Spell: null,
                UsesTargetMaxHp: true, MinimumRate: >= 0 and <= 100,
                MinimumAttackRate: 0, MaximumAttackRate: 0,
                FixedHealthAmount: null, FixedDamageAmount: null, CasterRecoveryRate: null,
                TargetMaxHpAtExecution: null, TopLevelSpellRecovery: false,
                SiphonBudget: null, SiphonHit: null, SiphonTargetHpCeiling: 0
            } maximum
            && maximum.EffectId == definition.EffectId && maximum.MaximumRate == maximum.MinimumRate;
}
