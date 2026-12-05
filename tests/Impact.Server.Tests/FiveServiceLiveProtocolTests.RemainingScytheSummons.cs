using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class FiveServiceLiveProtocolTests
{
    private sealed record RemainingScytheSummonOptions(bool Enabled, uint[] Choices, int BirthWaitMilliseconds);
    private sealed record RemainingScytheChoice(uint Effect, uint Source, ushort Stack, long ExpiresUtcMs);
    private sealed record RemainingScytheFrame(long Sequence, long At, DateTimeOffset Utc, ushort Opcode, string Hex);
    private sealed record RemainingScytheBirth(uint Actor, ushort Template, uint Owner, uint Hp, uint MaximumHp,
        long ZoneGeneration, RemainingScytheFrame Frame);

    private static RemainingScytheSummonOptions ReadRemainingScytheSummonOptions()
    {
        var enabled = Environment.GetEnvironmentVariable("HXSY_REMAINING_SCYTHE_SUMMONS") == "1";
        var raw = Environment.GetEnvironmentVariable("HXSY_REMAINING_SCYTHE_CHOICES");
        var waitRaw = Environment.GetEnvironmentVariable("HXSY_REMAINING_SCYTHE_BIRTH_WAIT_MS");
        Require(enabled || raw is null && waitRaw is null, "Scythe choices require the explicit summon opt-in.");
        var choices = (raw ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(value => uint.Parse(value, NumberStyles.None, CultureInfo.InvariantCulture)).ToArray();
        var wait = waitRaw is null ? 15000 : int.Parse(waitRaw, CultureInfo.InvariantCulture);
        Require(wait is >= 1000 and <= 30000 && choices.Distinct().Count() == choices.Length,
            "Scythe birth wait/explicit choices are invalid.");
        return new(enabled, choices, wait);
    }

    private sealed class RemainingScytheSummonProbe(Role role, ClientResourceCatalog resources,
        ClientCombatEffectProgramCatalog programs, uint mask, RemainingScytheSummonOptions options)
    {
        private readonly CandidateSummonSelectionFamily family = new ClientSummonSelectionCatalog(resources).Family(mask)
            ?? throw new InvalidDataException("Current selection family is unavailable.");
        private readonly ConcurrentQueue<RemainingScytheFrame> frames = new();
        private readonly ConcurrentDictionary<uint, RemainingScytheBirth> births = new();
        private readonly ConcurrentQueue<object> selectionRequests = new();
        private long sequence, dropped, generation;
        private PersistentCombatRoster.OwnerObservation? admitted, verifiedOwner;
        private ushort? producer;
        private ushort? controllerType;
        private uint[] beforeActors = [];
        private RemainingScytheChoice[] beforeChoices = [];
        private RemainingNativeInput? actualRequest;
        private RemainingScytheBirth[] liveFence = [];
        private object? birthEvidence;
        internal object? SelectionEvidence { get; set; }
        internal void SelectionAttempt(RemainingNativeInput request, object before, object desired)
            => selectionRequests.Enqueue(new { Kind = "request-attempt", ZoneGeneration = generation, Request = request, Before = before, Desired = desired });
        internal void SelectionSent(RemainingNativeInput request)
            => selectionRequests.Enqueue(new { Kind = "request-send-completed", ZoneGeneration = generation, Request = request,
                At = Stopwatch.GetTimestamp(), Utc = DateTimeOffset.UtcNow });
        internal bool HasCurrentSelectionSource(uint effect, uint source)
        {
            foreach (var frame in frames.Reverse())
            {
                if (frame.Opcode is not (BuffPackets.AddMessage or BuffPackets.RemoveMessage)) continue;
                var raw = Convert.FromHexString(frame.Hex);
                if (BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan(2)) != role.Character.Id
                    || BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan(6)) != effect) continue;
                var offset = frame.Opcode == BuffPackets.AddMessage ? 25 : 15;
                if (BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan(offset)) != source) continue;
                return frame.Opcode == BuffPackets.AddMessage && BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan(17)) == 0;
            }
            return false;
        }

        internal void BeginZone()
        {
            Interlocked.Increment(ref generation);
            births.Clear(); liveFence = []; actualRequest = null;
        }

        internal void Admit(PersistentCombatRoster.OwnerObservation owner)
        {
            Require(owner.OwnerPresent, "Summon observation requires the admitted real owner.");
            admitted = verifiedOwner = owner;
        }

        internal void VerifyOwner(PersistentCombatRoster.OwnerObservation owner)
        {
            Require(admitted is not null && owner.OwnerPresent && owner.OwnerEpoch == admitted.OwnerEpoch,
                "Summon sequence changed its admitted owner epoch.");
            verifiedOwner = owner;
        }

        internal bool IsProducer(PlayerSkillDefinition skill)
        {
            if (skill.Source?.RawFields is not { Count: 87 } fields || skill.ClassMask != mask) return false;
            var roots = fields[62].Split(';', StringSplitOptions.RemoveEmptyEntries)
                .Select(value => programs.Get(uint.Parse(value, CultureInfo.InvariantCulture))).ToArray();
            if (roots.Length == 0 || roots.Any(value => value.Program is null || value.Program.Gaps.Count != 0)) return false;
            var commands = roots.SelectMany(value => value.Program!.Once).OfType<CandidateEffectSummonCommand>().ToArray();
            var matches = commands.Length == family.Capacity && commands.All(command => command.IsOwned && command.Count == 1
                && command.OwnedType == commands[0].OwnedType && command.TemplateGroup == family.TemplateGroup
                && command.RequiredDistinctSelections == family.Capacity);
            if (matches) controllerType = commands[0].OwnedType;
            return matches;
        }

        private bool IsCommand(PlayerSkillDefinition skill)
        {
            if (skill.Source?.RawFields is not { Count: 87 } fields || skill.ClassMask != mask) return false;
            var roots = fields[62].Split(';', StringSplitOptions.RemoveEmptyEntries)
                .Select(value => programs.Get(uint.Parse(value, CultureInfo.InvariantCulture))).ToArray();
            return roots.Length > 0 && roots.All(value => value.Program is { Gaps.Count: 0, Once.Count: > 0 } program
                && program.Once.All(command => command is CandidateEffectPetAttackCommand pet && pet.BirthType == controllerType));
        }

        internal void RequireSequence(RemainingOrderedInputPlan plan, ClientSkillCatalog skills)
        {
            Require(plan.Steps.Count is 1 or 2 && plan.Steps.All(step => step.ControllerStepIndex is null),
                "Summon opt-in requires one producer or one producer then one command; no temporary-grant expansion.");
            var first = skills.GetByClientId(plan.Steps[0].Skill);
            Require(first is not null && IsProducer(first), "First actual ordered source is not the current complete selection summon family.");
            if (plan.Steps.Count == 2)
                Require(skills.GetByClientId(plan.Steps[1].Skill) is { } second && IsCommand(second),
                    "The dependent actual source is not the current owned-pet command family.");
        }

        internal void Observe(byte[] packet)
        {
            var opcode = Id(packet);
            if (opcode is not (SceneEntityPackets.SpawnMessage or SceneEntityPackets.RemoveMessage
                or BuffPackets.AddMessage or BuffPackets.RemoveMessage or ZoneCharacterPackets.StateMessage
                or ActorStatePackets.PropertyDeltaMessage or MeleeAttributeResultPackets.Message
                or SkillCastPackets.StartMessage or RequestFailurePackets.FailureMessage)) return;
            var serial = Interlocked.Increment(ref sequence);
            if (serial > 32768) { Interlocked.Increment(ref dropped); return; }
            var frame = new RemainingScytheFrame(serial, Stopwatch.GetTimestamp(), DateTimeOffset.UtcNow, opcode, Convert.ToHexString(packet));
            frames.Enqueue(frame);
            if (opcode == SceneEntityPackets.RemoveMessage && packet.Length == 6)
                births.TryRemove(BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)), out _);
            if (opcode != SceneEntityPackets.SpawnMessage) return;
            var reader = new PacketReader(packet); reader.U16(); var actor = reader.U32(); var template = reader.U16(); reader.Byte();
            reader.Raw(12); reader.Raw(8); reader.Byte(); reader.U32(); reader.String(); reader.U16(); reader.Raw(12);
            reader.Raw(8); reader.Raw(12); reader.U16(); var optional = reader.Raw(3);
            Require((optional[0] & ~0xB3) == 0 && (optional[1] & ~1) == 0 && optional[2] == 0,
                "Native summon observation has an unsupported current birth mask.");
            var hp = (optional[0] & 1) != 0 ? reader.U32() : 0;
            var maximum = (optional[0] & 2) != 0 ? reader.U32() : 0;
            if ((optional[0] & 0x10) != 0) reader.U32();
            var owner = (optional[0] & 0x20) != 0 ? reader.U32() : 0;
            if ((optional[0] & 0x80) != 0) reader.U32();
            if ((optional[1] & 1) != 0) reader.U32(); // C_Biology template reference.
            births.TryRemove(actor, out _); // any replacement birth invalidates its old observed identity
            if (owner == role.Character.Id) births[actor] = new(actor, template, owner, hp, maximum, generation, frame);
        }

        internal void BeforeInput(PlayerSkillDefinition skill)
        {
            Require(admitted is not null && verifiedOwner is { OwnerPresent: true }
                && admitted.OwnerEpoch == verifiedOwner.OwnerEpoch && role.RemainingScytheOwnerHp > 0 && dropped == 0,
                "Summon input has no live exact owner/complete observer.");
            if (IsProducer(skill))
            {
                producer = skill.SkillId; beforeActors = births.Keys.ToArray();
                beforeChoices = role.CurrentRemainingScytheChoices(family);
                Require(beforeChoices.Length == family.Capacity, "Current selection source set is incomplete before summon input.");
                actualRequest = null; liveFence = [];
            }
            else if (IsCommand(skill))
            {
                Require(actualRequest is not null && LiveFenceCurrent(), "Dependent command has no current new-birth/live-owner fence.");
            }
            else throw new InvalidDataException("Unrelated source is outside the explicit summon sequence.");
        }

        internal void BindRequest(PlayerSkillDefinition skill, RemainingNativeInput request)
        {
            if (producer == skill.SkillId) actualRequest = request;
        }

        private ushort[] ExpectedTemplates()
        {
            var effects = new ClientCombatEffectCatalog(resources);
            return beforeChoices.Select(choice =>
            {
                var definition = effects.Get(choice.Effect).Definition
                    ?? throw new InvalidDataException("Current selected effect definition is unavailable.");
                var replacements = definition.Macros.Where(macro => macro.Kind == 7016 && macro.Command?.Parameters is { Count: 6 } p
                    && p[0] <= family.TemplateGroup && p[1] >= family.TemplateGroup && p[2] is > 0 and <= ushort.MaxValue
                    && p[2] == decimal.Truncate(p[2]) && p.Skip(3).All(value => value == 0))
                    .Select(macro => checked((ushort)macro.Command!.Parameters[2])).Distinct().ToArray();
                Require(replacements.Length == 1, "Current selection has no unique template replacement for this summon group.");
                return replacements[0];
            }).ToArray();
        }

        private bool LiveFenceCurrent()
        {
            var choices = role.CurrentRemainingScytheChoices(family);
            return role.RemainingScytheOwnerHp > 0 && liveFence.Length == family.Capacity && choices.Select(value => (value.Effect, value.Source)).Order()
                .SequenceEqual(beforeChoices.Select(value => (value.Effect, value.Source)).Order())
                && liveFence.All(birth => births.TryGetValue(birth.Actor, out var current) && current == birth
                    && birth.ZoneGeneration == generation && birth.Owner == role.Character.Id
                    && role.partyTargetHp.TryGetValue(birth.Actor, out var hp) && hp > 0
                    && role.partyOwnedSummons.GetValueOrDefault(birth.Actor) == birth.Template);
        }

        internal async Task Complete(PlayerSkillDefinition skill, RemainingProfessionInputEvidence input,
            Func<string, object, Task> write)
        {
            if (!IsProducer(skill))
            {
                await write($"scythe-command-candidate-{role.Character.Id}-{skill.SkillId}.json", new { Character = role.Character.Id,
                    skill.SkillId, Owner = verifiedOwner, ZoneGeneration = generation, BirthFence = birthEvidence,
                    CurrentLiveFence = LiveFenceCurrent(), InputOutcome = input.Outcome,
                    ReleaseObservation = input.ReleaseObservation,
                    Boundary = "Actual command request/admission only; ReleaseUnproven remains unchanged. No fabricated action0, parent damage or new Buff. Exact Map command commit/targets/source and pet lifetime require independent review." });
                return;
            }
            var expected = ExpectedTemplates();
            Require(expected.Distinct().Count() == family.Capacity, "Selected choices do not resolve distinct current templates.");
            string? failure = null;
            if (actualRequest is null || input.Error is not null || input.Receipt is not { Accepted: true, Rejected: false, Failures: 0, Cancellations: 0 })
                failure = "original-producer-request-not-admitted";
            else
            {
                var began = Stopwatch.GetTimestamp();
                do
                {
                    var born = births.Values.Where(birth => birth.ZoneGeneration == generation && birth.Frame.At >= actualRequest.At
                        && !beforeActors.Contains(birth.Actor) && expected.Contains(birth.Template) && birth.Hp > 0 && birth.MaximumHp > 0
                        && birth.Owner == role.Character.Id).OrderBy(birth => birth.Actor).ToArray();
                    if (born.Length == family.Capacity && born.Select(birth => birth.Template).Order().SequenceEqual(expected.Order()))
                    { liveFence = born; if (LiveFenceCurrent()) break; }
                    await Task.Delay(25);
                } while (Stopwatch.GetElapsedTime(began).TotalMilliseconds < options.BirthWaitMilliseconds);
                if (!LiveFenceCurrent()) failure = "new-owned-distinct-positive-hp-birth-fence-not-established";
            }
            birthEvidence = new { Character = role.Character.Id, skill.SkillId, Owner = verifiedOwner, AdmittedOwner = admitted,
                ZoneGeneration = generation, OriginalRequest = actualRequest, PreviousActorIds = beforeActors,
                CurrentSelections = beforeChoices, ExpectedTemplates = expected, Births = liveFence,
                CurrentHp = liveFence.Select(birth => new { birth.Actor, Hp = role.partyTargetHp.GetValueOrDefault(birth.Actor) }).ToArray(),
                Established = failure is null, Reason = failure, DroppedFrames = dropped,
                Boundary = "Real post-request S36124 owner/template/HP plus same-zone live observer and existing admitted owner epoch. No wire incarnation/source GUID is invented; exact Map source/incarnation and full lifetime remain independent." };
            await write($"scythe-summon-birth-{role.Character.Id}-{skill.SkillId}.json", birthEvidence);
            await write($"scythe-summon-observation-{role.Character.Id}.json", Snapshot());
            Require(failure is null, failure ?? "Summon birth fence failed.");
        }

        internal object Snapshot() => new { Character = role.Character.Id, Family = family, Options = options,
            OwnedControllerType = controllerType,
            AdmittedOwner = admitted, LastVerifiedOwner = verifiedOwner, ZoneGeneration = generation,
            Selection = SelectionEvidence, BirthFence = birthEvidence, CurrentBirths = births.Values.OrderBy(value => value.Actor).ToArray(),
            SelectionRequests = selectionRequests.ToArray(),
            Frames = frames.ToArray(), DroppedFrames = dropped,
            Boundary = "Raw native selection/birth/removal/HP source evidence only. Observation and a candidate command are not an independent gameplay acceptance mark." };
    }

    private sealed partial class Role
    {
        internal RemainingScytheSummonProbe? remainingScytheSummons;
        internal long RemainingScytheOwnerHp => Volatile.Read(ref nativeProbeOwnHp);
        internal RemainingScytheChoice[] CurrentRemainingScytheChoices(CandidateSummonSelectionFamily family)
        {
            var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            var values = nativeProbeOwnBuffs.Where(pair => family.Effects.Contains(pair.Key.Effect)
                && pair.Value.Stack > 0 && pair.Value.ExpiresUtcMs > now)
                .Select(pair => new RemainingScytheChoice(pair.Key.Effect, pair.Key.Source, pair.Value.Stack, pair.Value.ExpiresUtcMs)).ToArray();
            Require(values.Length <= family.Capacity && values.All(value => value.Source != 0)
                && values.Select(value => value.Effect).Distinct().Count() == values.Length, "Ambiguous native selected effect/source set.");
            Require(remainingScytheSummons is null || values.All(value => remainingScytheSummons.HasCurrentSelectionSource(value.Effect, value.Source)),
                "Current selection lacks this admission's exact native self/group0 Add source.");
            return values;
        }

        internal async Task<object> SelectScytheSummons(ClientResourceCatalog resources, uint mask, IReadOnlyList<uint>? requested)
        {
            var family = new ClientSummonSelectionCatalog(resources).Family(mask)
                ?? throw new InvalidDataException("Current native selection family is unavailable.");
            var before = CurrentRemainingScytheChoices(family);
            var desired = requested is { Count: > 0 } ? requested.ToArray()
                : before.Select(value => value.Effect).Concat(family.Effects.Order()).Distinct().Take(family.Capacity).ToArray();
            Require(mask <= ushort.MaxValue && desired.Length == family.Capacity && desired.Distinct().Count() == desired.Length
                && desired.All(family.Effects.Contains) && RemainingScytheOwnerHp > 0, "Invalid current native summon selections/owner baseline.");
            var steps = new List<object>();
            using var changed = zone!.Observe(packet => (Id(packet) == BuffPackets.AddMessage && packet.Length >= 34
                || Id(packet) == BuffPackets.RemoveMessage && packet.Length == 23)
                && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)) == Character.Id
                && family.Effects.Contains(BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(6))), 64);
            foreach (var effect in desired)
            {
                var previousChoices = CurrentRemainingScytheChoices(family);
                if (previousChoices.Any(value => value.Effect == effect))
                { steps.Add(new { Effect = effect, Retained = true, Before = previousChoices }); continue; }
                var previous = previousChoices.FirstOrDefault(value => !desired.Contains(value.Effect));
                var packet = new PacketWriter(SummonFormRequests.Message).U16(checked((ushort)mask)).U32(effect).U32(previous?.Effect ?? 0).Build();
                var request = new RemainingNativeInput("scythe-selection/actual-input", Stopwatch.GetTimestamp(), DateTimeOffset.UtcNow, Convert.ToHexString(packet));
                remainingScytheSummons?.SelectionAttempt(request, previousChoices, desired);
                await zone.Send(packet);
                remainingScytheSummons?.SelectionSent(request);
                using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                var replies = new List<RemainingScytheFrame>();
                var added = false; var removed = previous is null;
                while (!added || !removed)
                {
                    var value = await changed.ReadAsync(deadline.Token); var reply = value.Payload;
                    replies.Add(new(replies.Count + 1, value.ReceivedAt, DateTimeOffset.UtcNow, Id(reply), Convert.ToHexString(reply)));
                    if (value.ReceivedAt < request.At) continue;
                    var selected = BinaryPrimitives.ReadUInt32LittleEndian(reply.AsSpan(6));
                    if (Id(reply) == BuffPackets.AddMessage && selected == effect
                        && BinaryPrimitives.ReadUInt16LittleEndian(reply.AsSpan(15)) > 0
                        && BinaryPrimitives.ReadUInt32LittleEndian(reply.AsSpan(25)) != 0) added = true;
                    if (Id(reply) == BuffPackets.RemoveMessage && previous is not null && selected == previous.Effect
                        && BinaryPrimitives.ReadUInt32LittleEndian(reply.AsSpan(15)) == previous.Source) removed = true;
                }
                var after = CurrentRemainingScytheChoices(family);
                Require(after.Any(value => value.Effect == effect) && (previous is null
                    || after.All(value => value.Effect != previous.Effect || value.Source != previous.Source)),
                    "Native selection acknowledgements differ from the current exact source view.");
                steps.Add(new { Effect = effect, Retained = false, Before = previousChoices, Previous = previous, Request = request, Replies = replies, After = after });
            }
            var final = CurrentRemainingScytheChoices(family);
            Require(final.Length == family.Capacity && desired.All(effect => final.Any(value => value.Effect == effect)), "Native selection set is incomplete.");
            return new { Character = Character.Id, Family = family, Before = before, DesiredEffects = desired, Steps = steps, After = final,
                resources.GameSha256, resources.PackageIndexSha256,
                Boundary = "Actual legal native selection requests and exact source Add/Remove; existing selections retained. No summon birth, grant, Road reset or attribute/effect acceptance is inferred." };
        }
    }
}
