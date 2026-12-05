using System.Collections.Concurrent;
using Impact.Server.Domain;

namespace Impact.Server.Persistence;

// One registry per database target/schema, shared by its stores and WithSchema
// aliases. Retired owners remain tracked until their final commit is confirmed.
public sealed class RuntimeHealthRegistry
{
    internal ConcurrentDictionary<long, PlayerHealthCheckpoint> Checkpoints { get; } = new();
    private readonly AsyncLocal<PlayerHealthCheckpoint.PendingHealth?> permittedWrite = new();

    public bool IsTracked(long characterId) => Checkpoints.ContainsKey(characterId);

    public bool TryRead(long characterId, out PlayerRuntimeHealth health)
    {
        health = null!;
        while (Checkpoints.TryGetValue(characterId, out var owner))
        {
            var found = owner.TryRead(out health);
            if (IsCurrent(owner)) return found;
        }
        health = null!; return false;
    }

    internal bool CanWriteCurrentHp(long characterId)
    {
        if (permittedWrite.Value is { } pending)
            return pending.Owner.CharacterId == characterId && IsCurrent(pending.Owner)
                && pending.Owner.HasAuthority(pending);
        return !IsTracked(characterId);
    }

    internal bool IsCurrent(PlayerHealthCheckpoint owner)
        => Checkpoints.TryGetValue(owner.CharacterId, out var current) && ReferenceEquals(current, owner);

    internal IDisposable AllowCheckpointWrite(PlayerHealthCheckpoint.PendingHealth pending)
    {
        if (!IsCurrent(pending.Owner) || !pending.Owner.HasAuthority(pending))
            throw new InvalidDataException("runtime-health-final-write-authority-unavailable");
        var previous = permittedWrite.Value;
        if (previous is not null)
            throw new InvalidOperationException("A final HP persistence scope is already active.");
        permittedWrite.Value = pending;
        return new WriteScope(this, previous);
    }

    private sealed class WriteScope(RuntimeHealthRegistry registry, PlayerHealthCheckpoint.PendingHealth? previous) : IDisposable
    {
        private bool disposed;
        public void Dispose()
        {
            if (disposed) return;
            disposed = true; registry.permittedWrite.Value = previous;
        }
    }
}
