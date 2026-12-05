using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

public sealed partial class ClientEffectCommandFactory
{
    internal CandidateEffectEventProgram QualifyPassiveEvent(CurrentCombatEffectDefinition source)
    {
        var trigger = DecodeEventProgram(source);
        ValidateEventChildren(trigger.Program, new HashSet<uint> { source.EffectId }, 0);
        return trigger;
    }

    internal void QualifyAttackTriggerGraph(CurrentCombatEffectDefinition source)
    {
        var program = Compile(source);
        if (program.Gaps.Count != 0)
            throw new InvalidDataException("attack-trigger-root-program: " + string.Join(';', program.Gaps));
        ValidateEventChildren(program, new HashSet<uint> { source.EffectId }, 0);
    }

    private void ValidateEventChildren(CandidateCombatEffectProgram program, HashSet<uint> path, int depth)
    {
        if (depth > 32) throw new InvalidDataException("equipment-event-child-depth-exceeded");
        var phases = program.Once.Concat(program.End).Concat(program.PeriodicCommands).ToArray();
        var ids = phases.OfType<CandidateEffectChildCommand>().SelectMany(command => command.ChildIds)
            .Concat(phases.OfType<CandidateEffectConditionalChildrenCommand>().SelectMany(command => command.ChildIds))
            .Concat(phases.OfType<CandidateEffectActivityChildCommand>().Select(command => command.ChildId))
            .Concat(phases.OfType<CandidateEffectTargetChildCommand>().Select(command => command.ChildId))
            .Concat(phases.OfType<CandidateEffectChildByTypeCommand>().Select(command => command.ChildId))
            .Concat(program.SpellHits.Select(command => command.EffectId))
            .Concat(program.BasicAttributes.Where(macro => macro.Kind == 2144).Select(macro => checked((uint)macro.Command!.Parameters[1])))
            .Concat(program.BasicAttributes.Where(macro => macro.Kind == 2148).Select(macro => checked((uint)macro.Command!.Parameters[1])))
            .Concat(program.BasicAttributes.Where(macro => macro.Kind == 2149).Select(macro => checked((uint)macro.Command!.Parameters[2]))).Distinct();
        foreach (var id in ids)
        {
            if (!path.Add(id)) throw new InvalidDataException($"equipment-event-child-cycle/{id}");
            var definition = definitions.Get(id).Definition ?? throw new InvalidDataException($"equipment-event-child-source/{id}");
            var child = Compile(definition);
            if (child.Gaps.Count != 0) throw new InvalidDataException($"equipment-event-child/{id}:" + string.Join(';', child.Gaps));
            ValidateEventChildren(child, path, depth + 1);
            if (child.EventProgram is { } nested) ValidateEventChildren(nested.Program, path, depth + 1);
            path.Remove(id);
        }
    }

