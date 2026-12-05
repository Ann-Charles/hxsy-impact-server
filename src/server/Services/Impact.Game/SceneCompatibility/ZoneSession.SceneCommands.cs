using System.Globalization;
using System.Diagnostics;
using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;
using Impact.Server.Runtime;

namespace Impact.Server.Hosting;

public sealed partial class ZoneSession
{
    // Only extracted scene algorithms enter here. Asset/reward observation,
    // strict flush/reload and the legacy session operation gate stay outside.
    private async Task<bool> HandleSceneCommandAsync(ushort message, PacketReader reader,
        IGameConnection connection, CancellationToken cancellationToken)
    {
        if (closing || disposed) throw new InvalidDataException("The scene command owner is retiring.");
        if (message == GmChatPackets.RequestMessage)
        {
            await HandleGmTextAsync(reader, connection, cancellationToken);
            return true;
        }
        if (pendingSelfItem is not null && message is MovementRequests.MoveMessage
            or CombatRequests.OrdinaryAttackMessage or CombatRequests.TargetedSkillMessage or CombatRequests.CenteredSkillMessage
            or JumpRequests.ActionMessage)
            await CancelSelfEventItemAsync(connection, cancellationToken, "player action interrupted casting");
        if (message == CombatRequests.StopKeepingMessage)
        {
            reader.End();
            var stopped = sharedScene.StopPlayerSkillKeeping(sceneLease);
            if (scene is not null) await scene.RefreshAsync(connection, cancellationToken);
            Log($"skill keeping stop received: accepted={stopped}");
            return true;
        }
        if (message == CombatRequests.ReleasePreparationMessage)
        {
            reader.End();
            await ReleaseHolySwordPreparationAsync(connection, cancellationToken);
            return true;
        }
        if (message == SummonFormRequests.Message)
        {
            await HandleSummonFormAsync(SummonFormRequests.Parse(reader), connection, cancellationToken);
            return true;
        }
        if (message == MovementRequests.MoveMessage)
        {
            if (!migrationSent) throw new InvalidDataException("Movement arrived before scene ready.");
            var movement = MovementRequests.ParseMove(reader);
            await CancelMenuExitAsync(connection, cancellationToken, "movement");
            // Reuse the latest reported source for the own-player jump animation context.
            // A requested destination is not a completed move. Only the accepted
            // source observation is checkpointed from the current scene lease.
            // The .58 acknowledgement confirms the reported source XY, not the requested destination.
            // The selected character is fixed by the redeemed Zone ticket; the request contains no actor ID.
            if (scene is not null)
            {
                var observed = await scene.ObserveMovementAsync(connection, movement, cancellationToken)
                    ?? throw new InvalidDataException("Movement no longer owns the current scene lease.");
                reportedX = observed.Player.Position.X;
                reportedY = observed.Player.Position.Y;
                if (!observed.Accepted)
                {
                    Log("movement refused by authoritative control state; qualified XY acknowledged and motion cleared");
                    return true;
                }
            }
            else
            {
                reportedX = movement.SourceX;
                reportedY = movement.SourceY;
                await connection.SendAsync(MovementPackets.PositionAcknowledgement(checked((uint)character.Id), movement), cancellationToken);
            }
            preserveUnavailableLocation = false;
            await AdvanceGatherAsync(connection, cancellationToken);
            Log($"movement acknowledged: source=({movement.SourceX:F3},{movement.SourceY:F3}), target=({movement.TargetX:F3},{movement.TargetY:F3}), controls={movement.ControlBytes.Length}");
            return true;
        }
        if (message == CombatRequests.OrdinaryAttackMessage)
        {
            if (!migrationSent) throw new InvalidDataException("Ordinary attack arrived before scene ready.");
            var attack = CombatRequests.ParseOrdinary(reader);
            if (attack.Mode != 2) await CancelMenuExitAsync(connection, cancellationToken, "attack input");
            await HandleOrdinaryAttackAsync(attack, connection, cancellationToken);
            return true;
        }
        if (message == CombatRequests.TargetedSkillMessage)
        {
            if (!migrationSent) throw new InvalidDataException("Targeted skill arrived before scene ready.");
            var skill = CombatRequests.ParseTargeted(reader);
            await CancelMenuExitAsync(connection, cancellationToken, "skill input");
            await HandleTargetedSkillAsync(skill, connection, cancellationToken);
            return true;
        }
        if (message == TargetSelectionRequests.SelectionMessage)
        {
            if (!migrationSent) throw new InvalidDataException("Target selection arrived before scene ready.");
            var target = TargetSelectionRequests.Parse(reader);
            var publishedInterest = scene is null ? System.Collections.Frozen.FrozenSet<CombatEffectEntity>.Empty
                : await scene.CapturePublishedActorInterestAsync(cancellationToken).ConfigureAwait(false);
            sharedScene.SetPlayerSummonTarget(sceneLease, target.ClearsSelection ? 0 : target.TargetActorId,
                publishedInterest);
            Log($"target selection reported: actor=0x{target.TargetActorId:X8}, cleared={target.ClearsSelection}; no skill action");
            return true;
        }
        if (message == JumpRequests.RelativeHeightMessage)
        {
            if (!migrationSent) throw new InvalidDataException("Jump height report arrived before scene ready.");
            var report = JumpRequests.ParseRelativeHeight(reader);
            if (sharedScene is not null && (!sharedScene.TrySnapshot(sceneLease, out var jumpOwner) || !jumpOwner.Player.IsAlive))
            {
                Log("jump relative-height report ignored: player dead or lease unavailable");
                return true;
            }
            // A report belongs to the next jump action. The local flight model bounds its use;
            // it does not change authoritative XY or reset the per-flight air-jump allowance.
            var retained = jumps.ReportRelativeHeight(report.RelativeHeight, Stopwatch.GetElapsedTime(sessionStart));
            if (retained && sharedScene is not null) sharedScene.ReportPlayerAirHeight(sceneLease, report.RelativeHeight);
            Log($"jump relative-height report received: value={report.RelativeHeight:F3}, retained={retained}; no standalone reply");
            return true;
        }
        if (message == JumpRequests.ActionMessage)
        {
            if (!migrationSent) throw new InvalidDataException("Jump action arrived before scene ready.");
            var jump = JumpRequests.ParseAction(reader);
            // C41097 is also the native own-centered skill input. Classify
            // before the jump state machine; the common skill admission still
            // validates learning, target mode, weapon, resources and cooldown.
            if (!JumpRequests.IsBuiltInMovement(jump.SkillId))
            {
                jumps.DiscardRelativeHeightReport();
                await CancelMenuExitAsync(connection, cancellationToken, "skill input");
                await HandleTargetedSkillAsync(new(jump.SkillId, sceneLease.ActorId, jump.Field16),
                    connection, cancellationToken, centered: true);
                return true;
            }
            await CancelMenuExitAsync(connection, cancellationToken, "jump input");
            if (sharedScene is not null && (!sharedScene.TrySnapshot(sceneLease, out var jumpOwner) || !jumpOwner.Player.IsAlive))
            {
                await connection.SendAsync(RequestFailurePackets.Failure(JumpRequests.ActionMessage), cancellationToken);
                Log("jump action refused: player dead or lease unavailable");
                return true;
            }
            if (sharedScene?.CanBeginPlayerJump(sceneLease) == true
                && jumps.TryJump(jump.SkillId, jump.Field16, Stopwatch.GetElapsedTime(sessionStart), out var motion))
            {
                if (sharedScene is not null && !sharedScene.RecordPlayerJumpMotion(sceneLease, motion,
                    jump.SkillId == JumpRequests.GroundJumpSkill))
                {
                    await connection.SendAsync(RequestFailurePackets.Failure(JumpRequests.ActionMessage), cancellationToken);
                    return true;
                }
                var castId = checked(++nextJumpCastId);
                // .58 official jump sequence registers skill animation 602/603 before mode4 physics.
                // The special jump consumer obtains self; castId is a session sequence, not actor identity.
                await connection.SendAsync(JumpPackets.SkillStart(jump.SkillId), cancellationToken);
                await connection.SendAsync(JumpPackets.SkillAction(castId, jump.SkillId,
                    reportedX, reportedY, motion.RelativeHeight), cancellationToken);
                await connection.SendAsync(JumpPackets.SkillResult(checked((uint)character.Id), jump.SkillId), cancellationToken);
                await connection.SendAsync(JumpPackets.Jump(checked((uint)character.Id), motion), cancellationToken);
                Log($"local jump accepted: skill={jump.SkillId}, cast={castId}, heading={jump.Heading:F3}, responses=40994/16863/8941/47983, mode={JumpPackets.OrdinaryJumpMode}, height={motion.RelativeHeight:F3}, parameter={motion.VelocityParameter:F3}");
            }
            else
            {
                await connection.SendAsync(RequestFailurePackets.Failure(JumpRequests.ActionMessage), cancellationToken);
                Log($"short skill action rejected by local jump state: skill={jump.SkillId}, field16={jump.Field16}, response=1978");
            }
            return true;
        }
        if (message == PlayerActionRequests.ActionMessage)
        {
            var action = PlayerActionRequests.Parse(reader);
            if (nextRequest != ZoneInitializationPackets.RequestSequence.Count)
                throw new InvalidDataException("Player action arrived before player construction completed.");
            // Kind 7 is also emitted automatically after player creation, before C15433.
            // Its preference update is not one of the confirmed movement-locking actions.
            if (action.Kind == 7)
            {
                Log("player action preference kind=7 received; local preference effects remain unimplemented");
                return true;
            }
            if (!migrationSent) throw new InvalidDataException("Player action arrived before scene ready.");
            // The native failure handler clears this request's pending action and restores idle.
            // Ignoring an unsupported action leaves movement locked while the camera still works.
            await connection.SendAsync(RequestFailurePackets.Failure(PlayerActionRequests.ActionMessage), cancellationToken);
            Log($"unsupported player action kind={action.Kind} rejected: request=51826, response=1978, context=0");
            return true;
        }
        return false;
    }
}
