using System.Security.Cryptography;
using System.Text;
using Impact.Server.Domain;
using Impact.Server.Domain.Quests;
using Impact.Server.Runtime;

namespace Impact.Server.Persistence;

public sealed partial class DeathRewardDispatcher
{
    private Task<DeferredAdmission> AdmitOrderedMemoryRewardAsync(DeathRewardWork job, CharacterAssetCoordinator assets)
        => assets.SubmitRoleOperationAsync(job.RoleOperation ??= CharacterRoleOperation.Capture(
                job.AccountId, job.CharacterId, "death-reward-memory", job,
                source: new CommandSourceIdentity("death-reward", job.Id.ToString("N")),
                retainedBytes: checked(4096L + (job.Monsters.Length + job.QuestDeaths.Length) * 2048L)),
            () => Task.FromResult(AdmitMemoryReward(job, assets)),
            expectedFailure: error => error is CharacterAssetUnavailableException or InvalidDataException or IOException);

    private DeferredAdmission AdmitMemoryReward(DeathRewardWork job, CharacterAssetCoordinator assets)
    {
        if (deferred.TryGetValue(job.Id, out var existing)) return existing;
        var owner = assets.OwnerToken(job.CharacterId);
        var store = job.RuntimeContextCaptured ? quests?.WithEnchantFacts(job.Enchants) : quests;
        IReadOnlyList<QuestEventCommit?> questResults = [];
        CharacterQuestAssetState? taskState = null;
        long sequence = 0;
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        if (job.QuestDeaths.Any(d => job.PlayerLease is null || d.KillerLease != job.PlayerLease
            || job.PlayerLease.Value.ActorId != job.PlayerActorId))
            throw new InvalidDataException("Task death source is not owned by its captured killer incarnation.");
        Func<Guid, Func<int>> deathDraw = death =>
        {
            var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"{death:N}/{job.CharacterId}/{job.Scene.MapId}/{job.Scene.InstanceId}"));
            var random = new Random(System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(hash));
            return () => random.Next(100);
        };
        InventoryItem PrepareItem(Guid death, uint template, Func<InventoryItem> create)
        {
            var key = $"{death:N}/{template}";
            if (!job.QuestItems.TryGetValue(key, out var item)) { item = create(); job.QuestItems.Add(key, item); }
            return item;
        }
        CharacterAssetMutation<IReadOnlyList<QuestEventCommit?>> Tasks(CharacterAssetMutationContext source)
        {
            if (store is null)
            {
                if (job.QuestDeaths.Length != 0) throw new InvalidDataException("Task death producer is not configured.");
                return new(source.State.Inventory, source.State.Profile, []) { Changed = false };
            }
            var planned = store.PlanOwnedDeathsMemory(source, job.AccountId, job.CharacterId, job.PlayerActorId,
                job.QuestDeaths.Where(d => !source.HasDeath(d.Incarnation)).ToArray(), job.Scene, now, deathDraw, PrepareItem);
            questResults = planned.Result; taskState = planned.Quests ?? source.State.Quests;
            return planned;
        }
        MonsterRewardBatchReceipt? memory = null;
        InventorySnapshot final;
        if (job.Monsters.Length != 0)
        {
            if (monsters is null || !monsters.TrySettleDeferred(job.AccountId, job.CharacterId, job.Scene, job.Monsters, now,
                job.Policy, out memory, (source, normal) =>
                {
                    var taskSource = source with { State = source.State with { Inventory = normal.Inventory, Profile = normal.Profile } };
                    var proposal = Tasks(taskSource);
                    var changed = normal.Changed || proposal.Changed;
                    sequence = source.State.LocalSequence + (changed ? 1 : 0);
                    return normal with { Inventory = proposal.Inventory, Profile = proposal.Profile, Quests = proposal.Quests,
                        GroundAdded = [.. normal.GroundAdded, .. proposal.GroundAdded], Changed = changed,
                        Result = normal.Result with { After = proposal.Inventory, Profile = proposal.Profile, AssetSequence = sequence } };
                })) throw new CharacterAssetUnavailableException("Live reward owner is not ready for memory admission.");
            final = memory!.After;
        }
        else
        {
            IReadOnlyList<GroundTreasure> ground = [];
            final = assets.Mutate(job.AccountId, job.CharacterId, source =>
            {
                var proposal = Tasks(source); ground = proposal.GroundAdded;
                sequence = source.State.LocalSequence + (proposal.Changed ? 1 : 0);
                return new CharacterAssetMutation<InventorySnapshot>(proposal.Inventory, proposal.Profile, proposal.Inventory)
                    { Changed = proposal.Changed, Quests = proposal.Quests, GroundAdded = ground };
            }, _ => target.GroundTreasures.Commit(ground, [], () => { }, pending: true));
        }
        // Both families were accepted in the same character version/receipt
        // batch. Publication can proceed before its async durability completion.
        QuestClientSnapshot? snapshot = null;
        if (store is not null && assets.TryRead(job.AccountId, job.CharacterId, out var current))
            snapshot = store.ReadMemorySnapshot(current!.Profile, final, taskState ?? current.Quests);
        var changedProgress = questResults.Where(r => r is not null).SelectMany(r => r!.Progress).GroupBy(p => p.MissionId).Select(g => g.Last()).ToArray();
        var preview = new DeathRewardResult(memory, questResults, final, snapshot, changedProgress) { MemoryAccepted = true };
        var admission = new DeferredAdmission(memory, sequence, owner == assets.OwnerToken(job.CharacterId) ? owner : null, preview);
        deferred[job.Id] = admission; previews[job.Id] = preview;
        return admission;
    }
}
