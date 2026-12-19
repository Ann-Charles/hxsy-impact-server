using System.Globalization;

namespace Impact.Server.Domain;

public sealed record SceneGeneratorCountCondition(uint PlacementId, uint Compare, uint Quantity)
    : SceneEventCondition(SceneEventCapabilities.GeneratorCount);
public sealed record SceneGeneratorControl(uint PlacementId, bool Resume, bool Clear)
    : SceneEventAction(SceneEventCapabilities.GeneratorControl);
public sealed record SceneGeneratorAction(uint PlacementId, ushort ActionId, string? Dialogue, int Seconds, bool Invincible)
    : SceneEventAction(SceneEventCapabilities.MonsterAction);
public sealed record SceneGeneratorEventGraph(uint MapId, uint RootEventId,
    IReadOnlyDictionary<uint, SceneEventProgram> Events, IReadOnlyDictionary<uint, bool> InitialStates);

public sealed record SceneGeneratorHookGap(uint MapId, uint PlacementId, int Column, uint EventId, string Diagnostic);

public sealed record SceneGeneratorLifecycle(uint DeathEventRaw, int LifetimeSeconds, SceneEventProgram? DeathProgram)
{
    public bool NonCombatScriptActor { get; init; }
    public IReadOnlyDictionary<int, SceneGeneratorEventGraph> Hooks { get; init; } = new Dictionary<int, SceneGeneratorEventGraph>();
    // Population is independent of a future event consumer. Keep every
    // unqualified source root, so activation reports the actual missing hook.
    public IReadOnlyDictionary<int, SceneGeneratorHookGap> DeferredHooks { get; init; } = new Dictionary<int, SceneGeneratorHookGap>();
    public ScenePatrolRoute? Patrol { get; init; }
    public IReadOnlyDictionary<uint, SceneEventProgram> PatrolEvents { get; init; } = new Dictionary<uint, SceneEventProgram>();
    public IReadOnlyList<uint> BirthEffects { get; init; } = [];
    public SceneActorPresentation? BirthPresentation { get; init; }
    public ushort? IdleMotion { get; init; }
}

// NPC/object population and complete-lifecycle qualification are separate. DeathEvent,
// lifetime and count/control semantics are explicitly V15 candidates (B21).
public static class CandidateSceneGeneratorLifecycle
{
    // Existing effect/tool preflights request a complete lifecycle. Preserve
    // that contract: a population plan with retained hooks is not full support.
    public static IReadOnlyDictionary<uint, SceneGeneratorLifecycle> Qualify(SceneMapData map)
    {
        var complete = QualifyPopulation(map).Where(pair => pair.Value.DeferredHooks.Count == 0).ToDictionary();
        while (true)
        {
            var invalid = complete.Where(pair => Programs(pair.Value).SelectMany(program => program.Branches)
                .SelectMany(SceneEventDependencies.Generators).Any(id => !complete.ContainsKey(id)))
                .Select(pair => pair.Key).ToArray();
            if (invalid.Length == 0) return complete;
            foreach (var id in invalid) complete.Remove(id);
        }
    }

