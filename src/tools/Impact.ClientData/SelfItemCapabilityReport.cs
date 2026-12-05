using System.Text.RegularExpressions;
using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence.ClientData;
namespace Impact.ClientData;
internal static class SelfItemCapabilityReport
{
    public static object Create(ClientResourceCatalog resources, ClientSceneCatalog maps)
    {
        var uses = new ClientItemUseCatalog(resources);
        var effects = new ClientCombatEffectCatalog(resources);
        var scenes = new ClientQuestSceneEventCatalog(resources);
        var missions = new ClientQuestCatalog(resources).GetAll();
        var generatorOwners = new Dictionary<uint, IReadOnlySet<uint>>();
        IReadOnlySet<uint> Owners(uint map)
        {
            if (!generatorOwners.TryGetValue(map, out var owners))
            {
                owners = ZoneSceneRuntime.CreateSharedScene(maps.GetMap(map)).World.ReadGeneratorStates().Keys.ToHashSet();
                generatorOwners.Add(map, owners);
            }
            return owners;
        }
        var links = missions.SelectMany(m => m.Scripts.SelectMany(s => s.Value.Instructions)
            .Where(i => i.Name == "AcceptInventoryItem" && i.Arguments.Count > 0)
            .Select(i => new { Item = uint.Parse(i.Arguments[0]), Mission = m.Id })).ToArray();
        var rows = uses.ReadUseInventory().Where(i => i.ItemType == 57 && i.TargetMode == 2
            && i.Effects.Any(e => e.MacroKinds.Contains(1076u))).Select(item =>
        {
            var roots = item.Effects.SelectMany(e => effects.Get(e.EffectId).Definition?.Macros
                .Where(m => m.Kind == 1076 && m.Command is not null).Select(m => m.Command!.Parameters) ?? [])
                .Select(p => (Map: (uint)p[0], Event: (uint)p[1])).Distinct().ToArray();
            var commands = new HashSet<string>();
            var generatorDependencies = new HashSet<string>();
            var traversalTruncated = false;
            foreach (var root in roots)
            {
                var scene = resources.GetSceneForMap(root.Map);
                if (scene is null) continue;
                var events = resources.GetSceneSection(scene, "event").GroupBy(r => r.ClientKey).ToDictionary(g => g.Key, g => g.First());
                var placements = resources.GetSceneSection(scene, "biology").GroupBy(r => r.ClientKey).ToDictionary(g => g.Key, g => g.ToArray());
                var seen = new HashSet<uint>(); var pending = new Queue<uint>(); pending.Enqueue(root.Event);
                while (pending.TryDequeue(out var id) && seen.Count < 256)
                {
                    if (!seen.Add(id) || !events.TryGetValue(id.ToString(), out var row)) continue;
                    // The trailing resource comment may contain macro names;
                    // only the declared script fields are executable evidence.
                    var count = row.Fields.Length > 2 && int.TryParse(row.Fields[2], out var n) ? n : 0;
                    foreach (var field in row.Fields.Skip(3).Take(Math.Clamp(count, 0, 112)))
                        foreach (Match match in Regex.Matches(field, @"Event_\w+[^:#\r\n]*"))
                        {
                            var command = match.Value.Trim(); commands.Add(command);
                            var parts = command.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                            if (parts[0] == "Event_TriggerEvent" && parts.Length > 1 && uint.TryParse(parts[1], out var child)) pending.Enqueue(child);
                            if (parts[0] is "Event_RebornMonster" or "Event_If_RebornMonster" or "Event_If_Monster" or "Event_MonsterAction"
                                && parts.Length > 1 && placements.TryGetValue(parts[1], out var sources) && sources.Length == 1)
                            {
                                var source = sources[0];
                                // V15 candidate producer hooks; keep original ordinals,
                                // never infer a task ID or drop the hidden death/battle tail.
                                foreach (var column in new[] { 10, 11, 12, 27 })
                                    if (source.Fields.Length >= column && uint.TryParse(source.Fields[column - 1], out var hook) && hook != 0)
                                    {
                                        generatorDependencies.Add($"map={root.Map},placement={source.ClientKey},source-column={column},event={hook}");
                                        pending.Enqueue(hook);
                                    }
                            }
                        }
                }
                traversalTruncated |= pending.Count != 0;
            }
            var lookup = uses.LookupSelfEventItem(item.ItemId);
            var missingGenerators = roots.SelectMany(r =>
            {
                var graph = scenes.GetForMap(r.Map, r.Event).Graph;
                if (graph is null) return Enumerable.Empty<string>();
                var branches = graph.Events.Values.SelectMany(e => e.Branches).ToArray();
                var required = branches.SelectMany(b => b.Actions).OfType<SceneGeneratorControl>().Select(a => a.PlacementId)
                    .Concat(branches.SelectMany(b => b.Conditions).OfType<SceneGeneratorStateCondition>().Select(c => c.PlacementId))
                    .Concat(branches.SelectMany(b => b.Conditions).OfType<SceneGeneratorCountCondition>().Select(c => c.PlacementId));
                return required.Distinct().Where(p => !Owners(r.Map).Contains(p)).Select(p => $"map={r.Map},placement={p}:generator-lifecycle-unqualified");
            }).Distinct().ToArray();
            return new { item.ItemId, item.ControlParametersRaw, item.CastTimeRaw,
                Missions = links.Where(l => l.Item == item.ItemId).Select(l => l.Mission).Distinct().Order().ToArray(),
                Supported = lookup.Definition is not null, lookup.Diagnostic,
                MissingGeneratorOwners = missingGenerators,
                GeneratorDependencies = generatorDependencies.Order().ToArray(), TraversalTruncated = traversalTruncated,
                Effects = item.Effects.Select(e => effects.Get(e.EffectId).Definition).Select(d => new {
                    d?.EffectId, d?.Kind, d?.Flags, d?.PeriodTenths, d?.EventKind, d?.Macros }).ToArray(),
                Roots = roots.Select(r => new { r.Map, r.Event, scenes.GetForMap(r.Map,r.Event).Diagnostic }).ToArray(),
                Commands = commands.Order().ToArray() };
        }).ToArray();
        return new { resources.GameSha256, resources.PackageIndexSha256, Count=rows.Length,
            Passed=rows.Count(r => r.Supported), GeneratorPreflightPassed=rows.Count(r=>r.Supported && r.MissingGeneratorOwners.Length == 0),
            QualificationOnly=true, DirectMissions=rows.SelectMany(r=>r.Missions).Distinct().Count(),
            FirstGaps=rows.Where(r=>!r.Supported).GroupBy(r=>Regex.Replace(r.Diagnostic!, @"\d+", "#"))
                .OrderByDescending(g=>g.Count()).Select(g=>new { Gap=g.Key, Items=g.Count(), Missions=g.SelectMany(r=>r.Missions).Distinct().Count() }).ToArray(),
            EventMacros=rows.SelectMany(r=>r.Commands.Select(c=>new { Row=r, Macro=c.Split(' ')[0] })).GroupBy(r=>r.Macro)
                .OrderByDescending(g=>g.Select(r=>r.Row.ItemId).Distinct().Count()).Select(g=>new { Macro=g.Key,
                    Items=g.Select(r=>r.Row.ItemId).Distinct().Count(), Missions=g.SelectMany(r=>r.Row.Missions).Distinct().Count() }).ToArray(), Rows=rows };
    }
}
