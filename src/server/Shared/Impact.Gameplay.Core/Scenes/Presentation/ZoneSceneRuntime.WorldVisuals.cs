using Impact.Server.Domain;
using Impact.Server.Protocol;

namespace Impact.Server.Hosting;

public sealed partial class ZoneSceneRuntime
{
    private readonly Dictionary<uint, SceneWorldVisualState> sentWorldVisuals = new();

    private async Task PublishScriptWorldVisualsAsync(IGameConnection connection, SharedSceneSnapshot snapshot, CancellationToken cancellationToken)
    {
        var active = snapshot.ScriptWorldVisuals.ToDictionary(value => value.Source.Token);
        foreach (var prior in sentWorldVisuals.ToArray())
        {
            if (active.TryGetValue(prior.Key, out var current) && current.Revision == prior.Value.Revision) continue;
            await connection.SendAsync(SceneWorldVisualPackets.Delete(prior.Key), cancellationToken);
            sentWorldVisuals.Remove(prior.Key);
        }
        foreach (var current in active.Values.OrderBy(value => value.Revision))
        {
            if (sentWorldVisuals.ContainsKey(current.Source.Token)) continue;
            await connection.SendAsync(SceneWorldVisualPackets.Create(current.Source), cancellationToken);
            sentWorldVisuals.Add(current.Source.Token, current);
        }
    }
}
