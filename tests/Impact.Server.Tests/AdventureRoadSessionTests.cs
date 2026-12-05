using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;
using Microsoft.Data.Sqlite;

internal static partial class PlayerTargetSkillSessionTests
{
    internal static async Task VerifyAdventureRoad()
    {
        var resources = new ClientResourceCatalog(Canonical, GameHash, IndexHash);
        var map = new ClientSceneCatalog(Canonical, GameHash, IndexHash).GetMap(2)!;
        using var directory = new SqliteTestDirectory("road-session");
        var f = new Fixture(resources, map, true, classMask: 1u << 20, testWeapon: 110196, targetMaxHp: 10000,
            databasePath: Path.Combine(directory.Path, "business.db"));
        var xp = new CharacterExperienceStore(new(resources), new(resources, f.Inventory.GetDefinition, new(resources)),
            new ClientMainWeaponStrengtheningAdapter(resources, f.Inventory.GetDefinition));
        var services = new AdventureRoadServices(new(f.DatabasePath, new(resources, new(resources)), f.WeaponResources), new(resources));
        await using (var wire = await Transport.Open(f, adventureRoad: services))
        {
            var initial = await wire.Enter();
            Require(initial.Single(p => Id(p) == 52112).SequenceEqual(AdventureRoadPackets.State([])), "Below-level road initialized open.");
            await wire.CommitProgress((_, active) =>
            {
                using var db = new SqliteConnection($"Data Source={f.DatabasePath};Pooling=False"); db.Open();
                using var tx = db.BeginTransaction();
                var after = xp.SetLevelInTransaction(db, tx, f.Character.Id, 4, new(active, 0, 0, 0, 0, 0));
                wire.ValidateProgressProfile(after); tx.Commit();
                return new ScenePersistedHealth<bool>(true, after.CurrentHp, after.MaxHp, after);
            }, _ => [], progressPublisher: true);
            var opened = await wire.Drain();
            Require(opened.Any(p => p.SequenceEqual(AdventureRoadPackets.State([40]))), "Upgrade did not publish opening through shared progress exit.");
            var before = f.Progress.GetOrCreate(f.Character);
            await VerifyRoadCenterCombat(f, wire);
            await wire.Request(new PacketWriter(56332).U16(1).U32(31).Build());
            var rejected = await wire.Drain();
            Require(rejected.Any(p => Id(p) == RequestFailurePackets.FailureMessage)
                && rejected.Any(p => p.SequenceEqual(AdventureRoadPackets.State([40])))
                && f.Progress.GetOrCreate(f.Character).AdventureRoadNodes.Count == 1,
                "Unsupported passive consumed a point or left client preview selected.");
            await wire.Request(new PacketWriter(56332).U16(1).U32(41).Build());
            var learned = await wire.Drain();
            var after = f.Progress.GetOrCreate(f.Character);
            VerifyCentralPackets(learned, after, f.Skills, 7);
            Require(learned.Any(p => p.SequenceEqual(AdventureRoadPackets.State([40, 41])))
                && after.DerivedField72 > before.DerivedField72 && f.World.Snapshot().Actors.Single(a => a.Kind == SceneActorKind.Player)
                    .OffensiveCache!.WeaponDamage1Raw == after.DerivedField72, "Live road learning did not update persisted and scene combat caches.");
            var frame = f.World.Snapshot().Actors.Single(a => a.Kind == SceneActorKind.Player).Attributes!;
            Require(frame.Channels["basic.rate.attack"].Sources.Any(s => s.Source.Kind == AttributeSourceKind.Passive
                && s.Source.Instance == "adventure-road/1048576/41"), "Published factory exit lost the passive source identity.");
            await wire.Request(new PacketWriter(56332).U16(1).U32(41).Build());
            Require((await wire.Drain()).Count == 1 && f.Progress.GetOrCreate(f.Character).DerivedField72 == after.DerivedField72,
                "Encrypted duplicate learning changed attributes or spent more points.");
            await wire.Request(new PacketWriter(5233).Build());
            var reset = await wire.Drain();
            Require(reset.Any(p => Id(p) == CurrencyPackets.BalanceMessage)
                && reset.Any(p => p.SequenceEqual(AdventureRoadPackets.State([40])))
                && f.Progress.GetOrCreate(f.Character).DerivedField72 == before.DerivedField72,
                "Reset omitted currency, full state or passive removal.");
            await wire.Request(new PacketWriter(56332).U16(1).U32(41).Build()); await wire.Drain();
        }
        await using (var reconnect = await Transport.Open(f, adventureRoad: services))
        {
            var packets = await reconnect.Enter();
            VerifyCentralPackets(packets, f.Progress.GetOrCreate(f.Character), f.Skills, 7);
            Require(packets.Any(p => p.SequenceEqual(AdventureRoadPackets.State([40, 41])))
                && f.Progress.GetOrCreate(f.Character).AdventureRoadNodes.Count == 2,
                "Reconnect lost full road selections.");
            await reconnect.CommitProgress((_, active) =>
            {
                using var db = new SqliteConnection($"Data Source={f.DatabasePath};Pooling=False"); db.Open();
                using var tx = db.BeginTransaction();
                var after = xp.SetLevelInTransaction(db, tx, f.Character.Id, 6, new(active, 0, 0, 0, 0, 0));
                reconnect.ValidateProgressProfile(after); tx.Commit();
                return new ScenePersistedHealth<bool>(true, after.CurrentHp, after.MaxHp, after);
            }, _ => [], progressPublisher: true);
            await reconnect.Drain();
            await reconnect.Request(new PacketWriter(56332).U16(1).U32(49).Build()); await reconnect.Drain();
            // Heal through the existing authoritative scene/store contract, then
            // reset a max-HP passive. Its clamp must reach the shared HP publisher.
            await reconnect.CommitProgress((actor, _) =>
            {
                var healed = new GmHealthStore(f.DatabasePath).Set(f.Character.AccountId, f.Character.Id,
                    actor.CurrentHp, actor.MaxHp, actor.MaxHp).Result;
                return new ScenePersistedHealth<bool>(true, healed.CurrentHp, healed.MaxHp, healed);
            }, _ => []);
            await reconnect.Refresh(); await reconnect.Drain();
            var full = f.Progress.GetOrCreate(f.Character);
            await reconnect.Request(new PacketWriter(5233).Build());
            var reset = await reconnect.Drain();
            var afterReset = f.Progress.GetOrCreate(f.Character);
            Require(afterReset.CurrentHp == afterReset.MaxHp && afterReset.CurrentHp < full.CurrentHp
                && reset.Any(p => p.SequenceEqual(ActorStatePackets.CurrentHpDelta((uint)f.Character.Id,
                    checked((int)afterReset.CurrentHp - (int)full.CurrentHp)))), "HP passive reset omitted the authoritative clamp delta.");
            var passiveSources = f.World.Snapshot().Actors.Single(a => a.Kind == SceneActorKind.Player).Attributes!.Totals
                .SelectMany(t => t.Sources).Where(s => s.Source.Kind == AttributeSourceKind.Passive)
                .Select(s => s.Source.Instance).Distinct().ToArray();
            Require(passiveSources.Length == 1 && passiveSources[0] == "adventure-road/1048576/40",
                "Reset lost the permanent center or left learned road sources in the battle snapshot.");
        }
        directory.Complete();
    }

