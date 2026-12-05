using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;
namespace Impact.Map.Runtime;

public sealed partial class MapRuntime
{
    private ClientNewbieBenefitCatalog? benefitCatalog;
    // Reuse the retained common self-effect cut. Game alone qualifies task and claim state.
    private MapGameBusinessFacts CaptureBenefitRewardFacts(ActorEntry actor, MapGameBusinessFacts facts,
        byte[] plaintext, SceneMapActionReservation reservation)
    {
        var ids = NewbieBenefitPackets.ReadClaim(new PacketReader(plaintext.AsSpan(2).ToArray()));
        benefitCatalog ??= new(gameplay!.Resources);
        var rewards = ids.Select(benefitCatalog.Get).SelectMany(row => row.Rewards).Where(r => r.Kind == "RewardBuff").ToArray();
        if (rewards.Length == 0) return facts;
        var world = actor.Scene.Definition.World;
        var player = reservation.BeforeSource with { Attributes = null, CombatCache = null, OffensiveCache = null,
            CombatCacheRevision = 0, OffensiveCacheRevision = 0, PatrolMotion = null, AiState = null };
        try
        {
            if (facts.CurrentHp == 0 || !PlayerSkillExecutionAdapter.TryPrepareRuntime(world, actor.Lease, gameplay!.TargetSkills,
                out var runtime, out var sourceKeys)) throw new InvalidDataException("newbie-benefit-effect-runtime-unavailable");
            var self = new CombatEffectEntity(actor.Lease.ActorId, actor.Lease.Token);
            var visited = new HashSet<uint>();
            void Warm(uint id)
            {
                if (!visited.Add(id)) return;
                if (visited.Count > 256) throw new InvalidDataException("newbie-benefit-effect-closure-budget");
                var program = gameplay!.TargetSkills.Effects.Programs.Get(id).Program
                    ?? throw new InvalidDataException($"newbie-benefit-effect-program-missing:{id}");
                foreach (var child in program.Once.OfType<CandidateEffectChildCommand>())
                    foreach (var next in child.ChildIds) Warm(next);
            }
            foreach (var reward in rewards) Warm(reward.Id);
            var cut = world.PrepareMapSelfItemEffectBatch(reservation, runtime!, rewards.Select(reward =>
                new CandidateCombatEffectApplication(reward.Id, self, self, 1, 1, checked((int)reward.Amount))
                { PersistSelfEffect = true }).ToArray(), result => CurrentOrdinaryEffectBuffBindings.Resolve(result,
                    transition => sourceKeys!.GetValueOrDefault((transition.Change.After ?? transition.Change.Before).Caster),
                    "Newbie benefit reward; shared retained effect lifecycle"));
            if (cut.Result.WorldActions.Count != 0 || !cut.ProposedKnownStates.TryGetValue(self, out var after) || !after.IsComplete)
                throw new InvalidDataException("newbie-benefit-effect-world-action-unmapped");
            var applications = cut.Result.Outcomes.Select(value => new MapSelfItemApplication(value.Application.EffectId,
                value.Application.Caster, value.Application.Target, value.Application.Level, value.Application.StackDelta,
                value.Application.DurationTenths, value.Application.PersistSelfEffect, value.Accepted, value.Suppressed, value.Reason)).ToArray();
            var transitions = cut.Result.Transitions.Select(value => new MapSelfItemTransition(value.Owner, value.Change.Kind,
                Instance(value.Change.Before), value.Change.After is { } next ? Instance(next) : null)).ToArray();
            var captured = new MapGameSelfItemFact(reservation.OperationId, 0, 0, player, cut.CapturedElapsed.Ticks,
                false, applications, transitions, [], after, []);
            preparedSelfItems.Add(reservation, new(captured, cut, []));
            return facts with { SelfItem = captured };
        }
        catch (Exception error) when (error is InvalidDataException or ArgumentException or OverflowException or SceneMemoryCommitRejectedException)
        {
            return facts with { SelfItem = new(reservation.OperationId, 0, 0, player, 0, false, [], [], [], facts.Enchants, [], error.Message) };
        }
    }
}
