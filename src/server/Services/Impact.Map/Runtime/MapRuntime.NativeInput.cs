using System.Buffers.Binary;
using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;
using Impact.Service.Contracts;

namespace Impact.Map.Runtime;

public sealed partial class MapRuntime
{
    public async Task<bool> HandleNativeInputAsync(SceneActorIdentity identity, byte[] plaintext,
        IGameConnection output, CancellationToken cancellationToken)
    {
        if (plaintext.Length < 2) throw new InvalidDataException("Map native frame has no message identity.");
        var actor = RequireActive(identity);
        var message = BinaryPrimitives.ReadUInt16LittleEndian(plaintext);
        var reader = new PacketReader(plaintext.AsSpan(2).ToArray());
        var activateReadySources = false;
        await actor.Commands.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (actor.Transfer is not null) return true;
            actor.Output = output;
            if (message == 43672)
            {
                reader.End();
                if (!actor.PreparationSent)
                {
                    var preparation = ZoneInitializationPackets.ScenePreparation(actor.Seed.MapClientId,
                        field40: BitConverter.SingleToUInt32Bits(actor.Seed.Position.X),
                        field44: BitConverter.SingleToUInt32Bits(actor.Seed.Position.Y));
                    TraceNativeInitialization(actor, message, [preparation]);
                    await output.SendAsync(preparation, cancellationToken);
                    actor.PreparationSent = true;
                }
                return true;
            }
            var initialization = ZoneInitializationPackets.RequestSequence;
            if (initialization.Contains(message))
            {
                reader.End();
                if (!actor.PreparationSent || actor.NextInitialization >= initialization.Count
                    || initialization[actor.NextInitialization] != message)
                    throw new InvalidDataException("Map received an out-of-order current-client scene initialization request.");
                if (!actor.Seed.InitializationFrames.TryGetValue(message, out var frames) || frames.Length == 0)
                    throw new InvalidDataException($"Game did not supply qualified native initialization values for request={message}.");
                TraceNativeInitialization(actor, message, frames);
                await output.SendBatchAsync(frames, cancellationToken);
                actor.NextInitialization++;
                await output.FlushAsync(cancellationToken);
                return true;
            }
            if (message == 15433)
            {
                reader.End();
                if (actor.NextInitialization != initialization.Count)
                    throw new InvalidDataException("Map scene-ready arrived before player initialization completed.");
                if (!actor.Ready)
                {
                    if (actor.Seed.ReadyFrames.Length == 0) throw new InvalidDataException("Game ready values are unavailable.");
                    TraceNativeInitialization(actor, message, actor.Seed.ReadyFrames);
                    await output.SendBatchAsync(actor.Seed.ReadyFrames, cancellationToken);
                    await output.FlushAsync(cancellationToken);
                    actor.Ready = true;
                    actor.Scene.Definition.World.MarkMapPlayerReady(actor.Lease);
                    activateReadySources = true;
                    await actor.View!.StartAsync(output, cancellationToken);
                    await SynchronizeGroundAsync(actor, output, cancellationToken);
                }
                return true;
            }
            // .63 registrations14116152B/141161562. The first card release
            // owns collection/decks only; refuse battle inputs without ending
            // the native session or inventing a match/result.
            if (message is 52674 or 56584)
            {
                await output.SendBatchAsync([RequestFailurePackets.Failure(message),
                    ChannelTextPackets.Literal("卡牌对战将在后续批次开放，当前可学习卡片和编辑牌组。")], cancellationToken);
                return true;
            }
            if (message == PlayerActionRequests.ActionMessage)
            {
                var action = PlayerActionRequests.Parse(reader);
                if (actor.NextInitialization != initialization.Count)
                    throw new InvalidDataException("Map player action arrived before player construction completed.");
                // The current client automatically emits this preference after
                // construction and before 15433. Reuse the native classification.
                if (action.Kind == 7) return true;
                if (!actor.Ready) throw new InvalidDataException("Map player action arrived before native scene-ready.");
                if (action.Kind is 4 or 5)
                {
                    if (actor.Scene.Definition.World.TrySetPlayerSitting(actor.Lease, action.Kind == 4, out var sitReason))
                    {
                        await output.SendAsync(ActorStatePackets.ActionAck(actor.Lease.ActorId, action.Kind), cancellationToken);
                        await actor.View!.RefreshAsync(output, cancellationToken);
                        return true;
                    }
                    log($"Map sit/stand rejected: actor={actor.Lease.ActorId}/{actor.Lease.Token},kind={action.Kind},reason={sitReason}");
                    await output.SendBatchAsync([
                        ActorStatePackets.ActionAck(actor.Lease.ActorId, action.Kind),
                        RequestFailurePackets.Failure(PlayerActionRequests.ActionMessage)
                    ], cancellationToken);
                    return true;
                }
                if (action.Kind == 17)
                {
                    if (gameplay?.Transport is { } transport
                        && actor.Scene.Definition.World.TryReadPlayerState(actor.Lease, out var playerState, out _)
                        && playerState.IsAlive)
                    {
                        await output.SendAsync(TransportPackets.Open(transport.UnlockedMapIds, 0), cancellationToken);
                        return true;
                    }
                    await output.SendAsync(RequestFailurePackets.Failure(PlayerActionRequests.ActionMessage), cancellationToken);
                    return true;
                }
                await output.SendAsync(RequestFailurePackets.Failure(PlayerActionRequests.ActionMessage), cancellationToken);
                return true;
            }
            // Construction can be interleaved with client messages owned by
            // another dispatcher or not yet migrated. Only Map's actual
            // gameplay capabilities require scene-ready here; do not turn an
            // unsupported startup message into a fatal scene input failure.
            if (!IsMapGameplayMessage(message)) return false;
            if (!actor.Ready) throw new InvalidDataException("Map gameplay arrived before native scene-ready.");
            if (message == MountPackets.CancelBuffMessage)
            {
                var effect = reader.U32(); reader.End();
                if (actor.Scene.Definition.World.TryReadPlayerState(actor.Lease, out var state, out _)
                    && state.Mount?.Source.Definition.EffectId == effect)
                    await HandleMountAsync(actor, false, output, cancellationToken);
                else
                    await output.SendAsync(RequestFailurePackets.Failure(message), cancellationToken);
                return true;
            }
            if (message == MountPackets.RequestMessage)
            {
                await HandleMountAsync(actor, MountPackets.Read(reader), output, cancellationToken);
                return true;
            }
            if (message is CombatRequests.OrdinaryAttackMessage or CombatRequests.TargetedSkillMessage
                or CombatRequests.CenteredSkillMessage)
                actor.Scene.Definition.World.DismountForCombat(actor.Lease);
            if (actor.ItemCast is { } pendingItem && message is JumpRequests.ActionMessage
                or CombatRequests.OrdinaryAttackMessage or CombatRequests.TargetedSkillMessage
                or CombatRequests.CenteredSkillMessage or CombatRequests.ReleasePreparationMessage)
            {
                // Commands owns this transient cast. Clear it before starting
                // the new action so a later cancellation cannot clear that skill.
                actor.ItemCast = null;
                await output.SendBatchAsync(ItemCastCancellationFrames(actor, pendingItem), cancellationToken);
            }
            if (actor.RecallCast is { } pendingRecall && message is MountPackets.RequestMessage
                or JumpRequests.ActionMessage or CombatRequests.OrdinaryAttackMessage
                or CombatRequests.TargetedSkillMessage or CombatRequests.CenteredSkillMessage
                or CombatRequests.ReleasePreparationMessage)
            {
                actor.RecallCast = null;
                await output.SendAsync(SkillCastPackets.ClearPreparation(actor.Lease.ActorId, pendingRecall.SkillId), cancellationToken);
                if (message == CombatRequests.ReleasePreparationMessage)
                {
                    reader.End();
                    return true;
                }
            }
            if (message == PlayerRevivePackets.RequestMessage)
            { var mode = reader.U32(); reader.End(); await ReviveAsync(actor, mode, output, cancellationToken); return true; }
            if (message == JumpRequests.RelativeHeightMessage)
            {
                var height = JumpRequests.ParseRelativeHeight(reader);
                var world = actor.Scene.Definition.World;
                if (world.TryReadPlayerState(actor.Lease, out var source, out var sceneElapsed) && source.IsAlive
                    && actor.Jumps.ReportRelativeHeight(height.RelativeHeight, sceneElapsed))
                    world.ReportPlayerAirHeight(actor.Lease, height.RelativeHeight);
                return true;
            }
            if (message == JumpRequests.ActionMessage)
            {
                var request = JumpRequests.ParseAction(reader);
                if (!JumpRequests.IsBuiltInMovement(request.SkillId))
                { actor.Scene.Definition.World.DismountForCombat(actor.Lease);
                  actor.Jumps.DiscardRelativeHeightReport();
                  await new ActorCombatContext(this, actor).HandleTargetedSkillAsync(new(request.SkillId,
                    actor.Lease.ActorId, request.Field16), output, cancellationToken, centered: true); return true; }
                var world = actor.Scene.Definition.World;
                if (!world.TryReadPlayerState(actor.Lease, out var source, out var sceneElapsed) || !source.IsAlive
                    || world.IsPlayerSkillBlocked(actor.Lease, request.SkillId)
                    || !world.CanBeginPlayerJump(actor.Lease)
                    || !actor.Jumps.TryJump(request.SkillId, request.Field16, sceneElapsed, out var motion)
                    || !world.RecordPlayerJumpMotion(actor.Lease, motion, request.SkillId == JumpRequests.GroundJumpSkill))
                { await output.SendAsync(RequestFailurePackets.Failure(JumpRequests.ActionMessage), cancellationToken); return true; }
                await output.SendBatchAsync([JumpPackets.SkillStart(request.SkillId),
                    JumpPackets.SkillAction(checked(++actor.JumpCastId), request.SkillId, source.Position.X, source.Position.Y, motion.RelativeHeight),
                    JumpPackets.SkillResult(actor.Lease.ActorId, request.SkillId), JumpPackets.Jump(actor.Lease.ActorId, motion)], cancellationToken);
                if (source.IsSitting) await actor.View!.RefreshAsync(output, cancellationToken);
                return true;
            }
            if (message == MovementRequests.MoveMessage)
            {
                var movement = MovementRequests.ParseMove(reader);
                await ObserveNativeMovementAsync(actor, movement, output, cancellationToken);
                return true;
            }
            if (message == CombatRequests.OrdinaryAttackMessage)
            { await HandleOrdinaryAsync(actor, CombatRequests.ParseOrdinary(reader), output, cancellationToken); return true; }
            if (message == EidolonRequests.StanceMessage)
            {
                var request = EidolonRequests.ParseStance(reader);
                var accepted = actor.Scene.Definition.World.TrySetEidolonStance(actor.Lease, request, out var reason);
                log($"eidolon stance {(accepted ? "accepted" : "refused")}: owner={actor.Lease.ActorId}, slot={request.TeamSlot}, "
                    + $"operation={request.Operation}, reason={reason}");
                if (!accepted) await output.SendAsync(RequestFailurePackets.Failure(message), cancellationToken);
                return true;
            }
            if (message == EidolonRequests.CommandMessage)
            {
                var request = EidolonRequests.ParseCommand(reader);
                ushort skill = 0;
                var reason = "eidolon-command-target-not-visible";
                var visible = request.Mode != 2 || request.TargetActorId == 0 || request.TargetActorId == actor.Lease.ActorId
                    || await actor.View!.IsVisibleAsync(request.TargetActorId, cancellationToken);
                var accepted = visible && actor.Scene.Definition.World.TryCommandEidolonSkill(actor.Lease, request, out skill, out reason);
                log($"eidolon command {(accepted ? "accepted" : "refused")}: owner={actor.Lease.ActorId}, slot={request.TeamSlot}, "
                    + $"operation={request.Operation}, mode={request.Mode}, target={request.TargetActorId}, claimedStatus={request.ClaimedStatus}, skill={skill}, reason={reason}");
                if (!accepted) await output.SendAsync(RequestFailurePackets.Failure(message), cancellationToken);
                return true;
            }
            if (message == CombatRequests.TargetedSkillMessage)
            { await new ActorCombatContext(this, actor).HandleTargetedSkillAsync(CombatRequests.ParseTargeted(reader), output, cancellationToken); return true; }
            if (message == CombatRequests.CenteredSkillMessage)
            {
                var request = CombatRequests.ParseCentered(reader);
                await new ActorCombatContext(this, actor).HandleTargetedSkillAsync(new(request.SkillId,
                    actor.Lease.ActorId, request.ControlFlags), output, cancellationToken, centered: true);
                return true;
            }
            if (message == CombatRequests.StopKeepingMessage)
            { reader.End(); actor.Scene.Definition.World.StopPlayerSkillKeeping(actor.Lease); return true; }
            if (message == CombatRequests.ReleasePreparationMessage)
            {
                reader.End();
                var world = actor.Scene.Definition.World;
                if (world.TryReleaseStarballSelection(actor.Lease, out var selected))
                    await output.SendAsync(SkillCastPackets.ClearPreparation(actor.Lease.ActorId, selected), cancellationToken);
                else if (!world.TryReleasePlayerSkillCharge(actor.Lease) && world.TryReleaseHolySwordPreparation(actor.Lease, out var charging))
                    await new ActorCombatContext(this, actor).HandleTargetedSkillAsync(new(charging!.Profile.Preparation!.SkillId,
                        charging.TargetActorId, CombatRequests.DirectReleaseFlag), output, cancellationToken,
                        centered: charging.TargetActorId == actor.Lease.ActorId);
                await actor.View!.RefreshAsync(output, cancellationToken); return true;
            }
            if (message == TargetSelectionRequests.SelectionMessage)
            {
                var selected = TargetSelectionRequests.Parse(reader);
                var publishedInterest = await actor.View!.CapturePublishedActorInterestAsync(cancellationToken)
                    .ConfigureAwait(false);
                actor.Scene.Definition.World.SetPlayerSummonTarget(actor.Lease, selected.ClearsSelection ? 0 : selected.TargetActorId,
                    publishedInterest);
                return true;
            }
            if (message == SummonFormRequests.Message)
            {
                var request = SummonFormRequests.Parse(reader);
                var skills = gameplay!.TargetSkills;
                var profile = actor.AssetView.Profile;
                var family = skills.SummonSelections.Family(request.ClassMask);
                if (family is null) return false;
                var reason = "summon-selection-current-family-unqualified";
                var accepted = family is not null && ((profile.ClassMask | profile.SecondaryClassMask) & request.ClassMask) != 0
                    && PlayerSkillExecutionAdapter.TryPrepareRuntime(actor.Scene.Definition.World, actor.Lease, skills, out var runtime, out _)
                    && actor.Scene.Definition.World.RegisterPlayerProfession(actor.Lease, runtime!, profile.ClassMask | profile.SecondaryClassMask)
                    && actor.Scene.Definition.World.TrySelectPlayerSummon(actor.Lease, runtime!, family, request.EffectId, request.Extra, out reason);
                if (!accepted) log($"summon selection refused: class={request.ClassMask}, selected={request.EffectId}, previous={request.Extra}, reason={reason}");
                else await actor.View!.RefreshAsync(output, cancellationToken);
                return true;
            }
            if (message == GroundTreasurePackets.PickUpMessage)
            {
                var treasure = reader.U32(); reader.End();
                await PickUpAsync(actor, treasure, output, cancellationToken); return true;
            }
            return false;
        }
        finally
        {
            if (actor.ItemCast is not null && actor.Scene.Definition.World.TryReadGmPlayer(actor.Lease, out var current) && current is not null)
                ObserveItemCastState(actor, current);
            actor.Commands.Release();
            if (activateReadySources)
            {
                // Loading input must not wait for Ready on the receiver. Once
                // the real Ready transition completes, finish its retained
                // native FIFO before background business can submit new roots.
                await DrainDeferredNativeBusinessAsync(actor).ConfigureAwait(false);
                await actor.Commands.WaitAsync(cancellationToken).ConfigureAwait(false);
                try
                {
                    if (actor.Active && !actor.Retiring && actor.Transfer is null && actor.Output is { IsClosed: false })
                    {
                        StartBusinessRecovery(actor);
                        RegisterAdmissionSceneEvents(actor);
                        StartBusinessSceneEvents(actor);
                        StartActorMaintenance(actor);
                    }
                }
                finally { actor.Commands.Release(); }
            }
        }
    }

    private void TraceNativeInitialization(ActorEntry actor, ushort request, IReadOnlyList<byte[]> frames)
    {
        var output = string.Join(',', frames.Select(frame => $"{BinaryPrimitives.ReadUInt16LittleEndian(frame)}/{frame.Length}"));
        log($"Map entry frames: actor={actor.Admission.Actor.ActorId}; map={actor.Seed.MapClientId}; request={request}; output={output}");
        if (request is 49132 or 15433 && actor.Scene.Definition.World.TryReadPlayerState(actor.Lease, out var player, out _))
            log($"Map entry health: actor={actor.Lease.ActorId}; request={request}; seed={actor.Seed.CurrentHp}/{actor.Seed.Profile.MaxHp}; "
                + $"live={player.CurrentHp}/{player.MaxHp}");
    }

    private async Task ObserveNativeMovementAsync(ActorEntry actor, MovementRequest movement,
        IGameConnection output, CancellationToken cancellationToken)
    {
        await actor.View!.ObserveMovementAsync(output, movement, cancellationToken);
        await AdvanceGatherAsync(actor, output, cancellationToken);
        await AdvanceRecallAsync(actor, output, cancellationToken);
        await SynchronizeGroundAsync(actor, output, cancellationToken);
    }

    private static bool IsMapGameplayMessage(ushort message) => message is
        PlayerRevivePackets.RequestMessage or JumpRequests.RelativeHeightMessage or JumpRequests.ActionMessage
        or MovementRequests.MoveMessage or CombatRequests.OrdinaryAttackMessage or CombatRequests.TargetedSkillMessage
        or CombatRequests.CenteredSkillMessage or CombatRequests.StopKeepingMessage or CombatRequests.ReleasePreparationMessage
        or TargetSelectionRequests.SelectionMessage or SummonFormRequests.Message or GroundTreasurePackets.PickUpMessage
        or MountPackets.RequestMessage or MountPackets.CancelBuffMessage or EidolonRequests.CommandMessage or EidolonRequests.StanceMessage;

    public async Task StopObserverAsync(SceneActorIdentity identity, CancellationToken cancellationToken)
    {
        var actor = RequireActor(identity);
        await CancelUnstartedNativeBusinessAsync(actor, cancellationToken).ConfigureAwait(false);
        if (actor.MaintenanceStop is { } stop) await stop.CancelAsync();
        if (actor.Maintenance is { } maintenance) await maintenance.WaitAsync(cancellationToken);
        // Retained recovery/event results may still need to publish through
        // this view while BeginActorRetirement waits for their actual proofs.
        // RetireActor owns final view disposal after those sources settle.
        if (actor.View is not null)
        {
            await actor.View.StopObservingAsync().AsTask().WaitAsync(cancellationToken);
            if (actor.Output is { IsClosed: false } output)
                await actor.View.ClearMapMarkersAsync(output, cancellationToken).ConfigureAwait(false);
        }
    }

    private sealed record PendingRecallCast(ushort SkillId, uint CooldownTenths, long CompletesAtUtcMs,
        ScenePoint StartPosition, ScenePoint Destination);

    private async Task HandleRecallSkillAsync(ActorEntry actor, RecallSkillDefinition recall,
        IGameConnection output, CancellationToken cancellationToken)
    {
        var world = actor.Scene.Definition.World;
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        if (gameplay is not { } catalogs || !world.TryReadPlayerState(actor.Lease, out var source, out _) || !source.IsAlive
            || !world.TryGetPlayerMenuExitState(actor.Lease, out var menu) || menu.InCombat
            || actor.ItemCast is not null || actor.RecallCast is not null)
        {
            await output.SendAsync(TargetedSkillFailurePackets.Refused(recall.SkillId), cancellationToken);
            return;
        }
        var learning = catalogs.Skills.AssessLearning(recall.SkillId,
            new(actor.AssetView.Profile.Level, actor.AssetView.Profile.ClassMask,
                actor.AssetView.Profile.SecondaryClassMask,
                actor.AssetView.RegisteredSkills ?? new Dictionary<ushort, ushort>()));
        if (!learning.MeetsKnownConditions
            || actor.RecallCooldowns.TryGetValue(recall.SkillId, out var readyAt) && now < readyAt)
        {
            await output.SendAsync(TargetedSkillFailurePackets.Refused(recall.SkillId), cancellationToken);
            return;
        }
        PlayerRevivePoint revivePoint;
        try { revivePoint = catalogs.Revive.ResolveNearest(actor.Seed.MapClientId, world.Key, source.Position); }
        catch (InvalidDataException error)
        {
            log($"recall skill refused: actor={actor.Lease.ActorId}, skill={recall.SkillId}, reason={error.Message}");
            await output.SendAsync(TargetedSkillFailurePackets.Refused(recall.SkillId), cancellationToken);
            return;
        }
        if (recall.PreparationTenths == 0)
        {
            await CompleteRecallAsync(actor, new(recall.SkillId, recall.CooldownTenths, now, source.Position, revivePoint.Position),
                output, cancellationToken);
            return;
        }
        actor.RecallCast = new(recall.SkillId, recall.CooldownTenths, now + recall.PreparationTenths * 100L,
            source.Position, revivePoint.Position);
        await output.SendAsync(SkillCastPackets.Preparation(recall.SkillId, recall.PreparationTenths,
            actor.Lease.ActorId, playPreparationAction: true), cancellationToken);
    }

    private async Task AdvanceRecallAsync(ActorEntry actor, IGameConnection output, CancellationToken cancellationToken)
    {
        if (actor.RecallCast is not { } pending) return;
        var world = actor.Scene.Definition.World;
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        if (!world.TryReadPlayerState(actor.Lease, out var source, out _) || !source.IsAlive
            || !world.TryGetPlayerMenuExitState(actor.Lease, out var menu) || menu.InCombat
            || source.Position != pending.StartPosition)
        {
            actor.RecallCast = null;
            await output.SendAsync(SkillCastPackets.ClearPreparation(actor.Lease.ActorId, pending.SkillId), cancellationToken);
            return;
        }
        if (now < pending.CompletesAtUtcMs) return;
        actor.RecallCast = null;
        await CompleteRecallAsync(actor, pending, output, cancellationToken);
    }

    private async Task CompleteRecallAsync(ActorEntry actor, PendingRecallCast pending,
        IGameConnection output, CancellationToken cancellationToken)
    {
        var world = actor.Scene.Definition.World;
        if (!world.TryRelocatePlayer(actor.Lease, pending.Destination, out var nextEpoch))
        {
            await output.SendAsync(SkillCastPackets.ClearPreparation(actor.Lease.ActorId, pending.SkillId), cancellationToken);
            return;
        }
        if (pending.CooldownTenths > 0)
            actor.RecallCooldowns[pending.SkillId] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + pending.CooldownTenths * 100L;
        await output.SendBatchAsync([
            SkillCastPackets.BuiltInActionEndWithCooldown(checked(++actor.GatherActionId), actor.Lease.ActorId,
                pending.SkillId, pending.CooldownTenths, pending.StartPosition),
            MovementPackets.PositionReset(pending.Destination.X, pending.Destination.Y, nextEpoch),
            SceneEntityPackets.GroundedRelocation(actor.Lease.ActorId, pending.Destination.X, pending.Destination.Y, nextEpoch)
        ], cancellationToken);
        await actor.View!.RefreshAsync(output, cancellationToken);
    }

    private async Task HandleGatherAsync(ActorEntry actor, TargetedSkillRequest request, SceneGatherSkill skill,
        IGameConnection output, CancellationToken cancellationToken)
    {
        var world = actor.Scene.Definition.World;
        if (request.Field24 == 0 && world.IsSameGather(actor.Lease, request.TargetActorId, request.SkillId)) return;
        if (request.Field24 == 0 && await actor.View!.IsVisibleAsync(request.TargetActorId, cancellationToken)
            && world.TryBeginGather(actor.Lease, request.TargetActorId, skill, actor.Scene.Definition.Policy.PlayerAiRadius, out _, out _))
            await output.SendAsync(SkillCastPackets.Preparation(skill.SkillId, skill.PreparationTenths,
                request.TargetActorId, playPreparationAction: true), cancellationToken);
        else await output.SendAsync(TargetedSkillFailurePackets.Refused(request.SkillId), cancellationToken);
    }
    private async Task AdvanceGatherAsync(ActorEntry actor, IGameConnection output, CancellationToken cancellationToken)
    {
        var world = actor.Scene.Definition.World;
        var accepted = world.AdvanceGather(actor.Lease, out var plan, out var reason);
        if (accepted is null || plan is null) return;
        Console.WriteLine($"Gather terminal: character={actor.Seed.Owner.Key.CharacterId}; target={plan.TargetId}; skill={plan.Skill.SkillId}; accepted={accepted.Value}; reason={reason ?? "complete"}");
        // Reason zero displays native "skill cancelled" text. Successful
        // gathering releases preparation through the terminal action alone.
        if (!accepted.Value)
            await output.SendAsync(SkillCastPackets.ClearPreparation(actor.Lease.ActorId, plan.Skill.SkillId), cancellationToken);
        await output.SendAsync(SkillCastPackets.BuiltInActionEnd(checked(++actor.GatherActionId), plan.TargetId,
            plan.Skill.SkillId, plan.SourcePosition), cancellationToken);
    }
    private void StartActorMaintenance(ActorEntry actor)
    {
        if (actor.Maintenance is not null) return;
        actor.MaintenanceStop = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        actor.Maintenance = MaintainActorAsync(actor, actor.MaintenanceStop.Token);
    }
    private async Task MaintainActorAsync(ActorEntry actor, CancellationToken cancellationToken)
    {
        await Task.Yield();
        try
        {
            using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(actor.Scene.Definition.Policy.TickMilliseconds));
            while (await timer.WaitForNextTickAsync(cancellationToken))
            {
                if (!actor.Active || actor.Retiring || actor.Transfer is not null || actor.Output is not { IsClosed: false } output) return;
                // Each view owns one maintenance turn. A slow native command or
                // accepted asset dependency skips only this actor's maintenance.
                if (!await actor.Commands.WaitAsync(0, cancellationToken)) continue;
                try
                {
                    using var scope = actor.Completion is { } proof
                        ? (output as IMapPublicationContext)?.BindPublication(0, proof) : null;
                    await AdvanceGatherAsync(actor, output, cancellationToken);
                    await AdvanceRecallAsync(actor, output, cancellationToken);
                    ground.Expire(actor.Admission.Actor.Scene, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
                    await SynchronizeGroundAsync(actor, output, cancellationToken);
                }
                finally { actor.Commands.Release(); }
                StartBusinessRecovery(actor);
                StartBusinessSceneEvents(actor);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
        catch (IOException error) when (actor.Output?.IsClosed == true) { log($"Map actor output retired: {actor.Admission.Actor}: {error.Message}"); }
    }
    private async Task SynchronizeGroundAsync(ActorEntry actor, IGameConnection output, CancellationToken cancellationToken)
    {
        if (!actor.Ready || !actor.Scene.Definition.World.TryReadPlayerState(actor.Lease, out var player, out _)) return;
        var visible = ground.Visible(actor.Admission.Actor.Scene, player.Position, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            operatingPolicy().DropVisibilityRadius).ToDictionary(value => value.ActorId);
        foreach (var old in actor.VisibleGround.Where(value => !visible.ContainsKey(value)).ToArray())
        { await output.SendAsync(GroundTreasurePackets.Remove(old), cancellationToken); actor.VisibleGround.Remove(old); }
        foreach (var value in visible.Values.Where(value => !actor.VisibleGround.Contains(value.ActorId)))
        { await output.SendAsync(GroundTreasurePackets.Spawn(value), cancellationToken); actor.VisibleGround.Add(value.ActorId); }
    }
}
