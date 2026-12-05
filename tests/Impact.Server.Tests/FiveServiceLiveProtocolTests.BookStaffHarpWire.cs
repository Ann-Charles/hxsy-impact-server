using System.Buffers.Binary;
using System.Diagnostics;
using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class FiveServiceLiveProtocolTests
{
    private sealed record BookNativeState(uint Energy, IReadOnlyList<uint> Queue, long Sequence,
        long ObservedTimestamp, string Hex);
    private sealed record CasterNativeBuff(uint Effect, uint Source, ushort Stacks, long ExpiresUtcMs, bool AdvertisedExpired);
    private sealed record CasterNativeState(long CapturedTimestamp, long CapturedUtcMs, BookNativeState? Book,
        IReadOnlyList<CasterNativeBuff> Buffs);
    private sealed record CasterResourceCastEvidence(PartyCastReceipt Receipt, CasterNativeState Before,
        CasterNativeState After, uint Selector, IReadOnlyList<uint> GainEffects, uint RemovedEffect,
        IReadOnlyList<object> Observations, string Boundary);
    private sealed record BookReleaseEvidence(PartyCastReceipt Receipt, BookNativeState Before, BookNativeState? After,
        bool ExactTailConsumed, string Boundary);

    private static bool IsBookReleaseController(PlayerSkillDefinition skill, ClientSpellVariableCatalog variables)
        => variables.GetByClientId(skill.SkillId)?.DefinitionSelectorRaw == 3
            && variables.BookVoid.Definition.ReleaseControls.Contains(skill.SkillId);

    private sealed partial class Role
    {
        private BookNativeState? bookNativeState;
        private long bookNativeSequence;
        private string? bookNativeDecodeError;

        internal void ResetBookStaffHarpNative()
        {
            Volatile.Write(ref bookNativeState, null); Volatile.Write(ref bookNativeDecodeError, null);
            Interlocked.Exchange(ref bookNativeSequence, 0);
        }

        internal void ObserveBookStaffHarpNative(byte[] packet)
        {
            if (Id(packet) != 37227) return;
            // Current packet includes opcode/u32 energy/u16 count/u32 skills.
            if (packet.Length < 8)
            { Volatile.Write(ref bookNativeDecodeError, "S37227 header is truncated"); return; }
            var count = BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(6));
            if (count > 3 || packet.Length != 8 + count * 4)
            { Volatile.Write(ref bookNativeDecodeError, "S37227 current queue count/complete payload differs"); return; }
            var queue = Enumerable.Range(0, count).Select(index => BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(8 + index * 4))).ToArray();
            if (queue.Any(skill => skill == 0))
            { Volatile.Write(ref bookNativeDecodeError, "S37227 contains an empty queue identity"); return; }
            Volatile.Write(ref bookNativeState, new(BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)),
                Array.AsReadOnly(queue), Interlocked.Increment(ref bookNativeSequence), Stopwatch.GetTimestamp(), Convert.ToHexString(packet)));
        }

        internal BookNativeState? CurrentBookNative => Volatile.Read(ref bookNativeState);

        internal CasterNativeState CaptureCasterNative()
        {
            Require(Volatile.Read(ref bookNativeDecodeError) is null, Volatile.Read(ref bookNativeDecodeError) ?? "");
            var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            return new(Stopwatch.GetTimestamp(), now, CurrentBookNative,
                nativeProbeOwnBuffs.OrderBy(pair => pair.Key.Effect).ThenBy(pair => pair.Key.Source)
                    .Select(pair => new CasterNativeBuff(pair.Key.Effect, pair.Key.Source, pair.Value.Stack,
                        pair.Value.ExpiresUtcMs, pair.Value.ExpiresUtcMs <= now)).ToArray());
        }

        internal PlayerSkillDefinition? CurrentBookTail(ClientSkillCatalog skills, ClientSpellVariableCatalog variables,
            out string? reason)
        {
            reason = Volatile.Read(ref bookNativeDecodeError);
            if (reason is not null) return null;
            if (CurrentBookNative is not { Queue.Count: > 0 } state)
            { reason = "actual-S37227-queue-is-empty-or-unobserved"; return null; }
            var raw = state.Queue[^1];
            if (raw is 0 or > ushort.MaxValue || !variables.BookVoid.Definition.GeneratedSkills.Contains((ushort)raw))
            { reason = "actual-S37227-tail-is-not-an-admitted-current-generation"; return null; }
            if (!variables.BookVoid.Definition.ReleaseControls.Any(controller => partyLearned.GetValueOrDefault(controller) > 0))
            { reason = "actual-native-release-controller-registration-unavailable"; return null; }
            var result = skills.GetByClientId((ushort)raw);
            if (result?.Targeting is null) reason = "actual-S37227-tail-has-no-current-definition-or-targeting";
            return reason is null ? result : null;
        }

        internal async Task<BookReleaseEvidence> CastCurrentBookTail(ClientSkillCatalog skills,
            ClientSpellVariableCatalog variables, uint[] targets, string phase, int milliseconds = 4000,
            bool prepareRecoveryRoom = true, bool preparePositivePosition = true)
        {
            var skill = CurrentBookTail(skills, variables, out var reason)
                ?? throw new InvalidDataException("Book release requires the actual online tail: " + reason);
            var recovery = skill.Source!.RawFields[54] == "7" && skill.Targeting!.TargetMode is 3 or 4;
            var actual = recovery ? new[] { checked((uint)Character.Id) } : targets;
            if (recovery && prepareRecoveryRoom)
                await PrepareNativeProbeHealth("gm hp 1", hp => hp == 1, "book-void-recovery-room/" + skill.SkillId);
            BookNativeState? before = null;
            var receipt = await PartyCast(skill, actual, phase, milliseconds,
                preparePositivePosition: !recovery && preparePositivePosition, allowPrimaryMissRetry: false, beforeSend: () =>
                {
                    before = CurrentBookNative;
                    Require(before is { Queue.Count: > 0 } && before.Queue[^1] == skill.SkillId,
                        "The real book tail changed during cooldown/position preparation; no stale hidden input was sent.");
                    return null!;
                });
            var after = CurrentBookNative;
            return new(receipt, before!, after, after is not null && after.Sequence > before!.Sequence
                && after.Queue.SequenceEqual(before.Queue.Take(before.Queue.Count - 1)),
                "S37227 proves actual queue consumption. Accepted/action/damage, exact HP, healing and mastery effects remain separate evidence; no hidden skill was added to persistent registrations.");
        }

        internal async Task<CasterResourceCastEvidence> CastWithCasterResourceEvidence(PlayerSkillDefinition skill,
            ClientSpellVariableCatalog variables, ClientCombatEffectProgramCatalog programs, uint[] targets,
            string phase, int milliseconds = 4000, bool preparePositivePosition = true)
        {
            var data = variables.GetByClientId(skill.SkillId) ?? throw new InvalidDataException("Current caster variable source missing.");
            CasterNativeState? before = null;
            var receipt = await PartyCast(skill, targets, phase, milliseconds, preparePositivePosition: preparePositivePosition,
                allowPrimaryMissRetry: false, beforeSend: () => { before = CaptureCasterNative(); return null!; });
            var after = CaptureCasterNative();
            uint gain = data.DefinitionSelectorRaw == 6 ? checked((uint)data.First(0)!.Value)
                : data.DefinitionSelectorRaw == 4 && data.First(2) is { } producer ? checked((uint)producer) : 0;
            uint removed = data.DefinitionSelectorRaw == 6 && data.First(2) is { } opposite ? checked((uint)opposite) : 0;
            var gainEffects = gain == 0 ? [] : data.DefinitionSelectorRaw == 4
                ? programs.Get(gain).Program!.Once.OfType<CandidateEffectChildCommand>().SelectMany(command => command.ChildIds).Distinct().ToArray()
                : new[] { gain };
            var observations = new List<object>();
            foreach (var effect in gainEffects)
            {
                var cap = programs.GetDefinition(effect).Definition?.MaximumStack;
                var previous = before!.Buffs.Where(buff => buff.Effect == effect && !buff.AdvertisedExpired).ToArray();
                var fresh = receipt.BuffFrames.Where(frame => frame.Opcode == BuffPackets.AddMessage
                    && frame.Actor == Character.Id && frame.Effect == effect && frame.SourceKey != 0).ToArray();
                var expected = cap is { } maximum ? Math.Min(maximum, previous.Sum(buff => buff.Stacks) + 1) : (int?)null;
                observations.Add(new { Effect = effect, Previous = previous, Current = after.Buffs.Where(buff => buff.Effect == effect),
                    FreshFrames = fresh, ExpectedFirstGainStack = expected,
                    ExpectedGainObserved = fresh.Any(frame => frame.Stacks == expected),
                    AdditionalEventGrantsPossible = fresh.Length > 1 });
            }
            if (removed != 0)
            {
                var previous = before!.Buffs.Where(buff => buff.Effect == removed && !buff.AdvertisedExpired).ToArray();
                observations.Add(new { RemovedEffect = removed, Previous = previous,
                    Current = after.Buffs.Where(buff => buff.Effect == removed),
                    FreshFrames = receipt.BuffFrames.Where(frame => frame.Actor == Character.Id && frame.Effect == removed).ToArray(),
                    ExpectedRemainingStack = Math.Max(0, previous.Sum(buff => buff.Stacks) - 1) });
            }
            return new(receipt, before!, after, data.DefinitionSelectorRaw, gainEffects, removed, observations,
                "Exact native self Buff/source/stack/TTL observations. Extra passive events can add layers after the cast-time operation; this window alone does not prove every stat, renewal rule or graphical tactic display.");
        }
    }
}
