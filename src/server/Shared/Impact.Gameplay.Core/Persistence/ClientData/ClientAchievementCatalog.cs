using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

public sealed record ScriptAchievementDefinition(uint Id, uint Points, uint Title);

public sealed class ClientAchievementCatalog(ClientResourceCatalog resources)
{
    private readonly ClientDefinitionCache<uint, ScriptAchievementDefinition> cache = new();
    // Type1 / objective1 is a single completed mission. Objective8 rows
    // require repeat counts, which the completed-mission set cannot prove.
    private readonly ClientDeferredDefinition<IReadOnlyDictionary<uint, uint[]>> missionAwards = new(() =>
        resources.GetAll("C_Achievement.ini")
            .Where(r => r.Fields.Length == 38 && r.Fields[5] == "1" && r.Fields[9] == "1" && r.Fields[11] == "1")
            .GroupBy(r => uint.Parse(r.Fields[10], System.Globalization.CultureInfo.InvariantCulture))
            .ToDictionary(g => g.Key, g => g.Select(r => checked((uint)r.ClientId!.Value)).ToArray()));
    public uint Points(CharacterAchievements state) => checked((uint)state.Completed.Sum(a => (long)Get(a.Id).Points));
    public ScriptAchievementDefinition Get(uint id) => cache.Get(id, key =>
    {
        var rows = resources.GetByClientId("C_Achievement.ini",key);
        if (rows.Count != 1 || rows[0].Fields.Length != 38) throw new InvalidDataException($"achievement={key}:source-layout-unavailable");
        var f = rows[0].Fields;
        uint U(int i) => f[i] is "" ? 0 : uint.Parse(f[i],System.Globalization.CultureInfo.InvariantCulture);
        var title = U(17);
        if (title != 0 && resources.GetByClientId("C_Title.ini",title).Count != 1)
            throw new InvalidDataException($"achievement={key}:title={title}:source-unavailable");
        return new(key,U(16),title);
    });
    public CharacterAchievements Award(CharacterAchievements before, uint id, long nowUtcMs)
    {
        var definition = Get(id);
        var completed = before.Completed.Any(a => a.Id == id);
        if (completed && (definition.Title == 0 || before.Titles.Contains(definition.Title))) return before;
        var timestamp = checked((uint)(nowUtcMs/1000));
        return new CharacterAchievements(completed ? before.Completed : [..before.Completed,new(id,timestamp)], definition.Title == 0
            ? before.Titles : before.Titles.Append(definition.Title).Distinct().ToArray()).Freeze();
    }

    public CharacterAchievements RestoreEarned(CharacterAchievements before, IEnumerable<uint> completedMissions, long nowUtcMs)
    {
        var after = before;
        foreach (var id in before.Completed.Select(a => a.Id)
            .Concat(completedMissions.Distinct().SelectMany(m => missionAwards.Value.GetValueOrDefault(m) ?? [])).Distinct())
            after = Award(after, id, nowUtcMs);
        return after;
    }

    public CharacterAchievements RestoreCompletedScenes(CharacterAchievements before, IEnumerable<CompletedSceneEventSource> completed,
        ClientQuestSceneEventCatalog scenes, long nowUtcMs)
    {
        var after = before;
        foreach (var source in completed)
        {
            var graph = scenes.GetForMap(source.MapId, source.RootEventId).Graph;
            if (graph is null || !graph.Events.Values.SelectMany(p => p.Branches).SelectMany(b => b.Actions).OfType<ScenePlayerAchievement>().Any()) continue;
            var active = new HashSet<uint>(); var awards = new HashSet<uint>();
            long? FullSteps(uint id)
            {
                if (!active.Add(id) || !graph.Events.TryGetValue(id, out var program)) return null;
                long total = 0;
                foreach (var branch in program.Branches)
                {
                    total += 1 + branch.Actions.Count; // Same condition/action turns as MapSceneEventProgression.
                    foreach (var action in branch.Actions)
                    {
                        if (action is SceneTriggerEvent child)
                        {
                            var steps = FullSteps(child.EventId); if (steps is null) return null; total += steps.Value;
                        }
                        else if (action is ScenePlayerAchievement award) awards.Add(award.Id);
                        else if (action is not (SceneVariableAction or SceneEventStateChange or SceneGeneratorAction
                            or SceneScreenMessage or SceneShowMessage or ScenePlayerBuff or ScenePlayerBuffRemoval)) return null;
                        if (total > 131072) return null;
                    }
                }
                active.Remove(id); return total;
            }
            // Completing a root alone proves no branch. The full maximum
            // number of turns in an acyclic, closed graph proves that none of
            // its action-bearing branches were skipped. Dynamic callbacks,
            // patrols, transfers and interrupted roots are not inferred.
            if (FullSteps(source.RootEventId) != source.Steps) continue;
            foreach (var id in awards) after = Award(after, id, nowUtcMs);
        }
        return after;
    }
}
