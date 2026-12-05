using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Protocol;

namespace Impact.Server.Hosting;

public sealed partial class ZoneSession
{
    private string? pendingAdventureRoadDiagnostic;
    private IReadOnlyDictionary<ushort, ushort> publishedPassiveSkillLevels = new Dictionary<ushort, ushort>();

    private Task PublishPlayerDerivedSnapshotAsync(IGameConnection connection, uint actorId,
        CharacterInitialProfile current, CancellationToken ct)
    {
        var snapshot = sharedScene.ReadPlayerAttributes(sceneLease);
        return PlayerDerivedStatsPublisher.PublishAsync(connection, actorId, current, ct,
            current.AttributeBuildPlan is null ? null : snapshot);
    }

    private async Task PublishPassiveAttributeSnapshotAsync(IGameConnection connection, CancellationToken ct)
    {
        var attributes = sharedScene.ReadPlayerAttributes(sceneLease)
            ?? throw new InvalidDataException("passive-attribute-snapshot-unavailable");
        foreach (var packet in PlayerPanelAttributePackets.ConditionalAttributes(sceneLease.ActorId, attributes))
            await connection.SendAsync(packet, ct);
        if (skillCatalog is null || registeredSkills.Count == 0) return;
        var values = PlayerSkillLevelPackets.Values(attributes, registeredSkills,
            id => skillCatalog.GetByClientId(id)?.ClassMask ?? 0, id => skillCatalog.GetByClientId(id)?.SpellGroup);
        if (attributes.Skills.WeaponLevels.Count == 0 && attributes.Skills.GroupLevels.Count == 0 && publishedPassiveSkillLevels.Count == 0) return;
        // A shared progress publication may have just sent authoritative base
        // levels. Restore every active modifier even if its effective value is
        // unchanged; the previous wire cache alone cannot detect that overwrite.
        var changed = values.Where(p => attributes.Skills.WeaponLevels.Count != 0 || attributes.Skills.GroupLevels.Count != 0
            || !publishedPassiveSkillLevels.TryGetValue(p.Key, out var old) || old != p.Value).ToArray();
        if (changed.Length != 0)
            await connection.SendAsync(PlayerSkillRegistrationPackets.UpdateEffectiveValues(changed), ct);
        publishedPassiveSkillLevels = values;
    }

    private bool TryApplyPassiveSkillEffects(CurrentTargetedSkillDefinition definition,
        out CurrentTargetedSkillDefinition result, out string? reason)
    {
        result = definition; reason = null;
        var attributes = sharedScene.ReadPlayerAttributes(sceneLease);
        if (attributes is null) { reason = "passive-skill-snapshot-unavailable"; return false; }
        if (expertSwaps.TryGetValue(definition.SkillId, out var swapped))
        {
            if (!registeredSkills.TryGetValue(swapped, out var learned) || learned == 0 || targetSkills is null)
            { reason = "weapon-expert-swapped-skill-not-active"; return false; }
            var replacement = targetSkills.Definitions.GetTriggered(swapped, definition.FormulaKey, out reason);
            if (replacement is null) return false;
            result = replacement with { SkillId = definition.SkillId,
                RegisteredFormulaSelection = definition.RegisteredFormulaSelection };
        }
        if (attributes.Skills.EffectReplacements.TryGetValue(result.SharedCooldownKey, out var effectReplacement))
            result = result with { EnchantId = effectReplacement, EffectIds = Array.AsReadOnly(new[] { effectReplacement }) };
        result = result with { MaximumRange = Math.Max(0,
            result.MaximumRange + attributes.Modifiers.SpellModifier(11, result.SpellGroup)) };
        return true;
    }

    private void SynchronizeAdventureRoadAttributes()
    {
        if (adventureRoad is null) return;
        var projection = adventureRoad.Effects.Project(profile,
            new PlayerAttributeFactory(sceneLease.ActorId, PlayerAttributeMacroFactory.QualifiedDefinitions));
        if (!sharedScene.ApplyPlayerAdventureRoadSources(sceneLease, projection.ActiveSources))
            throw new InvalidOperationException("Adventure road scene lease changed after commit.");
        sharedScene.RefreshPlayerPassivePredicates(sceneLease);
        var diagnostic = string.Join(';', projection.PendingCenterEffects.Select(g =>
            $"effect{g.EffectId}:slot{g.SourceSlot}:macro{g.MacroKind}:{g.Reason}"));
        if (diagnostic.Length != 0 && diagnostic != pendingAdventureRoadDiagnostic)
            Log($"Adventure road center effects pending: class={profile.ClassMask}, {diagnostic}; entire center effect contribution withheld");
        pendingAdventureRoadDiagnostic = diagnostic;
    }

