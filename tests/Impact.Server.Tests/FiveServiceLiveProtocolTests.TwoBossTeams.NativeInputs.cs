using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics;
using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class FiveServiceLiveProtocolTests
{
    private static bool IsBossRecoveryShape(PlayerSkillDefinition skill) => skill.Source?.RawFields is { Count: 87 } raw
        && raw[54] == "7" && skill.Targeting?.TargetMode is 1 or 3 or 4;

    private static bool IsBossUsableRecovery(Role role, PlayerSkillDefinition skill, BossRecoveryGraphs graphs)
        => (IsBossRecovery(skill) || role.bossSustain is not null && IsBossRecoveryShape(skill)) && graphs.HasPositiveHealth(skill);

    private static BossSkillChoice[] BossRecoveryChoices(Role role, ClientSkillCatalog skills,
        ClientSpellVariableCatalog variables, BossRecoveryGraphs graphs)
    {
        var choices = SelectBossRotation(role, skills, variables).Where(skill => IsBossUsableRecovery(role, skill, graphs))
            .Select(skill => role.DescribeRemainingBossChoice(skill, skills, variables, "actual-native-positive-recovery"))
            .Where(choice => choice.ResourceInput is not { CanSend: false }).ToList();
        if (role.SelectRemainingBossChoice(skills, variables, skill => IsBossUsableRecovery(role, skill, graphs)) is { } derived
            && choices.All(choice => choice.Skill.SkillId != derived.Skill.SkillId)) choices.Add(derived);
        return choices.ToArray();
    }

    private sealed partial class Role
    {
        internal BossSustainContext? bossSustain;
        private readonly ConcurrentDictionary<ushort, (ushort Parent, ushort Rank)> bossDerivedTimingRanks = new();
        private readonly ConcurrentDictionary<ushort, ushort> bossDerivedExecutionSkills = new();
        private readonly ConcurrentQueue<(ushort Requested, ushort Execution, ushort Parent, ushort Rank, long Sent)> bossDerivedTimingAdmissions = new();

        internal ushort BossExpectedExecutionSkill(ushort skill, long? acceptedAt = null)
        {
            if (bossSustain is null) return skill;
            if (acceptedAt is null) return bossDerivedExecutionSkills.GetValueOrDefault(skill, skill);
            var input = bossDerivedTimingAdmissions.Where(value => value.Requested == skill && value.Sent <= acceptedAt.Value)
                .OrderBy(value => value.Sent).LastOrDefault();
            return input.Sent == 0 ? skill : input.Execution;
        }

        internal ushort BossDerivedTimingRank(ushort skill, long? acceptedAt = null)
        {
            if (bossSustain is null) return 0;
            if (acceptedAt is not null)
                return bossDerivedTimingAdmissions.Where(value => (value.Requested == skill || value.Execution == skill) && value.Sent <= acceptedAt.Value)
                    .OrderBy(value => value.Sent).LastOrDefault().Rank;
            return bossDerivedTimingRanks.TryGetValue(skill, out var source)
                && partyLearned.GetValueOrDefault(source.Parent) == source.Rank ? source.Rank : (ushort)0;
        }

        internal bool BossDirectInputSupported(PlayerSkillDefinition skill, ClientSkillCatalog skills,
            ClientSpellVariableCatalog variables)
        {
            if (bossSustain is null) return true;
            var data = variables.GetByClientId(skill.SkillId);
            if (data is null) return true;
            if (data?.WeaponClassMask == ClientResonanceStringCatalog.ClassMask && data.DefinitionSelectorRaw == 28) return false;
            if (HasBossResourceInput(skill.SkillId, variables))
                return bossSustain.Resources is { } probe && PlanRemainingResourceInput(probe, skills, variables,
                    skill.SkillId, bossSustain.Level).CanSend;
            return data?.DefinitionSelectorRaw is not (35 or 36) || data.WeaponClassMask != Character.ClassId
                || skill.ClassMask != bossSustain.StarballMask || StarballDestiny > 0;
        }

        private bool HasBossResourceInput(ushort id, ClientSpellVariableCatalog variables)
        {
            var data = variables.GetByClientId(id);
            if (data is null) return false;
            return data is { WeaponClassMask: 16, DefinitionSelectorRaw: 5 }
                or { WeaponClassMask: ClientResonanceStringCatalog.ClassMask, DefinitionSelectorRaw: 10 or 27 }
                || data?.WeaponClassMask == variables.DragonStaff.ClassMask && data.DefinitionSelectorRaw is 30 or 31 or 32
                || data?.WeaponClassMask == ClientDragonPuppetCatalog.ClassMask && variables.DragonPuppet.Find(id) is not null;
        }

        internal BossSkillChoice DescribeRemainingBossChoice(PlayerSkillDefinition skill, ClientSkillCatalog skills,
            ClientSpellVariableCatalog variables, string label)
        {
            if (bossSustain?.Resources is not { } probe || !HasBossResourceInput(skill.SkillId, variables))
                return new(skill, label);
            var input = PlanRemainingResourceInput(probe, skills, variables, skill.SkillId, bossSustain.Level);
            if (input.ParentRegisteredValue > 0) Remember(input);
            return new(skill, label + "/" + input.Family, input.Parent) { ResourceInput = input };
        }

        private void Remember(RemainingResourceInputPlan input)
        {
            bossDerivedTimingRanks[input.Requested] = (input.Parent, input.ParentRegisteredValue);
            bossDerivedTimingRanks[input.ExpectedExecutionSkill] = (input.Parent, input.ParentRegisteredValue);
            bossDerivedExecutionSkills[input.Requested] = input.ExpectedExecutionSkill;
        }

        internal BossSkillChoice? SelectRemainingBossChoice(ClientSkillCatalog skills, ClientSpellVariableCatalog variables,
            Func<PlayerSkillDefinition, bool> usable)
        {
            if (bossSustain?.Resources is not { } probe) return null;
            var mask = checked((uint)Character.ClassId);
            var ids = new HashSet<ushort>();
            if (mask == ClientResonanceStringCatalog.ClassMask)
                foreach (var controller in partyLearned.Where(pair => pair.Value > 0).Select(pair => pair.Key)
                    .Where(id => variables.GetByClientId(id) is { WeaponClassMask: ClientResonanceStringCatalog.ClassMask, DefinitionSelectorRaw: 28 }))
                    ids.UnionWith(variables.Resonance.ReleaseChoices(controller));
            else if (mask == variables.DragonStaff.ClassMask)
                ids.UnionWith(skills.Definitions.Where(skill => skill.ClassMask == mask
                    && variables.GetByClientId(skill.SkillId)?.DefinitionSelectorRaw == 32).Select(skill => skill.SkillId));
            else if (mask == ClientDragonPuppetCatalog.ClassMask)
                ids.UnionWith(skills.Definitions.Where(skill => skill.ClassMask == mask
                    && variables.DragonPuppet.Find(skill.SkillId) is { IsRelease: true }).Select(skill => skill.SkillId));
            foreach (var id in ids.Order())
            {
                var skill = skills.GetByClientId(id);
                if (skill is null || !usable(skill)) continue;
                var input = PlanRemainingResourceInput(probe, skills, variables, id, bossSustain.Level);
                if (!input.CanSend || !input.ResourcePrerequisiteObserved) continue;
                Remember(input);
                return new(skill, "actual-current-" + input.Family + "-choice", input.Parent) { ResourceInput = input };
            }
            return null;
        }

        internal void RequireRemainingBossChoice(BossSkillChoice choice, ClientSkillCatalog skills, ClientSpellVariableCatalog variables)
        {
            if (choice.ResourceInput is not { } previous) return;
            Require(bossSustain?.Resources is not null, "Original resource observer is unavailable.");
            var current = PlanRemainingResourceInput(bossSustain!.Resources!, skills, variables, choice.Skill.SkillId, bossSustain.Level);
            Require(current.CanSend && current.ResourcePrerequisiteObserved && current.Parent == previous.Parent
                && current.ParentRegisteredValue == previous.ParentRegisteredValue
                && current.ExpectedExecutionSkill == previous.ExpectedExecutionSkill,
                "The current controller/base, actual native resource or exact live marker changed before the Boss input.");
            // This long-running Boss runner retains every original native
            // frame separately. The shared probe's diagnostic tail may roll
            // over; never claim its tail is complete or seed missing state.
            Require(current.ResourceBefore is null || bossSustain.Wire.Any(frame => frame.Observer == Character.Id
                    && frame.Opcode == current.ResourceBefore.Opcode && frame.Hex == current.ResourceBefore.Hex),
                "Current resource state has no exact original-owner raw witness in the complete Boss capture.");
            Require(current.ObservedEffectSources.All(source => bossSustain.Wire.Any(frame => frame.Observer == Character.Id
                    && frame.Opcode == BuffPackets.AddMessage && frame.Hex == source.Hex)),
                "A required live marker has no exact original-owner Buff source in the complete Boss capture.");
            Remember(current);
        }

        internal async Task<PartyCastReceipt> CastBossNativeChoice(BossSkillChoice choice, uint[] targets, string phase,
            int milliseconds, ClientSkillCatalog skills, ClientSpellVariableCatalog variables, Action beforeSend,
            CancellationToken cancellation, bool preparePositivePosition = false)
        {
            if (bossSustain is null) return await PartyCast(choice.Skill, targets, phase, milliseconds,
                allowPrimaryMissRetry: false, preparePositivePosition: preparePositivePosition, prepareHealingRoom: false,
                cancellationToken: cancellation, beforeSend: () => { beforeSend(); return null!; });
            var shape = PlanRemainingProfessionInputs(bossSustain.Catalog, skills, variables, checked((uint)Character.ClassId),
                partyLearned, new HashSet<ushort> { choice.Skill.SkillId }, [choice.Skill]).Single(plan => plan.Skill == choice.Skill.SkillId);
            Require(shape.InputSupported, "Boss native input shape is unavailable: " + shape.Reason);
            if (choice.ResourceInput is null && shape.InputKind is "ordinary" or "ordinary-preparation")
            {
                await WaitNativeProbeCooldown(choice.Skill).WaitAsync(cancellation);
                var ordinary = await PartyCast(choice.Skill, targets, phase, milliseconds, allowPrimaryMissRetry: false,
                    preparePositivePosition: preparePositivePosition, prepareHealingRoom: false, cancellationToken: cancellation,
                    beforeSend: () => { beforeSend(); BeginBossRecoveryInput(choice.Skill.SkillId); return null!; });
                return (await CompleteBossRecoveryWindow(ordinary, targets, skills, bossSustain.Wire, cancellation)).Receipt;
            }
            var captures = new ConcurrentQueue<ShieldProbeFrame>();
            var inputs = new List<RemainingNativeInput>();
            using var observation = PartyWire.Observe(packet =>
            {
                if (IsWhipFrame(Id(packet)) || Id(packet) is RequestFailurePackets.FailureMessage or 8034 or 49261 or 51698 or 39648)
                    captures.Enqueue(new(Stopwatch.GetTimestamp(), Id(packet), Convert.ToHexString(packet)));
                if (Id(packet) == RequestFailurePackets.FailureMessage) PartyWire.AcknowledgeExpectedFailure(packet);
                return false;
            }, 1);
            var cooldown = skills.GetByClientId(choice.ResourceInput?.Parent ?? choice.Skill.SkillId) ?? choice.Skill;
            await WaitNativeProbeCooldown(cooldown).WaitAsync(cancellation);
            PartyPositionPreparation? position = preparePositivePosition
                ? await PreparePartyPosition(choice.Skill, targets[0], phase, cancellation) : null;
            cancellation.ThrowIfCancellationRequested();
            RequireRemainingBossChoice(choice, skills, variables);
            await SelectPartyTarget(targets[0]);
            beforeSend();
            var opcode = shape.TargetMode <= 3 ? CombatRequests.CenteredSkillMessage : CombatRequests.TargetedSkillMessage;
            var request = new PacketWriter(opcode).U16(choice.Skill.SkillId).U32(shape.TargetMode <= 3 ? 0 : targets[0]).U16(0).Build();
            var main = await Send(request, phase + "/native-current-input");
            Volatile.Write(ref partyLastCastAt, main.At);
            string? interruption = null;
            var heldPending = shape.InputKind is "held-full-key-up" or "starball-selection-key-up";
            var keepingPending = shape.InputKind == "keeping-and-native-stop";
            try
            {
                if (shape.InputKind is "held-full-key-up" or "starball-selection-key-up")
                {
                    byte[]? start = null;
                    var limit = Stopwatch.GetTimestamp();
                    while (start is null && Stopwatch.GetElapsedTime(limit).TotalMilliseconds < 5000)
                    {
                        cancellation.ThrowIfCancellationRequested();
                        start = captures.Where(frame => frame.At >= main.At && frame.Opcode == SkillCastPackets.StartMessage)
                            .Select(frame => Convert.FromHexString(frame.Hex)).FirstOrDefault(packet => packet.Length == 14
                                && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(2)) == choice.Skill.SkillId);
                        if (start is null) await Task.Delay(15, cancellation);
                    }
                    Require(start is { Length: 14 }, "Actual held preparation did not publish its original native admission.");
                    if (start![12] != 0)
                    {
                        var tenths = BinaryPrimitives.ReadUInt32LittleEndian(start.AsSpan(4));
                        Require(tenths is > 0 and <= 300, "Actual held preparation is outside the current bounded shape.");
                        var hold = shape.Selector == 34 ? Math.Min(500d, tenths * 100d - 25) : tenths * 100d + 250;
                        var remaining = hold - Stopwatch.GetElapsedTime(main.At).TotalMilliseconds;
                        if (remaining > 0) await Task.Delay(TimeSpan.FromMilliseconds(remaining), cancellation);
                        await Send(new PacketWriter(CombatRequests.ReleasePreparationMessage).Build(), phase + "/actual-key-up");
                        heldPending = false;
                    }
                    else heldPending = false;
                }
                if (shape.InputKind == "keeping-and-native-stop")
                {
                    await Task.Delay(shape.KeepingMaximumTenths > 0 ? Math.Min(2000, shape.KeepingMaximumTenths * 100) : 2000, cancellation);
                    await Send(new PacketWriter(CombatRequests.StopKeepingMessage).Build(), phase + "/actual-keeping-stop");
                    keepingPending = false;
                }
                var remainingWindow = milliseconds - Stopwatch.GetElapsedTime(main.At).TotalMilliseconds;
                if (remainingWindow > 0) await Task.Delay(TimeSpan.FromMilliseconds(remainingWindow), cancellation);
            }
            catch (Exception error) when (error is OperationCanceledException or InvalidOperationException or TimeoutException)
            { interruption = error.ToString(); }
            finally
            {
                // These close the one original owner's already-sent input,
                // including cancellation after natural Boss death/budget end.
                // They never start another skill or fabricate its completion.
                try
                {
                    if (heldPending) await Send(new PacketWriter(CombatRequests.ReleasePreparationMessage).Build(), phase + "/original-input-key-up-on-interruption");
                    if (keepingPending) await Send(new PacketWriter(CombatRequests.StopKeepingMessage).Build(), phase + "/original-keeping-stop-on-interruption");
                }
                catch (Exception error) when (error is IOException or ObjectDisposedException or InvalidOperationException)
                { interruption = (interruption ?? "") + "/original-input-close-failed: " + error; }
                bossSustain.NativeInputs.Enqueue(new { choice.Input, choice.Controller, choice.ResourceInput, Shape = shape,
                    Inputs = inputs.ToArray(), Interruption = interruption,
                    ResourceProbeTailDroppedFrames = bossSustain.Resources?.DroppedFrames,
                    Boundary = "Only actual owner packets/current Catalog controller and native state. No resource generation, GM, movement preparation, fabricated learned key or extra encounter deadline." });
            }
            var actual = skills.GetByClientId(choice.ResourceInput?.ExpectedExecutionSkill ?? choice.Skill.SkillId) ?? choice.Skill;
            var receipt = CaptureNativeSkillInput(actual, targets[0], phase, main.At, main.Utc, main.Hex, captures.ToArray(), Stopwatch.GetTimestamp())
                with { PositionPreparation = position };
            return (await CompleteBossRecoveryWindow(receipt, targets, skills, bossSustain.Wire, cancellation)).Receipt;

            async Task<RemainingNativeInput> Send(byte[] packet, string label)
            {
                var input = new RemainingNativeInput(label, Stopwatch.GetTimestamp(), DateTimeOffset.UtcNow, Convert.ToHexString(packet));
                if (Id(packet) is CombatRequests.CenteredSkillMessage or CombatRequests.TargetedSkillMessage
                    && choice.ResourceInput is { } source)
                    bossDerivedTimingAdmissions.Enqueue((source.Requested, source.ExpectedExecutionSkill,
                        source.Parent, source.ParentRegisteredValue, input.At));
                if (Id(packet) is CombatRequests.CenteredSkillMessage or CombatRequests.TargetedSkillMessage)
                    BeginBossRecoveryInput(choice.Skill.SkillId);
                inputs.Add(input); await PartyWire.Send(packet); return input;
            }
        }
    }
}
