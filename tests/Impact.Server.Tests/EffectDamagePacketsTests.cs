using Impact.Server.Domain;
using Impact.Server.Protocol;

internal static class EffectDamagePacketsTests
{
    public static Task Run()
    {
        const uint source = 1, target = 0xC0000000;
        var metadata = new CurrentEffectDamagePresentation(51245, 0, 0);
        var change = new SceneHealthChange(target, 10, 6, 10, 4, 0, 1, null);
        var packet = EffectDamagePackets.CommittedHp(source, target, change, metadata);
        var reader = new PacketReader(packet);
        Require(packet.Length == 26 && reader.U16() == MeleeAttributeResultPackets.Message
            && reader.U32() == source && reader.U32() == target && reader.U32() == 51245
            && reader.U16() == 0 && reader.U16() == 1 && unchecked((int)reader.U32()) == -4
            && reader.U32() == 0, "Current effect HP result differs from the official51245 S45144 subset.");
        reader.End();
        // A resolved overkill of100 may commit only3 HP. Native delta and this
        // presentation policy use actual3; a second S53742 would be duplicate HP.
        var lethal = new SceneHealthChange(target, 3, 0, 10, 3, 0, 2, new(1, target, source));
        var lethalReader = new PacketReader(EffectDamagePackets.CommittedHp(source, target, lethal, metadata));
        lethalReader.U16(); var decoded = MeleeAttributeResultPackets.Parse(lethalReader);
        Require(decoded.RawValues is [-3] && decoded.Field40 == 51245 && decoded.Flags == 0,
            "An actual lethal HP clamp was replaced by resolved overkill or foreign presentation flags.");
        Reject(() => EffectDamagePackets.CommittedHp(0, target, change, metadata));
        Reject(() => EffectDamagePackets.CommittedHp(source, target + 1, change, metadata));
        Reject(() => EffectDamagePackets.CommittedHp(source, target, change with { ActualDamage = 5 }, metadata));
        Reject(() => EffectDamagePackets.CommittedHp(source, target, change with { ActualDamage = 0 }, metadata));
        Reject(() => EffectDamagePackets.CommittedHp(source, target, change with { ActualHealing = 1 }, metadata));
        Reject(() => EffectDamagePackets.CommittedHp(source, target, change, metadata with { AttributeKey = 2 }));
        var resources = new Impact.Server.Persistence.ClientData.ClientResourceCatalog(
            Impact.Server.Persistence.ClientData.ClientResourceIdentity.DatabasePath(Directory.GetCurrentDirectory()),
            Impact.Server.Persistence.ClientData.ClientResourceIdentity.GameSha256,
            Impact.Server.Persistence.ClientData.ClientResourceIdentity.PackageIndexSha256);
        var spells = new Impact.Server.Persistence.ClientData.ClientCombatEffectCatalog(resources);
        foreach (var id in new ushort[] { 52993, 52994, 52997, 52998 })
        foreach (var outcome in new[] { CandidateOrdinaryMeleeOutcome.Hit, CandidateOrdinaryMeleeOutcome.Critical, CandidateOrdinaryMeleeOutcome.Miss })
        {
            var skill = spells.ReadTriggeredEffectOnlySpell(id, 1);
            var typed = new CurrentEffectDamagePresentation(id, 0, 0) { SpellSource = skill, ResolvedOutcome = outcome };
            var committed = outcome == CandidateOrdinaryMeleeOutcome.Miss
                ? change with { AfterHp = change.BeforeHp, ActualDamage = 0 } : lethal;
            var frames = EffectDamagePackets.CommittedHealth(source, target, committed, typed);
            Require(frames.Count == (outcome == CandidateOrdinaryMeleeOutcome.Miss ? 1 : 2)
                && frames.All(frame => BitConverter.ToUInt16(frame) != MeleeAttributeResultPackets.Message),
                "A triggered C_Spell leaked into the C_Enchant result namespace.");
            if (frames.Count == 2)
            {
                var hp = new PacketReader(frames[0]);
                Require(hp.U16() == ActorStatePackets.PropertyDeltaMessage && hp.U32() == target && hp.U16() == 0
                    && unchecked((int)hp.U32()) == -3, "Triggered damage must apply its clamped HP exactly once.");
                hp.End();
            }
            var result = new PacketReader(frames[^1]);
            Require(result.U16() == SkillResultPackets.Message && result.U16() == id
                && result.U32() == target && result.U32() == source && result.U32() == committed.ActualDamage,
                "Triggered spell identity or committed result amount changed.");
            var expected = outcome == CandidateOrdinaryMeleeOutcome.Miss ? SkillResultPackets.MissPresentation
                : SkillResultPackets.HitPresentation | (outcome == CandidateOrdinaryMeleeOutcome.Critical ? SkillResultPackets.HighlightedHitPresentation : 0);
            Require(result.U32() == expected && result.U32() == skill.Presentation!.ReactionSelector
                && result.Byte() == skill.Presentation.Field56 && result.Byte() == skill.Presentation.Field57,
                "Triggered skill lost its native outcome or presentation metadata.");
            result.End();
            Reject(() => EffectDamagePackets.CommittedHp(source, target, committed, typed));
        }
        Console.WriteLine("PASS triggered C_Spell results use S8941 and exactly one committed HP delta; effect S45144 is preserved.");
        return Task.CompletedTask;
    }
    private static void Reject(Action operation)
    {
        try { operation(); } catch (ArgumentException) { return; }
        throw new Exception("Invalid/uncommitted effect HP result was encoded.");
    }
    private static void Require(bool value, string message) { if (!value) throw new Exception(message); }
}