    private void DecodeCooldownShift(CurrentCombatEffectDefinition definition, CurrentCombatEffectMacro macro, Emission output)
    {
        var p = macro.Command!.Parameters;
        if (p[0] != 0 || p.Skip(2).Any(v => v != 0) || p[1] != decimal.Truncate(p[1])
            || p[1] is < short.MinValue or > short.MaxValue) throw new FormatException("active-cooldown-shift-selector-unmapped");
        output.Once.Add(new CandidateEffectCooldownShiftCommand(macro.SourceSlot, (int)p[1]));
    }
    internal CandidateEffectEventProgram DecodeEventProgram(CurrentCombatEffectDefinition source)
    {
        int Value(int column) => source.RawFields[column - 1].Length == 0 ? 0 : int.Parse(source.RawFields[column - 1], System.Globalization.CultureInfo.InvariantCulture);
        var kind = Value(48); var flags = Value(49); var duration = Value(45); var cooldown = Value(55);
        var period = Value(46); var stack = Value(58);
        // Current original56/57 are preserved raw inputs. V15 C98B00 ->
        // 8D336B/8D3382 projects them into the event conflict group/priority.
        // Impact's client parser narrows56 to BYTE; do not copy that lossy
        // presentation storage into the server's candidate WORD group policy.
        var conflictGroup = Value(56); var priority = Value(57);
        // Current event headers also carry0x200 (e.g. timed on-attack
        // execution sources). Reuse the existing repeat-rejection lifecycle;
        // this is an explicit local policy, not an ignored presentation bit.
        // 0x8000 already belongs to the common lower-level refresh gate.
        // Current0x200000 event rows use the same attack/child phases; retain
        // that raw metadata with the ordinary lifecycle's local policy. This
        // does not promote the unknown client flag meaning to confirmed.
        // Current event12 rows152030/156173 explicitly say one execution per
        // killed biology. The scene queues that real committed death for the
        // exact living killer; it is neither an attack nor a clock event.
        if (source.EventKind is not (1 or 2 or 3 or 4 or 8 or 10 or 12 or 16) || source.EventProbability is < 1 or > 100
            || kind is not (0 or 1 or 2) || duration < 0 && duration != -2
            || duration > int.MaxValue / 100 || cooldown < 0
            || period is < 0 or > short.MaxValue || stack is < 0 or > short.MaxValue
            || conflictGroup is < 0 or > ushort.MaxValue || priority is < 0 or > byte.MaxValue
            || Value(50) != 0)
            throw new InvalidDataException("effect-event-header-owner-unavailable");
        var unmappedFlags = unchecked((uint)flags) & ~0x309A2Au;
        if (unmappedFlags is not (0 or 0x10000 or 0x40 or 0x10 or 0x4))
        {
            var missingCommands = source.EventMacros.Where(macro => Describe(macro.Kind).Status != EffectCommandMappingStatus.ExistingCandidate)
                .Select(macro => $"slot{macro.SourceSlot}:macro{macro.Kind}:{Describe(macro.Kind).Status}").ToArray();
            throw new InvalidDataException($"effect-event-header-flags-unqualified/raw0x{flags:X}/unsupported0x{unmappedFlags:X}"
                + (missingCommands.Length == 0 ? "" : "/event-commands=" + string.Join(',', missingCommands)));
        }
        CandidateEffectActorPresentationCommand? Presentation(int effectColumn, int boneColumn)
        {
            var raw = source.RawFields[effectColumn - 1]; var bone = Value(boneColumn);
            if (raw.Length == 0 && bone == 0) return null;
            if (raw.Length < 2 || raw[0] is not ('s' or 'S')
                || !int.TryParse(raw.AsSpan(1), System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture, out var effect)
                || effect <= 0 || !raw.Equals("s" + effect.ToString("D5", System.Globalization.CultureInfo.InvariantCulture), StringComparison.OrdinalIgnoreCase)
                || bone is < 0 or > short.MaxValue || !definitions.HasActorPresentation(effect))
                throw new InvalidDataException($"effect-event-presentation-pair-unavailable/columns{effectColumn},{boneColumn}");
            return new(-effectColumn, effect, (short)bone);
        }
        // Current51/52 and53/54 are paired s-resource/bone-shaped values.
        // Explicit local policy: emit qualified attached FX at admission/end.
        // Compound scaling syntax and original50 controls remain unavailable;
        // original columns stay anonymous and do not become confirmed fields.
        var startPresentation = Presentation(51, 52); var endPresentation = Presentation(53, 54);
        // Current original62 has3115 nonempty text rows (e.g. the event's
        // localized label), original63 has8 nonempty text rows. Neither has a
        // numeric row. Preserve both raw/unverified columns; parsing them as
        // integer business gates falsely rejected complete current programs.
        // An empty-kind event carrier has no owned Buff phase. Its current
        // interval is a local rearm policy, while its command graph executes
        // once per real event. Do not turn a 0.1s carrier with a 1s interval
        // into an aura that expires before it can execute its first command.
        var projectedMacros = source.EventMacros.ToArray();
        var selfAbsence = source.OrdinaryMacros.Where(macro => macro.Kind == 3104
            && macro.Command?.Parameters is { Count: 6 } parameters
            && parameters[0] == source.EffectId && parameters.Skip(1).All(value => value == 0)).ToArray();
        var activeInstanceGuard = source.EventKind is 1 or 2 or 16 && kind is 1 or 2 && duration > 0
            && Math.Max(1, stack) == 1 && selfAbsence.Length == 1 && source.OrdinaryMacros.Count() == 1;
        if (activeInstanceGuard) projectedMacros = projectedMacros.Concat(selfAbsence).ToArray();
        if (source.Kind == 1 && source.PeriodTenths == 0 && source.EventKind == 3 && kind == 1 && duration > 0 && period > 0
            && source.OrdinaryMacros.Any() && source.Macros.All(macro => macro.Kind == 7001)
            && source.Macros.All(macro => macro.Command?.Parameters is { Count: 6 } p
                && p[0] == 4 && p[1] == 0 && p[2] > 0 && p[4] > 0 && p[5] == 0)
            && source.OrdinaryMacros.All(macro => projectedMacros.Any(eventMacro =>
                macro.Command!.Parameters.Take(3).SequenceEqual(eventMacro.Command!.Parameters.Take(3))
                && macro.Command.Parameters[4] == eventMacro.Command.Parameters[4])))
        {
            // Current mixed received-hit aura rows pair identical radius,
            // recipient and child duration. Local candidate: both complete
            // hostile child payloads share the finite event's periodic phase;
            // never cast an ordinary sibling once at permanent-source entry.
            // Raw event slot ordinals remain unchanged in the source row.
            projectedMacros = source.Macros.ToArray();
        }
        var view = source with { Kind = (uint)kind, Flags = (uint)flags, PeriodTenths = kind == 0 ? 0u : (uint)period,
            ConflictGroup = (ushort)conflictGroup, Priority = (byte)priority, RawMaximumStack = (ushort)Math.Max(1, stack),
            Macros = projectedMacros, EventMacroSlots = [], EventKind = 0, EventProbability = 0,
            IsEventProjection = true };
        var program = Compile(view);
        if (program.Gaps.Count != 0) throw new InvalidDataException("effect-event-program: " + string.Join(';', program.Gaps));
        program = program with
        {
            Once = startPresentation is null ? program.Once : Array.AsReadOnly(program.Once.Prepend(startPresentation).ToArray()),
            End = endPresentation is null ? program.End : Array.AsReadOnly(program.End.Append(endPresentation).ToArray()),
            Conditions = !activeInstanceGuard ? program.Conditions : Array.AsReadOnly(program.Conditions.Select(condition =>
                condition.EffectId == source.EffectId && !condition.RequirePresent && !condition.SubjectCaster
                    && !condition.SubjectOwner && !condition.ByType
                    ? condition with { ActiveEventInstanceOnly = true } : condition).ToArray())
        };
        if (activeInstanceGuard && !program.Conditions.Any(condition => condition.ActiveEventInstanceOnly))
            throw new InvalidDataException("effect-event-active-instance-self-guard-unqualified");
        if (unmappedFlags == 0x10)
        {
            // Current finite attack/critical-stack descriptions promise one
            // complete clear, then their explicit End reward. Restrict this
            // candidate to the entire bounded attribute/self-End capability.
            if (source.EventKind is not (1 or 16) || duration <= 0 || period != 0
                || !CandidateEffectEventCapabilities.IsCriticalConsumedAttributeStack(program))
                throw new InvalidDataException($"effect-event-critical-stack-lifecycle-unqualified/raw0x{flags:X}");
            foreach (var end in program.End.Cast<CandidateEffectTargetChildCommand>())
            {
                var child = definitions.Get(end.ChildId).Definition is { } childDefinition ? Compile(childDefinition) : null;
                if (child is null || !CandidateEffectEventCapabilities.IsFiniteAttributeOnlyEvent(child with
                    { Definition = child.Definition with { IsEventProjection = true } }))
                    throw new InvalidDataException("effect-event-critical-stack-self-end-child-unqualified/" + end.ChildId);
            }
            program = program with { ConsumeOnOutgoingCritical = true };
        }
        if (unmappedFlags == 0x10000)
        {
            // Current same-bit rows include both finite attribute projections
            // and unrelated controls/areas/permanent effects. Only the complete
            // finite attribute capability gains this explicit local lifetime:
            // a real instance/stack/conflict, normal refresh and expiry rollback.
            // Keep raw flags untouched; this is not a general mask expansion.
            if (duration <= 0 || !CandidateEffectEventCapabilities.IsFiniteAttributeOnlyEvent(program))
                throw new InvalidDataException($"effect-event-finite-attribute-lifecycle-unqualified/raw0x{flags:X}");
            program = program with { FiniteAttributeEventLifecycle = true };
        }
        if (unmappedFlags == 0x4)
        {
            // Current same-bit received-hit sources pair permanent HP/defence
            // with a finite2034 incoming-damage reduction view. Only that
            // complete attribute capability uses ordinary refresh/expiry here;
            // raw0x4 on other payloads is not a general event permission.
            if (source.EventKind != 3 || kind != 1 || duration <= 0 || period != 0
                || program.Definition.MaximumStack != 1 || program.Start.Count != 0
                || program.BasicAttributes.Count == 0 || program.BasicAttributes.Any(macro => macro.Kind != 2034)
                || !CandidateEffectEventCapabilities.IsFiniteAttributeOnlyEvent(program))
                throw new InvalidDataException($"effect-event-finite-incoming-damage-attribute-unqualified/raw0x{flags:X}");
            program = program with { FiniteAttributeEventLifecycle = true };
        }
        var replacesSource = false;
        uint replacementEndEffect = 0;
        if (unmappedFlags == 0x40)
        {
            // Current received-damage sleep descriptions promise waking plus
            // a finite immunity state. Their source/event share a conflict
            // group with increasing priority. Only this complete transition
            // capability gains a local exact-source replacement lifecycle;
            // the raw bit remains unknown on unrelated event payloads.
            var ordinary = Compile(source with { Macros = source.OrdinaryMacros.ToArray(), EventMacroSlots = [],
                EventKind = 0, EventProbability = 0 });
            if (source.Kind != 2 || source.EventKind != 3 || duration <= 0 || source.ConflictGroup == 0
                || conflictGroup != source.ConflictGroup || priority <= source.Priority
                || ordinary.Gaps.Count != 0 || ordinary.Controls.Count != 3
                || !new[] { CandidateEffectControl.NoMove, CandidateEffectControl.NoAttack, CandidateEffectControl.NoMagic }
                    .All(control => ordinary.Controls.Any(command => command.Control == control))
                || !CandidateEffectEventCapabilities.IsFiniteAttributeOnlyEvent(program))
                throw new InvalidDataException($"effect-event-source-replacement-lifecycle-unqualified/raw0x{flags:X}");
            if (ordinary.End is not [CandidateEffectTargetChildCommand { TargetMode: 1, InclusiveProbability: 100 } end]
                || end.DurationTenths != duration || end.DurationTenths <= 0)
                throw new InvalidDataException("effect-event-source-replacement-complete-end-required");
            var marker = definitions.Get(end.ChildId).Definition is { } markerDefinition ? Compile(markerDefinition) : null;
            if (marker is not { Gaps.Count: 0, Definition.Kind: 1, Definition.Macros.Count: 0, EventProgram: null }
                || marker.Definition.ConflictGroup != source.ConflictGroup || marker.Definition.Priority < priority
                || marker.Once.Count != 0 || marker.End.Count != 0 || marker.PeriodicCommands.Count != 0
                || marker.Controls.Count != 0 || marker.BasicAttributes.Count != 0 || marker.Start.Count != 0)
                throw new InvalidDataException("effect-event-source-replacement-end-marker-unqualified");
            replacesSource = true;
            replacementEndEffect = end.ChildId;
        }
        // A current empty-kind event may have a real finite deadline and
        // only an explicit self-cleanup End graph. Preserve that deadline and
        // End phase: running the cleanup at Started would erase the source's
        // spell-hit modifier before its actual impact.
        var finiteOwnerCleanup = kind == 0 && duration > 0 && period == 0
            && CandidateFiniteOwnerModifierCapabilities.IsCleanupEvent(program, id =>
                definitions.Get(id).Definition is { } child ? new(Compile(child), null) : new(null, "missing-current-definition"));
        if (kind == 0 && !finiteOwnerCleanup && !CandidateEffectEventCapabilities.IsDirectCommandOnlyCarrier(program))
            throw new InvalidDataException("effect-event-kind-zero-needs-command-only-carrier");
        if (finiteOwnerCleanup) program = program with { FiniteOwnerCleanupEvent = true };
        program = program with { Definition = view with { RuntimeProgram = program } };
        if (duration == 0 && (program.BasicAttributes.Count != 0 || program.Start.Count != 0
            || program.Shields.Count != 0 || program.DamageTransfers.Count != 0 || program.LinearBlocks.Count != 0 || program.SkillBlocks.Count != 0))
            throw new InvalidDataException("effect-event-zero-duration-requires-direct-program");
        return new(source.EventKind, source.EventProbability, kind == 0 && !finiteOwnerCleanup || duration == 0 ? -1 : duration,
            kind == 0 ? Math.Max(cooldown, period) : cooldown, program)
            { ReplacesSourceInstance = replacesSource, SourceReplacementEndEffectId = replacementEndEffect };
    }
    private void DecodeExtendedAttribute(CurrentCombatEffectDefinition definition, CurrentCombatEffectMacro macro, Emission output)
    {
        var factory = new PlayerAttributeFactory(1, PlayerAttributeMacroFactory.QualifiedDefinitions);
        if (macro.Kind is 2305 or 2107) output.DamageRateLimit ??= definitions.AttributeDamageRateLimit;
        // Dynamic selector0 is resolved from the actual owner at publication.
        _ = PlayerExtendedCombatMacros.Project(definition, macro, new(AttributeSourceKind.Buff, "compile"), factory, null, 1,
            damageRateLimit: output.DamageRateLimit);
        output.BasicAttributes.Add(macro);
    }
}
