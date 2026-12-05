using Impact.Server.Protocol;
using Impact.Server.Persistence.ClientData;

internal static class WhipNativeMissObserverTests
{
    internal static void Run()
    {
        const uint source = 7001, target = 7002;
        const ushort skill = 52551, child = 52562;
        FiveServiceLiveProtocolTests.WhipWireResult Result(ushort selected, uint actor, uint recipient, int amount, uint flags)
            => FiveServiceLiveProtocolTests.WhipReadDamage(SkillResultPackets.Result(selected, actor, recipient, amount, flags, 0, 0, 0))!;
        var miss = Result(skill, source, target, 0, SkillResultPackets.MissPresentation);
        var hit = Result(skill, source, target, 100, SkillResultPackets.HitPresentation);
        bool Retry(IEnumerable<FiveServiceLiveProtocolTests.WhipWireResult> results, bool accepted = true, bool rejected = false,
            int failures = 0, int cancellations = 0) => FiveServiceLiveProtocolTests.WhipPrimaryMissCanRetry(skill, source,
                [target], results, accepted, rejected, failures, cancellations);
        Require(Retry([miss]), "Exact accepted body Miss was not eligible for a cooldown-bound retry.");
        Require(!Retry([]) && !Retry([Result(child, source, target, 0, SkillResultPackets.MissPresentation)])
            && !Retry([Result(skill, source + 1, target, 0, SkillResultPackets.MissPresentation)])
            && !Retry([Result(skill, source, target + 1, 0, SkillResultPackets.MissPresentation)])
            && !Retry([Result(skill, source, target, 0, 0)])
            && !Retry([Result(skill, source, target, 1, SkillResultPackets.MissPresentation)])
            && !Retry([Result(skill, source, target, 0, SkillResultPackets.MissPresentation | SkillResultPackets.HealingPresentation)])
            && !Retry([miss, hit]), "Missing, foreign, child-only, unflagged zero, healing or mixed damage was mistaken for a body Miss.");
        Require(!Retry([miss], accepted: false) && !Retry([miss], rejected: true) && !Retry([miss], failures: 1)
            && !Retry([miss], cancellations: 1), "A refused, failed or cancelled cast was eligible for retry.");
        IReadOnlyDictionary<uint, long> hp = new Dictionary<uint, long> { [target] = -100 };
        Require(FiveServiceLiveProtocolTests.WhipHasPrimaryHit(skill, source, [target], [hit], hp)
            && !FiveServiceLiveProtocolTests.WhipHasPrimaryHit(skill, source, [target], [hit], new Dictionary<uint, long>())
            && !FiveServiceLiveProtocolTests.WhipHasPrimaryHit(skill, source, [target], [Result(child, source, target, 100, 1)], hp),
            "A primary positive case lost exact own damage+HP or accepted only a child result.");
        string Child(IEnumerable<FiveServiceLiveProtocolTests.WhipWireResult> results)
            => FiveServiceLiveProtocolTests.WhipChildOutcome(child, source, target, results, hp);
        Require(Child([Result(child, source, target, 0, SkillResultPackets.MissPresentation)]) == "miss"
            && Child([Result(child, source, target, 0, 0)]) == "non-hit" && Child([]) == "missing"
            && Child([Result(child, source + 1, target, 0, SkillResultPackets.MissPresentation)]) == "missing",
            "Child Miss, zero, absence or foreign source was not distinguished.");
        var effect = FiveServiceLiveProtocolTests.WhipReadDamage(MeleeAttributeResultPackets.Result(source, target, child,
            ActorStatePackets.CurrentHpProperty, [-100], 0))!;
        var zero = FiveServiceLiveProtocolTests.WhipReadDamage(MeleeAttributeResultPackets.Result(source, target, child,
            ActorStatePackets.CurrentHpProperty, [0], 1))!;
        var effectMiss = FiveServiceLiveProtocolTests.WhipReadDamage(MeleeAttributeResultPackets.Result(source, target, child,
            ActorStatePackets.CurrentHpProperty, [0], 0))!;
        var nonHp = FiveServiceLiveProtocolTests.WhipReadDamage(MeleeAttributeResultPackets.Result(source, target, child, 1, [0], 0))!;
        var mixedZero = FiveServiceLiveProtocolTests.WhipReadDamage(MeleeAttributeResultPackets.Result(source, target, child,
            ActorStatePackets.CurrentHpProperty, [-100, 100], 0))!;
        var rawLowBit = FiveServiceLiveProtocolTests.WhipReadDamage(MeleeAttributeResultPackets.Result(source, target, child,
            ActorStatePackets.CurrentHpProperty, [0], 9))!;
        Require(effect.Channel == 45144 && effect.Source == source && effect.Target == target && effect.Skill == child
            && effect.HpDelta == -100 && Child([effect]) == "hit" && Child([zero]) == "non-hit" && Child([effectMiss]) == "miss",
            "Exact1999 HP channel or current zero-HP raw-bit conversion was lost.");
        Require(effectMiss.RawFlags == 0 && effectMiss.Flags == SkillResultPackets.MissPresentation
            && Child([nonHp]) == "missing" && Child([mixedZero]) == "non-hit" && Child([rawLowBit]) == "non-hit",
            "Raw flags were lost, or a non-HP/mixed vector/raw low bit was mistaken for a damage Miss.");
        Require(!Retry([effectMiss]) && !FiveServiceLiveProtocolTests.WhipHasPrimaryHit(skill, source, [target], [effect], hp),
            "A child effect channel was mistaken for the requested primary result.");
        var resources = new ClientResourceCatalog(ClientResourceIdentity.DatabasePath(Directory.GetCurrentDirectory()),
            ClientResourceIdentity.GameSha256, ClientResourceIdentity.PackageIndexSha256);
        var programs = new ClientCombatEffectProgramCatalog(new(resources), new(resources));
        var baseCombo = FiveServiceLiveProtocolTests.WhipResolveChildEvidencePolicy([121011, 121080], 4, programs, 88);
        Require(baseCombo.SinglePreparationOnly && baseCombo.EffectIds.Contains(121081u) && baseCombo.EffectIds.Contains(121082u)
            && baseCombo.TriggeredSkills.Contains((ushort)52993) && baseCombo.TriggeredSkills.Contains((ushort)52994)
            && baseCombo.Reasons.Count(reason => reason.Contains("effect-removal", StringComparison.Ordinal)) >= 2,
            "Current triggered spells did not expose both actual removal roots to evidence scope.");
        var middleCombo = FiveServiceLiveProtocolTests.WhipResolveChildEvidencePolicy([121083, 121084], 4, programs, 88);
        var finalCombo = FiveServiceLiveProtocolTests.WhipResolveChildEvidencePolicy([121087, 121088], 4, programs, 88);
        Require(middleCombo.SinglePreparationOnly && middleCombo.EffectIds.Contains(121085u) && middleCombo.EffectIds.Contains(121086u)
            && finalCombo.SinglePreparationOnly && finalCombo.EffectIds.Contains(121089u) && finalCombo.EffectIds.Contains(121090u),
            "Current specialization child roots/conditional mark lifetime lost their single-preparation fence.");
        var ending = FiveServiceLiveProtocolTests.WhipResolveChildEvidencePolicy([121106], 4, programs, 88);
        var harmless = FiveServiceLiveProtocolTests.WhipResolveChildEvidencePolicy([121078], 4, programs, 88);
        Require(ending.EffectIds.Contains(121111u) && !harmless.SinglePreparationOnly,
            "The observer omitted an End child or classified every graph as consuming.");
        var prior = new[] { Result(child, source, target, 100, SkillResultPackets.HitPresentation) };
        var current = new[] { Result(child, source, target, 0, SkillResultPackets.MissPresentation) };
        var fenced = FiveServiceLiveProtocolTests.WhipEvidenceAttempts(current, new[] { prior }, baseCombo.SinglePreparationOnly).SelectMany(attempt => attempt);
        var unfenced = FiveServiceLiveProtocolTests.WhipEvidenceAttempts(current, new[] { prior }, harmless.SinglePreparationOnly).SelectMany(attempt => attempt);
        Require(Child(fenced) == "miss" && Child(unfenced) == "hit",
            "A consuming/state-dependent child was falsely satisfied by a hit from an earlier preparation.");
        Console.WriteLine("Whip native observer: exact body Miss, failure/cancel exclusion, own damage+HP, child source/target/channel and Miss/zero/missing distinctions PASS.");
        Console.WriteLine("Whip consuming observer: real1999 removal roots, three current specialization graphs, End traversal and no cross-preparation child evidence PASS.");
    }
    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
}
