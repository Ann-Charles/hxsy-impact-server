using Impact.Server.Domain;
using Impact.Server.Protocol;

namespace Impact.Server.Hosting;

public sealed partial class ZoneSession
{
    private uint nextGatherCastId;
    private async Task HandleGatherAsync(TargetedSkillRequest request, SceneGatherSkill skill,
        IGameConnection connection, CancellationToken ct)
    {
        string? reason = "gather-target-not-visible";
        // Repeated clicks must not send a failure into an accepted cast or
        // extend its deadline. Its single terminal action drains the wait.
        if (request.Field24 == 0 && sharedScene.IsSameGather(sceneLease, request.TargetActorId, request.SkillId))
        {
            Log($"gather repeat retained: skill={request.SkillId},target=0x{request.TargetActorId:X8}");
            return;
        }
        if (pendingSelfItem is not null) reason = "gather-item-cast-pending";
        if (pendingSelfItem is null && request.Field24 == 0 && scene is not null && await scene.IsVisibleAsync(request.TargetActorId, ct)
            && sharedScene.TryBeginGather(sceneLease, request.TargetActorId, skill, playerCombatRadius, out _, out reason))
        {
            // Current S40994 byte45 must be true: 1404D95E0 otherwise skips
            // preparation animation entirely; virtual224 selects source col3.
            await connection.SendAsync(SkillCastPackets.Preparation(skill.SkillId, skill.PreparationTenths, request.TargetActorId,
                playPreparationAction: true), ct);
            Log($"gather started: skill={skill.SkillId}, target=0x{request.TargetActorId:X8}, preparationTenths={skill.PreparationTenths}");
            return;
        }
        await connection.SendAsync(TargetedSkillFailurePackets.Refused(request.SkillId), ct);
        Log($"gather refused: skill={request.SkillId},target=0x{request.TargetActorId:X8},reason={reason}");
    }

    private async Task AdvanceGatherAsync(IGameConnection connection, CancellationToken ct)
    {
        var result = sharedScene.AdvanceGather(sceneLease, out var plan, out var reason);
        if (result is null || plan is null) return;
        // Reason zero displays native "skill cancelled" text; only send it
        // for an interruption. ActionEnd releases successful preparation.
        if (!result.Value)
            await connection.SendAsync(SkillCastPackets.ClearPreparation(sceneLease.ActorId, plan.Skill.SkillId), ct);
        var position = sharedScene.TrySnapshot(sceneLease, out var observation)
            ? observation.Player.Position : plan.SourcePosition;
        await connection.SendAsync(SkillCastPackets.BuiltInActionEnd(checked(++nextGatherCastId), plan.TargetId,
            plan.Skill.SkillId, position), ct);
        if (result.Value)
            await connection.SendAsync(SkillResultPackets.Result(plan.Skill.SkillId, sceneLease.ActorId, plan.TargetId,
                0, SkillResultPackets.HitPresentation, 0, 0, 1), ct);
        else await connection.SendAsync(TargetedSkillFailurePackets.Refused(plan.Skill.SkillId), ct);
        if (scene is not null) await scene.RefreshAsync(connection, ct);
        Log($"gather {(result.Value ? "completed" : "interrupted")}: skill={plan.Skill.SkillId},target=0x{plan.TargetId:X8},reason={reason}");
    }
}
