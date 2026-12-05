using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class PlayerTargetSkillSessionTests
{
    public static async Task VerifyBasicBuffSession()
    {
        var resources = new ClientResourceCatalog(Canonical, GameHash, IndexHash);
        var map = new ClientSceneCatalog(Canonical, GameHash, IndexHash).GetMap(2)!;
        var f = new Fixture(resources, map, equip: true, classMask: 1048576, testWeapon: 110196, targetMaxHp: 20000);
        ScenePlayerLease lease;
        uint baseMaximum;
        await using (var wire = await Transport.Open(f))
        {
            await wire.Enter();
            lease = wire.Lease;
            baseMaximum = f.World.ReadPlayerAttributes(lease)!.Core!.MaxHp;
            Require(PlayerSkillExecutionAdapter.TryPrepareRuntime(f.World, lease, f.Services, out var runtime, out var keys),
                "Formal basic Buff runtime was unavailable.");
            var program = resources.GetAll("C_Enchant.ini").Where(r => r.ClientId.HasValue && r.Fields.Contains("2085"))
                .Select(r => f.Services.Effects.Programs.Get(r.ClientId!.Value).Program)
                .First(p => p is { Gaps.Count: 0, Conditions.Count: 0, GeneratedStart.Count: 0, Once.Count: 0 }
                    && p.BasicAttributes.Any(m => m.Kind == 2085 && m.Command!.Parameters[3] is > 0 and <= 20)
                    && p.BasicAttributes.All(m => m.Command!.Parameters.All(v => v is >= 0 and <= 20)))!;
            var owner = new CombatEffectEntity(lease.ActorId, lease.Token);
            var proposal = runtime!.PrepareBatch([new(program.Definition.EffectId, owner, owner, 1, 1, 300)], f.World.Snapshot().Elapsed);
            var bindings = CurrentOrdinaryEffectBuffBindings.Resolve(proposal.Result,
                t => keys!.GetValueOrDefault((t.Change.After ?? t.Change.Before).Caster), "Canonical basic Buff Session fixture");
            Require(f.World.TryCommitCombatEffectState(proposal, bindings), "Canonical basic Buff failed to commit.");
            await wire.Refresh(); await wire.Drain();
            var buff = f.World.ReadPlayerAttributes(lease)!;
            Require(buff.Core!.MaxHp > baseMaximum, "Canonical HP rate was not reflected in live HP capacity.");
            await wire.Request(new PacketWriter(GmChatPackets.RequestMessage).String("gm heal").Build());
            await wire.Drain();
            Require(f.World.Snapshot().Actors.Single(a => a.ActorId == lease.ActorId).CurrentHp == buff.Core.MaxHp,
                "Formal GM heal stopped at the permanent maximum.");
            await wire.Skill(52333, f.TargetActorId);
            var started = await wire.Drain();
            Require(started.Any(p => Id(p) == SkillCastPackets.StartMessage), "A compiled basic Buff still blocked the formal skill.");
            var plan = f.World.Snapshot().PlayerSkillEvents!.Last(e => e.Kind == SceneOrdinaryCombatEventKind.Started).Plan;
            for (int i = 0; i < plan.Profile.HitOffsets.Count; i++)
            {
                f.Clock.AdvanceTo(plan.StartedAt + plan.Profile.HitOffsets[i]);
                Require(f.World.DispatchPlayerTargetSkills() > 0,
                    "Basic Buff skill failed: " + string.Join(';', f.World.ReadPlayerTargetSkillFaults().Select(e => e.Reason)));
                await wire.Refresh(); await wire.Drain();
            }
            Require(wire.Wear.Calls == 1 && f.Progress.GetOrCreate(f.Character).MaxHp == baseMaximum
                && f.Progress.GetOrCreate(f.Character).CurrentHp == buff.Core.MaxHp,
                "Skill resources repeated wear, clipped temporary HP or persisted the Buff maximum.");
            f.Clock.AdvanceTo(plan.StartedAt + TimeSpan.FromSeconds(7));
            await wire.Ordinary(f.TargetActorId); await wire.Drain();
            Require(f.World.Snapshot().PlayerOrdinaryEvents!.Any(e => e.Kind == SceneOrdinaryCombatEventKind.Started)
                && f.World.ReadPlayerTargetSkillFaults().Count == 0,
                "Ordinary attack failed on the same connection after a basic Buff skill.");
            f.World.CancelPlayerOrdinaryAttack(lease);
            Console.WriteLine($"Formal basic Buff effect{program.Definition.EffectId}: heal above permanent cap, four skill cuts, one wear and ordinary attack on same TCP PASS.");
        }
        await using (var reconnected = await Transport.Open(f))
        {
            await reconnected.Enter();
            var fresh = f.World.ReadPlayerAttributes(reconnected.Lease)!;
            Require(reconnected.Lease.Token != lease.Token && fresh.Core!.MaxHp == baseMaximum
                && fresh.Totals.All(t => t.Sources.All(s => s.Source.Kind != AttributeSourceKind.Buff)),
                "A nonpersistent basic Buff leaked into a new login's sources.");
        }
    }
}
