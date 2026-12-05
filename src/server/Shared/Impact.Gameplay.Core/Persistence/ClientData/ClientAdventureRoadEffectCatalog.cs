using System.Collections.Concurrent;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

public sealed record AdventureRoadEffectProjection(IReadOnlyList<PlayerAttributeSourceUpdate> ActiveSources,
    IReadOnlyList<AttributeMacroGap> PendingCenterEffects)
{
    public IReadOnlySet<ushort> GrantedSkills { get; init; } = new HashSet<ushort>();
    public IReadOnlyDictionary<ushort, ushort> SwappedSkills { get; init; } = new Dictionary<ushort, ushort>();
    public IReadOnlyList<EquipmentEffectEvent> Events { get; init; } = [];
}

// The free center is also the client's opening marker. Each listed definition
// is an independent effect root. An unsupported center root remains pending;
// other complete roots still have real source ownership. Purchased nodes keep
// requiring every root before any point is spent.
public sealed class ClientAdventureRoadEffectCatalog(ClientResourceCatalog resources)
{
    private readonly ClientCombatEffectCatalog effects = new(resources);
    private readonly ClientParameterCatalog parameters = new(resources);
    private readonly ClientEffectCommandFactory commands = new(new(resources), new(resources));
    private readonly ClientEquipmentEventCatalog eventCatalog = new(resources);
    private readonly Lazy<ClientAdventureRoadCatalog> roads = new(() => new(resources, new(resources)));
    private readonly ConcurrentDictionary<string, IReadOnlyList<CurrentCombatEffectDefinition>> nodes = new();

    internal CharacterInitialProfile Initialize(CharacterInitialProfile profile, bool administrativeLevelChange = false)
    {
        if (administrativeLevelChange && profile.AdventureRoadNodes.Count != 0)
        {
            if (profile.Level < AdventureRoadDefinition.OpeningLevel) return profile with { AdventureRoadNodes = [] };
            var current = roads.Value.Get(profile.ClassMask);
            if (profile.AdventureRoadNodes.Count > current.Budget(profile.Level))
                return profile with { AdventureRoadNodes = current.ValidateSelection(profile.Level, [AdventureRoadDefinition.CenterPosition]) };
        }
        if (profile.Level < AdventureRoadDefinition.OpeningLevel || profile.AdventureRoadNodes.Count != 0) return profile;
        var definition = roads.Value.Get(profile.ClassMask);
        return profile with { AdventureRoadNodes = definition.ValidateSelection(profile.Level, [AdventureRoadDefinition.CenterPosition]) };
    }