    public static IReadOnlyDictionary<uint, SceneGeneratorLifecycle> QualifyPopulation(SceneMapData map)
    {
        var plans = new Dictionary<uint, SceneGeneratorLifecycle>();
        // Only explicit current population-control references opt friendly
        // actors into a controller. Shop/report NPCs keep their fixed identity.
        var controlled = new HashSet<uint>();
        foreach (var definition in map.Events)
            if (definition.Fields.Count >= 4 && U(definition.Fields[2], out var branchCount) && branchCount <= 112)
                foreach (var branch in definition.Fields.Skip(3).Take((int)branchCount))
                {
                    var sections = branch.Split('#');
                    if (sections.Length != 3) continue;
                    foreach (var action in sections[2].Split(':', StringSplitOptions.RemoveEmptyEntries))
                    {
                        var args = action.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                        if (args.Length == 4 && args[0] == "Event_RebornMonster" && U(args[1], out var placement)
                            && args[2] is "5" or "6" && args[3] is "7" or "8") controlled.Add(placement);
                    }
                }
        var sources = map.Biology.Where(s => s.ClientId is not null).GroupBy(s => s.ClientId!.Value)
            .Where(g => g.Count() == 1).ToDictionary(g => g.Key, g => g.Single());
        foreach (var (id, source) in sources)
        {
            if (LocalSceneInteraction.FromDefinition(source.Definition).Type is not (2 or 3 or 4 or 5)
                || source.SpawnDefinition is not { SupportsLayout: true, TimedLifetimeSeconds: >= 0 } spawn
                || source.RawFields.Count != spawn.SourceFieldCount
                || !U(source.RawFields[9], out var eventId)) continue;
            var hooks = new Dictionary<int, SceneGeneratorEventGraph>();
            var deferred = new Dictionary<int, SceneGeneratorHookGap>();
            var hookGap = false;
            var birthEffects = new List<uint>();
            SceneActorPresentation? birthPresentation = null;
            if (source.RawFields[16] is not ("" or "0") || source.RawFields[17] is not ("" or "0"))
            {
                // V15 Zone8234B0/8234B4 ->823581/823589: col17 is an
                // attached presentation ID and col18 its attachment parameter.
                // Current layout/actor packet is independently mapped; this is
                // a rendering candidate, not a population condition or Buff.
                if (!U(source.RawFields[16], out var fx) || fx is 0 or > int.MaxValue
                    || !short.TryParse(source.RawFields[17], NumberStyles.Integer, CultureInfo.InvariantCulture, out var bone)) continue;
                birthPresentation = new((int)fx, bone);
            }
            if (source.RawFields.Count == 30 && source.RawFields[29] is not ("" or "0"))
            {
                if (!U(source.RawFields[29], out var birthEffect) || birthEffect == 0
                    || map.ScriptEffects?.Programs(birthEffect).Program is not { Gaps.Count: 0, Definition.Kind: 1 or 2 }) continue;
                birthEffects.Add(birthEffect);
            }
            if (map.GeneratorEvents is not null)
                foreach (var column in new[] { 10, 11, 12, 27 })
                {
                    if (!U(source.RawFields[column - 1], out var hook)) { hookGap = true; break; }
                    if (hook == 0) continue;
                    var graph = map.GeneratorEvents(hook);
                    // Death carries the captured valid killer. Birth, return
                    // and first battle keep node context; no invented recipient.
                    if (graph is null || column is 11 or 12 or 27 && graph.Events.Values.SelectMany(p => p.Branches)
                        .Any(b => b.Conditions.Any(c => c.Capability == SceneEventCapabilities.PlayerCondition)
                            || b.Actions.Any(a => a is SceneClientTriggerRegistration or SceneGeneratorDialogue { Audience: 13 } or SceneScriptThreat { TargetSelector: 13 })
                            || b.Actions.Any(a => (a.Capability & (SceneEventCapabilities.PlayerBuff | SceneEventCapabilities.Cinematic
                                | SceneEventCapabilities.Transport | SceneEventCapabilities.ScreenMessage | SceneEventCapabilities.Achievement)) != 0)))
                    {
                        deferred.Add(column, new(map.MapClientId, id, column, hook,
                            graph is null ? map.GeneratorEventDiagnostic?.Invoke(hook) ?? "event-closure-unqualified"
                                : "node-hook-player-authority-unavailable"));
                        continue;
                    }
                    hooks.Add(column, graph);
                }
            if (hookGap) continue;
            if (SceneOrdinaryAiProfileFactory.CreateForPlacement(source) is null)
                foreach (var column in new[] { 12, 27 }.Where(hooks.ContainsKey).ToArray())
                {
                    var graph = hooks[column]; hooks.Remove(column);
                    deferred.Add(column, new(map.MapClientId, id, column, graph.RootEventId, "combat-hook-ai-owner-unavailable"));
                }
            // V15 info+80 is col28's motion vector, +98 is col29's
            // mode. 823BD0 passes its first value to CKfm::GetMotionEndTime.
            // These are neither C_Dialogue IDs nor scene interaction events.
            ushort? idleMotion = null;
            if (source.RawFields[27] is not ("" or "0"))
            {
                if (source.RawFields[28] == "1" && ushort.TryParse(source.RawFields[27], NumberStyles.None,
                    CultureInfo.InvariantCulture, out var motion) && motion > 0
                    && (motion is >= 201 and <= 203 || source.Definition.ModelActions?.FindAction(motion) is not null))
                    idleMotion = motion;
                else deferred.Add(28, new(map.MapClientId, id, 28, 0,
                    $"spawn-motion-list/mode={source.RawFields[28]}: unsupported motion metadata"));
            }
            SceneEventProgram? deathProgram = null;
            if (eventId != 0 && !hooks.ContainsKey(10) && !deferred.ContainsKey(10))
            {
                var rows = map.Events.Where(e => e.ClientKey == eventId.ToString(CultureInfo.InvariantCulture)).ToArray();
                if (rows.Length != 1) continue;
                deathProgram = SceneEventCompiler.Compile(map.SceneKey, rows[0],
                    SceneEventCapabilities.GeneratorCount | SceneEventCapabilities.GeneratorControl | SceneEventCapabilities.MonsterAction, sources.ContainsKey,
                    id => map.CandidateDialogueTexts.GetValueOrDefault(id)).Program;
                if (deathProgram is null) continue;
            }
            var route = LocalScenePatrol.ReadRoute(source.Patrol);
            var actions = new Dictionary<uint, SceneEventProgram>();
            if (route?.Mode == 4)
            {
                if (source.Definition.CandidateAiMovement is not { WalkSpeed: > 0, RunSpeed: > 0 }
                    || route.Slots.Any(s => s.EventCandidate < 0 || s.EventCandidate != MathF.Truncate(s.EventCandidate)
                        || s.EventCandidate > uint.MaxValue)) continue;
                var valid = true;
                foreach (var actionEvent in route.Slots.Where(s => s.EventCandidate > 0).Select(s => (uint)s.EventCandidate).Distinct())
                {
                    var rows = map.Events.Where(e => e.ClientKey == actionEvent.ToString(CultureInfo.InvariantCulture)).ToArray();
                    if (rows.Length != 1) { valid = false; break; }
                    var action = SceneEventCompiler.Compile(map.SceneKey, rows[0],
                        SceneEventCapabilities.GeneratorCount | SceneEventCapabilities.GeneratorControl | SceneEventCapabilities.MonsterAction, sources.ContainsKey,
                        id => map.CandidateDialogueTexts.GetValueOrDefault(id)).Program;
                    if (action is null) { valid = false; break; }
                    actions.Add(actionEvent, action);
                }
                if (!valid) continue;
            }
            else route = null;
            var plan = new SceneGeneratorLifecycle(eventId, spawn.TimedLifetimeSeconds.Value, deathProgram)
            { Patrol = route, PatrolEvents = actions, Hooks = hooks, DeferredHooks = deferred, BirthEffects = birthEffects,
                BirthPresentation = birthPresentation, IdleMotion = idleMotion,
                NonCombatScriptActor = controlled.Contains(id) && LocalSceneInteraction.FromDefinition(source.Definition) is { Type: 3 or 4, IsOffensiveTarget: false } };
            if (CandidateSceneGeneratorProfile.Create(source, allowToolTargets: true, lifecycle: plan) is not null
                && (SceneBiologyDeathCleanupProfile.Create(source.Definition, allowToolTargets: true) is not null || plan.NonCombatScriptActor)
                && LocalSceneAppearance.PictureId(source.Definition) is not null) plans.Add(id, plan);
        }
        // Local patrol/death-only programs still require their complete actual
        // controller closure. Deferred callbacks never grant missing owners.
        while (true)
        {
            var invalid = plans.Where(pair =>
                (pair.Value.DeathProgram is { } death ? pair.Value.PatrolEvents.Values.Prepend(death) : pair.Value.PatrolEvents.Values)
                .SelectMany(program => program.Branches).SelectMany(SceneEventDependencies.Generators).Any(id => !plans.ContainsKey(id)))
                .Select(pair => pair.Key).ToArray();
            if (invalid.Length == 0) break;
            foreach (var id in invalid) plans.Remove(id);
        }
        foreach (var (id, plan) in plans.ToArray())
        {
            var hooks = plan.Hooks.ToDictionary(); var deferred = plan.DeferredHooks.ToDictionary();
            foreach (var (column, graph) in hooks.ToArray())
            {
                var missing = graph.Events.Values.SelectMany(e => e.Branches).SelectMany(SceneEventDependencies.Generators)
                    .Distinct().Where(key => !plans.ContainsKey(key)).ToArray();
                if (missing.Length == 0) continue;
                hooks.Remove(column);
                deferred[column] = new(map.MapClientId, id, column, graph.RootEventId,
                    "hook-generator-owners-unqualified/" + string.Join(',', missing));
            }
            plans[id] = plan with { Hooks = hooks, DeferredHooks = deferred };
        }
        return plans;
    }

    private static IEnumerable<SceneEventProgram> Programs(SceneGeneratorLifecycle lifecycle) =>
        (lifecycle.DeathProgram is { } death ? lifecycle.PatrolEvents.Values.Prepend(death) : lifecycle.PatrolEvents.Values)
            .Concat(lifecycle.Hooks.Values.SelectMany(g => g.Events.Values));

    private static bool U(string value, out uint result)
    { result = 0; return value.Length == 0 || uint.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out result); }
}
