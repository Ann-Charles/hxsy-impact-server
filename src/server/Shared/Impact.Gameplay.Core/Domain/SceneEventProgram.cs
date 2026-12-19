using System.Globalization;

namespace Impact.Server.Domain;

[Flags]
public enum SceneEventCapabilities
{
    None = 0, GeneratorCount = 1, PlayerCondition = 2,
    GeneratorControl = 4, MonsterAction = 8, ScreenMessage = 16,
    PlayerBuff = 32, Cinematic = 64, TriggerEvent = 128, Transport = 256, EventState = 512, Equipment = 1024,
    WorldAction = 2048, Achievement = 4096
}

public abstract record SceneEventCondition(SceneEventCapabilities Capability);
public abstract record SceneEventAction(SceneEventCapabilities Capability);
public sealed record ScenePlayerAchievement(uint Id) : SceneEventAction(SceneEventCapabilities.Achievement);
public sealed record SceneEventStateCondition(uint EventId, bool Enabled) : SceneEventCondition(SceneEventCapabilities.EventState);
public sealed record SceneEventStateChange(uint EventId, bool Enabled) : SceneEventAction(SceneEventCapabilities.EventState);
public sealed record SceneGeneratorStateCondition(uint PlacementId, bool Enabled) : SceneEventCondition(SceneEventCapabilities.GeneratorCount);
public sealed record ScenePlayerEventCondition(string Macro, uint First, uint Second, uint Third)
    : SceneEventCondition(SceneEventCapabilities.PlayerCondition);
public sealed record ScenePlayerBuffCondition(uint EffectId, uint Compare, ushort Stack)
    : SceneEventCondition(SceneEventCapabilities.PlayerCondition)
{
    public bool Evaluate(SceneKnownEnchantState state) => state.IsComplete
        && SceneEventExecutor.Compare(state.Stacks.GetValueOrDefault(EffectId), Stack, Compare);
}
public sealed record SceneScreenMessage(uint TextIndex, string Text)
    : SceneEventAction(SceneEventCapabilities.ScreenMessage);
public sealed record SceneTriggerEvent(uint EventId, uint DelaySeconds)
    : SceneEventAction(SceneEventCapabilities.TriggerEvent);
// Registration is metadata for a later native input. It is deliberately not
// SceneTriggerEvent: closure preparation must never schedule the callback.
public sealed record SceneClientTriggerRegistration(uint Selector, uint SourceMode, uint EventId)
    : SceneEventAction(SceneEventCapabilities.WorldAction);
public sealed record ScenePlayerBuff(uint EffectId, ushort Level, int DurationTenths)
    : SceneEventAction(SceneEventCapabilities.PlayerBuff)
{
    public ushort Stack { get; init; } = 1;
    public bool RestoreWithoutOnce { get; init; }
}
public sealed record ScenePlayerBuffRemoval(uint EffectId)
    : SceneEventAction(SceneEventCapabilities.PlayerBuff);
public sealed record ScenePlayerEquipOwned(IReadOnlyList<uint> ItemIds)
    : SceneEventAction(SceneEventCapabilities.Equipment);
public sealed record SceneBlackOut(IReadOnlyList<(uint TextId, uint Seconds)> Texts)
    : SceneEventAction(SceneEventCapabilities.Cinematic);
public sealed record ScenePlayCutScene(string FileName)
    : SceneEventAction(SceneEventCapabilities.Cinematic)
{
    public ushort Type { get; init; } = 1;
}
// Target selectors retain their resource identity. 15 addresses a generator;
// 31 addresses the local node's players, never the first nearby connection.
public sealed record SceneAudienceAction(uint Selector, uint PlacementId, SceneEventAction Action)
    : SceneEventAction(SceneEventCapabilities.WorldAction)
{
    public uint? SourceSelector { get; init; }
    public int? SourceDuration { get; init; }
}
public sealed record SceneScriptKill(uint BiologyId) : SceneEventAction(SceneEventCapabilities.WorldAction);
public sealed record SceneScriptThreat(uint PlacementId, uint TargetSelector, uint TargetPlacementId)
    : SceneEventAction(SceneEventCapabilities.WorldAction);
public sealed record SceneShowMessage(uint TextId, string Text, ushort Mode)
    : SceneEventAction(SceneEventCapabilities.ScreenMessage);
public sealed record ScenePlaySound(string Stem, uint Token, bool Loop)
    : SceneEventAction(SceneEventCapabilities.Cinematic);
public sealed record SceneScreenEffect(uint Kind, uint Parameter, uint Seconds)
    : SceneEventAction(SceneEventCapabilities.Cinematic);
public sealed record ScenePlayerTransport(uint MapId, uint AreaId, ScenePoint Position)
    : SceneEventAction(SceneEventCapabilities.Transport)
{
    // Preserve the original fourth argument. Its nonzero native presentation
    // meaning is not established by the server's local navigation policy.
    public uint SourceMode { get; init; }
}

public sealed record SceneEventBranch(IReadOnlyList<SceneEventCondition> Conditions,
    IReadOnlyList<SceneEventAction> Actions);
