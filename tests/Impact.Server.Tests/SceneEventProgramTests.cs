using Impact.Server.Domain;

internal static class SceneEventProgramTests
{
    internal static Task Run()
    {
        const SceneEventCapabilities player = SceneEventCapabilities.PlayerCondition | SceneEventCapabilities.ScreenMessage;
        const SceneEventCapabilities world = SceneEventCapabilities.GeneratorCount | SceneEventCapabilities.GeneratorControl | SceneEventCapabilities.MonsterAction;
        SceneEventCompilation Compile(SceneEventCapabilities capability, params string[] branches) => SceneEventCompiler.Compile("fixture-scene",
            new("41", new[] { "41", "5", branches.Length.ToString() }.Concat(branches).Append("resource comment").ToArray()),
            capability, _ => true, id => "dialogue-" + id, id => "message-" + id);
        var program = Compile(player,
            "#:Event_If_Level 1 3 0:Event_If_Level 2 8 0:#:Event_ScreenMessage 21 0 0:",
            "#:Event_If_Level 3 99 0:Event_If_MissionCheck 26 77 13:#:Event_ScreenMessage 22 0 0:",
            "#:#:Event_ScreenMessage 23 0 0:").Program!;
        var visited = new List<uint>(); var messages = new List<uint>();
        var result = SceneEventExecutor.Execute(program, new("fixture-scene", player, c =>
        {
            var condition = (ScenePlayerEventCondition)c; visited.Add(condition.Second);
            return condition.Macro == "Event_If_Level" && SceneEventExecutor.Compare(5, condition.Second, condition.First);
        }, a => { messages.Add(((SceneScreenMessage)a).TextIndex); return true; }));
        Require(visited.SequenceEqual(new uint[] { 3, 8, 99 }) && messages.SequenceEqual(new uint[] { 21, 23 })
            && result == new SceneEventExecution(2, 2), "Conditions did not short-circuit AND or later branches were lost.");
        var ordered = Compile(world,
            "#:Event_If_Monster 17 3 0:#:Event_RebornMonster 18 5 7:Event_MonsterAction 18 823 31 1 0 0:",
            "#:#:Event_RebornMonster 19 6 8:").Program!;
        var actions = new List<SceneEventAction>();
        var state = 0;
        result = SceneEventExecutor.Execute(ordered, new("fixture-scene", world,
            c => SceneEventExecutor.Compare(state, ((SceneGeneratorCountCondition)c).Quantity, ((SceneGeneratorCountCondition)c).Compare),
            a => { actions.Add(a); state++; return true; }));
        Require(actions is [SceneGeneratorControl { PlacementId: 18, Resume: true, Clear: false },
            SceneGeneratorAction { PlacementId: 18, ActionId: 823, Dialogue: "dialogue-31" },
            SceneGeneratorControl { PlacementId: 19, Resume: false, Clear: true }] && result.AppliedActions == 3,
            "Mixed supported scene actions did not execute in resource order.");
        actions.Clear();
        result = SceneEventExecutor.Execute(ordered, new("fixture-scene", world, _ => true,
            a => { actions.Add(a); return a is not SceneGeneratorControl { PlacementId: 18 }; }));
        Require(actions.Count == 2 && actions.All(a => a is SceneGeneratorControl) && result.AppliedActions == 1,
            "A failed action did not stop its branch or wrongly stopped the next branch.");
        var callbacks = 0;
        var context = new SceneEventExecutionContext("fixture-scene", SceneEventCapabilities.GeneratorCount | SceneEventCapabilities.GeneratorControl,
            _ => { callbacks++; return false; }, _ => { callbacks++; return true; });
        Expect(() => SceneEventExecutor.Execute(ordered, context));
        Expect(() => SceneEventExecutor.Execute(program, context with { SceneKey = "another-scene", Capabilities = player }));
        Require(callbacks == 0, "Context mismatch was found after callbacks/effects.");
        foreach (var script in new[] { "#:#:UnknownAction 1 2 3:", "#:#:Event_ScreenMessage 21 0 1:",
            "#:#:Event_ScreenMessage bad 0 0:", "#:#:   :" })
        {
            var invalid = Compile(player, "#:#:Event_ScreenMessage 21 0 0:", script);
            Require(invalid.Program is null && invalid.Diagnostic!.Contains("event=41:branch=1:"),
                "An unsupported later branch escaped whole-program qualification or lost its source identity.");
        }
        Require(Compile(player, "#:#:Event_RebornMonster 18 5 7:").Program is null,
            "A scene action entered the personal inventory transaction without scene authority.");
        var stateCapabilities = world | SceneEventCapabilities.EventState;
        var states = Compile(stateCapabilities,
            "#:Event_If_EventState 99 6 0:Event_If_RebornMonster 18 5 0:#:Event_EventState 99 5 0:").Program;
        Require(states?.Branches[0].Conditions is [SceneEventStateCondition { EventId: 99, Enabled: false },
            SceneGeneratorStateCondition { PlacementId: 18, Enabled: true }], "Shared event/generator conditions were not typed.");
        var first = new SharedSceneInstance(new("fixture-scene", 1), []);
        var other = new SharedSceneInstance(new("fixture-scene", 2), []);
        var one = first.RegisterPlayer(1, 1, new(0, 0), 10, 10);
        var two = first.RegisterPlayer(2, 2, new(0, 0), 10, 10);
        var isolated = other.RegisterPlayer(3, 3, new(0, 0), 10, 10);
        var initial = new Dictionary<uint, bool> { [41] = true, [99] = false };
        Require(first.PreparePlayerSceneEvents(one, initial, []) && other.PreparePlayerSceneEvents(isolated, initial, []),
            "Scene state initialization failed.");
        Require(first.TryApplyPlayerSceneState(one, new SceneEventStateChange(99, true))
            && first.EvaluatePlayerSceneCondition(two, new SceneEventStateCondition(99, true))
            && other.EvaluatePlayerSceneCondition(isolated, new SceneEventStateCondition(99, false)),
            "Event state was personal or leaked into another instance.");
        first.UnregisterPlayer(one);
        var replacement = first.RegisterPlayer(1, 1, new(0, 0), 10, 10);
        Require(first.PreparePlayerSceneEvents(replacement, initial, [])
            && first.EvaluatePlayerSceneCondition(replacement, new SceneEventStateCondition(99, true))
            && !first.TryApplyPlayerSceneState(one, new SceneEventStateChange(99, false)),
            "Reentry reset shared state or a retired lease changed it.");
        Require(!first.PreparePlayerSceneEvents(replacement, initial, [states!]),
            "Missing generator owner escaped whole-graph preflight.");
        Require(SceneEventExecutor.Compare(5, 5, 1) && SceneEventExecutor.Compare(5, 5, 2)
            && SceneEventExecutor.Compare(5, 5, 3) && SceneEventExecutor.Compare(5, 4, 4)
            && !SceneEventExecutor.Compare(5, 5, 0), "Candidate comparison modes changed.");
        var buffBranch = Compile(player, "#:Event_If_BuffCheck 45641 13 1 2 0:#:Event_ScreenMessage 21 0 0:").Program;
        Require(buffBranch?.Branches[0].Conditions is [ScenePlayerBuffCondition { EffectId: 45641, Compare: 1, Stack: 2 }],
            "Five-argument BuffCheck was not compiled as a typed stack predicate.");
        foreach (var stack in new ushort[] { 0, 1, 2, 3 })
        foreach (var mode in new uint[] { 1, 2, 3, 4 })
        {
            var enchantState = new SceneKnownEnchantState(true, stack == 0 ? new Dictionary<uint, ushort>() : new() { [45641] = stack });
            var check = new ScenePlayerBuffCondition(45641, mode, 2);
            Require(check.Evaluate(enchantState) == SceneEventExecutor.Compare(stack, 2, mode)
                && !check.Evaluate(enchantState with { IsComplete = false }), "BuffCheck guessed unknown state or changed a comparison.");
        }
        foreach (var condition in new[] { "45641 14 1 1 0", "45641 13 5 1 0", "45641 13 1 1 33", "45641 13 1 32768 0", "0 13 1 1 0" })
            Require(Compile(player, $"#:Event_If_BuffCheck {condition}:#:").Program is null,
                "An unowned selector/parameter escaped BuffCheck qualification.");
        return Task.CompletedTask;
    }
    private static void Require(bool value, string reason) { if (!value) throw new InvalidOperationException(reason); }
    private static void Expect(Action action)
    { try { action(); } catch (InvalidOperationException) { return; } throw new InvalidOperationException("Expected context rejection."); }
}