    private Task SendAdventureRoadAsync(IGameConnection connection, CancellationToken ct)
        => connection.SendAsync(AdventureRoadPackets.State(profile.AdventureRoadNodes), ct);

    private async Task HandleAdventureRoadAsync(ushort message, PacketReader reader,
        IGameConnection connection, CancellationToken ct)
    {
        // Business rejection is caught inside persistence. Transport errors after
        // commit propagate normally and cannot rerun a debit or report a rollback.
        var persistentCommitted = false;
        try
        {
            IReadOnlyList<uint>? requested = null;
            if (message == AdventureRoadPackets.LearnRequest) requested = AdventureRoadPackets.ReadLearn(reader);
            else reader.End();
            if (adventureRoad is null || !migrationSent)
                throw new InvalidDataException("adventure-road-services-or-scene-unavailable");
            var transition = await CommitPlayerProgressCoreAsync((actor, fury) =>
            {
                void Commit(AdventureRoadCommit proposed, Action commit)
                {
                    adventureRoad.Effects.RequireLearnable(proposed.Profile);
                    ValidatePlayerProgressProfile(proposed.Profile);
                    commit();
                }
                var result = requested is null
                    ? adventureRoad.Store.Reset(character, Commit, FuryPercentages(fury))
                    : adventureRoad.Store.Learn(character, requested, Commit, FuryPercentages(fury));
                persistentCommitted = true;
                return new ScenePersistedHealth<AdventureRoadCommit>(result, result.Profile.CurrentHp,
                    result.Profile.MaxHp, result.Profile);
            }, async (commit, token) =>
            {
                persistentCommitted = true;
                if (commit.Result.Changed)
                    await PublishPlayerDerivedSnapshotAsync(connection, sceneLease.ActorId, commit.Profile, token);
                if (commit.Result.GoldAfter is { } gold)
                    await CurrencyStatePublisher.PublishBalanceAsync(connection, 1, gold, token);
                await SendAdventureRoadAsync(connection, token);
                if (commit.Result.Changed) await PublishPassiveAttributeSnapshotAsync(connection, token);
                if (commit.Before.CurrentHp != commit.Profile.CurrentHp && scene is not null)
                    await scene.RefreshAsync(connection, token);
                Log($"Adventure road committed: request={message}, changed={commit.Result.Changed}, "
                    + $"selected={string.Join(',', commit.Result.State.Selected)}, remaining={commit.Result.State.RemainingPoints}");
            }, ct, memoryPlan: (source, fury, scope) =>
            {
                var proposed = adventureRoad.Store.PlanMemory(source, character, requested, requested is null, FuryPercentages(fury));
                adventureRoad.Effects.RequireLearnable(proposed.Result.Profile);
                var live = proposed.Result.Profile;
                live = live with { CurrentHp = scope.ProjectCurrentHp(live) };
                return proposed.Project(result => new ScenePersistedHealth<AdventureRoadCommit>(
                    result with { Profile = live }, live.CurrentHp, live.MaxHp, live));
            });
            if (transition is null) throw new InvalidDataException("adventure-road-scene-owner-unavailable");
        }
        catch (Exception error) when (!persistentCommitted && error is InvalidDataException or OverflowException)
        {
            Log($"Adventure road rejected: request={message}, reason={error.Message}");
            await connection.SendAsync(RequestFailurePackets.Failure(message), ct);
            await SendAdventureRoadAsync(connection, ct);
            var text = error.Message.StartsWith("adventure-road-node-effects-unavailable", StringComparison.Ordinal)
                ? "此节点的效果尚未接通，未消耗点数。"
                : error.Message == "Insufficient currency balance." ? "金币不足，无法重置冒险之路。"
                : "冒险之路操作未完成，已恢复当前状态。";
            await connection.SendAsync(ChannelTextPackets.Literal(text), ct);
        }
    }
}
