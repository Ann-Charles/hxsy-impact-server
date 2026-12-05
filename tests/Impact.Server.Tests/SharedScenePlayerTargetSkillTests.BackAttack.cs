using System.Buffers.Binary;
using Impact.Server.Domain;
using Impact.Server.Protocol;

internal static partial class SharedScenePlayerTargetSkillTests
{
    // Concentrated execution only: actual common scene calculation -> split
    // committed cuts -> native result codec, including explicit per-cut tails.
    private static void VerifyBackAttackNativeResults()
    {
        foreach (var outcome in new[] { CandidateOrdinaryMeleeOutcome.Hit,
            CandidateOrdinaryMeleeOutcome.Critical, CandidateOrdinaryMeleeOutcome.Miss })
        {
            var f = new Fixture(combatRandom: outcome == CandidateOrdinaryMeleeOutcome.Miss ? new MissRandom() : new HitRandom());
            f.Profile = f.Profile with
            {
                Definition = f.Profile.Definition with { DefinitionFlags = CandidateBackAttack.CurrentForceBackFlag },
                Attacker = f.Profile.Attacker with { FinalCritical = outcome == CandidateOrdinaryMeleeOutcome.Critical ? 10000 : 0 },
                CutPresentations = [new(1012, 7, 1), new(201, 9, 0)]
            };
            Require(f.Begin(() => new(true), out _) is null, "Back result fixture could not begin a common cast.");
            f.Clock.Advance(TimeSpan.FromMilliseconds(200));
            Require(f.World.DispatchPlayerTargetSkills() == 1, "Back result fixture lost its first committed cut.");
            f.Clock.Advance(TimeSpan.FromMilliseconds(200));
            var expectedCuts = outcome == CandidateOrdinaryMeleeOutcome.Miss ? 1 : 2;
            Require(f.World.DispatchPlayerTargetSkills() == expectedCuts - 1, "Back result fixture lost or duplicated a later cut.");
            var cuts = f.World.Snapshot().PlayerSkillEvents!.Where(e => e.Kind == SceneOrdinaryCombatEventKind.CutCommitted).ToArray();
            var expectedFlags = outcome switch
            {
                CandidateOrdinaryMeleeOutcome.Hit => 0x401u,
                CandidateOrdinaryMeleeOutcome.Critical => 0x501u,
                _ => 0x8u
            };
            Require(cuts.Length == expectedCuts && cuts.All(e => e.Plan.Result!.Outcome == outcome
                && e.Plan.Result!.BackAttack == (outcome != CandidateOrdinaryMeleeOutcome.Miss)),
                "Only resolved successful hits may carry the candidate back result.");
            foreach (var cut in cuts)
            {
                var packet = TargetedSkillEventPackets.FromEvent(cut).Single();
                var metadata = f.Profile.CutPresentations![cut.SliceIndex];
                Require(BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(16)) == expectedFlags
                    && BinaryPrimitives.ReadInt32LittleEndian(packet.AsSpan(12)) == cut.PresentationAmount
                    && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(20)) == metadata.ReactionSelector
                    && packet[24] == metadata.Field56 && packet[25] == metadata.Field57,
                    "Back presentation changed damage, critical flags or explicit per-cut metadata.");
                // Codec must trust the resolved result, not reconstruct it
                // from flags or geometry at observation/publication time.
                var ordinary = cut with { Plan = cut.Plan with { Result = cut.Plan.Result! with { BackAttack = false } } };
                var plain = TargetedSkillEventPackets.FromEvent(ordinary).Single();
                Require((BinaryPrimitives.ReadUInt32LittleEndian(plain.AsSpan(16)) & 0x400) == 0,
                    "An unresolved definition flag leaked into native result presentation.");
            }
        }
    }
}
