using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

public sealed record WeaponExpertEffectProjection(IReadOnlyList<PlayerAttributeSourceUpdate> Sources,
    IReadOnlyList<EquipmentEffectEvent> Events, IReadOnlySet<ushort> GrantedSkills,
    IReadOnlyDictionary<ushort, ushort> SwappedSkills);

// A specialization produces complete passive sources. Core/conditional math
// remains with the common factory; selected skill registrations are a separate
// consumer. Unsupported compound nodes fail before selection/point commit.
public sealed class ClientWeaponExpertEffectCatalog(ClientResourceCatalog resources)
{
    private readonly ClientWeaponExpertCatalog catalog = new(resources);
    private readonly ClientCombatEffectCatalog effects = new(resources);
    private readonly ClientEquipmentEventCatalog events = new(resources);
    private readonly ClientParameterCatalog parameters = new(resources);
    private readonly ClientEffectCommandFactory commands = new(new(resources), new(resources));

    public WeaponExpertEffectProjection Project(CharacterInitialProfile profile, PlayerAttributeFactory factory)
    {
        profile.WeaponExpert.Validate();
        var state = profile.WeaponExpert;
        if (profile.Level < catalog.OpeningLevel || state.SelectedBranch < 0) return new([], [], new HashSet<ushort>(), new Dictionary<ushort, ushort>());
        if (!state.Weapons.TryGetValue(profile.ClassMask, out var branches))
            throw new InvalidDataException("weapon-expert-active-weapon-state-missing");
        var branch = branches[state.SelectedBranch];
        if (catalog.AllocationCost(profile.ClassMask, branch.Allocation) > state.Budget(profile.ClassMask))
            throw new InvalidDataException("weapon-expert-persisted-points-invalid");
        var sources = new List<PlayerAttributeSourceUpdate>(); var triggers = new Dictionary<uint, EquipmentEffectEvent>();
        var grants = new HashSet<ushort>(); var swaps = new Dictionary<ushort, ushort>();
        foreach (var definition in catalog.Route(profile.ClassMask, state.SelectedBranch))
            Node(definition.Id, definition.EffectsAt(branch.Level), 1);
        foreach (var (id, rank) in branch.Allocation.OrderBy(pair => pair.Key))
            Node(id, [catalog.Definitions[id].CommonEffectId], rank);
        return new(sources.AsReadOnly(), Array.AsReadOnly(triggers.Values.OrderBy(e => e.EffectId).ToArray()),
            grants, new System.Collections.ObjectModel.ReadOnlyDictionary<ushort, ushort>(swaps));

        void Node(uint definitionId, IReadOnlyList<uint> ids, ushort stack)
        {
            var source = new AttributeSource(AttributeSourceKind.Passive,
                $"weapon-expert/{profile.ClassMask}/{state.SelectedBranch}/{definitionId}");
            var contributions = new List<PlayerAttributeContribution>();
            var path = new HashSet<uint>();
            foreach (var id in ids) Expand(id, 0);
            sources.Add(new(source, Array.AsReadOnly(contributions.ToArray())));

            void Expand(uint id, int depth)
            {
                if (depth > 16 || !path.Add(id)) throw new InvalidDataException($"weapon-expert-effect-cycle/{definitionId}/{id}");
                var effect = effects.Get(id).Definition ?? throw new InvalidDataException($"weapon-expert-effect-missing/{definitionId}/{id}");
                if (effect.PeriodTenths != 0) throw new InvalidDataException($"weapon-expert-periodic-owner-unavailable/{id}");
                if (effect.EventMacroSlots.Count != 0)
                {
                    if (stack != 1) throw new InvalidDataException($"weapon-expert-event-rank-owner-unavailable/{id}");
                    try { triggers[id] = events.Get(id)
                        ?? throw new InvalidDataException("passive-event-capability-unavailable"); }
                    catch (Exception error) when (error is FormatException or OverflowException or InvalidDataException)
                    { throw new InvalidDataException($"weapon-expert-event-unavailable/{id}: {error.Message}", error); }
                    contributions.Add(ClientPassiveSourceMarkers.Create(factory, source, id));
                }
                var ordinary = new List<CurrentCombatEffectMacro>();
                var ordinaryMacros = triggers.TryGetValue(id, out var eventOwner)
                    ? CandidateEffectEventCapabilities.OrdinarySourceMacros(effect, eventOwner.Program) : effect.OrdinaryMacros.ToArray();
                var ownedSlots = new HashSet<int>();
                if (ordinaryMacros.Any(macro => macro.Kind is 1823 or 2302 or 7002))
                {
                    var lifecycle = commands.Compile(effect).PassiveSourceLifecycle;
                    if (lifecycle is null) throw new InvalidDataException($"weapon-expert-source-lifecycle-unavailable/{id}");
                    ownedSlots.UnionWith(lifecycle.Definition.Macros.Select(macro => macro.SourceSlot));
                    if (ordinaryMacros.Where(macro => macro.Kind is 1823 or 2302 or 7002).Any(macro => !ownedSlots.Contains(macro.SourceSlot)))
                        throw new InvalidDataException($"weapon-expert-source-lifecycle-slot-unavailable/{id}");
                    contributions.Add(factory.Create(source, 0, $"passive.root-effect.{id}", stack,
                        new(AttributeMerge.Maximum, "Current mixed grant/removal source; local admission cleanup through common passive lifecycle"), effectId: id));
                }
                foreach (var macro in ordinaryMacros)
                {
                    if (ownedSlots.Contains(macro.SourceSlot)) continue; // The exact source lifecycle owns its presentation/removal.
                    var p = macro.Command?.Parameters;
                    if (macro.Kind is 2301 or 2304 or 1082 or 2215)
                    {
                        if (p is not { Count: 6 } || p.Any(value => value != decimal.Truncate(value)))
                            throw new InvalidDataException($"weapon-expert-macro-input/{id}/{macro.SourceSlot}");
                        if (macro.Kind is 2301 or 2304)
                        {
                            contributions.Add(ClientPassiveSkillGrants.AccumulateProjected(macro, effects.HasCurrentSpell, grants, swaps,
                                factory, source, effect.EffectId));
                        }
                        else if (macro.Kind == 2215)
                        {
                            if (stack != 1) throw new InvalidDataException($"weapon-expert-hit-rank-unmapped/{id}");
                            var hits = commands.ProjectPassiveSpellHits(effect with { Macros = [macro], EventMacroSlots = [] }, source, factory);
                            if (!hits.Complete) throw new InvalidDataException($"weapon-expert-hit-input/{id}/"
                                + string.Join(';', hits.Gaps.Select(gap => gap.Reason)));
                            contributions.AddRange(hits.Contributions.Select(hit => hit with { EvaluationOrder = checked((int)definitionId) }));
                        }
                        else
                        {
                            // Existing1082 decoder: guaranteed self child with
                            // the permanent -2 lifetime. Other selectors/durations
                            // need a lifecycle owner, never an immediate fallback.
                            if (p[0] < 100 || p[0] > short.MaxValue || p[1] is <= 0 or > uint.MaxValue
                                || p[2] != -2 || p.Skip(3).Any(value => value != 0))
                                throw new InvalidDataException($"weapon-expert-child-lifecycle-unavailable/{id}/{macro.SourceSlot}");
                            Expand(checked((uint)p[1]), depth + 1);
                        }
                    }
                    else ordinary.Add(macro);
                }
                var projection = PlayerAttributeMacroFactory.Project(effect with { Macros = ordinary, EventMacroSlots = [] },
                    source, factory, mainWeaponMask: profile.ClassMask,
                    damageRateLimit: checked((int)parameters.GetNumericValue(439)),
                    againstTargetRateLimit: checked((int)parameters.GetNumericValue(440)),
                    levelAttributeBasis: ordinary.Any(m => m.Kind == 2082) ? effects.ReadCandidateLevelAttributeBasis(profile.Level) : null,
                    spellGroupExists: effects.HasCurrentSpellGroup, resolveSpellGroupSelector: effects.ResolveCurrentSpellGroupSelector);
                if (!projection.Complete) throw new InvalidDataException($"weapon-expert-effect-unqualified/{definitionId}/{id}/"
                    + string.Join(';', projection.Gaps.Select(g => $"slot{g.SourceSlot}:macro{g.MacroKind}:{g.Reason}")));
                contributions.AddRange(projection.Contributions.Select(c => c with
                {
                    Value = c.Rule.Merge != AttributeMerge.Add ? c.Value
                        : c.Definition.Unit is AttributeUnit.PercentagePoints or AttributeUnit.Scalar || c.Definition.NativeKey.HasValue
                            ? (float)(c.Value * stack) : c.Value * stack,
                    EvaluationOrder = checked((int)definitionId)
                }));
                path.Remove(id);
            }
        }
    }
    public void RequireLearnable(CharacterInitialProfile proposed)
        => _ = Project(proposed, new PlayerAttributeFactory(1, PlayerAttributeMacroFactory.QualifiedDefinitions));
}
