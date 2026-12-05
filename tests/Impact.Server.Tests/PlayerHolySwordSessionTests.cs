using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;
using Microsoft.Data.Sqlite;

internal static partial class PlayerTargetSkillSessionTests
{
    public static Task VerifyHolySwordTargetedSkills() => VerifyHolySword(false);
    public static Task VerifyHolySwordBurstSkills() => VerifyHolySword(true);
    public static Task VerifyHolySwordAdvancedSkills() => VerifyHolySword(false, true);
    public static Task VerifyHolySwordAdvancedBurstSkills() => VerifyHolySword(true, true);
    public static Task VerifyHolySwordPeriodicBuffDisplay() => VerifyHolySword(true, onlySkill: 52606);
    public static Task VerifyHolySwordGroundFields() => VerifyHolySword(true, onlySkill: 52605);
    public static async Task VerifyHolySwordCenteredAndChain()
    {
        foreach (var burst in new[] { false, true })
        {
            await VerifyHolySword(burst, onlySkill: 52604);
            await VerifyHolySword(burst, onlySkill: 52606);
            await VerifyHolySword(burst, onlySkill: 52607, verifyChain: true);
        }
    }
    public static async Task VerifyHolySwordLeap()
    {
        await VerifyHolySword(false, onlySkill: 52603, verifyMovement: true);
        await VerifyHolySword(true, onlySkill: 52603, verifyMovement: true);
    }
    public static async Task VerifyHolySwordResourceLifecycle()
    {
        var resources = new ClientResourceCatalog(Canonical, GameHash, IndexHash);
        var weapon = resources.GetAll("C_Item.ini").Where(r => r.ClientId is not null && r.Fields[8] == "19"
            && r.Fields[9] == "9" && r.Fields[13] is "" or "0" or "1" && r.Fields[68] == "4096"
            && r.Fields[15] is "" or "0" && r.Fields[16] is "" or "0").OrderBy(r => r.ClientId).First().ClientId!.Value;
        var f = new Fixture(resources, new ClientSceneCatalog(Canonical, GameHash, IndexHash).GetMap(2)!,
            equip: true, classMask: 4096, testWeapon: weapon, qualifyNoRoute: true);
        await using (var wire = await Transport.Open(f))
        {
            await wire.Enter();
            var owner = f.World.Snapshot().PlayerHolySword.Single();
            Require(owner.Value == 0, "Holy Sword new lease inherited charge.");
            f.Clock.AdvanceTo(TimeSpan.FromSeconds(.5)); await wire.Refresh();
            var packets = await wire.Drain();
            int step = new ClientSpellVariableCatalog(resources).HolySwordChargeStep;
            Require(f.World.Snapshot().PlayerHolySword.Single().Value == step
                && packets.Any(p => p.SequenceEqual(CharacterResourcePackets.HolySword(step))), "Holy Sword tick or native meter publication failed.");
            f.Clock.AdvanceTo(TimeSpan.FromSeconds(20)); await wire.Refresh(); await wire.Drain();
            Require(f.World.PlayerHolySwordFull(owner.Lease), "Holy Sword meter did not cap at full.");
            Require(f.World.TryChangePlayerHealth(owner.Lease, _ => 0, out _),
                "Holy Sword death fixture failed.");
            await wire.Refresh(); packets = await wire.Drain();
            Require(f.World.Snapshot().PlayerHolySword.Single().Value == 0
                && packets.Any(p => p.SequenceEqual(CharacterResourcePackets.HolySword(0))), "Holy Sword death retained charge.");
            f.Clock.AdvanceTo(TimeSpan.FromSeconds(30));
            Require(f.World.Snapshot().PlayerHolySword.Single().Value == 0, "Dead Holy Sword accumulated charge.");
        }
        await using var reconnect = await Transport.Open(f); await reconnect.Enter();
        Require(f.World.Snapshot().PlayerHolySword.Single().Value == 0, "Holy Sword reconnect retained retired charge.");
    }
    private static async Task VerifyHolySword(bool burst, bool advanced = false, ushort? onlySkill = null, bool verifyMovement = false, bool verifyChain = false)
    {
        var resources = new ClientResourceCatalog(Canonical, GameHash, IndexHash);
        var weapon = resources.GetAll("C_Item.ini").Where(r => r.ClientId is not null
            && r.Fields[8] == "19" && r.Fields[9] == "9" && r.Fields[13] is "" or "0" or "1"
            && r.Fields[68] == "4096" && r.Fields[15] is "" or "0" && r.Fields[16] is "" or "0")
            .OrderBy(r => r.ClientId).First().ClientId!.Value;
        var map = new ClientSceneCatalog(Canonical, GameHash, IndexHash).GetMap(2)!;
        if (verifyMovement) map = map with { Collision = new(new(0, 0, 896, 896, 0x40, new byte[896 * 896])) };
        foreach (ushort skill in advanced ? new ushort[] { 52890, 52892, 52894, 52896, 52899, 52902, 52905, 52907, 52909 }
            : new ushort[] { 52601, 52602, 52603, 52604, 52605, 52606, 52607, 52608, 52609, 52610 })
        {
            if (onlySkill is { } selectedSkill && skill != selectedSkill) continue;
            if (burst && skill == 52608) continue;
            var f = new Fixture(resources, map, equip: true, classMask: 4096, testWeapon: weapon,
                targetMaxHp: 50000, qualifyNoRoute: true, castItem: skill == 52608 ? 15978u : null,
                targetOffsetX: verifyMovement ? 8 : 1, sweepTargets: verifyChain, chainTargets: verifyChain);
            await using var wire = await Transport.Open(f); await wire.Enter();
            var adapter = new ClientMainWeaponStrengtheningAdapter(resources, f.Inventory.GetDefinition);
            var xp = new CharacterExperienceStore(new(resources),
                new(resources, f.Inventory.GetDefinition, new ClientMainWeaponCatalog(resources)), adapter);
            await wire.CommitProgress((_, _) =>
            {
                using var db = new SqliteConnection($"Data Source={f.DatabasePath};Pooling=False"); db.Open();
                using var tx = db.BeginTransaction();
                var profile = xp.SetLevelInTransaction(db, tx, f.Character.Id, 30);
                wire.ValidateProgressProfile(profile); tx.Commit();
                return new ScenePersistedHealth<CharacterInitialProfile>(profile, profile.CurrentHp, profile.MaxHp, profile);
            }, _ => [], progressPublisher: true);
            await wire.Drain();
            if (advanced || skill is 52609 or 52610) wire.SetRegisteredValues(new Dictionary<ushort, ushort> { [skill] = 1 });
            for (int repeat = 0; repeat < 2; repeat++)
            {
                var hp = TargetActor(f).CurrentHp;
                var chainHp = verifyChain ? f.World.Snapshot().Actors.Where(a => a.Kind == SceneActorKind.Biology)
                    .ToDictionary(a => a.ActorId, a => a.CurrentHp) : null;
                var beforePosition = f.World.Snapshot().Actors.Single(a => a.ActorId == f.Character.Id).Position;
                var movementSequence = f.World.Snapshot().LastWorldEffectSequence;
                if (burst) f.Clock.AdvanceTo(f.World.Snapshot().Elapsed + TimeSpan.FromSeconds(20));
                if (burst && skill == 52606)
                {
                    var lease = f.World.Snapshot().PlayerHolySword.Single().Lease;
                    Require(f.World.TryChangePlayerHealth(lease, a => a.MaxHp / 2, out _),
                        "Holy Sword healing fixture failed.");
                }
                bool centered = resources.GetByClientId("C_Spell.ini", skill).Single().Fields[32] is "0" or "1" or "3";
                if (centered) await wire.CenteredSkill(skill, burst ? (ushort)0 : (ushort)1);
                else await wire.Skill(skill, f.TargetActorId, burst ? (ushort)0 : (ushort)1);
                var packets = await wire.Drain();
                var castPackets = new List<byte[]>(packets);
                var plan = f.World.Snapshot().PlayerSkillEvents!.Last(e => e.Kind is
                    SceneOrdinaryCombatEventKind.Started or SceneOrdinaryCombatEventKind.Preparing).Plan;
                var actionMessage = SkillCastPackets.ActionMessage;
                Require(plan.Profile.ConsumesHolySword == burst, "Holy Sword meter did not select its owned variant.");
                if (burst)
                {
                    var preparation = plan.Profile.Preparation ?? throw new Exception("Holy Sword burst lost its preparation.");
                    Require(preparation.SkillId == skill && preparation.Tenths > 0
                        && packets.Any(p => p.SequenceEqual(SkillCastPackets.Preparation(skill,
                            (uint)preparation.Tenths, plan.TargetActorId, playPreparationAction: true)))
                        && packets.All(p => Id(p) != SkillCastPackets.ActionMessage), $"Holy Sword {skill} skipped native charging.");
                    f.Clock.AdvanceTo(plan.StartedAt + TimeSpan.FromMilliseconds(preparation.Tenths * 100L) - TimeSpan.FromTicks(1));
                    Require(f.World.DispatchPlayerTargetSkills() == 0 && TargetActor(f).CurrentHp == hp,
                        $"Holy Sword {skill} damaged before charging completed.");
                    f.Clock.AdvanceTo(plan.StartedAt + TimeSpan.FromMilliseconds(preparation.Tenths * 100L));
                    f.World.DispatchPlayerTargetSkills(); await wire.Refresh(); packets = await wire.Drain();
                    castPackets.AddRange(packets);
                    var actionIndex = Array.FindIndex(packets.ToArray(), p => Id(p) == actionMessage);
                    Require(actionIndex >= 0 && packets.All(p => Id(p) is not (63186 or SkillCastPackets.StartMessage))
                        && (TargetActor(f).CurrentHp == hp || plan.Profile.HitOffsets[0] == TimeSpan.FromMilliseconds(preparation.Tenths * 100L)),
                        $"Holy Sword {skill} did not end charging before its action/impact.");
                }
                else Require(plan.Profile.Preparation is null && packets.Any(p => Id(p) == actionMessage),
                    $"Holy Sword {skill} did not start its normal instant action.");
                for (int i = 0; i < plan.Profile.HitOffsets.Count; i++)
                {
                    f.Clock.AdvanceTo(plan.StartedAt + plan.Profile.HitOffsets[i]);
                    f.World.DispatchPlayerTargetSkills(); await wire.Refresh(); packets = await wire.Drain();
                    castPackets.AddRange(packets);
                }
                if (verifyMovement)
                {
                    var own = new CombatEffectEntity(plan.Source.ActorId, plan.Source.Token);
                    var move = f.World.Snapshot().WorldEffectEvents!.Where(e => e.Sequence > movementSequence
                        && e.Source == own && e.Owner == own && e.FloatDuration is null).Single();
                    var afterPosition = f.World.Snapshot().Actors.Single(a => a.ActorId == f.Character.Id).Position;
                    Require(move.Action == 108 && afterPosition == move.Position && afterPosition != beforePosition
                        && LocalScenePatrolPosition.DistanceSquared(afterPosition, TargetActor(f).Position)
                            < LocalScenePatrolPosition.DistanceSquared(beforePosition, TargetActor(f).Position)
                        && castPackets.Count(p => p.SequenceEqual(WorldEffectPackets.FromEvent(move, f.World.Snapshot().Elapsed))) == 1,
                        "Canonical Holy Sword leap did not move/land toward its target and send exactly one matching native displacement.");
                    var moveIndex = castPackets.FindIndex(p => p.SequenceEqual(WorldEffectPackets.FromEvent(move, f.World.Snapshot().Elapsed)));
                    var swordIndex = castPackets.FindIndex(p => Id(p) == SkillCastPackets.ActionMessage);
                    Require(move.PlayerSkillCastId == plan.CastId && move.MovementStartAction is null && move.MovementEndAction is null
                        && moveIndex >= 0 && swordIndex > moveIndex,
                        "Leap must publish displacement before its canonical sword action, without guessed model overrides.");
                }
                Require((skill is 52606 or 52608 || TargetActor(f).CurrentHp < hp) && f.World.ReadPlayerTargetSkillFaults().Count == 0,
                    $"Holy Sword {skill} lost damage: " + string.Join(';', f.World.ReadPlayerTargetSkillFaults().Select(e => e.Reason)));
                if (verifyChain)
                {
                    for (var tick = 0; tick < 32; tick++)
                    {
                        f.Clock.AdvanceTo(f.World.Snapshot().Elapsed + TimeSpan.FromMilliseconds(100));
                        f.World.DispatchPlayerTargetSkills(); await wire.Refresh(); castPackets.AddRange(await wire.Drain());
                    }
                    var starts = f.World.Snapshot().PlayerSkillEvents!.Where(e => e.Kind == SceneOrdinaryCombatEventKind.Started
                        && e.Plan.CastId == plan.CastId).Select(e => e.Plan).ToArray();
                    Require(starts.All(p => p.Profile.Area is { Radius: 20 }
                        && p.Profile.Area.ChainLinks == (burst ? 6 : 3)),
                        "Canonical chain must use original47 search radius and original42 total target count, not warning extent41.");
                    Require(starts.Select(p => p.TargetActorId).SequenceEqual(new[] { f.TargetActorId, f.NearbyActorId, f.OutsideActorId })
                        && castPackets.Count(p => Id(p) == SkillCastPackets.ActionMessage) == 1
                        && castPackets.All(p => Id(p) != SkillCastPackets.ChainTargetsMessage),
                        "Chain must start once and select each subsequent victim at its hop boundary.");
                    foreach (var hop in starts.Skip(1))
                    {
                        var bytes = SkillCastPackets.ChainHop(hop);
                        Require(castPackets.Count(p => p.SequenceEqual(bytes)) == 1, "A hop was missing or replayed.");
                        var path = new PacketReader(bytes);
                        Require(path.U16() == 47988 && path.U32() == plan.CastId
                            && path.U16() == hop.Profile.Definition.SkillId && path.U32() == hop.ChainPrevious!.ActorId,
                            "Native hop identity/source changed.");
                    }
                    Require(starts.All(p => f.World.Snapshot().Actors.Single(a => a.ActorId == p.TargetActorId).CurrentHp < chainHp![p.TargetActorId])
                        && f.World.Snapshot().Actors.Single(a => a.ActorId == f.HiddenActorId).CurrentHp == chainHp![f.HiddenActorId],
                        "Canonical chain did not damage each advertised victim or struck an out-of-range target.");
                }
                Require(wire.Wear.Calls == (skill is 52606 or 52608 ? 0 : repeat + 1), $"Holy Sword {skill} consumed wear per victim/cut.");
                if (skill == 52608) Require(f.Inventory.Get(f.Character.AccountId, f.Character.Id).Items
                    .Where(i => i.TemplateId == 15978).Sum(i => i.Quantity) == 1 - repeat, "Holy Sword reagent was not consumed once per cast.");
                if (skill == 52606) Require(f.World.Snapshot().Actors.Single(a => a.ActorId == f.Character.Id).Attributes?.Channels
                    .GetValueOrDefault("combat.received-damage.0")?.Value == -28, "Holy Sword self mitigation did not reach the combat snapshot.");
                if (burst && (skill == 52604 || skill is 52905 or 52907 or 52909))
                {
                    var auraHp = TargetActor(f).CurrentHp;
                    var tickAt = f.World.Snapshot().Elapsed;
                    var tickSeconds = advanced ? 1 : 2;
                    for (int tick = 1; tick <= 3; tick++)
                    {
                        f.Clock.AdvanceTo(tickAt + TimeSpan.FromSeconds(tickSeconds * tick));
                        await wire.Refresh(); await wire.Drain();
                        Require(TargetActor(f).CurrentHp < auraHp && f.World.ReadCombatEffectFaults().Count == 0,
                            $"Holy Sword {skill} aura tick did not damage: " + string.Join(';', f.World.ReadCombatEffectFaults().Select(e => e.Reason)));
                        auraHp = TargetActor(f).CurrentHp;
                    }
                    // Visit the remaining scheduled deadlines, then verify the
                    // expired aura cannot keep installing damaging children.
                    for (int tick = 4; tick <= 12 / tickSeconds; tick++)
                    {
                        f.Clock.AdvanceTo(tickAt + TimeSpan.FromSeconds(tickSeconds * tick));
                        await wire.Refresh(); await wire.Drain();
                    }
                    auraHp = TargetActor(f).CurrentHp;
                    f.Clock.AdvanceTo(f.World.Snapshot().Elapsed + TimeSpan.FromSeconds(tickSeconds));
                    await wire.Refresh(); await wire.Drain();
                    Require(TargetActor(f).CurrentHp == auraHp, "Expired Holy Sword aura continued damaging.");
                }
                if (burst && skill == 52605)
                {
                    var flameFields = f.World.Snapshot().GroundFields.ToArray();
                    Require(flameFields.Length > 0 && flameFields.All(field => field.Effect == "s308152"
                        && castPackets.Count(packet => packet.SequenceEqual(GroundFieldPackets.Add(field))) == 1),
                        "Linked flame ground visuals were missing or repeated at field creation.");
                    var flameHp = TargetActor(f).CurrentHp;
                    f.Clock.AdvanceTo(f.World.Snapshot().Elapsed + TimeSpan.FromSeconds(1));
                    await wire.Refresh(); var flameTickPackets = await wire.Drain();
                    Require(flameFields.All(field => !flameTickPackets.Any(packet => packet.SequenceEqual(GroundFieldPackets.Add(field)))),
                        "Linked flame damage ticks replayed ground visual creation.");
                    Require(TargetActor(f).CurrentHp < flameHp && f.World.ReadPlayerTargetSkillFaults().Count == 0
                        && f.World.Snapshot().PlayerSkillEvents!.Any(e => e.Plan.Profile.Definition.SkillId == 51172),
                        "Holy Sword linked flame did not commit through common damage/events.");
                    f.Clock.AdvanceTo(f.World.Snapshot().Elapsed + TimeSpan.FromSeconds(7));
                    await wire.Refresh(); var flameExpiryPackets = await wire.Drain();
                    Require(f.World.Snapshot().GroundFields.Count == 0 && !flameExpiryPackets.Any(packet =>
                        Id(packet) == GroundFieldPackets.AddMessage),
                        "Expired linked flame fields remained active or replayed native creation.");
                    flameHp = TargetActor(f).CurrentHp;
                    f.Clock.AdvanceTo(f.World.Snapshot().Elapsed + TimeSpan.FromSeconds(1));
                    await wire.Refresh(); await wire.Drain();
                    Require(TargetActor(f).CurrentHp == flameHp, "Expired linked flame continued damaging.");
                }
                if (burst && skill == 52606)
                {
                    var healed = f.World.Snapshot().Actors.Single(a => a.ActorId == f.Character.Id).CurrentHp;
                    for (int tick = 0; tick < 3; tick++)
                    {
                        f.Clock.AdvanceTo(f.World.Snapshot().Elapsed + TimeSpan.FromMilliseconds(1007));
                        await wire.Refresh(); var healingPackets = await wire.Drain();
                        Require(!healingPackets.Any(p => Id(p) == BuffPackets.AddMessage
                            && System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(2)) == f.Character.Id),
                            "Holy Sword periodic healing replayed an own buff add after delayed dispatch.");
                        var nowHp = f.World.Snapshot().Actors.Single(a => a.ActorId == f.Character.Id).CurrentHp;
                        Require(nowHp > healed && f.World.ReadCombatEffectFaults().Count == 0,
                            "Holy Sword percent healing tick failed: " + string.Join(';', f.World.ReadCombatEffectFaults().Select(e => e.Reason)));
                        healed = nowHp;
                    }
                    var expiryPackets = new List<byte[]>();
                    for (int tick = 3; tick < 10; tick++)
                    {
                        f.Clock.AdvanceTo(f.World.Snapshot().Elapsed + TimeSpan.FromMilliseconds(1007));
                        await wire.Refresh(); var tickPackets = await wire.Drain(); expiryPackets.AddRange(tickPackets);
                        Require(!tickPackets.Any(p => Id(p) == BuffPackets.AddMessage
                            && System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(2)) == f.Character.Id),
                            "Holy Sword late periodic tick replayed an own buff addition.");
                    }
                    Require(new uint[] { 51169, 51184 }.All(effect => expiryPackets.Any(p => Id(p) == BuffPackets.RemoveMessage
                        && System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(6)) == effect)),
                        "Holy Sword periodic Buffs did not remove after their final tick.");
                }
                if (burst && skill is 52896 or 52899 or 52902)
                {
                    await wire.Refresh(); await wire.Drain();
                    var frame = f.World.Snapshot().Actors.Single(a => a.ActorId == f.Character.Id).Attributes!;
                    uint fieldEffect = skill == 52896 ? 52898u : skill == 52899 ? 52901u : 52904u;
                    Require(frame.Totals.Any(t => t.Sources.Any(s => s.EffectId == fieldEffect)),
                        $"Holy Sword advanced field {fieldEffect} did not contribute to the source snapshot.");
                    var lease = f.World.Snapshot().PlayerHolySword.Single().Lease;
                    var position = f.World.Snapshot().Actors.Single(a => a.ActorId == f.Character.Id).Position;
                    Require(f.World.MovePlayer(lease, new(position.X + 20, position.Y + 20)), "Field departure failed.");
                    f.Clock.AdvanceTo(f.World.Snapshot().Elapsed + TimeSpan.FromSeconds(2));
                    await wire.Refresh(); await wire.Drain();
                    Require(!f.World.Snapshot().Actors.Single(a => a.ActorId == f.Character.Id).Attributes!.Totals
                        .Any(t => t.Sources.Any(s => s.EffectId == fieldEffect)), "Departed field retained an expired contribution.");
                    f.Clock.AdvanceTo(f.World.Snapshot().Elapsed + TimeSpan.FromSeconds(7));
                    Require(f.World.MovePlayer(lease, position), "Field return failed.");
                    await wire.Refresh(); await wire.Drain();
                    Require(!f.World.Snapshot().Actors.Single(a => a.ActorId == f.Character.Id).Attributes!.Totals
                        .Any(t => t.Sources.Any(s => s.EffectId == fieldEffect)), "Expired field refreshed on reentry.");
                }
                if (burst && skill == 52609 && repeat == 1)
                {
                    f.Clock.AdvanceTo(f.World.Snapshot().Elapsed + TimeSpan.FromSeconds(2));
                    Require(f.World.Snapshot().Elapsed < plan.StartedAt + TimeSpan.FromMilliseconds(plan.Profile.CooldownTenths * 100L),
                        "Cooldown reset fixture accidentally waited for natural cooldown.");
                    await wire.Skill(skill, f.TargetActorId, 1); packets = await wire.Drain();
                    Require(packets.Any(p => Id(p) == SkillCastPackets.ActionMessage), "Holy Sword linked cooldown reset did not clear its master.");
                    var followup = f.World.Snapshot().PlayerSkillEvents!.Last(e => e.Kind == SceneOrdinaryCombatEventKind.Started).Plan;
                    foreach (var offset in followup.Profile.HitOffsets)
                    {
                        f.Clock.AdvanceTo(followup.StartedAt + offset);
                        f.World.DispatchPlayerTargetSkills(); await wire.Refresh(); await wire.Drain();
                    }
                }
                f.Clock.AdvanceTo(f.World.Snapshot().Elapsed > plan.StartedAt + TimeSpan.FromMilliseconds(Math.Max(plan.Profile.CooldownTenths, plan.Profile.CastGateTenths + 1) * 100L)
                    ? f.World.Snapshot().Elapsed + TimeSpan.FromMilliseconds(1)
                    : plan.StartedAt + TimeSpan.FromMilliseconds(Math.Max(plan.Profile.CooldownTenths, plan.Profile.CastGateTenths + 1) * 100L));
                await wire.Refresh(); await wire.Drain();
            }
            if (skill == 52608)
            {
                var events = f.World.Snapshot().PlayerSkillEvents!.Count;
                await wire.CenteredSkill(skill); var rejected = await wire.Drain();
                Require(rejected.Any(p => p.SequenceEqual(TargetedSkillFailurePackets.Refused(skill)))
                    && f.World.Snapshot().PlayerSkillEvents!.Count == events,
                    "Holy Sword cast without reagent did not reject atomically.");
                await wire.Refresh(); await wire.Drain();
            }
        }
    }
}
