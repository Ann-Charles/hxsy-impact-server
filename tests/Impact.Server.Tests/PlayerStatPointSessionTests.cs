using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;
using Microsoft.Data.Sqlite;

internal static partial class PlayerTargetSkillSessionTests
{
    internal static async Task VerifyStatPoints()
    {
        var resources = new ClientResourceCatalog(Canonical, GameHash, IndexHash);
        var map = new ClientSceneCatalog(Canonical, GameHash, IndexHash).GetMap(2)!;
        using var directory = new SqliteTestDirectory("stat-point-session");
        var f = new Fixture(resources, map, true, classMask: 1u << 20, testWeapon: 110196,
            databasePath: Path.Combine(directory.Path, "business.db"));
        var xp = new CharacterExperienceStore(new(resources), new(resources, f.Inventory.GetDefinition, new(resources)),
            new ClientMainWeaponStrengtheningAdapter(resources, f.Inventory.GetDefinition));
        var store = new CharacterStatPointStore(f.DatabasePath, new(resources), resources, f.WeaponResources);
        await using (var wire = await Transport.Open(f, statPoints: store))
        {
            Require((await wire.Enter()).Count(p => Id(p) == PlayerStatPointPackets.StateMessage) == 2,
                "Login omitted one independent point side.");
            await wire.CommitProgress((_, active) =>
            {
                using var db = new SqliteConnection($"Data Source={f.DatabasePath};Pooling=False"); db.Open();
                using var tx = db.BeginTransaction();
                var after = xp.SetLevelInTransaction(db, tx, f.Character.Id, 4, new(active, 0, 0, 0, 0, 0));
                wire.ValidateProgressProfile(after); tx.Commit();
                return new ScenePersistedHealth<bool>(true, after.CurrentHp, after.MaxHp, after);
            }, _ => [], progressPublisher: true);
            var level = await wire.Drain();
            Require(level.Any(p => p.SequenceEqual(PlayerStatPointPackets.State(new(3, 0), 0))),
                "Shared progress publisher omitted the newly earned balance.");
            var before = f.Progress.GetOrCreate(f.Character);
            await wire.Request(new PacketWriter(PlayerStatPointPackets.AllocateRequest).Byte(0).Byte(3).Byte(0).Byte(0).Build());
            var allocated = await wire.Drain(); var after = f.Progress.GetOrCreate(f.Character);
            Require(after.StatPoints.Damage == 3 && after.DerivedField72 > before.DerivedField72
                && allocated.Any(p => p.SequenceEqual(PlayerStatPointPackets.State(after.StatPoints, 0)))
                && f.World.Snapshot().Actors.Single(a => a.Kind == SceneActorKind.Player).OffensiveCache!.WeaponDamage1Raw == after.DerivedField72,
                "Allocation did not publish and rebuild the authoritative combat cache.");
            await wire.Request(new PacketWriter(PlayerStatPointPackets.AllocateRequest).Byte(0).Byte(3).Byte(0).Byte(0).Build());
            var rejected = await wire.Drain();
            Require(rejected.Any(p => Id(p) == RequestFailurePackets.FailureMessage)
                && rejected.Count(p => Id(p) == PlayerStatPointPackets.StateMessage) == 2
                && f.Progress.GetOrCreate(f.Character).StatPoints == after.StatPoints,
                "Over-budget replay changed persisted points or failed to restore both client previews.");
            await wire.Request(new PacketWriter(PlayerStatPointPackets.ResetRequest).Byte(0).Build());
            var reset = await wire.Drain();
            Require(reset.Any(p => Id(p) == CurrencyPackets.BalanceMessage)
                && f.Progress.GetOrCreate(f.Character).DerivedField72 == before.DerivedField72,
                "Native reset omitted atomic currency/attribute synchronization.");
            await wire.Request(new PacketWriter(PlayerStatPointPackets.AllocateRequest).Byte(0).Byte(1).Byte(1).Byte(1).Build());
            await wire.Drain();
        }
        var retained = f.Progress.GetOrCreate(f.Character);
        await using (var reconnect = await Transport.Open(f, statPoints: store))
        {
            var packets = await reconnect.Enter();
            Require(packets.Any(p => p.SequenceEqual(PlayerStatPointPackets.State(retained.StatPoints, 0)))
                && f.Progress.GetOrCreate(f.Character).StatPoints == retained.StatPoints
                && f.Progress.GetOrCreate(f.Character).DerivedField72 == retained.DerivedField72,
                "Reconnect lost allocation or applied the point contribution twice.");
            await reconnect.CommitProgress((_, active) =>
            {
                using var db = new SqliteConnection($"Data Source={f.DatabasePath};Pooling=False"); db.Open();
                using var tx = db.BeginTransaction();
                var after = xp.SetLevelInTransaction(db, tx, f.Character.Id, 10, new(active, 0, 0, 0, 0, 0));
                reconnect.ValidateProgressProfile(after); tx.Commit();
                return new ScenePersistedHealth<bool>(true, after.CurrentHp, after.MaxHp, after);
            }, _ => [], progressPublisher: true);
            await reconnect.Drain();
            var beforeHp = f.Progress.GetOrCreate(f.Character);
            await reconnect.Request(new PacketWriter(PlayerStatPointPackets.AllocateRequest).Byte(1).Byte(1).Byte(0).Byte(0).Build());
            await reconnect.Drain();
            var hpAllocated = f.Progress.GetOrCreate(f.Character);
            Require(hpAllocated.MaxHp > beforeHp.MaxHp && hpAllocated.CurrentHp == beforeHp.CurrentHp,
                "Live HP allocation healed the character.");
            await reconnect.CommitProgress((actor, _) =>
            {
                var healed = new GmHealthStore(f.DatabasePath).Set(f.Character.AccountId, f.Character.Id,
                    actor.CurrentHp, actor.MaxHp, actor.MaxHp).Result;
                return new ScenePersistedHealth<bool>(true, healed.CurrentHp, healed.MaxHp, healed);
            }, _ => []);
            await reconnect.Refresh(); await reconnect.Drain();
            var full = f.Progress.GetOrCreate(f.Character);
            await reconnect.Request(new PacketWriter(PlayerStatPointPackets.ResetRequest).Byte(1).Build());
            var hpResetPackets = await reconnect.Drain(); var hpReset = f.Progress.GetOrCreate(f.Character);
            Require(hpReset.CurrentHp == hpReset.MaxHp && hpReset.CurrentHp < full.CurrentHp
                && hpResetPackets.Any(p => p.SequenceEqual(ActorStatePackets.CurrentHpDelta((uint)f.Character.Id,
                    checked((int)hpReset.CurrentHp - (int)full.CurrentHp)))),
                "Live HP reset omitted its authoritative health clamp delta.");
        }
        directory.Complete();
    }
}