    public AdventureRoadEffectProjection Project(CharacterInitialProfile profile, PlayerAttributeFactory factory)
    {
        if (profile.AdventureRoadNodes.Count == 0) return new([], []);
        var definition = roads.Value.Get(profile.ClassMask);
        definition.ValidateSelection(profile.Level, profile.AdventureRoadNodes);
        var active = new List<PlayerAttributeSourceUpdate>();
        var pendingCenter = new List<AttributeMacroGap>();
        var grants = new HashSet<ushort>(); var swaps = new Dictionary<ushort, ushort>();
        var triggers = new Dictionary<uint, EquipmentEffectEvent>();
        foreach (var position in profile.AdventureRoadNodes)
        {
            var source = Source(profile.ClassMask, position);
            var contributions = new List<PlayerAttributeContribution>();
            var gaps = new List<AttributeMacroGap>();
            var nodeGrants = new HashSet<ushort>(); var nodeSwaps = new Dictionary<ushort, ushort>();
            var nodeEvents = new Dictionary<uint, EquipmentEffectEvent>();
            foreach (var effect in Get(definition.Nodes[position]))
            {
                var rootContributions = new List<PlayerAttributeContribution>();
                var rootGaps = new List<AttributeMacroGap>();
                var rootGrants = new HashSet<ushort>(); var rootSwaps = new Dictionary<ushort, ushort>();
                var rootEvents = new Dictionary<uint, EquipmentEffectEvent>();
                void FinishRoot()
                {
                    if (rootGaps.Count != 0) { gaps.AddRange(rootGaps); return; }
                    contributions.AddRange(rootContributions);
                    nodeGrants.UnionWith(rootGrants);
                    foreach (var (from, to) in rootSwaps)
                    {
                        if (nodeSwaps.TryGetValue(from, out var previous) && previous != to)
                            throw new InvalidDataException($"adventure-road-node-skill-swap-conflict/{position}/{from}");
                        nodeSwaps[from] = to;
                    }
                    foreach (var (id, trigger) in rootEvents) nodeEvents[id] = trigger;
                }
                var ordinary = effect;
                var runtimeProgram = commands.Compile(effect);
                if (effect.OrdinaryMacros.Any(macro => macro.Kind == 2148))
                {
                    try { commands.QualifyAttackTriggerGraph(effect); }
                    catch (InvalidDataException error)
                    { rootGaps.Add(new(effect.EffectId, 0, 2148, error.Message, [])); FinishRoot(); continue; }
                }
                if (effect.EventMacroSlots.Count == 0 && runtimeProgram.PassiveSourceLifecycle is null
                    && (runtimeProgram.Once.Count != 0 || runtimeProgram.End.Count != 0))
                {
                    try
                    {
                        QualifyRuntimeRoot(effect, new HashSet<uint>());
                        rootContributions.Add(factory.Create(source, 0, $"passive.root-effect.{effect.EffectId}", 1,
                            new(AttributeMerge.Maximum, "Current complete source-owned passive self root; common scene effect lifecycle"), effectId: effect.EffectId));
                    }
                    catch (InvalidDataException error) { rootGaps.Add(new(effect.EffectId, 0, 0, error.Message, [])); }
                    FinishRoot();
                    continue; // Runtime owns the entire graph, including hit metadata.
                }
                if (effect.EventMacroSlots.Count != 0)
                {
                    try { rootEvents[effect.EffectId] = eventCatalog.Get(effect.EffectId)
                        ?? throw new InvalidDataException("passive-event-capability-unavailable"); }
                    catch (Exception error) when (error is FormatException or OverflowException or InvalidDataException)
                    { rootGaps.Add(new(effect.EffectId, 0, 0, "adventure-road-event-program-unavailable: " + error.Message, [])); FinishRoot(); continue; }
                    rootContributions.Add(ClientPassiveSourceMarkers.Create(factory, source, effect.EffectId));
                    ordinary = effect with { Macros = CandidateEffectEventCapabilities.OrdinarySourceMacros(effect,
                        rootEvents[effect.EffectId].Program), EventMacroSlots = [] };
                }
                if (runtimeProgram.PassiveSourceLifecycle is { } lifecycle)
                {
                    try
                    {
                        QualifyRuntimeRoot(effect, new HashSet<uint>());
                        rootContributions.Add(factory.Create(source, 0, $"passive.root-effect.{effect.EffectId}", 1,
                            new(AttributeMerge.Maximum, "Current mixed event/source-owned self children; common retirement lifecycle"), effectId: effect.EffectId));
                        var ownedSlots = lifecycle.Definition.Macros.Select(macro => macro.SourceSlot).ToHashSet();
                        ordinary = ordinary with { Macros = ordinary.Macros.Where(macro => !ownedSlots.Contains(macro.SourceSlot)).ToArray() };
                    }
                    catch (InvalidDataException error) { rootGaps.Add(new(effect.EffectId, 0, 0, error.Message, [])); }
                }
                foreach (var macro in ordinary.Macros.Where(m => m.Kind is 2301 or 2304))
                {
                    try { rootContributions.Add(ClientPassiveSkillGrants.AccumulateProjected(macro, effects.HasCurrentSpell,
                        rootGrants, rootSwaps, factory, source, effect.EffectId)); }
                    catch (InvalidDataException error)
                    { rootGaps.Add(new(effect.EffectId, macro.SourceSlot, macro.Kind, error.Message, macro.RawParameters)); }
                }
                ordinary = ordinary with { Macros = ordinary.Macros.Where(m => m.Kind is not (2301 or 2304)).ToArray() };
                var hits = commands.ProjectPassiveSpellHits(ordinary, source, factory);
                rootContributions.AddRange(hits.Contributions);
                rootGaps.AddRange(hits.Gaps);
                var projection = PlayerAttributeMacroFactory.Project(ordinary with
                    { Macros = ordinary.Macros.Where(m => m.Kind != 2215).ToArray() }, source, factory, mainWeaponMask: profile.ClassMask,
                    damageRateLimit: checked((int)parameters.GetNumericValue(439)),
                    againstTargetRateLimit: checked((int)parameters.GetNumericValue(440)), spellGroupExists: effects.HasCurrentSpellGroup,
                    resolveSpellGroupSelector: effects.ResolveCurrentSpellGroupSelector);
                rootContributions.AddRange(projection.Contributions);
                rootGaps.AddRange(projection.Gaps);
                FinishRoot();
            }
            if (gaps.Count != 0)
            {
                if (position != AdventureRoadDefinition.CenterPosition)
                    throw new InvalidDataException("adventure-road-node-effects-unavailable/" + position + "/" + Describe(gaps));
                pendingCenter.AddRange(gaps);
                // Source definitions in C_AdventureRoad's list are separate
                // roots. Keep only failed complete roots pending; FinishRoot
                // has removed all their grants/events/attributes together.
            }
            // The common build plan and Map frame already consume the same
            // permanent movement channels used by weapon specialization. Do
            // not retain the former road-only gate after that consumer exists.
            foreach (var (from, to) in nodeSwaps)
            {
                if (swaps.TryGetValue(from, out var existing) && existing != to)
                    throw new InvalidDataException($"adventure-road-skill-swap-conflict/{from}");
                swaps[from] = to;
            }
            grants.UnionWith(nodeGrants);
            foreach (var (effectId, trigger) in nodeEvents) triggers[effectId] = trigger;
            active.Add(new(source, Array.AsReadOnly(contributions.Select(row => row with { EvaluationOrder = checked((int)position) }).ToArray())));
        }
        return new(active.AsReadOnly(), pendingCenter.AsReadOnly())
        { GrantedSkills = grants, SwappedSkills = new System.Collections.ObjectModel.ReadOnlyDictionary<ushort, ushort>(swaps),
            Events = Array.AsReadOnly(triggers.Values.OrderBy(trigger => trigger.EffectId).ToArray()) };
    }