public sealed record SceneEventProgram(string SceneKey, uint EventId, IReadOnlyList<SceneEventBranch> Branches);
public sealed record SceneEventCompilation(SceneEventProgram? Program, string? Diagnostic);

public static class SceneEventDependencies
{
    public static IEnumerable<uint> Generators(SceneEventBranch branch) =>
        branch.Conditions.OfType<SceneGeneratorCountCondition>().Select(value => value.PlacementId)
            .Concat(branch.Conditions.OfType<SceneGeneratorStateCondition>().Select(value => value.PlacementId))
            .Concat(branch.Actions.OfType<SceneGeneratorControl>().Select(value => value.PlacementId));

    public static IEnumerable<uint> ActorPlacements(SceneEventBranch branch) =>
        branch.Actions.OfType<SceneGeneratorAction>().Select(value => value.PlacementId)
            .Concat(branch.Actions.OfType<SceneGeneratorWorldAction>().Select(value => value.PlacementId))
            .Concat(branch.Actions.OfType<SceneAudienceAction>().Where(value => value.Selector == 15).Select(value => value.PlacementId))
            .Concat(branch.Actions.OfType<SceneScriptThreat>().SelectMany(value => value.TargetSelector == 15
                ? new[] { value.PlacementId, value.TargetPlacementId } : new[] { value.PlacementId }));
}

// Current resource grammar/identities; V15 Mission 443620, 5203C0, 5205D0 and
// 520630 supply candidate branch ordering, short-circuit AND and action ordering.
// Capabilities describe the caller's authority/transaction, not item/event IDs.
public static class SceneEventCompiler
{
    public static SceneEventCompilation Compile(string scene, SceneScriptEventSource source,
        SceneEventCapabilities capabilities, Func<uint, bool>? generatorExists = null,
        Func<uint, string?>? dialogueText = null, Func<uint, string?>? screenText = null,
        Func<string, IReadOnlyList<string>, SceneEventAction?>? additionalAction = null)
    {
        SceneEventCompilation Reject(string reason) => new(null, $"scene={scene},event={source.ClientKey}:{reason}");
        var f = source.Fields;
        if (!U(source.ClientKey, out var eventId) || eventId == 0 || f.Count < 5 || f[0] != source.ClientKey
            || f[1] != "5" && !(f[1] == "6" && capabilities.HasFlag(SceneEventCapabilities.EventState))
            || !U(f[2], out var count) || count is 0 or > 112 || f.Count < count + 4)
            return Reject("unsupported-layout-or-activation");
        // N complete scripts followed by a resource comment; never execute the comment.
        if (f.Skip(checked((int)count + 4)).Any(v => v is not ("" or "0"))) return Reject("unexpected-event-tail");
        var branches = new List<SceneEventBranch>();
        for (var index = 0; index < count; index++)
        {
            var parts = f[3 + index].Split('#');
            if (parts.Length != 3 || parts[0].Length != 0) return Reject($"branch={index}:unsupported-script-shape");
            var conditions = new List<SceneEventCondition>(); var actions = new List<SceneEventAction>();
            foreach (var text in parts[1].Split(':', StringSplitOptions.RemoveEmptyEntries))
            {
                var a = Tokens(text);
                // V15 Mission registry F01370 binds this five-argument name to
                // BuffCheckByStack@54C940, not the empty BuffCheck@54C930.
                if (a.Length == 6 && a[0] == "Event_If_BuffCheck" && U(a[1], out var effect)
                    && effect > 0 && a[2] == "13" && U(a[3], out var compare) && compare is >= 1 and <= 4
                    && U(a[4], out var stack) && stack <= short.MaxValue && a[5] == "0"
                    && capabilities.HasFlag(SceneEventCapabilities.PlayerCondition))
                { conditions.Add(new ScenePlayerBuffCondition(effect, compare, (ushort)stack)); continue; }
                if (a.Length != 4 || !U(a[1], out var first) || !U(a[2], out var second) || !U(a[3], out var third))
                    return Reject($"branch={index}:malformed-condition:{text}");
                SceneEventCondition? condition = a[0] switch
                {
                    "Event_If_EventState" when first > 0 && second is 5 or 6 && third == 0
                        => new SceneEventStateCondition(first, second == 5),
                    "Event_If_Variable" when first > 0 && second is >= 1 and <= 4
                        => new SceneVariableCondition(first, second, third),
                    "Event_If_RebornMonster" when first > 0 && second is 5 or 6 && third == 0
                        && generatorExists?.Invoke(first) == true => new SceneGeneratorStateCondition(first, second == 5),
                    "Event_If_Monster" when first > 0 && second is >= 1 and <= 4
                        && generatorExists?.Invoke(first) == true => new SceneGeneratorCountCondition(first, second, third),
                    "Event_If_Level" when first is >= 1 and <= 4 => new ScenePlayerEventCondition(a[0], first, second, third),
                    "Event_If_ScreenMessage" when first == 4 && second > 0 && third == 17
                        => new ScenePlayerEventCondition(a[0], first, second, third),
                    "Event_If_Gender" when second == 0 && third == 0 && CharacterBodyType.TryEventSelector(first, out _)
                        => new ScenePlayerEventCondition(a[0], first, second, third),
                    "Event_If_MissionCheck" when first is 26 or 27 or 28 && second > 0 && third == 13
                        => new ScenePlayerEventCondition(a[0], first, second, third),
                    _ => null
                };
                if (condition is null || !capabilities.HasFlag(condition.Capability))
                    return Reject($"branch={index}:unsupported-condition:{text}");
                conditions.Add(condition);
            }
            foreach (var text in parts[2].Split(':', StringSplitOptions.RemoveEmptyEntries))
            {
                var a = Tokens(text);
                if (a.Length == 0) return Reject($"branch={index}:malformed-action:{text}");
                // String arguments (cutscene names) belong to their typed resolver.
                // Existing callers retain their strict numeric grammar/capabilities.
                if (additionalAction?.Invoke(a[0], Array.AsReadOnly(a.Skip(1).ToArray())) is { } extra)
                {
                    if (!capabilities.HasFlag(extra.Capability)) return Reject($"branch={index}:unsupported-action:{text}");
                    actions.Add(extra);
                    continue;
                }
                var values = new uint[a.Length - 1];
                for (var i = 1; i < a.Length; i++)
                    if (!U(a[i], out values[i - 1])) return Reject($"branch={index}:malformed-action:{text}");
                SceneEventAction? action = null;
                if (a[0] == "Event_EventState" && values.Length == 3 && values[0] > 0 && values[1] is 5 or 6 && values[2] == 0)
                    action = new SceneEventStateChange(values[0], values[1] == 5);
                else if (a[0] == "Event_RebornMonster" && values.Length == 3 && values[0] > 0
                    && values[1] is 5 or 6 && values[2] is 7 or 8 && generatorExists?.Invoke(values[0]) == true)
                    action = new SceneGeneratorControl(values[0], values[1] == 5, values[2] == 8);
                else if (a[0] == "Event_MonsterAction" && values.Length == 6 && values[0] > 0
                    && generatorExists?.Invoke(values[0]) == true && values[1] <= ushort.MaxValue && (values[1] > 0 || values[2] > 0)
                    && values[3] is > 0 and <= 3600 && values[4] is 0 or 57 or 58
                    && (values[5] == 0 || values[5] == values[2]))
                {
                    var words = values[2] == 0 ? null : dialogueText?.Invoke(values[2]);
                    if (values[2] == 0 || ValidText(words))
                        action = new SceneGeneratorAction(values[0], (ushort)values[1], words, (int)values[3], values[4] != 58);
                }
                else if (a[0] == "Event_ScreenMessage" && values.Length == 3 && values[0] > 0
                    && values[1] == 0 && values[2] == 0 && screenText?.Invoke(values[0]) is { } words && ValidText(words))
                    action = new SceneScreenMessage(values[0], words);
                if (action is null || !capabilities.HasFlag(action.Capability))
                    return Reject($"branch={index}:unsupported-action-or-reference:{text}");
                actions.Add(action);
            }
            branches.Add(new(conditions.AsReadOnly(), actions.AsReadOnly()));
        }
        return new(new(scene, eventId, branches.AsReadOnly()), null);
    }

