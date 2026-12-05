using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics;
using Impact.Server.Protocol;

internal static partial class FiveServiceLiveProtocolTests
{
    private sealed record BossOrdinaryReadiness(long Character, uint Boss, string Phase, long RequestedAt, long ReadyAt,
        ushort LatestAttackClockTenths, ushort? StartedAttackClockTenths, double GuardMilliseconds,
        BossNativeFrame LatestClock, BossNativeFrame? PreviousStarted, long? ConservativeNotBefore, string Boundary);

    private static async Task WaitBossOrdinaryReady(Role role, ConcurrentQueue<BossNativeFrame> wire, uint boss,
        long budgetStarted, int budgetSeconds, string phase)
    {
        var requested = Stopwatch.GetTimestamp();
        while (true)
        {
            Require(role.BossOwnHp > 0 && role.PartyTargetAlive(boss), "A real ordinary source/target died before the next paced input.");
            Require(Stopwatch.GetElapsedTime(budgetStarted).TotalSeconds < budgetSeconds,
                "Waiting for the real ordinary clock exhausted the same encounter/phase budget.");
            var own = wire.Where(frame => frame.Observer == role.Character.Id).ToArray();
            var clocks = own.Where(frame => frame.Opcode == InitialStatsPackets.DerivedStatsMessage
                && Convert.FromHexString(frame.Hex).Length == 56).OrderBy(frame => frame.At).ToArray();
            Require(clocks.Length > 0, "No exact current S8825 attack clock is captured; no guessed successful ordinary interval is substituted.");
            var latest = clocks[^1];
            var latestClock = BinaryPrimitives.ReadUInt16LittleEndian(Convert.FromHexString(latest.Hex).AsSpan(34));
            Require(latestClock is >= 5 and <= 32767, "Current S8825 attack clock is outside the ordinary capability range.");
            var started = own.Where(frame => frame.Opcode == OrdinaryMeleePackets.Message)
                .Where(frame => ReadBossOrdinary(frame) is { } result && result.Source == role.Character.Id
                    && result.Animation is > 0 and < ushort.MaxValue).MaxBy(frame => frame.At);
            ushort? originalClock = null;
            long? notBefore = null;
            if (started is not null)
            {
                var atStart = clocks.LastOrDefault(frame => frame.At <= started.At);
                Require(atStart is not null, "The prior native ordinary Started has no preceding S8825 clock baseline.");
                originalClock = BinaryPrimitives.ReadUInt16LittleEndian(Convert.FromHexString(atStart!.Hex).AsSpan(34));
                Require(originalClock is >= 5 and <= 32767, "Prior actual ordinary Started used an unqualified clock baseline.");
                // Current runtime reserves a deadline at admission; mode2 only
                // cancels remaining cuts, not that deadline. Wait a full native
                // interval from received Started, conservatively keeping every
                // slower clock observed since it.100ms is a local transport/tick
                // guard, not recovered official timing or proof of acceptance.
                var maximumClock = clocks.Where(frame => frame.At >= atStart.At)
                    .Select(frame => BinaryPrimitives.ReadUInt16LittleEndian(Convert.FromHexString(frame.Hex).AsSpan(34))).Max();
                Require(maximumClock is >= 5 and <= 32767, "A slower observed ordinary clock is outside current admission capability.");
                notBefore = started.At + (long)Math.Ceiling((maximumClock * 100d + 100d) * Stopwatch.Frequency / 1000d);
            }
            var now = Stopwatch.GetTimestamp();
            if (notBefore is null || now > notBefore)
            {
                role.bossOrdinaryReadiness.Enqueue(new(role.Character.Id, boss, phase, requested, now, latestClock,
                    originalClock, 100, latest, started, notBefore,
                    "S8825 body54 bytes: attack clock wire+34 is PlayerOffensiveCache.AttackClockTenths. Actual own S219 positive animation is Started; FFFF is a cut. This local conservative full-interval wait never proves accepted input, and no deadline is inferred from the hit plus100ms. Rejection/outcome is observed independently."));
                return;
            }
            await Task.Delay(25);
        }
    }

    private static bool IsBossOrdinaryRejection(BossNativeFrame frame, long owner)
        => frame.Observer == owner && frame.Opcode == RequestFailurePackets.FailureMessage
            && Convert.FromHexString(frame.Hex) is { Length: 10 } packet
            && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)) == CombatRequests.OrdinaryAttackMessage;

    private static async Task WaitBossOrdinaryFirstOutcome(Role role, ConcurrentQueue<BossNativeFrame> wire,
        uint boss, long sent, int milliseconds, Func<bool> withinBudget)
    {
        while (true)
        {
            var own = wire.Where(frame => frame.Observer == role.Character.Id && frame.At >= sent).ToArray();
            var rejected = own.FirstOrDefault(frame => IsBossOrdinaryRejection(frame, role.Character.Id));
            if (rejected is not null)
                throw new InvalidOperationException($"Actual C31053 was explicitly rejected: owner={role.Character.Id}, boss={boss}, at={rejected.At}, hex={rejected.Hex}. No accepted/cut/AI success is inferred and no blind outcome wait or automatic retry follows.");
            if (own.Any(frame => IsBossOrdinaryOutcome(frame, checked((uint)role.Character.Id), boss))) return;
            Require(role.BossOwnHp > 0 && role.PartyTargetAlive(boss), "Actual player/Boss died before the ordinary input's first native outcome.");
            Require(withinBudget() && Stopwatch.GetElapsedTime(sent).TotalMilliseconds < milliseconds,
                "Actual ordinary input has neither a first exact outcome nor explicit rejection within the bounded observation; raw Started/failure frames are retained.");
            await Task.Delay(10);
        }
    }

    private sealed partial class Role
    {
        internal readonly ConcurrentQueue<BossOrdinaryReadiness> bossOrdinaryReadiness = new();
    }
}
