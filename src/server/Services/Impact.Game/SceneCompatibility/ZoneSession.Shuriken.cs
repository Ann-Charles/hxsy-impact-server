using Impact.Server.Domain;
using Impact.Server.Protocol;

namespace Impact.Server.Hosting;

public sealed partial class ZoneSession
{
    // Current UI140409760 recognizes this enchant family, independently of
    // same-number C_Spell records. These are protocol choices, not skill exceptions.
    private static readonly uint[] ShurikenForms = [52711, 52712, 52713];

    private async Task HandleSummonFormAsync(SummonFormRequest request, IGameConnection connection, CancellationToken ct)
    {
        if (targetSkills?.SummonSelections.Family(request.ClassMask) is { } family)
        {
            var selectionReason = "summon-selection-profession-unqualified";
            var selectionAccepted = ((profile.ClassMask | profile.SecondaryClassMask) & request.ClassMask) != 0
                && PlayerSkillExecutionAdapter.TryPrepareRuntime(sharedScene, sceneLease, targetSkills, out var selectionRuntime, out _)
                && sharedScene.RegisterPlayerProfession(sceneLease, selectionRuntime!, profile.ClassMask | profile.SecondaryClassMask)
                && sharedScene.TrySelectPlayerSummon(sceneLease, selectionRuntime!, family, request.EffectId, request.Extra, out selectionReason);
            Log($"summon selection: effect={request.EffectId}, previous={request.Extra}, accepted={selectionAccepted}, reason={selectionReason}");
            if (selectionAccepted && scene is not null) await scene.RefreshAsync(connection, ct);
            return;
        }
        if (request.ClassMask != 8192 || request.Extra != 0 || !ShurikenForms.Contains(request.EffectId)
            || ((profile.ClassMask | profile.SecondaryClassMask) & request.ClassMask) == 0 || targetSkills is null)
        { Log($"summon form refused: class={request.ClassMask}, effect={request.EffectId}, reason=current-form-choice-unqualified"); return; }
        if (!PlayerSkillExecutionAdapter.TryPrepareRuntime(sharedScene, sceneLease, targetSkills, out var runtime, out _)
            || !sharedScene.RegisterPlayerProfession(sceneLease, runtime!, profile.ClassMask | profile.SecondaryClassMask))
        { Log("summon form refused: effect-runtime-unavailable"); return; }
        var accepted = sharedScene.TryReplacePlayerSelfEffects(sceneLease, runtime!, ShurikenForms, request.EffectId, out var reason);
        Log($"summon form selection: effect={request.EffectId}, accepted={accepted}, reason={reason}");
        if (accepted && scene is not null) await scene.RefreshAsync(connection, ct);
    }
}
