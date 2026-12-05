using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;
using Microsoft.Data.Sqlite;

internal static partial class PlayerTargetSkillSessionTests
{
    public static async Task VerifyHolySwordHeldInput()
    {
        var resources = new ClientResourceCatalog(Canonical, GameHash, IndexHash);
        var weapon = resources.GetAll("C_Item.ini").Where(r => r.ClientId is not null && r.Fields[8] == "19"
            && r.Fields[9] == "9" && r.Fields[13] is "" or "0" or "1" && r.Fields[68] == "4096"
            && r.Fields[15] is "" or "0" && r.Fields[16] is "" or "0").OrderBy(r => r.ClientId).First().ClientId!.Value;
        var map = new ClientSceneCatalog(Canonical, GameHash, IndexHash).GetMap(2)!;
        map = map with { Collision = new(new(0, 0, 896, 896, 0x40, new byte[896 * 896])) };
        var f = new Fixture(resources, map, equip: true, classMask: 4096, testWeapon: weapon,
            targetMaxHp: 50000, qualifyNoRoute: true, targetOffsetX: 8);
        await using var wire = await Transport.Open(f); await wire.Enter();
        var adapter = new ClientMainWeaponStrengtheningAdapter(resources, f.Inventory.GetDefinition);
        var xp = new CharacterExperienceStore(new(resources),
            new(resources, f.Inventory.GetDefinition, new ClientMainWeaponCatalog(resources)), adapter);
        await wire.CommitProgress((_, _) =>
        {
            using var db = new SqliteConnection($"Data Source={f.DatabasePath};Pooling=False"); db.Open();
            using var tx = db.BeginTransaction(); var profile = xp.SetLevelInTransaction(db, tx, f.Character.Id, 30);
            wire.ValidateProgressProfile(profile); tx.Commit();
            return new ScenePersistedHealth<CharacterInitialProfile>(profile, profile.CurrentHp, profile.MaxHp, profile);
        }, _ => [], progressPublisher: true);
        await wire.Drain();
        f.Clock.AdvanceTo(TimeSpan.FromSeconds(20));
        await wire.Skill(52603, f.TargetActorId, 0); var packets = await wire.Drain();
        var charge = f.World.Snapshot().PlayerSkillEvents!.Last().Plan;
        Require(charge.Profile.ConsumesHolySword && charge.Profile.EarlyReleaseFallbackQualified
            && f.World.PlayerHolySwordFull(charge.Source)
            && packets.Any(p => Id(p) == SkillCastPackets.StartMessage)
            && packets.All(p => Id(p) != SkillCastPackets.ActionMessage), "Charging spent energy or attacked before the hold decision.");
        f.Clock.AdvanceTo(charge.StartedAt + TimeSpan.FromMilliseconds(25));
        await wire.Request(new PacketWriter(CombatRequests.ReleasePreparationMessage).Build());
        packets = await wire.Drain();
        var normal = f.World.Snapshot().PlayerSkillEvents!.Last(e => e.Kind == SceneOrdinaryCombatEventKind.Started).Plan;
        Require(normal.Profile.Definition.SkillId == 52603 && !normal.Profile.ConsumesHolySword
            && normal.Profile.Preparation is null && f.World.PlayerHolySwordFull(normal.Source)
            && packets.All(p => Id(p) != 63186)
            && packets.Any(p => p.SequenceEqual(SkillCastPackets.TargetAction(normal.CastId, normal.TargetActorId,
                52603, (uint)normal.Profile.CooldownTenths, normal.SourcePosition, normal.Profile.Definition.AnimationSelector))),
            "Native short release did not transfer to the normal sword action while retaining full energy.");
        foreach (var offset in normal.Profile.HitOffsets)
        { f.Clock.AdvanceTo(normal.StartedAt + offset); f.World.DispatchPlayerTargetSkills(); await wire.Refresh(); await wire.Drain(); }
        Require(f.World.Snapshot().PlayerSkillEvents!.All(e => e.Kind != SceneOrdinaryCombatEventKind.CutCommitted
            || e.Plan.CastId != charge.CastId) && wire.Wear.Calls == 1, "Cancelled burst hit later or short release wore equipment twice.");
        f.Clock.AdvanceTo(f.World.Snapshot().Elapsed + TimeSpan.FromSeconds(20));
        await wire.Skill(52603, f.TargetActorId, 0); await wire.Drain();
        var held = f.World.Snapshot().PlayerSkillEvents!.Last().Plan;
        f.Clock.AdvanceTo(held.StartedAt + TimeSpan.FromMilliseconds(held.Profile.Preparation!.Tenths * 100L));
        f.World.DispatchPlayerTargetSkills(); await wire.Refresh(); packets = await wire.Drain();
        Require(f.World.Snapshot().PlayerHolySword.Single(s => s.Lease == held.Source).Value == 0
            && packets.Any(p => p.SequenceEqual(SkillCastPackets.TargetAction(held.CastId, held.TargetActorId,
                held.Profile.Definition.SkillId, (uint)held.Profile.CooldownTenths, held.SourcePosition,
                held.Profile.Definition.AnimationSelector))) && packets.All(p => Id(p) != 63186),
            "Completed hold did not spend once and publish its sword animation without an interrupt.");
        var sequence = f.World.Snapshot().LastPlayerSkillSequence;
        await wire.Request(new PacketWriter(CombatRequests.ReleasePreparationMessage).Build()); await wire.Drain();
        Require(f.World.Snapshot().LastPlayerSkillSequence == sequence, "Late release cancelled or duplicated a completed burst.");
        foreach (var offset in held.Profile.HitOffsets)
        { f.Clock.AdvanceTo(held.StartedAt + offset); f.World.DispatchPlayerTargetSkills(); await wire.Refresh(); await wire.Drain(); }
        Require(wire.Wear.Calls == 2 && f.World.ReadPlayerTargetSkillFaults().Count == 0,
            "Held burst lost its damage or consumed wear per cut.");
    }
}
