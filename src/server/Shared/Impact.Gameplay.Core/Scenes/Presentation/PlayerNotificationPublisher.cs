using Impact.Server.Domain;
using Impact.Server.Protocol;

namespace Impact.Server.Hosting;

// All calls are after commit. No persistence, transaction replay or snapshot inference here.
internal static class PlayerNotificationPublisher
{
    public static Task RecoveryAsync(IGameConnection connection, uint effectId, uint actualHealing,
        Func<uint, string?>? effectNames, CancellationToken ct)
        => PrepareRecovery(effectId, actualHealing, effectNames) is { } packet
            ? connection.SendAsync(packet, ct) : Task.CompletedTask;

    internal static byte[]? PrepareRecovery(uint effectId, uint actualHealing, Func<uint, string?>? effectNames)
    {
        if (actualHealing == 0) return null;
        var name = effectNames?.Invoke(effectId);
        if (string.IsNullOrWhiteSpace(name))
        {
            Console.WriteLine($"[{DateTimeOffset.Now:O}] recovery notification unavailable: effect={effectId}, source=T_Enchant_cn.ini, reason=missing-or-ambiguous-name");
            return null;
        }
        return PlayerNotificationPackets.Recovery(name, actualHealing);
    }

    public static Task ExperienceAsync(IGameConnection connection, ulong credited, CancellationToken ct)
        => credited == 0 ? Task.CompletedTask : connection.SendAsync(PlayerNotificationPackets.Experience(credited), ct);

    public static async Task ExperienceAsync(IGameConnection connection, IReadOnlyList<ExperienceRewardBreakdown> rewards,
        CancellationToken ct)
    {
        foreach (var reward in rewards)
            if (reward.CreditedExperience != 0)
                await connection.SendAsync(PlayerNotificationPackets.Experience(reward), ct);
    }

    public static Task MoneyAsync(IGameConnection connection, ulong before, ulong after, CancellationToken ct)
        => after <= before ? Task.CompletedTask : connection.SendAsync(PlayerNotificationPackets.Money(after - before), ct);

    public static Task DamageAsync(IGameConnection connection, DamageNotificationSource source,
        PlayerNotificationCategory direction, SceneOrdinaryCombatEventKind kind, SceneHealthChange? health, CancellationToken ct)
    {
        var packet = PlayerNotificationPackets.Damage(source, direction, kind, health?.ActualDamage ?? 0);
        return packet is null ? Task.CompletedTask : connection.SendAsync(packet, ct);
    }
}
