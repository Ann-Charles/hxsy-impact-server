namespace Impact.Server.Domain;

// Local bounded callback policy. A closed simple delayed cycle may continue
// while its normal conditions hold; branching or escaping cycles need a
// separate bounded lifetime policy before they can enter the shared scheduler.
public static class SceneEventGraphQualification
{
    public static string? Validate(IReadOnlyDictionary<uint, SceneEventProgram> programs, uint root)
    {
        if (!programs.ContainsKey(root) || programs.Count > 64)
            return "event graph exceeds bounded dispatch policy or has no root";
        var edges = new Dictionary<uint, SceneTriggerEvent[]>();
        foreach (var (id, program) in programs)
        {
            if (id == 0 || program.EventId != id) return $"event={id}:invalid graph definition identity";
            var actions = program.Branches.SelectMany(branch => branch.Actions).ToArray();
            if (actions.Length > 64) return $"event={id}:too many actions";
            // Arrival callbacks execute only after a finite traversal. Treat
            // them conservatively as zero-delay for cycle admission: a repeated
            // same-position patrol cannot masquerade as a timed continuation.
            var children = actions.OfType<SceneTriggerEvent>().Concat(actions.OfType<SceneGeneratorPatrol>()
                .SelectMany(value => value.ArrivalEvents).Select(id => new SceneTriggerEvent(id, 0)))
                .Concat(actions.OfType<SceneClientTriggerRegistration>().Select(value => new SceneTriggerEvent(value.EventId, 0))).ToArray();
            if (children.Any(child => child.DelaySeconds > 3600 || !programs.ContainsKey(child.EventId)))
                return $"event={id}:unqualified callback destination or delay";
            edges.Add(id, children);
        }

        var indices = new Dictionary<uint, int>(); var low = new Dictionary<uint, int>();
        var stack = new Stack<uint>(); var stacked = new HashSet<uint>();
        var components = new List<uint[]>(); var next = 0;
        void Visit(uint id)
        {
            indices[id] = low[id] = next++; stack.Push(id); stacked.Add(id);
            foreach (var child in edges[id])
            {
                if (!indices.ContainsKey(child.EventId))
                { Visit(child.EventId); low[id] = Math.Min(low[id], low[child.EventId]); }
                else if (stacked.Contains(child.EventId)) low[id] = Math.Min(low[id], indices[child.EventId]);
            }
            if (low[id] != indices[id]) return;
            var component = new List<uint>(); uint member;
            do { member = stack.Pop(); stacked.Remove(member); component.Add(member); } while (member != id);
            components.Add(component.ToArray());
        }
        foreach (var id in programs.Keys.Order()) if (!indices.ContainsKey(id)) Visit(id);

        var cycles = new Dictionary<uint, int>();
        foreach (var component in components)
        {
            var members = component.ToHashSet();
            if (component.Length == 1 && !edges[component[0]].Any(child => child.EventId == component[0])) continue;
            var label = component.Min();
            // Count across all branches conservatively, even if their conditions
            // might exclude each other. One callback cannot multiply next laps.
            if (component.Any(id => edges[id].Count(child => members.Contains(child.EventId)) != 1))
                return $"event-cycle={label}:expanding or branching internal callbacks are not qualified";
            // Repeatedly producing an external subtree can create indefinitely
            // many delayed descendants or independent persistent loops. Keep
            // that family explicit until it owns a finite source/lifetime bound.
            if (component.Any(id => edges[id].Any(child => !members.Contains(child.EventId))))
                return $"event-cycle={label}:external callback fan-out has no bounded cycle lifetime";
            if (component.All(id => edges[id].Single().DelaySeconds == 0))
                return $"event-cycle={label}:zero-delay trigger cycle is not qualified";
            foreach (var id in component) cycles.Add(id, component.Length);
        }

        var weights = new Dictionary<uint, int>();
        int Weight(uint id)
        {
            if (cycles.TryGetValue(id, out var lap)) return lap;
            if (weights.TryGetValue(id, out var previous)) return previous;
            var value = 1;
            foreach (var child in edges[id])
            {
                value += Weight(child.EventId);
                if (value > 1024) break;
            }
            weights[id] = value; return value;
        }
        return Weight(root) > 1024 ? "event callback fan-out exceeds bounded dispatch policy" : null;
    }
}
