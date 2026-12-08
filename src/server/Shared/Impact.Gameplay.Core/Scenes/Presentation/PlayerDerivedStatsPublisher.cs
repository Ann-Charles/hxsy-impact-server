using System.Runtime.CompilerServices;
using Impact.Server.Domain;
using Impact.Server.Protocol;

namespace Impact.Server.Hosting;

internal static class PlayerDerivedStatsPublisher
{
    private sealed class PublishedState
    {
        public SemaphoreSlim Gate { get; } = new(1, 1);
        public byte[]? Stats { get; set; }
        public IReadOnlyList<byte[]> Rates { get; set; } = [];
    }

    // Scene and session producers share the exact accepted output snapshot. The
    // weak connection key makes reconnect/switching transport start with no cache.
    private static readonly ConditionalWeakTable<IGameConnection, PublishedState> published = new();

    public static async Task PublishAsync(IGameConnection connection, uint actorId,
        CharacterInitialProfile profile, CancellationToken cancellationToken, PlayerBattleAttributeSnapshot? snapshot = null,
        bool force = false)
    {
        var frames = Prepare(actorId, profile, snapshot);
        // S8825 also replaces ActorData's base movement value. Even when the
        // compiled speed has not changed, restore it after these statistics in
        // the same native group instead of relying on the view's delta cache.
        if (snapshot?.Core?.MovementSpeed is { } movement)
            frames = [.. frames, ActorStatePackets.MovementSpeed(actorId, movement)];
        var stats = frames[0];
        var rates = frames.Skip(1).ToArray();
        var state = published.GetValue(connection, _ => new());
        await state.Gate.WaitAsync(cancellationToken);
        try
        {
            if (connection.IsClosed) throw new IOException("The game transport has closed.");
            if (!force && state.Stats is not null && stats.AsSpan().SequenceEqual(state.Stats)
                && rates.Length == state.Rates.Count
                && rates.Zip(state.Rates).All(pair => pair.First.AsSpan().SequenceEqual(pair.Second))) return;
            await connection.SendBatchAsync(frames, cancellationToken);
            state.Stats = stats;
            state.Rates = rates;
        }
        finally { state.Gate.Release(); }
    }

    // Prepare one fixed group for common completion or remote initialization;
    // all producers still use the same panel projection and validation.
    internal static byte[][] Prepare(uint actorId, CharacterInitialProfile profile,
        PlayerBattleAttributeSnapshot? snapshot = null)
    {
        if (snapshot is not null)
        {
            if (snapshot.ActorId != actorId || snapshot.Core?.PanelProfile is not { } compiled)
                throw new InvalidDataException("panel-compiled-attribute-snapshot-unavailable");
            profile = compiled with { CurrentHp = profile.CurrentHp };
        }
        // Validate the complete typed snapshot before advancing transport encryption.
        var rates = PlayerPanelAttributePackets.DerivedAttributeRates(actorId, profile);
        var flats = PlayerPanelAttributePackets.DerivedAttributeFlats(actorId, profile);
        var stats = InitialStatsPackets.DerivedStats(profile);
        // The current bridge refreshes EquipmentWnd before writing its own
        // property. A repeated absolute first key refreshes after all channels
        // have been installed, including zero residuals after gem removal.
        // Trailing S51692 mode3 emits UI event 0x3f4 so EquipmentWnd::UpdateEquipScore
        // refreshes /Equip/BG/Score immediately after S8825 updates PlayerData+0x50.
        return new[] { stats }.Concat(flats).Concat(rates)
            .Concat(flats.Count != 0 && rates.Count != 0 ? new[] { rates[0] } : [])
            .Concat([WeaponClassPackets.RefreshEquipmentWindow()]).ToArray();
    }
}
