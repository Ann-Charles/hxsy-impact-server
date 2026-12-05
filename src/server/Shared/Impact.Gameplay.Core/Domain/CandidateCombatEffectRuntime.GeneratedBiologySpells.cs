namespace Impact.Server.Domain;

public sealed partial class CandidateCombatEffectRuntime
{
    private void ExecuteGeneratedBiologySpell(Work work, CandidateEffectGeneratedBiologySpellCommand command,
        CombatEffectEntity caster, ushort level, TimeSpan now, CandidateCombatEffectInstance? parent)
    {
        if (publishingScene is not SharedSceneInstance scene || level is < 1 or > 100
            || !work.Owners.TryGetValue(caster, out var source))
            throw new Gap("generated-biology-spell-scene-source-or-reference-unavailable");
        try
        {
            if (parent is null || parent.Caster != caster || parent.Level != level
                || parent.Definition.Kind is not (1 or 2) || parent.Definition.IsEventProjection
                || parent.Definition.SourceSha256 != command.EffectSourceSha256
                || !parent.Definition.Macros.Any(macro => macro.SourceSlot == command.SourceSlot && macro.Kind == 1999
                    && macro.Command?.Parameters is { Count: 6 } values && values[0] == command.Skill && values[1] == 0
                    && values[2] == (command.NativeSecondFlag ? 1 : 0) && values.Skip(3).All(value => value == 0)))
                throw new Gap("generated-biology-spell-exact-parent-link-unavailable");
            var biology = scene.ReadGeneratedBiologySpellSource(caster);
            var action = command.Resolve(biology, level);
            var spell = action.Definition;
            CandidateGeneratedBiologySpellCapabilities.RequireDefinition(spell);
            if (spell.SkillId != command.Skill || spell.FormulaKey != level)
                throw new Gap("generated-biology-spell-current-reference-mismatch");
            // Qualify the entire target-root class before checking recipients.
            // An empty circle must not conceal an unknown or partial graph.
            foreach (var effect in spell.EffectIds)
            {
                var lookup = programs(effect);
                if (lookup.Program is not { } program
                    || !CandidateGeneratedBiologySpellCapabilities.IsCompletePureTargetRoot(program, command.EffectSourceSha256))
                    throw new Gap($"generated-biology-spell-target-root-graph-unqualified/{spell.SkillId}/{effect}: "
                        + (lookup.Reason ?? string.Join(';', lookup.Program?.Gaps ?? [])));
            }
            var snapshot = scene.PreviewCombatAttributes(caster, AttributeSources(source));
            if (snapshot is not { CanCalculateCombat: true, Core.Biology: not null })
                throw new Gap("generated-biology-spell-source-frame-unavailable");
            var qualification = command.QualifySource(PredicateState(source, source.Effects.KnownState), snapshot)
                ?? throw new Gap("generated-biology-spell-source-modifiers-unqualified");
            var targets = scene.ReadGeneratedBiologySpellTargets(caster, spell.AreaShapeExtent, out var center);
            if (targets.Any(target => !work.Owners.ContainsKey(target)))
                throw new Gap("generated-biology-spell-recipient-runtime-owner-unavailable");
            var cast = new CandidateGeneratedBiologySpellCast(action, caster, center);
            foreach (var target in targets)
            {
                var targetState = work.Owners[target];
                var targetFrame = scene.PreviewCombatAttributes(target, AttributeSources(targetState))
                    ?? throw new Gap("generated-biology-spell-target-frame-unavailable");
                var damage = scene.ResolveGeneratedBiologySpell(spell, caster, target, snapshot, targetFrame,
                    new EffectDamageRandom(Draw), out var liveHp, out var maximum, out var canReceiveDamage);
                var hp = work.AttackHealth.GetValueOrDefault(target, liveHp);
                var amount = !canReceiveDamage || damage.Outcome == CandidateOrdinaryMeleeOutcome.Miss ? 0 : damage.ResolvedDamage;
                var health = ResolveHealthChange(work, target, hp, maximum, -(long)amount,
                    new(caster, spell.SkillId, command.SourceSlot));
                work.AttackHealth[target] = health.After;
                var attack = new CandidateEffectAttackContext(caster, target, damage.ResolvedDamage, damage.Outcome, health.After)
                {
                    CanReceiveDamage = canReceiveDamage, ActualDamage = checked((int)health.Damage),
                    SpellSource = spell, SkillOrigin = CandidateEffectSkillOrigin.From(spell),
                    ReferenceLevel = level, GeneratedBiologySpell = cast
                };
                AddResolvedHealth(work, caster, target, command.SourceSlot, spell.SkillId, health, attack);
                work.ExecutedSpells.Add(new(spell.SkillId, command.SourceSlot, caster, target,
                    parent?.InstanceId, parent?.Definition.EffectId));
                var roots = CandidatePlayerSpellEffectRoots.Create(spell, caster, target, level, qualification.Duration,
                    spell.EffectIds.ToDictionary(effect => effect, _ => new CandidateSpellRootEffectEligibility(
                        canReceiveDamage && health.After > 0 && damage.Outcome != CandidateOrdinaryMeleeOutcome.Miss,
                        true, "Current1999 typed NPC centered spell; exact staged player damage and complete target roots")), attack);
                var previousSpell = work.SpellSource;
                var previousOrigin = work.SkillOrigin;
                var previousPersistent = work.PersistSelfEffect;
                try
                {
                    foreach (var root in roots)
                    {
                        var mutation = ApplyRoot(work, root, now);
                        if (!mutation.Accepted && !IsExpectedTriggeredRootRefusal(mutation)
                            && !(mutation.Reason == "spell-root-refused-before-roll"
                                && (!canReceiveDamage || health.After == 0 || damage.Outcome == CandidateOrdinaryMeleeOutcome.Miss)))
                            throw new Gap(mutation.Reason ?? "generated-biology-spell-target-root-refused");
                    }
                }
                finally { work.SpellSource = previousSpell; work.SkillOrigin = previousOrigin; work.PersistSelfEffect = previousPersistent; }
            }
            // No eligible actual player is a legal empty application. The
            // enclosing original periodic clock still completes/requeues once.
        }
        catch (Exception error) when (error is InvalidDataException or FormatException or OverflowException)
        { throw new Gap(error.Message); }
    }
}
