using System.Buffers.Binary;
using System.Diagnostics;
using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class FiveServiceLiveProtocolTests
{
    private sealed partial class PairedUtilityRun
    {
        private readonly Dictionary<ushort, BossCastTiming> hiddenBookTiming = [];

        private BossCastTiming Timing(Role owner, PlayerSkillDefinition skill)
        {
            if (owner.partyLearned.GetValueOrDefault(skill.SkillId) > 0)
                return sharedBossCastTiming.Value.Get(owner, skill);
            Require(owner == caster && mode == "book" && variables.BookVoid.Definition.GeneratedSkills.Contains(skill.SkillId)
                && owner.CurrentBookNative is { Queue.Count: > 0 } state && state.Queue[^1] == skill.SkillId,
                "An unregistered input lacks the exact current real book-tail entitlement.");
            var controls = variables.BookVoid.Definition.ReleaseControls.Where(id => owner.partyLearned.GetValueOrDefault(id) > 0).ToArray();
            Require(controls.Length == 1, "The exact one actually registered book release controller is unavailable.");
            var rank = owner.partyLearned[controls[0]];
            var definition = targeted.Get(skill.SkillId, rank, out var reason) ?? throw new InvalidDataException(reason);
            Require(ClientPlayerSkillTimingCatalog.TryReadCastGateTenths(definition, out var gate, out reason), reason ?? "Book native caster gate absent.");
            var source = skill.Source ?? throw new InvalidDataException("Book tail source absent.");
            var prepared = source.RawFields[31] is "8" or "34" || (skill.Flags & (1UL << 34)) != 0
                || PlayerSkillPreparationPolicy.IsOrdinary(skill.Kind, skill.Flags, source.RawFields);
            var preparation = 0;
            if (prepared)
            {
                Require(new ClientPlayerSkillTimingCatalog(resources).TryCreatePreparation(owner.Character.Appearance, skill, out var value, out reason),
                    reason ?? "Book tail preparation absent.");
                preparation = checked(value!.Tenths * 100);
            }
            BossCastTiming timing;
            if (definition.IsActionlessSelfEffect || definition.IsActionlessTargetCommand)
                timing = new(skill.SkillId, rank, true, preparation, 0, 0, checked(gate * 100), null, definition.AnimationSelector, null, null);
            else
            {
                Require(owner.Character.Appearance.Length >= 32, "Book tail actual appearance absent.");
                var body = (BinaryPrimitives.ReadUInt64LittleEndian(owner.Character.Appearance.AsSpan(24, 8)) >> 36) & 3;
                var model = new ClientModelActionCatalog(resources).Get(body switch
                    { 0 => "char/g.kfm", 1 => "char/b.kfm", 2 => "char/l.kfm", _ => "char/s.kfm" }).Definition
                    ?? throw new InvalidDataException("Book actual model absent.");
                var action = checked((int)definition.AnimationSelector);
                Require(model.FindAction(action) is not null, "Book tail has no actual model action.");
                var motion = new ClientMotionCatalog(resources).Get(model.Source.Prefix.ModelKey, action).Definition
                    ?? throw new InvalidDataException("Book tail actual motion absent.");
                Require(motion.DeclaredKeyCount == motion.Keys.Count && motion.Keys.All(k => float.IsFinite(k.TimeSeconds) && k.TimeSeconds >= 0),
                    "Book tail needs all finite declared current motion keys.");
                var ends = motion.Keys.Where(k => k.Name == "end").ToArray();
                var hits = motion.Keys.Where(k => k.Name.Contains("hit", StringComparison.Ordinal)).OrderBy(k => k.TimeSeconds).ToArray();
                if (definition.IsSelfEffectCast && definition.Damage.Attribute == 7 && hits.Length == 0 && ends.Length == 1) hits = ends;
                Require(ends.Length == 1 && ends[0].TimeSeconds is > 0 and <= 600 && hits.Length > 0
                    && hits.All(k => k.TimeSeconds <= ends[0].TimeSeconds), "Book tail has no complete current hit/end schedule.");
                Require(CandidatePlayerSkillHitExpansion.TryCreate(definition, hits, out var expanded, out reason) && expanded.Count > 0,
                    reason ?? "Book tail hit expansion absent.");
                timing = new(skill.SkillId, rank, false, preparation,
                    Math.Max(checked(expanded.Max(k => k.Tenths) * 100), checked((int)Math.Ceiling(expanded.Max(k => k.Source.TimeSeconds) * 1000d))),
                    checked((int)Math.Ceiling(ends[0].TimeSeconds * 1000d)), checked(gate * 100), model.Source.Prefix.ModelKey,
                    definition.AnimationSelector, motion.SourceSha256, model.Source.Sha256);
            }
            hiddenBookTiming[skill.SkillId] = timing;
            observations.Add(new { Phase = phase, Kind = "actual-book-tail-timing", Skill = skill.SkillId, Controller = controls[0], ActualNativeControllerRank = rank,
                Timing = timing, CurrentQueue = owner.CurrentBookNative,
                Boundary = "Same current server entitlement: real queue grants one temporary use at the actual registered release-control rank. No persistent/native learned dictionary entry is fabricated." });
            return timing;
        }

        private bool CasterReady(Role owner)
        {
            var own = wire.Where(f => f.Observer == owner.Character.Id).ToArray();
            var accepted = own.Where(f => f.Opcode == SkillCastPackets.StartMessage
                && Convert.FromHexString(f.Hex) is { Length: 14 } p && p[12] != 0).MaxBy(f => f.At);
            if (accepted is null) return true;
            var packet = Convert.FromHexString(accepted.Hex); var id = BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(2));
            if (!hiddenBookTiming.TryGetValue(id, out var timing)) return owner.BossCommonCastGate(skills, wire).Ready;
            var preparation = BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(4));
            Require(preparation <= short.MaxValue && preparation * 100L == timing.PreparationMilliseconds,
                "Actual book-tail admission preparation differs from its current sourced timing.");
            var action = own.Where(f => f.At >= accepted.At && Role.ReadPairedUtilityAction(Convert.FromHexString(f.Hex)) is { } a && a.Skill == id).MinBy(f => f.At);
            var canceled = own.Any(f => f.At >= accepted.At && f.Opcode == SkillCastPackets.CancellationMessage
                && Convert.FromHexString(f.Hex) is { Length: 9 } p && BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(2)) == owner.Character.Id
                && BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(6)) == id);
            if (!timing.Actionless && action is null && !canceled) return false;
            var deadline = accepted.At + (long)Math.Ceiling((preparation * 100d + timing.CastGateMilliseconds) * Stopwatch.Frequency / 1000d);
            if (action is not null) deadline = Math.Max(deadline, action.At + (long)Math.Ceiling(Math.Max(timing.LastHitMilliseconds, timing.EndMilliseconds) * Stopwatch.Frequency / 1000d));
            return Stopwatch.GetTimestamp() > deadline + (long)Math.Ceiling(1500d * Stopwatch.Frequency / 1000d);
        }
    }

    private sealed partial class Role
    {
        // Reuse the existing complete native parser in Role. This wrapper only
        // exposes that parser to the sibling paired-run helper.
        internal static (uint Cast, ushort Skill)? ReadPairedUtilityAction(byte[] packet) => PartyAction(packet);
    }
}
