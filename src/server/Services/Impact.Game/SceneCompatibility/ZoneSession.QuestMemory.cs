using Impact.Server.Domain;
using Impact.Server.Domain.Quests;
using Impact.Server.Persistence;

namespace Impact.Server.Hosting;

public sealed partial class ZoneSession
{
    private static bool RequiresMemoryRewardPublication(ushort message) => message is
        Impact.Server.Protocol.InventoryRequests.MoveMessage or Impact.Server.Protocol.InventoryRequests.SplitMessage
        or Impact.Server.Protocol.InventoryRequests.DiscardMessage or Impact.Server.Protocol.InventoryRequests.OrganizeMessage
        or Impact.Server.Protocol.StrengtheningPackets.RequestMessage or Impact.Server.Protocol.QuestPackets.OperationMessage
        or Impact.Server.Protocol.ItemUseRequests.NormalMessage or Impact.Server.Protocol.ItemUseRequests.BatchMessage;

    private async Task<PlayerProgressCommit<NativeQuestCommit>?> CommitQuestProgressCoreAsync(uint mission, QuestOperation operation,
        Func<SharedSceneActor, float, ScenePersistedHealth<NativeQuestCommit>> compatibility,
        Func<PlayerProgressCommit<NativeQuestCommit>, CancellationToken, Task> publish, CancellationToken ct,
        IReadOnlyList<uint>? removeEffects, Action admitted)
    {
        if (progress.DatabasePath.Assets is not { } assets)
            return await CommitPlayerProgressCoreAsync(compatibility, publish, ct, removeEffects);
        if (disposed || closing || !migrationSent) return null;
        CharacterInitialProfile? before = null;
        NativeQuestCommit? accepted = null;
        if (!sharedScene.TryCommitPlayerMemoryEquipment(sceneLease, (actor, fury, scope) =>
        {
            if (!actor.IsAlive) throw new QuestOperationRejected("Dead player cannot operate a task.");
            var store = questServices!.Create(new(fury, 0, 0, 0, 0, 0)).WithEnchantFacts(CaptureQuestEnchantFacts());
            var result = assets.Mutate(character.AccountId, character.Id, source =>
            {
                if (source.State.Profile.Level != actor.Level || source.State.Profile.MaxHp != (actor.CommittedMaxHp ?? actor.MaxHp))
                    throw new InvalidDataException("Task memory baseline differs from the live player.");
                before = source.State.Profile with { CurrentHp = actor.CurrentHp };
                var proposal = store.PlanOperationMemory(source, character.AccountId, character.Id, mission, operation, refreshBeforeTurnIn: true,
                    (profile, recycle) =>
                    {
                        var projected = profile with { CurrentHp = scope.ProjectCurrentHp(profile, recycle) };
                        ValidatePlayerProgressProfile(projected);
                        _ = skillCatalog?.GetLevelAbilities(projected, registeredSkills);
                        return projected;
                    });
                accepted = proposal.Result;
                if (!accepted.Commit.Planning.Success) throw new QuestOperationRejected(accepted.Commit.Planning.Rejection ?? "Task rejected.");
                return proposal;
            }, commitMemory: accept => scope.Commit(accepted!.Profile!, accept, accepted.RemoveEffects));
            return new ScenePersistedHealth<NativeQuestCommit>(result, result.Profile!.CurrentHp, result.Profile.MaxHp, result.Profile);
        }, out var health, growth: true)) throw new QuestOperationRejected("Task scene owner is temporarily unavailable.");
        profile = health!.AppliedProfile ?? accepted!.Profile!;
        admitted();
        // Runtime full Buff maximum/HP stays out of the durable baseline.
        var resultWithRuntime = health.Result with { Profile = profile };
        var abilities = skillCatalog?.GetLevelAbilities(profile, registeredSkills) ?? [];
        var fresh = abilities.Where(a => !registeredSkills.TryGetValue(a.SkillId, out var value) || value == 0).ToArray();
        var changed = abilities.Where(a => registeredSkills.TryGetValue(a.SkillId, out var value) && value != 0 && value != a.RawValue).ToArray();
        if (fresh.Length != 0 || changed.Length != 0)
        {
            var all = registeredSkills.ToDictionary();
            foreach (var ability in fresh.Concat(changed)) all[ability.SkillId] = ability.RawValue;
            registeredSkills = all;
        }
        var transition = new PlayerProgressCommit<NativeQuestCommit>(resultWithRuntime, before!, profile, health.Change)
        { NewAbilities = Array.AsReadOnly(fresh), UpdatedAbilities = Array.AsReadOnly(changed) };
        // Acceptance is already irreversible inside this process before sends;
        // transport failures never run the proposal again.
        ProtectCommittedTransfer();
        if (scene is not null && profile.Level != before!.Level)
            await scene.PublishLevelUpAsync(profile.CurrentHp, token => publish(transition, token), ct);
        else await publish(transition, ct);
        return transition;
    }
}
