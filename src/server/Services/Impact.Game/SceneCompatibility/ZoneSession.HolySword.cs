using Impact.Server.Domain;
using Impact.Server.Protocol;

namespace Impact.Server.Hosting;

public sealed partial class ZoneSession
{
    private async Task ReleaseHolySwordPreparationAsync(IGameConnection connection, CancellationToken cancellationToken)
    {
        if (sharedScene.TryReleaseStarballSelection(sceneLease, out var starSelection))
        {
            await connection.SendAsync(SkillCastPackets.ClearPreparation(sceneLease.ActorId, starSelection), cancellationToken);
            if (scene is not null) await scene.RefreshAsync(connection, cancellationToken);
            return;
        }
        if (sharedScene.TryReleasePlayerSkillCharge(sceneLease))
        {
            if (scene is not null) await scene.RefreshAsync(connection, cancellationToken);
            return;
        }
        if (!sharedScene.TryReleaseHolySwordPreparation(sceneLease, out var charging)) return;
        var master = charging!.Profile.Preparation!.SkillId;
        var after = sharedScene.Snapshot().LastPlayerSkillSequence;
        // A short press releases into the ordinary master. It preserves the
        // full meter and requalifies the current target/source through one entry.
        await HandleTargetedSkillAsync(new(master, charging.TargetActorId, 1), connection, cancellationToken,
            centered: charging.TargetActorId == sceneLease.ActorId);
        if (!sharedScene.Snapshot().PlayerSkillEvents!.Any(e => e.Sequence > after && e.Plan.Source == sceneLease
            && e.Kind == SceneOrdinaryCombatEventKind.Started && e.Plan.Profile.Definition.SkillId == master))
            await connection.SendAsync(SkillCastPackets.ClearPreparation(sceneLease.ActorId, master), cancellationToken);
        Log($"holy-sword early release: master={master}, target=0x{charging.TargetActorId:X8}; normal master admission attempted, energy retained");
    }

    private bool TrySelectHolySwordVariant(ushort requested, ushort flags, CurrentTargetedSkillDefinition master,
        out CurrentTargetedSkillDefinition selected, out bool burst, out string? reason)
    {
        selected = master; burst = false; reason = null;
        var variables = targetSkills!.Variables.GetByClientId(requested);
        if (variables?.DefinitionSelectorRaw != 8 || (flags & 1) != 0 || !sharedScene.PlayerHolySwordFull(sceneLease)) return true;
        if (variables.Variables.Count != 1 || !variables.Variables.TryGetValue(1, out var values)
            || values.Count != 1 || values[0] is < 1 or > ushort.MaxValue
            || master.RegisteredFormulaSelection is not { } formula)
        { reason = "holy-sword-burst-variable-or-master-formula-unavailable"; return false; }
        var variant = targetSkills.Definitions.Get((ushort)values[0], master.FormulaKey, out reason);
        if (variant is null || variant.Kind != master.Kind || variant.WeaponMask != master.WeaponMask
            || variant.TargetMode != master.TargetMode)
        { reason ??= "holy-sword-burst-definition-lineage-mismatch"; return false; }
        selected = variant with { RegisteredFormulaSelection = formula with { SkillId = variant.SkillId },
            CooldownTenths = master.CooldownTenths };
        burst = true; return true;
    }
}
