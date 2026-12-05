using Impact.Server.Domain;

public static class CandidatePlayerFuryResourcesTests
{
    public static Task Run()
    {
        var definition = Definition();
        var resource = new CandidatePlayerFuryResources(definition,
            new(6, definition.Tiers.Select(t => t.EffectId).ToArray(), "explicit synthetic decay", "explicit synthetic family"));
        var empty = SceneKnownEnchantState.KnownEmpty;
        Require(resource.TryQualifyKnownSelf(empty, out _), "Known false child gates must qualify the full no-op branch.");
        Require(!resource.TryQualifyKnownSelf(new(false, new Dictionary<uint, ushort>()), out _),
            "Unknown effect state was accepted as absent.");
        Require(!resource.TryQualifyKnownSelf(new(true, new Dictionary<uint, ushort> { [91] = 1 }), out _),
            "A present conditional child was silently discarded.");
        var cast = resource.OnCast(100, TimeSpan.Zero);
        Require(cast.NotifyValue && cast.Value == 100 && cast.EffectCommands.Count == 0,
            "The cap notification must not prematurely install a tier.");
        Require(resource.TryTick(TimeSpan.FromSeconds(1), empty, out var tick, out _)
            && tick!.EffectCommands.SequenceEqual(new[] { new CandidateFuryEffectCommand(84, true) })
            && tick.Value == 94 && tick.ActiveAttackPercent == 5,
            "The timer must choose the tier before decay and apply its real attributes.");
        var token = Guid.NewGuid();
        var callbacks = 0;
        Require(resource.ExecuteOutgoingAttack(token, TimeSpan.FromSeconds(1), new FixedRandom(0), request =>
        {
            callbacks++;
            Require(request.Definition.Damage.EffectId == 92, "The attack selected a wrong child.");
            Require(!resource.ExecuteOutgoingAttack(Guid.NewGuid(), TimeSpan.FromSeconds(1), new FixedRandom(0), _ =>
                throw new InvalidOperationException("Recursive own-source attack escaped its guard.")), "Nested attack was accepted.");
            return true;
        }), "An ordinary attack event, including a possible miss, must execute the type1 child.");
        Require(!resource.ExecuteOutgoingAttack(token, TimeSpan.FromSeconds(1), new FixedRandom(0), _ => true)
            && callbacks == 1, "The same native trigger batch repeated the child.");
        Require(resource.TryTick(TimeSpan.FromSeconds(2), empty, out tick, out _)
            && tick!.SuppressedPeriodicChildren.SequenceEqual(new uint[] { 94 })
            && tick.EffectCommands.Count == 0 && tick.Value == 88,
            "An existing tier must run the false periodic child gate without restarting the buff.");
        Require(resource.TryTick(TimeSpan.FromSeconds(20), empty, out tick, out _)
            && tick!.Value == 82 && tick.NextTickAt == TimeSpan.FromSeconds(21),
            "A late actual event must not replay all missed decay ticks.");
        Require(resource.TryTick(TimeSpan.FromSeconds(21), empty, out _, out _)
            && resource.TryTick(TimeSpan.FromSeconds(22), empty, out tick, out _)
            && tick!.EffectCommands.SequenceEqual(new[]
            { new CandidateFuryEffectCommand(84, false), new CandidateFuryEffectCommand(83, true) }),
            "Conflict replacement must remove the actual previous tier before adding another.");
        Require(resource.Reset().EffectCommands.Single() == new CandidateFuryEffectCommand(83, false)
            && resource.Value == 0 && resource.ReceivedRates is null && resource.NextTickAt is null,
            "Lifecycle reset retained state or omitted the active buff removal.");
        var received = CandidateFuryReceivedDamage.ApplyOrdinaryMobCut(125, new(-4, -60, 0),
            CandidateFuryIncomingBranch.OrdinaryMobMeleeToNormalPlayerKnownFuryOnly);
        Require(received.CommittedDamage == 120, "Melee incorrectly consumed both2034 channels or rounded before the final factor.");
        Require(CandidateFuryReceivedDamage.ApplyOrdinaryMobCut(6, new(-75, 0, 0),
            CandidateFuryIncomingBranch.OrdinaryMobMeleeToNormalPlayerKnownFuryOnly).CommittedDamage == 2,
            "The native float32 final round must round a positive tie away from zero.");
        return Task.CompletedTask;
    }

    private static CurrentFuryDefinition Definition()
    {
        var once = new CurrentFuryDamageEffect(92, 50, 50, 10, 0, false, true, false, 0, Array.Empty<string>());
        var attack = new CurrentFuryAttackEffect(100, 1, 0, 4, 0, 6, 1, false, once);
        var tiers = Enumerable.Range(1, 4).Select(i => new CurrentFuryTierDefinition((uint)(80 + i),
            i == 4 ? 5 : i, new((short)-i, (short)-i, 0), 10, 8, 0, 1,
            new((uint)(90 + i), 10, new(91, 1, 1, true, false), Array.Empty<CurrentEnchantMacro>()),
            i == 4 ? attack : null, Array.Empty<string>())).ToArray();
        return new(tiers, new string('a', 64), "synthetic controls with non-canonical IDs");
    }

    private sealed class FixedRandom(int value) : ICandidateOrdinaryMeleeRandom
    { public int Next(int exclusiveUpperBound) => value < exclusiveUpperBound ? value : throw new InvalidOperationException(); }
    private static void Require(bool condition, string message)
    { if (!condition) throw new InvalidOperationException(message); }
}