    public void RequireLearnable(CharacterInitialProfile proposed)
    {
        var factory = new PlayerAttributeFactory(1, PlayerAttributeMacroFactory.QualifiedDefinitions);
        _ = Project(proposed, factory);
    }

    private void QualifyRuntimeRoot(CurrentCombatEffectDefinition definition, HashSet<uint> path)
    {
        if (path.Count > 32 || !path.Add(definition.EffectId)) throw new InvalidDataException("passive-root-effect-cycle");
        var complete = commands.Compile(definition);
        var program = complete.PassiveSourceLifecycle ?? complete;
        if (complete.EventProgram is not null) _ = commands.QualifyPassiveEvent(definition);
        if (program.Gaps.Count != 0 || definition.PeriodTenths != 0
            || program.PeriodicHealth.Count != 0 || program.PeriodicCommands.Count != 0
            || program.DamageTransfers.Count != 0 || program.LinearBlocks.Count != 0 || program.SkillBlocks.Count != 0
            || program.Forms.Count != 0 || program.Rides.Count != 0 || program.Movement.Count != 0)
            throw new InvalidDataException("passive-root-self-lifecycle-unqualified/" + definition.EffectId);
        foreach (var command in program.Once.Concat(program.End))
        {
            var children = command switch
            {
                CandidateEffectConditionalChildrenCommand child => child.ChildIds,
                CandidateEffectTargetChildCommand { TargetMode: 1 or 6 or 13 } child => new[] { child.ChildId },
                CandidateEffectRemoveCommand => Array.Empty<uint>(),
                CandidateEffectSpellPresentationCommand => Array.Empty<uint>(),
                _ => throw new InvalidDataException("passive-root-command-owner-unavailable/" + definition.EffectId)
            };
            foreach (var id in children)
                QualifyRuntimeRoot(effects.Get(id).Definition ?? throw new InvalidDataException("passive-root-child-source/" + id), path);
        }
        path.Remove(definition.EffectId);
    }

    private IReadOnlyList<CurrentCombatEffectDefinition> Get(AdventureRoadNode node) => nodes.GetOrAdd(string.Join(';', node.DefinitionIds), _ =>
        Array.AsReadOnly(node.DefinitionIds.Select(id => effects.Get(id).Definition
            ?? throw new InvalidDataException($"adventure-road-effect-source/{node.Position}/{id}/{effects.Get(id).Reason}")).ToArray()));

    public static AttributeSource Source(uint classMask, uint position)
        => new(AttributeSourceKind.Passive, $"adventure-road/{classMask}/{position}");
    private static string Describe(IEnumerable<AttributeMacroGap> gaps) => string.Join(';', gaps.Select(g =>
        $"effect{g.EffectId}:slot{g.SourceSlot}:macro{g.MacroKind}:{g.Reason}"));
}
