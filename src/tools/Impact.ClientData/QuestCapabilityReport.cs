using Impact.Server.Domain.Quests;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;

namespace Impact.ClientData;

// Read-only module qualification using production composition. A static pass is
// deliberately not labelled a verified lifecycle or a playable task.
internal static class QuestCapabilityReport
{
    public static object Create(ClientResourceCatalog resources, string database)
    {
        var definitions = new ClientQuestCatalog(resources).GetAll();
        var items = new ClientItemCatalog(new ClientDataCatalog(database, resources.GameSha256, resources.PackageIndexSha256), resources);
        var unusedBusinessPath = Path.GetFullPath("work/tmp/quest-capability-unused.db");
        var inventory = new InventoryStore(unusedBusinessPath, items.GetItem);
        var equipment = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new ClientMainWeaponCatalog(resources));
        var store = NativeQuestStore.CreateCurrent(unusedBusinessPath, resources, inventory, equipment);
        var results = definitions.Select(d => new
        {
            mission = d.Id, d.Name, startNpc = d.StartNpcId, finishNpc = d.FinishNpcId,
            diagnostics = store.Check(d.Id)
        }).ToArray();
        var referenced = definitions.SelectMany(d => d.Scripts.SelectMany(s => s.Value.Instructions
            .Select(i => new { mission = d.Id, phase = s.Key, instruction = i }))).ToArray();
        return new
        {
            gameSha256 = resources.GameSha256, packageIndexSha256 = resources.PackageIndexSha256,
            policy = "Production static preflight only; not lifecycle/producer/client verification. No business database opened or mutated.",
            missions = results.Length, staticPassed = results.Count(r => r.diagnostics.Count == 0),
            staticBlocked = results.Count(r => r.diagnostics.Count != 0),
            capabilities = referenced.GroupBy(r => (r.phase, r.instruction.Name)).OrderBy(g => g.Key.phase).ThenBy(g => g.Key.Name)
                .Select(g => new
                {
                    phase = g.Key.phase.ToString(), macro = g.Key.Name,
                    missions = g.Select(r => r.mission).Distinct().Order().ToArray(),
                    parameterSets = g.GroupBy(r => string.Join(' ', r.instruction.Arguments)).OrderByDescending(p => p.Count())
                        .Select(p => new { arguments = p.Key, missions = p.Select(r => r.mission).Distinct().Order().ToArray() }).ToArray()
                }).ToArray(),
            gaps = results.SelectMany(r => r.diagnostics.Select(d => new { r.mission, diagnostic = d }))
                .GroupBy(r => (r.diagnostic.Phase, r.diagnostic.Name, r.diagnostic.Reason))
                .OrderByDescending(g => g.Select(r => r.mission).Distinct().Count())
                .Select(g => new { phase = g.Key.Phase.ToString(), macro = g.Key.Name, reason = g.Key.Reason,
                    missions = g.Select(r => r.mission).Distinct().Order().ToArray() }).ToArray(),
            results
        };
    }
}
