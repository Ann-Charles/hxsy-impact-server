using Impact.Server.Domain;
using Impact.Server.Protocol;

namespace Impact.Server.Hosting;

public sealed partial class ZoneSceneRuntime
{
    private readonly HashSet<uint> sentGroundFields = new();

    private async Task PublishGroundFieldsAsync(IGameConnection connection, SharedSceneObservation observation,
        CancellationToken cancellationToken)
    {
        // Native event1025 owns expiry. Remember every observed birth, including
        // out-of-view fields, to avoid restarting a full native lifetime later.
        var current = observation.Scene.GroundFields.Where(f => f.ExpiresAt > observation.Scene.Elapsed).ToArray();
        var keys = current.Select(f => f.Key).ToHashSet();
        foreach (var key in sentGroundFields.Where(key => !keys.Contains(key)).ToArray())
        {
            sentGroundFields.Remove(key);
            Console.WriteLine($"[{DateTimeOffset.Now:O}] local ground field removed: observer={observerLease.ActorId}, key={key}");
        }
        foreach (var field in current.Where(f => !sentGroundFields.Contains(f.Key)))
        {
            // S35255 resolves the caster before entering Shape14. A visible
            // field with an unknown caster cannot create a native effect.
            if (!Within(field.Position, observation.Player.Position, policy.SpawnRadius)
                || field.SourceActorId != observerLease.ActorId && !sentPositions.ContainsKey(field.SourceActorId))
            { sentGroundFields.Add(field.Key); continue; }
            await connection.SendAsync(GroundFieldPackets.Add(field), cancellationToken);
            sentGroundFields.Add(field.Key);
            Console.WriteLine($"[{DateTimeOffset.Now:O}] local ground field sent: observer={observerLease.ActorId}, "
                + $"key={field.Key}, skill={field.SkillId}, source={field.SourceActorId}, effect={field.Effect}, "
                + $"position=({field.Position.X:F3},{field.Position.Y:F3}), height=client-terrain, message={GroundFieldPackets.AddMessage}");
        }
    }

    private static bool Within(ScenePoint first, ScenePoint second, float radius)
        => (double)(first.X - second.X) * (first.X - second.X)
            + (double)(first.Y - second.Y) * (first.Y - second.Y) <= (double)radius * radius;
}