    private static string[] Tokens(string text) => text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
    private static bool ValidText(string? value) => !string.IsNullOrEmpty(value) && value.Length <= 1024 && !value.Contains('\0');
    private static bool U(string value, out uint result) => uint.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out result);
}

public sealed record SceneEventExecutionContext(string SceneKey, SceneEventCapabilities Capabilities,
    Func<SceneEventCondition, bool> Evaluate, Func<SceneEventAction, bool> Apply);
public sealed record SceneEventExecution(int MatchedBranches, int AppliedActions);

public static class SceneEventExecutor
{
    // Preflight the entire program before callbacks, so even a false branch cannot
    // conceal an unsupported side effect from an inventory or scene transaction.
    public static SceneEventExecution Execute(SceneEventProgram program, SceneEventExecutionContext context)
    {
        if (program.SceneKey != context.SceneKey)
            throw new InvalidOperationException($"scene={program.SceneKey},event={program.EventId}:context-scene-mismatch={context.SceneKey}");
        foreach (var branch in program.Branches)
        {
            if (branch.Conditions.Any(c => !context.Capabilities.HasFlag(c.Capability))
                || branch.Actions.Any(a => !context.Capabilities.HasFlag(a.Capability)))
                throw new InvalidOperationException($"scene={program.SceneKey},event={program.EventId}:context-capability-mismatch");
        }
        var matched = 0; var applied = 0;
        foreach (var branch in program.Branches)
        {
            if (!branch.Conditions.All(context.Evaluate)) continue;
            matched++;
            foreach (var action in branch.Actions)
            {
                if (!context.Apply(action)) break;
                applied++;
            }
        }
        return new(matched, applied);
    }

    public static bool Compare(long value, long expected, uint mode) => mode switch
    { 1 => value >= expected, 2 => value <= expected, 3 => value == expected, 4 => value != expected, _ => false };
}