    private static async Task VerifyRoadCenterCombat(Fixture f, Transport wire)
    {
        var source = f.World.Snapshot().Actors.Single(a => a.Kind == SceneActorKind.Player).Attributes!;
        Require(source.Channels["combat.damage.physical.0"].Sources.Any(s => s.EffectId == 52360),
            "The current source cannon center did not publish its physical damage channel.");
        foreach (var skill in new ushort[] { 52333, 52334 })
        {
            await wire.Skill(skill, f.TargetActorId); await wire.Drain();
            var plan = f.World.Snapshot().PlayerSkillEvents!.Last(e => e.Kind == SceneOrdinaryCombatEventKind.Started).Plan;
            for (var i = 0; i < plan.Profile.HitOffsets.Count; i++)
            {
                f.Clock.AdvanceTo(plan.StartedAt + plan.Profile.HitOffsets[i]);
                Require(f.World.DispatchPlayerTargetSkills() > 0,
                    "Road center aborted source cannon: " + string.Join(';', f.World.ReadPlayerTargetSkillFaults().Select(v => v.Reason)));
                await wire.Refresh();
                Require((await wire.Drain()).Any(p => Id(p) == SkillResultPackets.Message),
                    "A current road center skill lost a native damage result.");
            }
            f.Clock.AdvanceTo(plan.StartedAt + TimeSpan.FromSeconds(6));
            await wire.Refresh(); await wire.Drain();
        }
        await wire.Ordinary(f.TargetActorId); var ordinary = await wire.Drain();
        Require(ordinary.All(p => Id(p) != RequestFailurePackets.FailureMessage)
            && f.World.Snapshot().PlayerOrdinaryEvents!.Any(e => e.Kind == SceneOrdinaryCombatEventKind.Started),
            "Road center ordinary attack failed or closed the connection.");
        f.Clock.AdvanceTo(f.World.Snapshot().Elapsed + TimeSpan.FromSeconds(3));
        f.World.DispatchPlayerOrdinaryCombat();
        f.World.CancelPlayerOrdinaryAttack(f.World.Snapshot().PlayerSkillEvents!.Last().Plan.Source);
        await wire.Refresh(); await wire.Drain();
        Console.WriteLine("Formal level4 source cannon road center: both four-hit skills then ordinary attack on same connection PASS.");
    }

    private static void VerifyCentralPackets(IReadOnlyList<byte[]> packets, CharacterInitialProfile profile,
        ClientSkillCatalog skills, ushort effective)
    {
        foreach (var key in new ushort[] { 1096, 1098 })
            Require(packets.Any(p => Id(p) == 57191 && BitConverter.ToUInt16(p, 6) == key
                && BitConverter.ToSingle(p, 8) == 25), "Center target-element rate was not sent to the native panel.");
        var values = new Dictionary<ushort, ushort>();
        foreach (var packet in packets.Where(p => Id(p) == 61419))
            for (int offset = 4; offset < packet.Length; offset += 4)
                values[BitConverter.ToUInt16(packet, offset)] = BitConverter.ToUInt16(packet, offset + 2);
        var ordinary = skills.GetLevelAbilities(profile)
            .Where(s => skills.GetByClientId(s.SkillId)?.ClassMask == profile.ClassMask).ToArray();
        Require(ordinary.Length != 0 && ordinary.All(s => s.RawValue == profile.Level
            && values.GetValueOrDefault(s.SkillId) == effective),
            "Skill wire view lost the central bonus or persisted it in the base level.");
    }
}
