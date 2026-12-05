using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Protocol;
using System.Buffers.Binary;
using Impact.Server.Persistence.ClientData;

internal static class SceneGatheringTests
{
    public static Task Run()
    {
        var resources = new ClientResourceCatalog("work/runtime/sqlite/impact_client_18_0_1_58.db",
            PlayerCombatCacheSnapshot.ClientSha256, "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388");
        var skills = new ClientGatherSkillCatalog(resources);
        Require(skills.Definitions.Select(s => s.SkillId).Order().SequenceEqual(new ushort[] { 62033, 62034 }),
            "Current built-in family qualification lost a variant or admitted unrelated unlearned skills.");
        var map = new ClientSceneCatalog(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256).GetMap(2)!;
        var sources = map.Biology.Where(p => LocalSceneInteraction.FromDefinition(p.Definition).Type == 2
            && p.Definition.TemplateFlags is { } flags && (flags & (1UL << 18)) != 0).ToArray();
        Require(sources.Any(p => p.BiologyClientId == 40334), "Original mushroom source is absent.");
        var cases = 0;
        foreach (var source in sources)
            foreach (var skill in skills.Definitions)
            {
                var clock = new Clock(); var world = ZoneSceneRuntime.CreateSharedScene(map with { Biology = [source] }, clock).World;
                var target = world.Snapshot().Actors.First(a => a.Kind == SceneActorKind.Biology);
                var radius = SceneBiologyPlayerCombatProfile.GetBodyRadius(source.Definition)!.Value;
                var lease = world.RegisterPlayer(11, 11, new(target.Position.X + skill.Range + radius + 1.5f - .01f, target.Position.Y), 100, 100);
                Require(world.TryBeginGather(lease, target.ActorId, skill, 1.5f, out _, out var reason), $"Canonical gather refused {source.ClientKey}/{skill.SkillId}: {reason}");
                Require(!world.TryBeginGather(lease, target.ActorId, skill, 1.5f, out _, out _), "Duplicate preparation was admitted.");
                Require(world.IsSameGather(lease, target.ActorId, skill.SkillId), "Accepted repeated gather identity is missing.");
                var stationary = world.Snapshot().Actors.Single(a => a.ActorId == lease.ActorId).Position;
                world.MovePlayer(lease, stationary);
                clock.Set(skill.PreparationTenths / 10d - .001);
                Require(world.AdvanceGather(lease, out _, out _) is null && world.Snapshot().Actors.Single(a => a.ActorId == target.ActorId).IsAlive,
                    "Gather killed before its source preparation deadline.");
                clock.Set(skill.PreparationTenths / 10d);
                Require(world.AdvanceGather(lease, out _, out _) == true && world.AdvanceGather(lease, out _, out _) is null,
                    "Gather did not complete once at equality.");
                clock.Set(skill.PreparationTenths / 10d + 1);
                var deaths = world.ReadBiologyDeathNotifications();
                Require(deaths.Count == 1 && deaths[0].FinalActor.ActorId == target.ActorId
                    && deaths[0].KillerLease == lease && deaths[0].RewardOwnerCharacterId == 11 && !deaths[0].IsToolRemoval,
                    "Gather bypassed the common owned death journal.");
                clock.Set(skill.PreparationTenths / 10d + source.SpawnDefinition!.RebornSeconds!.Value + 5);
                Require(world.Snapshot().Actors.Any(a => a.Kind == SceneActorKind.Biology && a.IsAlive && a.ActorId != target.ActorId),
                    "Gather did not release the original generator for replenishment.");
                cases++;
            }
        foreach (var source in sources)
            foreach (var skill in skills.Definitions)
            {
                var world = ZoneSceneRuntime.CreateSharedScene(map with { Biology = [source] }).World;
                var target = world.Snapshot().Actors.First(a => a.Kind == SceneActorKind.Biology);
                var radius = SceneBiologyPlayerCombatProfile.GetBodyRadius(source.Definition)!.Value;
                var lease = world.RegisterPlayer(11, 11, new(target.Position.X + skill.Range + radius + 1.5f + .01f, target.Position.Y), 100, 100);
                Require(!world.TryBeginGather(lease, target.ActorId, skill, 1.5f, out _, out var reason)
                    && reason!.StartsWith("gather-out-of-range:", StringComparison.Ordinal), "Edge distance over maximum was accepted.");
            }
        var prepare = SkillCastPackets.Preparation(62033, 20, 0xC0000001, playPreparationAction: true);
        Require(prepare.Length == 14 && prepare[12] == 1 && prepare[13] == 1,
            "Collection preparation must enable the native preparation action.");
        var finish = SkillCastPackets.BuiltInActionEnd(1, 0xC0000001, 62033, new(10, 20));
        Require(finish.Length == 39 && BinaryPrimitives.ReadUInt16LittleEndian(finish) == 16863
            && BinaryPrimitives.ReadUInt32LittleEndian(finish.AsSpan(12)) == 0
            && BinaryPrimitives.ReadUInt32LittleEndian(finish.AsSpan(28)) == uint.MaxValue,
            "Collection terminal action must release native preparation without fabricated animation/cooldown.");
        var gatherSource = sources.First(); var gather = skills.Definitions.First();
        foreach (var reserved in new[] { "source", "target" })
        {
            var clock = new Clock(); var world = ZoneSceneRuntime.CreateSharedScene(map with { Biology = [gatherSource] }, clock).World;
            var target = world.Snapshot().Actors.First(a => a.Kind == SceneActorKind.Biology);
            var lease = world.RegisterPlayer(11, 11, target.Position, 100, 100);
            var reserver = world.RegisterPlayer(12, 12, target.Position, 100, 100);
            var unrelated = world.RegisterPlayer(13, 13, target.Position, 100, 100);
            Require(world.TryBeginGather(lease, target.ActorId, gather, 1.5f, out var original, out _),
                "Reserved gather fixture could not prepare its original source.");
            var entity = world.ReadMapGmBiologyTarget(reserver, target.ActorId)!.Value;
            var hold = world.TryReserveMapAction(Guid.NewGuid(), reserved == "source" ? lease : reserver,
                reserved == "source" ? [] : [entity])
                ?? throw new InvalidOperationException("Gather fixture could not reserve the actual participant.");
            try
            {
                clock.Set(gather.PreparationTenths / 10d + .1);
                Require(world.AdvanceGather(lease, out var waiting, out var reason) is null
                    && waiting == original && reason == $"gather-{reserved}-busy-map-reservation"
                    && world.IsSameGather(lease, target.ActorId, gather.SkillId)
                    && world.Snapshot().Actors.Single(a => a.ActorId == target.ActorId).CurrentHp == target.CurrentHp
                    && world.ReadBiologyDeathNotifications().Count == 0,
                    $"A {reserved} reservation consumed, replaced or completed the original gather plan.");
                Require(world.ObservePlayerMovement(unrelated, new(target.Position.X + 1, target.Position.Y)) is { Accepted: true },
                    "A frozen gather participant blocked unrelated role movement.");
            }
            finally { hold.AbortBeforeCommit(); }
            var resumed = world.AdvanceGather(lease, out var completed, out var completionReason);
            Require(resumed == true && completed == original && world.AdvanceGather(lease, out _, out _) is null
                && world.ReadBiologyDeaths().Count == 1,
                $"The original gather did not resume exactly once after its {reserved} reservation released: result={resumed}, reason={completionReason}.");
            // The current death cleanup profile has its own notification-ready
            // deadline; a committed death does not imply that deadline elapsed.
            clock.Set(gather.PreparationTenths / 10d + 1);
            Require(world.ReadBiologyDeathNotifications().Count == 1,
                "The resumed gather did not publish its one ordinary ready death notification.");
        }
        foreach (var interruption in new[] { "move-return", "damage-heal", "competing", "detach" })
        {
            var clock = new Clock(); var world = ZoneSceneRuntime.CreateSharedScene(map with { Biology = [gatherSource] }, clock).World;
            var target = world.Snapshot().Actors.First(a => a.Kind == SceneActorKind.Biology);
            var lease = world.RegisterPlayer(11, 11, target.Position, 100, 100);
            Require(world.TryBeginGather(lease, target.ActorId, gather, 1.5f, out _, out _), "Interruption fixture could not prepare.");
            if (interruption == "move-return")
            { world.MovePlayer(lease, new(target.Position.X + 1, target.Position.Y)); world.MovePlayer(lease, target.Position); }
            if (interruption == "damage-heal")
            {
                world.TryCommitPlayerHealth(lease, _ => new ScenePersistedHealth<int>(0, 90, 100), out _);
                world.TryCommitPlayerHealth(lease, _ => new ScenePersistedHealth<int>(0, 100, 100), out _);
            }
            if (interruption == "competing")
            {
                var other = world.RegisterPlayer(12, 12, target.Position, 100, 100);
                Require(world.TryBeginGather(other, target.ActorId, gather, 1.5f, out _, out _), "Competing source was refused prematurely.");
                clock.Set(gather.PreparationTenths / 10d);
                Require(world.AdvanceGather(other, out _, out _) == true, "Competing winner did not finish.");
            }
            if (interruption == "detach") world.DetachPlayer(lease);
            clock.Set(gather.PreparationTenths / 10d + .1);
            Require(world.AdvanceGather(lease, out _, out _) == (interruption == "detach" ? null : false),
                $"Gather interruption lost: {interruption}");
        }
        var ordinarySource = map.Biology.First(p => LocalSceneInteraction.FromDefinition(p.Definition).Type == 5);
        var ordinary = ZoneSceneRuntime.CreateSharedScene(map with { Biology = [ordinarySource] }).World;
        var enemy = ordinary.Snapshot().Actors.First(a => a.Kind == SceneActorKind.Biology);
        var player = ordinary.RegisterPlayer(11, 11, enemy.Position, 100, 100);
        Require(!ordinary.TryBeginGather(player, enemy.ActorId, gather, 1.5f, out _, out _), "Gather admitted an ordinary monster.");
        Console.WriteLine($"VERIFIED gather: {sources.Length} current map2 collectible generators x {skills.Definitions.Count} built-in variants = {cases} lifecycle cases; source/target reservation preserves fixed plan and independent movement, exact resume, equality, duplicate, replenishment, move-return, damage-heal, competing source, detach and ordinary target refusal.");
        return Task.CompletedTask;
    }
    private sealed class Clock : TimeProvider
    {
        private long ticks;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => ticks;
        public void Set(double seconds) => ticks = TimeSpan.FromSeconds(seconds).Ticks;
    }
    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
}
