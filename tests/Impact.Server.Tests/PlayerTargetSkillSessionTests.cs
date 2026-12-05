using System.Buffers.Binary;
using System.Collections;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Security.Cryptography;
using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;
using Microsoft.Data.Sqlite;

internal static partial class PlayerTargetSkillSessionTests
{
    private const string Canonical = "work/runtime/sqlite/impact_client_18_0_1_58.db";
    private const string GameHash = "21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2";
    private const string IndexHash = "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388";
    private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
    private const float SpawnX = 466.198f, SpawnY = 437.207f;

    public static async Task Run()
    {
        if (!File.Exists(Canonical)) { Console.WriteLine("SKIP targeted skill session: current canonical sample absent."); return; }
        var before = ReferenceHash();
        var resources = new ClientResourceCatalog(Canonical, GameHash, IndexHash);
        var actualMap = new ClientSceneCatalog(Canonical, GameHash, IndexHash).GetMap(2)
            ?? throw new InvalidDataException("The current S002 map is required.");
        await VerifyNoMainWeapon(resources, actualMap);
        await VerifyNativeCastAndReconnect(resources, actualMap);
        await VerifyRegisteredFormulaCast(resources, actualMap);
        await VerifyLastDurabilityWithoutTargetView(resources, actualMap);
        await VerifyPurchasedWeaponCombat(resources, actualMap);
        await VerifySweepSkill(resources, actualMap);
        await VerifyNonAiBiologyCombat(resources, actualMap);
        await VerifySourceCannonOrdinary(resources, actualMap);
        await VerifyGenericIceSkillsOnly();
        await VerifyLevelTwoCombatOnly();
        Require(before.SequenceEqual(ReferenceHash()), "The Session skill test modified the canonical reference.");
    }

    internal static async Task VerifyPurchasedWeaponCombatOnly()
    {
        var resources = new ClientResourceCatalog(Canonical, GameHash, IndexHash);
        var map = new ClientSceneCatalog(Canonical, GameHash, IndexHash).GetMap(2)
            ?? throw new InvalidDataException("The current S002 map is required.");
        await VerifyPurchasedWeaponCombat(resources, map);
    }

    internal static async Task VerifySourceCannonOrdinaryOnly()
    {
        var before = ReferenceHash();
        var resources = new ClientResourceCatalog(Canonical, GameHash, IndexHash);
        var map = new ClientSceneCatalog(Canonical, GameHash, IndexHash).GetMap(2)
            ?? throw new InvalidDataException("The current S002 map is required.");
        await VerifySourceCannonOrdinary(resources, map);
        Require(before.SequenceEqual(ReferenceHash()), "The source cannon Session test modified the canonical reference.");
    }

    private static async Task VerifySourceCannonOrdinary(ClientResourceCatalog resources, SceneMapData map)
    {
        // A real current type27 item is placed only in this isolated test bag.
        // Its source is not asserted to be an official starter grant.
        var f = new Fixture(resources, map, equip: false, classMask: 1u << 20, testWeapon: 110196);
        await using (var wire = await Transport.Open(f))
        {
            await wire.Enter();
            var bare = f.Progress.GetOrCreate(f.Character);
            Require(bare.EquipmentAttributeBaseline is { IsLocalCandidate: true }
                && bare.DerivedField72 == 58 && bare.DerivedField48 == 150,
                "The source cannon did not acquire an explicitly sourced candidate baseline.");
            await wire.Move(new(0, 0, 0), new(1, 0, 5)); await wire.Drain();
            var profile = f.Progress.GetOrCreate(f.Character);
            Require(profile.DerivedField72 == 194 && profile.DerivedField48 == 155
                && profile.EquipmentAttributeBaseline == bare.EquipmentAttributeBaseline,
                "Equipping source cannon lost its candidate baseline, native attack or critical-damage macro.");
            var beforeHp = TargetActor(f).CurrentHp;
            await wire.Ordinary(f.TargetActorId); var starts = await wire.Drain();
            var start = f.World.ReadPlayerOrdinaryCombatEvents(0).Single();
            Require(start.ActionId == 8301 && start.Kind == SceneOrdinaryCombatEventKind.Started
                && starts.Any(packet => packet.SequenceEqual(OrdinaryMeleePackets.FromEvent(start)))
                && starts.All(packet => Id(packet) != RequestFailurePackets.FailureMessage)
                && wire.Wear.Calls == 1 && f.Axe.Durability == 99,
                "Source cannon did not start its current native ordinary action and one wear transaction.");
            f.Clock.AdvanceTo(TimeSpan.FromSeconds(10));
            while (f.World.DispatchPlayerOrdinaryCombat() != 0) { }
            await wire.Refresh(); var packets = await wire.Drain();
            var cuts = f.World.ReadPlayerOrdinaryCombatEvents(start.Sequence)
                .Where(item => item.Kind == SceneOrdinaryCombatEventKind.CutCommitted).ToArray();
            Require(cuts.Length > 0 && cuts.All(item => item.HealthChange is { ActualDamage: > 0 }
                    && packets.Any(packet => packet.SequenceEqual(OrdinaryMeleePackets.FromEvent(item))))
                && TargetActor(f).CurrentHp < beforeHp && wire.Wear.Calls == 1 && f.Axe.Durability == 99
                && packets.Any(packet => Id(packet) == ActorStatePackets.PropertyDeltaMessage
                    && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)) == f.TargetActorId),
                "Source cannon ordinary cuts failed to commit native results, target HP or exactly one wear.");
            Require(packets.Count(packet => Id(packet) == ChannelTextPackets.Message
                && packet[2] == (byte)PlayerNotificationCategory.DamageDealt) == cuts.Length,
                "Each own-source ordinary cut must publish exactly one damage-dealt log.");
            await wire.Refresh();
            Require((await wire.Drain()).All(packet => Id(packet) != ChannelTextPackets.Message || packet[2] != 15),
                "An unchanged view replayed own-source damage notifications.");
        }
        await using (var reconnect = await Transport.Open(f))
        {
            VerifyEquippedWeaponDurability(await reconnect.Enter(), f, 99);
            var profile = f.Progress.GetOrCreate(f.Character);
            Require(profile.DerivedField72 == 194 && profile.DerivedField48 == 155
                && profile.EquipmentAttributeBaseline is { IsLocalCandidate: true },
                "Source cannon reconnect lost its captured baseline or applied critical damage twice.");
        }
    }

    internal static async Task VerifyNonAiBiologyCombatOnly()
    {
        var before = ReferenceHash();
        var resources = new ClientResourceCatalog(Canonical, GameHash, IndexHash);
        var map = new ClientSceneCatalog(Canonical, GameHash, IndexHash).GetMap(2)
            ?? throw new InvalidDataException("The current S002 map is required.");
        await VerifyNonAiBiologyCombat(resources, map);
        Require(before.SequenceEqual(ReferenceHash()), "The non-AI Session test modified the canonical reference.");
    }

    private static async Task VerifyNonAiBiologyCombat(ClientResourceCatalog resources, SceneMapData actualMap)
    {
        // Select the actual reported definition from the hash-checked catalog;
        // Hold only the cloned route at an unsupported mode to keep exercising
        // incoming combat without AI now that the actual mode0 is implemented.
        // C0000082 in the reported S002 instance maps to original placement140,
        // source_row817, Biology40325 and patrol138 (mode0).
        var source = actualMap.Biology.FirstOrDefault(placement => placement.ClientId == 140
            && placement.Definition.DisplayName == "垂耳羚羊"
            && ScenePlacementPolicy.Evaluate(placement).SpawnEligible
            && placement.Definition.CandidateModelBounds is { Kind: ModelBoundsKind.Biology }
            && SceneBiologyPlayerCombatProfile.TryCreate(placement.Definition, out _, out _))
            ?? throw new InvalidDataException("The actual antelope with combat inputs and body bounds is required.");
        Require(source.SourceRow == 817 && source.BiologyClientId == 40325 && source.PatrolClientKey == "138",
            "The reported antelope no longer maps to its independently audited canonical source.");
        var routeFields = source.Patrol!.RawFields.ToArray(); routeFields[113] = "7";
        source = source with { Patrol = source.Patrol with { RawFields = routeFields } };
        actualMap = actualMap with { Biology = actualMap.Biology.Select(row => row.ClientId == source.ClientId ? source : row).ToArray() };
        var placementId = source.ClientId!.Value;
        var ordinary = new Fixture(resources, actualMap, equip: true, purchasedAxe: true,
            targetPlacement: placementId);
        await using (var wire = await Transport.Open(ordinary))
        {
            await wire.Enter();
            VerifyNonAiTarget(ordinary, source);
            var beforeHp = TargetActor(ordinary).CurrentHp;
            await wire.Ordinary(ordinary.TargetActorId);
            var starts = await wire.Drain();
            var start = ordinary.World.ReadPlayerOrdinaryCombatEvents(0).Single();
            Require(starts.Any(packet => packet.SequenceEqual(OrdinaryMeleePackets.FromEvent(start)))
                && starts.All(packet => Id(packet) != RequestFailurePackets.FailureMessage)
                && wire.Wear.Calls == 1 && ordinary.Axe.Durability == 99,
                "A real non-AI antelope could not receive native ordinary start and one weapon wear.");
            ordinary.Clock.AdvanceTo(TimeSpan.FromSeconds(10));
            while (ordinary.World.DispatchPlayerOrdinaryCombat() != 0) { }
            await wire.Refresh();
            var packets = await wire.Drain();
            var committed = ordinary.World.ReadPlayerOrdinaryCombatEvents(start.Sequence)
                .Where(item => item.Kind == SceneOrdinaryCombatEventKind.CutCommitted).ToArray();
            Require(committed.Length > 0 && committed.All(item => item.HealthChange is { ActualDamage: > 0 }
                    && packets.Any(packet => packet.SequenceEqual(OrdinaryMeleePackets.FromEvent(item))))
                && TargetActor(ordinary).CurrentHp < beforeHp
                && packets.Any(packet => Id(packet) == ActorStatePackets.PropertyDeltaMessage
                    && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)) == ordinary.TargetActorId)
                && wire.Wear.Calls == 1 && TargetActor(ordinary).AiState is null,
                "Ordinary damage to a qualified non-AI biology lost HP/results or fabricated an AI controller.");
        }

        var strike = new Fixture(resources, actualMap, equip: true, purchasedAxe: true,
            targetPlacement: placementId);
        await using (var wire = await Transport.Open(strike))
        {
            await wire.Enter(); VerifyNonAiTarget(strike, source);
            await wire.Skill(51501, strike.TargetActorId);
            var plan = strike.World.Snapshot().PlayerSkillEvents!.Single().Plan;
            Started(await wire.Drain(), strike, plan);
            Require(wire.Wear.Calls == 0 && strike.Axe.Durability == 100,
                "A non-AI target charged strike weapon wear at cast start.");
            strike.Clock.AdvanceTo(plan.StartedAt + plan.Profile.HitOffsets[0]);
            Require(strike.World.DispatchPlayerTargetSkills() == 1, "Strike did not dispatch against a non-AI biology.");
            await wire.Refresh(); var packets = await wire.Drain();
            Cut(packets, strike, plan); Resources(packets, strike, plan.CastId);
            Require(wire.Wear.Calls == 1 && strike.Axe.Durability == 99
                && TargetActor(strike).AiState is null && strike.World.DispatchPlayerTargetSkills() == 0,
                "Strike repeated wear/cuts or assigned AI to a non-AI target.");
        }

        var sweep = new Fixture(resources, actualMap, equip: true, purchasedAxe: true,
            targetPlacement: placementId);
        await using (var wire = await Transport.Open(sweep))
        {
            await wire.Enter(); VerifyNonAiTarget(sweep, source);
            var beforeHp = TargetActor(sweep).CurrentHp;
            await wire.Skill(51502, sweep.TargetActorId);
            var starts = await wire.Drain();
            var plan = sweep.World.Snapshot().PlayerSkillEvents!.Single().Plan;
            Require(plan.Profile.Definition.SkillId == 51502 && plan.Profile.HitOffsets.Count == 3
                && starts.Count(packet => Id(packet) == SkillCastPackets.StartMessage) == 1
                && starts.Count(packet => Id(packet) == SkillCastPackets.ActionMessage) == 1
                && wire.Wear.Calls == 0 && sweep.Axe.Durability == 100,
                "Sweep did not start its three native cuts against a non-AI primary target.");
            var actualDamage = 0L;
            for (var index = 0; index < plan.Profile.HitOffsets.Count; index++)
            {
                sweep.Clock.AdvanceTo(plan.StartedAt + plan.Profile.HitOffsets[index]);
                Require(sweep.World.DispatchPlayerTargetSkills() == 1,
                    "Sweep failed to dispatch a native cut against a qualified non-AI biology.");
                await wire.Refresh(); var packets = await wire.Drain();
                var result = new PacketReader(packets.Single(packet => Id(packet) == SkillResultPackets.Message));
                Require(result.U16() == SkillResultPackets.Message && result.U16() == 51502
                    && result.U32() == sweep.TargetActorId && result.U32() == sweep.Character.Id
                    && result.U32() > 0 && result.U32() == 1
                    && result.U32() == plan.Profile.CutPresentations![index].ReactionSelector
                    && result.Byte() == 0 && result.Byte() == (index == 0 ? 1 : 0),
                    "A non-AI sweep cut lost its target, damage or native per-cut presentation.");
                result.End();
                var committed = sweep.World.Snapshot().PlayerSkillEvents!.Last(item => item.Kind
                    == SceneOrdinaryCombatEventKind.CutCommitted && item.Plan.CastId == plan.CastId);
                var change = committed.HealthChange ?? throw new InvalidOperationException("The non-AI sweep cut did not commit HP.");
                Require(change.ActualDamage > 0 && packets.Any(packet => Id(packet) == ActorStatePackets.PropertyDeltaMessage
                        && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)) == sweep.TargetActorId)
                    && wire.Wear.Calls == 1 && sweep.Axe.Durability == 99
                    && TargetActor(sweep).AiState is null,
                    "Sweep lost non-AI HP or charged weapon wear per cut instead of once per cast.");
                actualDamage += change.ActualDamage;
                if (index == 0) Resources(packets, sweep, plan.CastId);
            }
            Require(actualDamage == beforeHp - TargetActor(sweep).CurrentHp
                && sweep.World.DispatchPlayerTargetSkills() == 0,
                "The three non-AI sweep cuts disagree with authoritative HP or replayed after completion.");
        }

        var npc = actualMap.Biology.First(placement => placement.ClientId is not null
            && ScenePlacementPolicy.Evaluate(placement).SpawnEligible
            && LocalSceneInteraction.FromDefinition(placement.Definition).Type == 3);
        var npcFixture = new Fixture(resources, actualMap, equip: true, purchasedAxe: true,
            targetPlacement: npc.ClientId!.Value);
        await using (var wire = await Transport.Open(npcFixture))
        {
            await wire.Enter();
            await RejectOrdinaryWithoutConsumption(npcFixture, wire);
            await RejectWithoutConsumption(npcFixture, wire, 51501, npcFixture.TargetActorId);
            await RejectWithoutConsumption(npcFixture, wire, 51502, npcFixture.TargetActorId);
            Require(wire.Wear.Calls == 0, "An ordinary NPC consumed combat wear.");
        }
        var missing = new Fixture(resources, actualMap, equip: true, purchasedAxe: true,
            targetPlacement: placementId, targetBoundsMissing: true);
        await using (var wire = await Transport.Open(missing))
        {
            await wire.Enter();
            await RejectOrdinaryWithoutConsumption(missing, wire);
            await RejectWithoutConsumption(missing, wire, 51501, missing.TargetActorId);
            await RejectWithoutConsumption(missing, wire, 51502, missing.TargetActorId);
            Require(wire.Wear.Calls == 0 && TargetActor(missing).AiState is null,
                "Missing current body bounds consumed combat resources or fabricated an AI controller.");
        }
        Console.WriteLine($"Canonical antelope placement{placementId}/biology{source.BiologyClientId} with isolated mode7 hold fixture: native ordinary/51501/three-cut51502 HP and one wear, NPC/missing-bounds rejection without resources or AI PASS.");
    }

    private static SharedSceneActor TargetActor(Fixture f)
    {
        var snapshot = f.World.Snapshot();
        return snapshot.Actors.Concat(snapshot.RetiredBiology ?? []).Single(actor => actor.ActorId == f.TargetActorId);
    }

    private static void VerifyNonAiTarget(Fixture f, SceneBiologyPlacement source)
    {
        var target = f.Map.Biology.Single(placement => placement.ClientId == source.ClientId);
        Require(target.Definition == source.Definition && target.Patrol == source.Patrol
            && SceneOrdinaryAiProfileFactory.CreateForPlacement(target) is null
            && TargetActor(f).AiState is null && TargetActor(f).CurrentHp == source.Definition.TemplateMaxHp,
            "The non-AI reproduction changed canonical target data, patrol, birth HP or invented AI.");
        var lease = f.Fury?.OwnLease ?? throw new InvalidOperationException("The non-AI Session did not register its player lease.");
        Require(f.World.TryGetBiologyCombatTarget(lease, f.TargetActorId, out var qualified)
            && qualified!.Placement.AiProfile is null
            && qualified.Placement.BodyRadius == source.Definition.CandidateModelBounds!.CandidateRadius,
            "Incoming target radius still depends on an outgoing AI profile.");
    }

    private static async Task RejectOrdinaryWithoutConsumption(Fixture f, Transport wire)
    {
        var before = f.World.Snapshot();
        var inventory = f.Inventory.Get(f.Character.AccountId, f.Character.Id);
        var profile = f.RawProfile(); var fury = f.Fury;
        await wire.Ordinary(f.TargetActorId); var packets = await wire.Drain();
        Require(packets.Count == 1 && Id(packets[0]) == RequestFailurePackets.FailureMessage,
            "An unqualified ordinary target entered a native attack or changed resources.");
        var after = f.World.Snapshot();
        Require(after.LastPlayerOrdinarySequence == before.LastPlayerOrdinarySequence
            && after.LastPlayerFurySequence == before.LastPlayerFurySequence
            && after.Actors.Select(actor => (actor.ActorId, actor.CurrentHp)).SequenceEqual(before.Actors.Select(actor => (actor.ActorId, actor.CurrentHp)))
            && f.Inventory.Get(f.Character.AccountId, f.Character.Id).Items.SequenceEqual(inventory.Items)
            && f.RawProfile() == profile && f.Fury?.Value == fury?.Value
            && f.Fury?.ActiveTierEffectId == fury?.ActiveTierEffectId,
            "An ordinary refusal changed target HP, durability, saved profile, Fury or attack scheduling.");
    }

    private static async Task VerifyPurchasedWeaponCombat(ClientResourceCatalog resources, SceneMapData map)
    {
        // Reproduce the actual reported loadout in an isolated business database.
        // The store/item definitions and purchase transaction are real; saved
        // qualities are fixed to the observed instance so random pool draws
        // cannot hide an unsupported elemental combination or make this flaky.
        var ordinary = new Fixture(resources, map, equip: false, purchasedAxe: true);
        var original = ordinary.Axe;
        await using (var wire = await Transport.Open(ordinary))
        {
            await wire.Enter();
            await wire.Move(new(0, 0, original.Slot), new(1, 0, 5));
            CheckMovePackets(await wire.Drain(), new(0, 0, original.Slot), new(1, 0, 5), attributes: true);
            var profile = ordinary.Progress.GetOrCreate(ordinary.Character);
            Require(ordinary.Weapons.TryCreate(profile, ordinary.Inventory.Get(ordinary.Character.AccountId, ordinary.Character.Id),
                out var capability, out var reason) && capability is { ActionId: 1320, CanResolveOutgoingCombat: true },
                "The purchased live-quality axe cannot reach its real ordinary action: " + reason);
            var lAppearance = new byte[32];
            BinaryPrimitives.WriteUInt64LittleEndian(lAppearance.AsSpan(24, 8), 2UL << 36);
            Require(ordinary.OrdinaryCombat.TryCreateQualified(profile, lAppearance, capability!.Attacker,
                capability.SourceCache, capability.ActionId, capability.EffectiveBaseRange, 0, 0,
                out var selected, out reason)
                && selected.Action.Timeline is { ModelKey: "l", ActionId: 1020 }
                && selected.Action.Slices is [{ QuantizedSourceTenths: 6 }]
                && selected.Provenance.Contains("requested action1320", StringComparison.Ordinal),
                "The actual l-body empty-hit action did not select its same-body default keys: " + reason);
            Require(ordinary.OrdinaryCombat.TryCreateQualified(profile, new byte[32], capability.Attacker,
                capability.SourceCache, capability.ActionId, capability.EffectiveBaseRange, 0, 0,
                out var gSelected, out reason)
                && gSelected.Action.Timeline is { ModelKey: "g", ActionId: 1320 },
                "A g-body axe with real hit keys incorrectly selected the default action: " + reason);
            Require(!ordinary.OrdinaryCombat.TryCreateQualified(profile, lAppearance, capability.Attacker,
                capability.SourceCache, 32767, capability.EffectiveBaseRange, 0, 0, out _, out reason)
                && reason!.Contains("action32767", StringComparison.Ordinal),
                "An unknown action borrowed default keys instead of retaining its original identity.");
            await wire.Ordinary(ordinary.TargetActorId);
            var started = ordinary.World.ReadPlayerOrdinaryCombatEvents(0).Single();
            var startPackets = await wire.Drain();
            Require(started.Kind == SceneOrdinaryCombatEventKind.Started && started.ActionId == 1020
                && startPackets.Any(packet => packet.SequenceEqual(OrdinaryMeleePackets.FromEvent(started)))
                && startPackets.All(packet => Id(packet) != RequestFailurePackets.FailureMessage)
                && wire.Wear.Calls == 1 && ordinary.Axe.Durability == 99,
                "The bought axe did not start native S219 with its atomic ordinary wear.");
            // All current axe cuts fit within its attack interval. Move the
            // isolated clock past each cut and dispatch without client polling.
            var hpBefore = ordinary.World.Snapshot().Actors.Single(actor => actor.ActorId == ordinary.TargetActorId).CurrentHp;
            ordinary.Clock.AdvanceTo(TimeSpan.FromSeconds(10));
            var cuts = 0;
            while (ordinary.World.DispatchPlayerOrdinaryCombat() != 0) cuts++;
            await wire.Refresh();
            var cutPackets = await wire.Drain();
            var committed = ordinary.World.ReadPlayerOrdinaryCombatEvents(started.Sequence)
                .Where(item => item.Kind == SceneOrdinaryCombatEventKind.CutCommitted).ToArray();
            Require(cuts > 0 && committed.Length > 0 && committed.Sum(item => (long)item.HealthChange!.ActualDamage) > 0
                && ordinary.World.Snapshot().Actors.Single(actor => actor.ActorId == ordinary.TargetActorId).CurrentHp < hpBefore
                && committed.All(item => cutPackets.Any(packet => packet.SequenceEqual(OrdinaryMeleePackets.FromEvent(item))))
                && cutPackets.Any(packet => Id(packet) == ActorStatePackets.PropertyDeltaMessage
                    && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)) == ordinary.TargetActorId)
                && wire.Wear.Calls == 1,
                "The bought axe start failed to reach actual damage, target HP and native S219 results exactly once.");
        }
        var afterOrdinary = ordinary.Axe;
        Require(afterOrdinary.QualityCode == original.QualityCode && afterOrdinary.AttributeQuality == original.AttributeQuality
            && afterOrdinary.QualityCombos == original.QualityCombos && afterOrdinary.Field58 == 100,
            "Ordinary wear changed the purchased instance's maximum durability, fixed qualities or combinations.");

        var skill = new Fixture(resources, map, equip: true, purchasedAxe: true);
        var skillOriginal = skill.Axe;
        await using (var wire = await Transport.Open(skill))
        {
            VerifyEquippedWeaponDurability(await wire.Enter(), skill, 100);
            await wire.Skill(51501, skill.TargetActorId);
            var plan = skill.World.Snapshot().PlayerSkillEvents!.Single().Plan;
            Started(await wire.Drain(), skill, plan);
            Require(wire.Wear.Calls == 0 && skill.Axe.Durability == 100,
                "A bought axe's skill consumed durability before its actual hit.");
            skill.Clock.AdvanceTo(plan.StartedAt + plan.Profile.HitOffsets[0]);
            Require(skill.World.DispatchPlayerTargetSkills() == 1,
                "The live-quality bought axe did not dispatch its current skill hit.");
            await wire.Refresh();
            var packets = await wire.Drain();
            Cut(packets, skill, plan);
            Resources(packets, skill, plan.CastId);
            Require(wire.Wear.Calls == 1 && skill.Axe.Durability == 99
                && skill.Axe.Field58 == 100
                && skill.Axe.QualityCode == skillOriginal.QualityCode
                && skill.Axe.AttributeQuality == skillOriginal.AttributeQuality
                && skill.Axe.QualityCombos == skillOriginal.QualityCombos
                && skill.World.DispatchPlayerTargetSkills() == 0,
                "The bought axe's skill failed one atomic hit/wear or rerolled its qualities.");
            await RejectWithoutConsumption(skill, wire, 51501, skill.TargetActorId);
        }
        var persistent = skill.Axe;
        await using (var reconnected = await Transport.Open(skill))
        {
            var entered = await reconnected.Enter();
            VerifyEquippedWeaponDurability(entered, skill, 99);
            Require(skill.Axe == persistent && entered.Any(packet => packet.SequenceEqual(
                InventoryPackets.FinalState(skill.Inventory.Get(skill.Character.AccountId, skill.Character.Id), skill.Inventory.GetDefinition)))
                && skill.Fury is { Value: 0, ActiveTierEffectId: null },
                "A bought combat weapon's reconnect lost its committed wear/qualities or replayed temporary Fury.");
        }
        Console.WriteLine("Purchased live-quality body2 axe: S4480 current/max durability100/100 then99/100, native equip, S219 action/results/HP, S40994/S16863 cast, first-hit S8941/wear and reconnect PASS.");
    }

    // Read actual encrypted-TCP S4480 in native group/slot order, independently
    // of a regenerated expected packet. MigrationDone divides by runtime max
    // durability (signed DataItem+58), so equality of two bad packets is not a
    // sufficient reconnect assertion. Optional widths follow 14031F470's reader.
    private static void VerifyEquippedWeaponDurability(IReadOnlyList<byte[]> packets, Fixture fixture, ushort expectedCurrent,
        ushort? expectedSkill = null, byte expectedSkillLevel = 1)
    {
        var reader = new PacketReader(packets.Single(packet => Id(packet) == InventoryPackets.EquipmentStateMessage));
        Require(reader.U16() == InventoryPackets.EquipmentStateMessage, "The equipment initialization message changed.");
        var groups = reader.Byte();
        (ushort Current, ushort Maximum)? weapon = null;
        for (var groupIndex = 0; groupIndex < groups; groupIndex++)
        {
            var group = reader.Byte();
            var bitmap = reader.U32();
            for (var slot = 0; slot < 32; slot++)
            {
                if ((bitmap & (1u << slot)) == 0) continue;
                var template = reader.U32();
                Require(template != 0, "An occupied equipment slot carried an empty DataItem.");
                var current = reader.U16(); var maximum = reader.U16();
                reader.String(); reader.Byte();
                var mask = reader.Raw(7);
                for (var bit = 0; bit < 56; bit++)
                {
                    if ((mask[bit / 8] & (1 << (bit % 8))) == 0) continue;
                    var width = bit switch
                    {
                        0 or 16 or 31 => 4,
                        >= 18 and <= 25 => (bit & 1) == 0 ? 4 : 1,
                        26 or 30 => 2,
                        27 => 8,
                        _ => throw new InvalidDataException($"The qualified equipment fixture has an unsupported optional bit{bit}.")
                    };
                    reader.Raw(width);
                }
                if (group == 0 && slot == 5)
                {
                    Require(weapon is null && template == fixture.WeaponTemplateId,
                        "Native S4480 did not identify the unique actual main weapon.");
                    weapon = (current, maximum);
                }
            }
        }
        var abilities = reader.U16();
        var learned = new Dictionary<ushort, byte>();
        for (var index = 0; index < abilities; index++) learned.Add(reader.U16(), reader.Byte());
        Require(expectedSkill is null || learned.GetValueOrDefault(expectedSkill.Value) == expectedSkillLevel,
            "Reconnect omitted the level-unlocked skill from the real S4480 learned-state tail.");
        Require(reader.U16() == 6, "Native S4480 fixed fields changed.");
        reader.Raw(12); reader.Byte(); reader.Byte(); reader.End();
        Require(weapon is { Maximum: 100 } && weapon.Value.Current == expectedCurrent
            && unchecked((short)weapon.Value.Maximum) > 0
            && 10000 / unchecked((short)weapon.Value.Maximum) == 100
            && checked((int)weapon.Value.Current * 10000) / unchecked((short)weapon.Value.Maximum) == expectedCurrent * 100,
            "Body2 MigrationDone would receive an invalid divisor or wear/reconnect changed maximum durability.");
    }

    private static async Task VerifyNoMainWeapon(ClientResourceCatalog resources, SceneMapData actualMap)
    {
        var f = new Fixture(resources, actualMap, equip: false);
        await using var wire = await Transport.Open(f);
        await wire.Enter();
        await RejectWithoutConsumption(f, wire, 51501, f.TargetActorId);
        Require(f.Inventory.Get(f.Character.AccountId, f.Character.Id).Items.Single(item => item.TemplateId == 10002)
                is { ContainerId: 0, Slot: 0, Durability: 100 }
            && f.World.Snapshot().PlayerSkillEvents is { Count: 0 },
            "An unequipped real axe started a weapon skill or consumed its instance.");

        // A bag rearrangement must not invoke the complete combat composition.
        // Equipping and removing this same real instance must still rebuild it.
        var rebuilds = f.Contributions.RebuildCalls;
        var profile = f.RawProfile();
        await wire.Move(new(0, 0, 0), new(0, 0, 2));
        var bagPackets = await wire.Drain();
        CheckMovePackets(bagPackets, new(0, 0, 0), new(0, 0, 2), attributes: false);
        Require(f.Contributions.RebuildCalls == rebuilds && f.RawProfile() == profile
            && f.Axe is { ContainerId: 0, Slot: 2, Durability: 100 },
            "A bag rearrangement recalculated combat or changed its persistent profile/weapon resources.");

        await wire.Move(new(0, 0, 2), new(1, 0, 5));
        var equipPackets = await wire.Drain();
        CheckMovePackets(equipPackets, new(0, 0, 2), new(1, 0, 5), attributes: true);
        Require(f.Contributions.RebuildCalls > rebuilds && f.Axe is { ContainerId: 1, Slot: 5, Durability: 100 }
            && f.Progress.GetOrCreate(f.Character).DerivedField72 > CharacterInitialProfile.Create(4).DerivedField72
            && equipPackets[3].SequenceEqual(InitialStatsPackets.DerivedStats(f.Progress.GetOrCreate(f.Character))),
            "Equipping the actual main weapon skipped its complete attributes or published a stale derived result.");

        rebuilds = f.Contributions.RebuildCalls;
        await wire.Move(new(1, 0, 5), new(0, 0, 0));
        var unequipPackets = await wire.Drain();
        CheckMovePackets(unequipPackets, new(1, 0, 5), new(0, 0, 0), attributes: true);
        Require(f.Contributions.RebuildCalls > rebuilds && f.Axe is { ContainerId: 0, Slot: 0, Durability: 100 }
            && f.Progress.GetOrCreate(f.Character).DerivedField72 == CharacterInitialProfile.Create(4).DerivedField72
            && unequipPackets[3].SequenceEqual(InitialStatsPackets.DerivedStats(f.Progress.GetOrCreate(f.Character))),
            "Removing the actual main weapon kept its old attributes or changed its durability.");
    }

    private static void CheckMovePackets(IReadOnlyList<byte[]> packets, InventoryAddress source,
        InventoryAddress target, bool attributes)
    {
        var expected = attributes
            ? new ushort[] { InventoryPackets.MoveReplyMessage, InventoryPackets.SlotUpdateMessage,
                InventoryPackets.SlotUpdateMessage, InitialStatsPackets.DerivedStatsMessage,
                ActorStatePackets.PropertyAbsoluteMessage, ActorStatePackets.PropertyAbsoluteMessage, ActorStatePackets.PropertyAbsoluteMessage,
                ActorStatePackets.PropertyAbsoluteMessage, ActorStatePackets.PropertyAbsoluteMessage, ActorStatePackets.PropertyAbsoluteMessage }
            : new ushort[] { InventoryPackets.MoveReplyMessage, InventoryPackets.SlotUpdateMessage,
                InventoryPackets.SlotUpdateMessage };
        Require(packets.Select(Id).SequenceEqual(expected),
            "A native main-weapon/bag move lost ACK-before-slot ordering or emitted an unrelated derived update.");
        var ack = new PacketReader(packets[0]);
        Require(ack.U16() == InventoryPackets.MoveReplyMessage
            && ack.U16() == source.Kind && ack.U16() == source.Slot && ack.U16() == source.Group
            && ack.U16() == target.Kind && ack.U16() == target.Slot && ack.U16() == target.Group
            && ack.Byte() == 1, "A native main-weapon/bag move ACK changed its resolved addresses or success.");
        ack.End();
    }

    private static async Task VerifyRegisteredFormulaCast(ClientResourceCatalog resources, SceneMapData actualMap)
    {
        // Isolated server registration fixture; this does not implement rank grants.
        var f = new Fixture(resources, actualMap, equip: true);
        await using var wire = await Transport.Open(f);
        await wire.Enter();
        wire.SetRegisteredValues(new Dictionary<ushort, ushort> { [51501] = 2 });
        wire.SetSelfEffects(new(true, new Dictionary<uint, ushort> { [120834] = 0 }));
        await RejectWithoutConsumption(f, wire, 51501, f.TargetActorId);
        wire.SetSelfEffects(SceneKnownEnchantState.KnownEmpty);
        // Complete scene state is independent of the external owner. Unknown
        // commands still reject, while current ice-only channels preserve this
        // physical cast's registered rank and resource transaction.
        f.SetSceneSourceEffects(new(true, new Dictionary<uint, ushort> { [51244] = 1 }));
        await RejectWithoutConsumption(f, wire, 51501, f.TargetActorId);
        f.SetSceneSourceEffects(new(true, new Dictionary<uint, ushort> { [120679] = 1, [120675] = 2 }));
        await wire.Skill(51501, f.TargetActorId);
        var packets = await wire.Drain();
        var plan = f.World.Snapshot().PlayerSkillEvents!.Single().Plan;
        Started(packets, f, plan);
        Require(f.Progress.GetOrCreate(f.Character).Level == 1
            && plan.Profile.Definition is { FormulaKey: 2, RegisteredFormulaSelection.RegisteredRawValue: 2 }
            && plan.Profile.Definition.Damage.OnceDamage == 42,
            "Session cast replaced registered rank2 with character level1.");
        wire.SetRegisteredValues(new Dictionary<ushort, ushort> { [51501] = 3 });
        f.Clock.AdvanceTo(plan.StartedAt + plan.Profile.HitOffsets[0]);
        Require(f.World.DispatchPlayerTargetSkills() == 1, "Registered Formula cast lost its scheduled hit.");
        await wire.Refresh(); packets = await wire.Drain();
        Cut(packets, f, plan); Resources(packets, f, plan.CastId);
        Require(plan.Profile.Definition.FormulaKey == 2 && wire.Wear.Calls == 1 && f.Axe.Durability == 99,
            "Later registration changes rewrote a reserved cast or duplicated resource wear.");
    }

    private static async Task VerifyNativeCastAndReconnect(ClientResourceCatalog resources, SceneMapData actualMap)
    {
        var f = new Fixture(resources, actualMap, equip: true);
        uint baseAttack;
        await using (var wire = await Transport.Open(f))
        {
            var entered = await wire.Enter();
            var persisted = f.Progress.GetOrCreate(f.Character);
            baseAttack = persisted.DerivedField72;
            Require(persisted.CurrentHp == 100 && baseAttack > 190
                && f.Inventory.Get(f.Character.AccountId, f.Character.Id).Items.Single(item => item.TemplateId == 10002)
                    is { ContainerId: 1, Slot: 5, Durability: 100 }
                && f.Skills.GetObservedInitialAbilities(persisted).Any(ability => ability.SkillId == 51501 && ability.RawValue == 1)
                && entered.Any(packet => Id(packet) == SceneEntityPackets.SpawnMessage),
                "Actual current axe, learned skill, persisted HP or visible target did not reach Zone entry.");
            await RejectWithoutConsumption(f, wire, 62005, f.TargetActorId);
            await RejectWithoutConsumption(f, wire, ushort.MaxValue, f.TargetActorId);
            await RejectWithoutConsumption(f, wire, 51501, f.HiddenActorId);
            f.SetTargetEffects(new(false, new Dictionary<uint, ushort>()));
            await RejectWithoutConsumption(f, wire, 51501, f.TargetActorId);
            f.SetTargetEffects(new(true, new Dictionary<uint, ushort> { [51545] = 1 }));
            await RejectWithoutConsumption(f, wire, 51501, f.TargetActorId);
            f.SetTargetEffects(SceneKnownEnchantState.KnownEmpty);
            wire.SetSelfEffects(new(false, new Dictionary<uint, ushort>()));
            await RejectWithoutConsumption(f, wire, 51501, f.TargetActorId);
            wire.SetSelfEffects(SceneKnownEnchantState.KnownEmpty);

            await wire.Skill(51501, f.TargetActorId);
            var start = await wire.Drain();
            var firstPlan = f.World.Snapshot().PlayerSkillEvents!.Single().Plan;
            Started(start, f, firstPlan);
            Require(wire.Wear.Calls == 0 && f.Axe.Durability == 100,
                "Skill weapon wear ran at cast start instead of the first native hit.");
            Require(start.All(packet => Id(packet) != CharacterResourcePackets.ClassResourceMessage)
                && f.Fury is { Value: 20, ActiveTierEffectId: null },
                "The first ordinary cast notified before its native timer or skipped signed key0 Fury.");
            f.Clock.AdvanceTo(firstPlan.StartedAt + firstPlan.Profile.HitOffsets[0]);
            Require(f.World.DispatchPlayerTargetSkills() == 1, "The actual Session cast did not schedule its current literal hit.");
            await wire.Refresh();
            var firstCut = await wire.Drain();
            Cut(firstCut, f, firstPlan);
            Require(wire.Wear.Calls == 1 && f.Axe.Durability == 99,
                "The actual first native hit failed to commit exactly one weapon wear attempt.");
            Resources(firstCut, f, firstPlan.CastId);
            Require(f.World.DispatchPlayerTargetSkills() == 0 && wire.Wear.Calls == 1,
                "An already completed native hit repeated weapon wear.");
            await RejectWithoutConsumption(f, wire, 51501, f.TargetActorId);
            f.Clock.AdvanceTo(firstPlan.StartedAt + TimeSpan.FromSeconds(1));
            var firstTimer = f.World.DispatchPlayerFury();
            Require(firstTimer.Updates == 1 && firstTimer.Faults.Count == 0, "The Session Fury timer faulted.");
            await wire.Refresh();
            var timerPackets = await wire.Drain();
            FuryValue(timerPackets.Single(packet => Id(packet) == CharacterResourcePackets.ClassResourceMessage), 14);

            // Cooldown expires at equality. The independent actor gate must
            // also have expired before another legitimate native cast starts.
            f.Clock.AdvanceTo(firstPlan.StartedAt + TimeSpan.FromMilliseconds(firstPlan.Profile.CooldownTenths * 100L));
            await wire.Skill(51501, f.TargetActorId);
            var secondPlan = f.World.Snapshot().PlayerSkillEvents!.Last().Plan;
            Require(secondPlan.CastId != firstPlan.CastId, "A valid subsequent cast reused or rejected the prior plan.");
            Started(await wire.Drain(), f, secondPlan);
            Require(wire.Wear.Calls == 1 && f.Axe.Durability == 99, "A subsequent cast consumed wear before its hit.");
            f.Clock.AdvanceTo(secondPlan.StartedAt + secondPlan.Profile.HitOffsets[0]);
            Require(f.World.DispatchPlayerTargetSkills() == 1, "A legitimate subsequent cast failed its cut.");
            var secondTimer = f.World.DispatchPlayerFury();
            Require(secondTimer.Updates == 1 && secondTimer.Faults.Count == 0, "The repeated cast did not complete Fury tier execution.");
            await wire.Refresh();
            var secondCut = await wire.Drain();
            Cut(secondCut, f, secondPlan);
            Resources(secondCut, f, secondPlan.CastId);
            Require(wire.Wear.Calls == 2 && f.Axe.Durability == 98, "Repeated legitimate casts did not own separate first-hit wear.");
            Require(secondCut.Any(packet => Id(packet) == BuffPackets.AddMessage)
                && secondCut.Any(packet => Id(packet) == InitialStatsPackets.DerivedStatsMessage)
                && f.Fury is { Value: 28, ActiveTierEffectId: 51241, Profile: { DerivedField72: var liveAttack } }
                && liveAttack > baseAttack && f.Progress.GetOrCreate(f.Character).DerivedField72 == baseAttack,
                "The repeated cast lost live Fury attributes or persisted the temporary percentage.");
            FuryValue(secondCut.Single(packet => Id(packet) == CharacterResourcePackets.ClassResourceMessage), 28);
        }
        Require(f.World.Snapshot().Actors.All(actor => actor.Kind != SceneActorKind.Player),
            "Closing the actual skill session retained its player lease.");
        var afterClose = f.Progress.GetOrCreate(f.Character);
        Require(afterClose.CurrentHp == 100 && afterClose.DerivedField72 == baseAttack
            && afterClose.ExtendedProperties[1] == 23 && f.Scalar("SELECT json_extract(profile_json,'$.FutureSkillField') FROM character_progress;") == 73,
            "Session close reset persistent HP/currency/future data or retained temporary Fury attributes.");
        await using var reconnected = await Transport.Open(f);
        var reentry = await reconnected.Enter();
        var ownState = new PacketReader(reentry.Single(packet => Id(packet) == ZoneCharacterPackets.StateMessage));
        Require(ownState.U16() == ZoneCharacterPackets.StateMessage && ownState.U32() == f.Character.Id,
            "Reconnection changed the character identity.");
        ownState.String(); ownState.String(); ownState.String(); ownState.U32(); ownState.Byte(); ownState.U32(); ownState.U16();
        Require(ownState.U32() == 100 && ownState.U32() == afterClose.MaxHp,
            "Reconnected S4038 did not publish persistent health.");
        Require(reentry.Single(packet => Id(packet) == InitialStatsPackets.DerivedStatsMessage)
                .SequenceEqual(InitialStatsPackets.DerivedStats(f.Progress.GetOrCreate(f.Character)))
            && reentry.All(packet => Id(packet) is not (BuffPackets.AddMessage or CharacterResourcePackets.ClassResourceMessage))
            && f.Fury is { Value: 0, ActiveTierEffectId: null },
            "Reconnected attributes came from the old Fury lease or replayed its resource history.");
    }

    private static async Task VerifyLastDurabilityWithoutTargetView(ClientResourceCatalog resources, SceneMapData actualMap)
    {
        var f = new Fixture(resources, actualMap, equip: true); f.SetAxeDurability(1);
        await using var wire = await Transport.Open(f); await wire.Enter();
        await wire.Skill(51501, f.TargetActorId);
        var plan = f.World.Snapshot().PlayerSkillEvents!.Single().Plan;
        Started(await wire.Drain(), f, plan);
        Require(wire.Wear.Calls == 0 && f.Axe.Durability == 1, "A nearly broken weapon wore before its first hit.");
        Require(f.World.MovePlayer(f.Fury!.OwnLease, new(SpawnX + 200, SpawnY + 200)), "The isolated target-view exit failed.");
        await wire.Refresh(); await wire.Drain();
        f.Clock.AdvanceTo(plan.StartedAt + plan.Profile.HitOffsets[0]);
        Require(f.World.DispatchPlayerTargetSkills() == 1, "The hidden-target first hit lost its accepted cast.");
        await wire.Refresh(); var packets = await wire.Drain();
        Resources(packets, f, plan.CastId);
        Require(wire.Wear.Calls == 1 && f.Axe.Durability == 0
            && f.Progress.GetOrCreate(f.Character) is { CurrentHp: 100, DerivedField72: 190, DerivedField60: 20 }
            && f.World.Snapshot().Actors.Single(actor => actor.ActorId == f.Character.Id).OffensiveCache?.WeaponDamage1 == 190
            && packets.Any(packet => Id(packet) == InitialStatsPackets.DerivedStatsMessage)
            && packets.All(packet => Id(packet) != SkillResultPackets.Message),
            "A last durability point failed atomic cache/native updates or emitted S8941 for an unseen target.");
        Require(f.World.DispatchPlayerTargetSkills() == 0 && wire.Wear.Calls == 1,
            "A hidden-target completed cut replayed its wear transaction.");
    }

    private static async Task VerifySweepSkill(ClientResourceCatalog resources, SceneMapData actualMap)
    {
        var f = new Fixture(resources, actualMap, equip: true, purchasedAxe: true, sweepTargets: true);
        await using var wire = await Transport.Open(f);
        await wire.Enter();
        var initial = f.World.Snapshot().Actors.ToDictionary(actor => actor.ActorId, actor => actor.CurrentHp);
        await wire.Skill(51502, f.TargetActorId);
        var started = await wire.Drain();
        var plan = f.World.Snapshot().PlayerSkillEvents!.Single().Plan;
        Require(plan.Profile.Definition.SkillId == 51502 && plan.Profile.Definition.AnimationSelector == 2030
            && plan.Profile.Area is { Radius: 5 }
            && plan.Profile.HitOffsets.SequenceEqual(new[]
            { TimeSpan.FromMilliseconds(400), TimeSpan.FromMilliseconds(900), TimeSpan.FromMilliseconds(1500) })
            && plan.Profile.CutPresentations!.Select(item => item.ReactionSelector).SequenceEqual(new uint[] { 1012, 201, 1012 })
            && started.Count(packet => Id(packet) == SkillCastPackets.StartMessage) == 1
            && started.Count(packet => Id(packet) == SkillCastPackets.ActionMessage) == 1
            && started.All(packet => Id(packet) != RequestFailurePackets.FailureMessage)
            && f.Fury is { Value: 25 } && f.Axe.Durability == 100 && wire.Wear.Calls == 0,
            "The actual body2 sweep did not start action2030, all three native keys, its target circle or cast resources.");
        var action = new PacketReader(started.Single(packet => Id(packet) == SkillCastPackets.ActionMessage));
        Require(action.U16() == SkillCastPackets.ActionMessage && action.U32() == plan.CastId
            && action.U32() == f.TargetActorId && action.U16() == 51502
            && action.U32() == plan.Profile.CooldownTenths && plan.Profile.CooldownTenths > 0,
            "Sweep omitted a real cooldown deadline or used a stale target/cast identity.");
        action.Raw(12);
        Require(action.U32() == 2030 && action.U16() == 0 && action.U16() == 0
            && action.Byte() == 0 && action.Byte() == 0 && action.Byte() == 0,
            "Sweep action did not carry the current native selector and qualified trailing fields.");
        action.End();
        var committedTargets = new HashSet<uint>();
        for (var index = 0; index < plan.Profile.HitOffsets.Count; index++)
        {
            f.Clock.AdvanceTo(plan.StartedAt + plan.Profile.HitOffsets[index]);
            f.World.DispatchPlayerTargetSkills();
            await wire.Refresh();
            var packets = await wire.Drain();
            var results = packets.Where(packet => Id(packet) == SkillResultPackets.Message).ToArray();
            foreach (var packet in results)
            {
                var reader = new PacketReader(packet);
                Require(reader.U16() == SkillResultPackets.Message && reader.U16() == 51502,
                    "A sweep cut used another skill's result.");
                var target = reader.U32();
                Require(target == f.TargetActorId || target == f.NearbyActorId,
                    "Sweep damaged a target outside its current target circle.");
                Require(reader.U32() == f.Character.Id && reader.U32() > 0 && reader.U32() == 1
                    && reader.U32() == plan.Profile.CutPresentations![index].ReactionSelector
                    && reader.Byte() == 0 && reader.Byte() == (index == 0 ? 1 : 0),
                    "A sweep result lost its authoritative damage, native per-key reaction or first-key marker.");
                reader.End(); committedTargets.Add(target);
            }
            Require(packets.All(packet => Id(packet) != RequestFailurePackets.FailureMessage)
                && wire.Wear.Calls == 1 && f.Axe.Durability == 99 && f.Axe.Field58 == 100,
                "Sweep refused after acceptance or charged weapon wear once per victim/cut.");
            if (index == 0) Resources(packets, f, plan.CastId);
        }
        Require(committedTargets.SetEquals(new[] { f.TargetActorId, f.NearbyActorId })
            && f.World.Snapshot().Actors.Single(actor => actor.ActorId == f.OutsideActorId).CurrentHp == initial[f.OutsideActorId]
            && f.World.DispatchPlayerTargetSkills() == 0,
            "Native sweep results reached only its selected target, crossed the radius or replayed a completed cut.");
        // This untouched visible monster also proves recasting the same skill
        // after its real cooldown, even when the original victims died.
        Require(f.World.MovePlayer(f.Fury!.OwnLease, new(SpawnX + 11, SpawnY)),
            "The isolated sweep cooldown target move failed.");
        await wire.Refresh(); await wire.Drain();
        await RejectWithoutConsumption(f, wire, 51502, f.OutsideActorId);
        f.Clock.AdvanceTo(plan.StartedAt + TimeSpan.FromMilliseconds(plan.Profile.CooldownTenths * 100L));
        await wire.Skill(51502, f.OutsideActorId);
        var second = await wire.Drain();
        var nextPlan = f.World.Snapshot().PlayerSkillEvents!.Last().Plan;
        Require(nextPlan.CastId != plan.CastId && nextPlan.TargetActorId == f.OutsideActorId
            && second.Any(packet => Id(packet) == SkillCastPackets.ActionMessage)
            && second.All(packet => Id(packet) != RequestFailurePackets.FailureMessage)
            && f.Axe.Durability == 99 && wire.Wear.Calls == 1,
            "Sweep cooldown failed to expire at equality or a new accepted cast consumed wear before impact.");
        Console.WriteLine("Body2 sweep51502: native action2030, positive cooldown/expiry, three Motion keys, multiple S8941 targets/radius and one wear PASS.");
    }

    private static async Task RejectWithoutConsumption(Fixture f, Transport wire, ushort skill, uint target)
    {
        var before = f.World.Snapshot();
        var inventory = f.Inventory.Get(f.Character.AccountId, f.Character.Id);
        var profile = f.RawProfile();
        var fury = f.Fury;
        await wire.Skill(skill, target);
        var replies = await wire.Drain();
        Require(replies.Count == 1, "A rejected skill produced unrelated resource or action updates.");
        var failure = new PacketReader(replies[0]);
        Require(failure.U16() == SkillCastPackets.StartMessage && failure.U16() == skill
            && failure.U32() == 0 && failure.U32() == 0 && failure.Byte() == 0 && failure.Byte() == 0,
            "A rejected C59811 did not release its native UI and action wait states."); failure.End();
        var after = f.World.Snapshot();
        Require(after.LastPlayerSkillSequence == before.LastPlayerSkillSequence
            && after.LastPlayerFurySequence == before.LastPlayerFurySequence
            && after.Actors.Select(actor => (actor.ActorId, actor.CurrentHp)).SequenceEqual(before.Actors.Select(actor => (actor.ActorId, actor.CurrentHp)))
            && f.Inventory.Get(f.Character.AccountId, f.Character.Id).Items.SequenceEqual(inventory.Items)
            && f.RawProfile() == profile && f.Fury?.Value == fury?.Value
            && f.Fury?.ActiveTierEffectId == fury?.ActiveTierEffectId,
            "A refused skill changed HP, durability, a persistent profile, Fury or a scheduled cast.");
    }

    private static void Started(IReadOnlyList<byte[]> packets, Fixture f, ScenePlayerTargetSkillPlan plan)
    {
        var start = packets.Where(packet => Id(packet) is SkillCastPackets.StartMessage or SkillCastPackets.ActionMessage).ToArray();
        Require(start.Length == 2 && Id(start[0]) == SkillCastPackets.StartMessage && Id(start[1]) == SkillCastPackets.ActionMessage
            && packets.All(packet => Id(packet) != RequestFailurePackets.FailureMessage)
            && BinaryPrimitives.ReadUInt32LittleEndian(start[1].AsSpan(2)) == plan.CastId
            && BinaryPrimitives.ReadUInt32LittleEndian(start[1].AsSpan(6)) == f.TargetActorId
            && plan.Profile.Definition.SkillId == 51501 && plan.Profile.Definition.AnimationSelector == 2029
            && plan.Profile.HitOffsets is [var hit]
            && hit == (f.WeaponTemplateId == 110178 ? TimeSpan.Zero : TimeSpan.FromMilliseconds(700)),
            "The real current skill did not traverse native start/action and its selected body's literal-hit timing.");
    }

    private static void Cut(IReadOnlyList<byte[]> packets, Fixture f, ScenePlayerTargetSkillPlan plan)
    {
        var committed = f.World.Snapshot().PlayerSkillEvents!.Last(item => item.Kind == SceneOrdinaryCombatEventKind.CutCommitted && item.Plan.CastId == plan.CastId);
        var change = committed.HealthChange ?? throw new InvalidOperationException("The current Session cut did not commit HP.");
        var resolved = committed.Plan.Result ?? throw new InvalidOperationException("The actual cut did not resolve damage.");
        Require(change.ActualDamage > 0, "The deterministic current Session hit did not commit actual HP.");
        var health = packets.Where(packet => Id(packet) == ActorStatePackets.PropertyDeltaMessage
            && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)) == f.TargetActorId).ToArray();
        Require(health.Length == 1, "The actual Session cut duplicated or lost its HP delta.");
        var hp = new PacketReader(health[0]); hp.U16(); hp.U32();
        Require(hp.U16() == 0 && unchecked((int)hp.U32()) == -(int)change.ActualDamage,
            "The native target HP delta differs from the authoritative commit."); hp.End();
        var result = new PacketReader(packets.Single(packet => Id(packet) == SkillResultPackets.Message));
        Require(result.U16() == SkillResultPackets.Message && result.U16() == 51501
            && result.U32() == f.TargetActorId && result.U32() == f.Character.Id
            && unchecked((int)result.U32()) == resolved.ResolvedDamage && result.U32() == 1
            && result.U32() == 0 && result.Byte() == 0 && result.Byte() == 1,
            "The actual Session hit used a placeholder or a guessed S8941 target/source/result shape."); result.End();
        Require(f.World.Snapshot().Actors.Single(actor => actor.ActorId == f.TargetActorId).CurrentHp == change.AfterHp,
            "The completed native result did not share its authoritative target state.");
    }

    private static void FuryValue(byte[] packet, uint value)
    {
        var r = new PacketReader(packet);
        Require(r.U16() == CharacterResourcePackets.ClassResourceMessage && r.U32() == 4 && r.U32() == value,
            "The real Session Fury timer used a guessed actor property or wrong value."); r.End();
    }
    private static void Resources(IReadOnlyList<byte[]> packets, Fixture f, uint castId)
    {
        var cut = f.World.Snapshot().PlayerSkillEvents!.Single(item => item.Kind == SceneOrdinaryCombatEventKind.CutCommitted
            && item.Plan.CastId == castId && item.WeaponResources is not null);
        var receipt = cut.WeaponResources ?? throw new InvalidOperationException("The actual first hit did not journal its committed weapon receipt.");
        Require(receipt.DurabilityChanged && receipt.Before.Items.Single(item => item.TemplateId == f.WeaponTemplateId).Durability
                == receipt.After.Items.Single(item => item.TemplateId == f.WeaponTemplateId).Durability + 1,
            "The accepted skill receipt did not own one atomic durability decrement.");
        var expected = InventoryPackets.Updates(receipt.Before, receipt.After, f.Inventory.GetDefinition).ToArray();
        Require(expected.Length > 0 && expected.All(update => packets.Any(packet => packet.SequenceEqual(update))),
            "The actual Session first-hit journal lost native equipped-instance updates.");
        if (receipt.AttributesChanged)
            Require(packets.Any(packet => packet.SequenceEqual(InitialStatsPackets.DerivedStats(receipt.Profile))),
                "The first-hit resource commit changed caches without native S8825.");
    }
    private static byte[] ReferenceHash()
    {
        using var file = new FileStream(Canonical, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return SHA256.HashData(file);
    }
    private static ushort Id(byte[] packet) => BinaryPrimitives.ReadUInt16LittleEndian(packet);

    private sealed class Fixture
    {
        public string DatabasePath { get; }
        public BusinessDatabaseTarget Target { get; }
        public Character Character { get; }
        public CharacterProgressStore Progress { get; }
        public InventoryStore Inventory { get; }
        public ClientSkillCatalog Skills { get; }
        public ClientPlayerOrdinaryCombatCatalog OrdinaryCombat { get; }
        public ClientMainWeaponCatalog Weapons { get; }
        public CountingEquipmentAdapter Contributions { get; }
        public PlayerWeaponResourceStore WeaponResources { get; }
        public PlayerTargetSkillServices Services { get; }
        public SceneMapData Map { get; }
        public Clock Clock { get; } = new();
        public ZoneSceneDefinition Scene { get; }
        public SharedSceneInstance World => Scene.World;
        public uint TargetActorId { get; }
        public uint HiddenActorId { get; }
        public uint NearbyActorId { get; }
        public uint OutsideActorId { get; }
        public ScenePlayerFurySnapshot? Fury => World.Snapshot().PlayerFurySnapshots!.SingleOrDefault(item => item.OwnLease.ActorId == Character.Id);
        public uint WeaponTemplateId { get; }
        public InventoryItem Axe => Inventory.Get(Character.AccountId, Character.Id).Items.Single(item => item.TemplateId == WeaponTemplateId);
        public Fixture(ClientResourceCatalog resources, SceneMapData actualMap, bool equip, bool purchasedAxe = false,
            bool sweepTargets = false, uint? targetPlacement = null, bool targetBoundsMissing = false,
            uint classMask = 4, uint? testWeapon = null, uint? targetMaxHp = null, string? databasePath = null,
            bool qualifyNoRoute = false, uint? castItem = null, float targetOffsetX = 1, bool chainTargets = false,
            DevelopmentDatabaseTestFixture? development = null)
        {
            DatabasePath = databasePath ?? Path.Combine("work", "tmp", "tests", "targeted-session-" + Guid.NewGuid().ToString("N"), "business.db");
            Target = development?.Target ?? (BusinessDatabaseTarget)DatabasePath;
            var characters = new CharacterStore(Target);
            if (development is null) characters.Initialize();
            var account = development?.CreateAccount("skill-session") ?? characters.GetOrCreateLocalAccount("targeted-skill-session-test");
            var appearance = new byte[32];
            // The reported live character has body2 (char/l.kfm). Its current
            // action2029 literal hit is .078s -> 0 tenths, so it must execute at
            // the next dispatch, without applying the g-body's .78s timing.
            if (purchasedAxe || classMask != 4) BinaryPrimitives.WriteUInt64LittleEndian(appearance.AsSpan(24, 8), 2UL << 36);
            Character = development?.CreateCharacter(account, 0, "技能整链测试", checked((int)classMask), appearance)
                ?? characters.Create(account, 0, "技能整链测试", checked((int)classMask), appearance);
            Progress = new(Target); Progress.GetOrCreate(Character);
            var items = new ClientItemCatalog(new ClientDataCatalog(Canonical, GameHash, IndexHash), resources);
            Inventory = new(Target, items.GetItem);
            WeaponTemplateId = testWeapon ?? (purchasedAxe ? 110178u : 10002u);
            var initial = StarterInventory.ForClass(classMask).Select(item => new InitialInventoryItem(1, item.Slot, item.TemplateId,
                item.Quantity, item.BindFlags, item.Field58)).ToList();
            if (castItem is { } reagent) initial.Add(new InitialInventoryItem(0, 25, reagent, 2, 0, 0));
            if (!purchasedAxe) initial.Add(new(0, 0, WeaponTemplateId, 1));
            Inventory.EnsureInitial(account, Character.Id, "Impact58ObservedClass4-v1",
                [new(0, 30), new(1, 32, InventoryContainerKind.Equipment)],
                initial);
            if (development is null)
                Execute("UPDATE character_vitals SET current_hp=100; UPDATE character_progress SET profile_json=json_set(profile_json,'$.FutureSkillField',73); INSERT OR REPLACE INTO character_currency_balances SELECT character_id,0,1,23,0 FROM character_progress;");
            else
            {
                using var db = BusinessDatabase.OpenForCharacter(Target, Character.Id);
                using var tx = db.BeginTransaction();
                BusinessDatabase.RequireOwner(db, tx, account, Character.Id);
                CharacterProfilePersistence.Patch(db, tx, Character.Id, new Dictionary<string, object?>
                { [nameof(CharacterInitialProfile.CurrentHp)] = 100u, ["FutureSkillField"] = 73 });
                CharacterCurrencyStore.Set(db, tx, Character.Id, 1, 23);
                tx.Commit();
            }
            if (purchasedAxe)
            {
                var shops = new ClientNpcShopCatalog(resources, items);
                var purchases = new NpcShopPurchaseStore(DatabasePath, Inventory, shops.GetStore);
                var context = new NpcShopContext(0x80001000, 10210, Guid.NewGuid(), new(1, Guid.NewGuid()),
                    new("S002"), 514, "equipment_shop");
                var receipt = purchases.Purchase(account, Character.Id, context, new(2, 1, 0));
                Require(receipt.After.Items.Single(item => item.TemplateId == WeaponTemplateId) is
                { Quantity: 1, Durability: 100, Field58: 100, QualityCode: 4, AttributeQuality: not null, QualityCombos: not null },
                    "The isolated canonical shop did not generate a real quality4 axe instance.");
                using var connection = new SqliteConnection($"Data Source={DatabasePath}"); connection.Open();
                using var command = connection.CreateCommand();
                command.CommandText = "UPDATE inventory_items SET attribute_quality=$quality,quality_combo0=$c0,quality_combo1=$c1,quality_combo2=$c2,quality_combo3=0 WHERE template_id=$id;";
                command.Parameters.AddWithValue("$quality", new ItemAttributeQuality(117, 120, 117, 114, 113, 113).Packed);
                command.Parameters.AddWithValue("$c0", new ItemQualityCombo(2165, 0).Packed);
                command.Parameters.AddWithValue("$c1", new ItemQualityCombo(753, 110).Packed);
                command.Parameters.AddWithValue("$c2", new ItemQualityCombo(378, 119).Packed);
                command.Parameters.AddWithValue("$id", WeaponTemplateId);
                Require(command.ExecuteNonQuery() == 1, "The isolated live-quality reproduction did not identify one bought instance.");
            }
            if (equip) Inventory.Move(account, Character.Id, new(0, 0), new(1, 5), 1);
            Skills = new(resources);
            OrdinaryCombat = new(resources);
            Contributions = new(new ClientMainWeaponStrengtheningAdapter(resources, items.GetItem));
            Weapons = new(resources, Contributions);
            WeaponResources = new(Target, Weapons);
            Services = new(new(resources), new(resources), new(resources), new(resources), new(resources));
            var eligible = actualMap.Biology.Where(placement => placement.ClientId is not null
                && placement.Definition.TemplateCategory is not (4 or 11)
                && placement.Definition.TemplateLevel <= 10 && placement.Definition.TemplateMaxHp >= 400
                && ScenePlacementPolicy.Evaluate(placement).SpawnEligible
                && SceneOrdinaryAiProfileFactory.CreateForPlacement(placement) is not null
                && SceneBiologyPlayerCombatProfile.TryCreate(placement.Definition, out _, out _))
                .DistinctBy(placement => placement.ClientId).Take(sweepTargets ? 4 : 2).ToArray();
            Require(eligible.Length == (sweepTargets ? 4 : 2), "Current ordinary AI templates with actual combat profiles are required.");
            if (targetPlacement is { } selectedPlacement)
            {
                eligible[0] = actualMap.Biology.Single(placement => placement.ClientId == selectedPlacement);
                if (eligible[1].ClientId == selectedPlacement)
                    eligible[1] = actualMap.Biology.First(placement => placement.ClientId is not null
                        && placement.ClientId != selectedPlacement
                        && ScenePlacementPolicy.Evaluate(placement).SpawnEligible
                        && SceneOrdinaryAiProfileFactory.CreateForPlacement(placement) is not null
                        && SceneBiologyPlayerCombatProfile.TryCreate(placement.Definition, out _, out _));
                if (targetBoundsMissing)
                    eligible[0] = eligible[0] with { Definition = eligible[0].Definition with { CandidateModelBounds = null } };
            }
            if (targetMaxHp is { } testHp)
            {
                eligible[0] = eligible[0] with { Definition = eligible[0].Definition with { TemplateMaxHp = testHp } };
                if (chainTargets) eligible = eligible.Select(p => p with
                    { Definition = p.Definition with { TemplateMaxHp = testHp } }).ToArray();
            }
            // Keep canonical definitions, IDs and models. This session fixture
            // uses individual stationary ordinary-AI targets at controlled coordinates;
            // population generators and their patrol-slot births have separate tests.
            // Dedicated non-AI reproductions retain their exact canonical route.
            eligible = eligible.Select(p => SceneOrdinaryAiProfileFactory.CreateForPlacement(p) is null
                ? p : p with { Patrol = null, PatrolClientKey = qualifyNoRoute ? "0" : p.PatrolClientKey }).ToArray();
            Map = actualMap with
            {
                Biology = sweepTargets
                    ? [eligible[0] with { X = SpawnX + 1, Y = SpawnY },
                        eligible[1] with { X = SpawnX + 1000, Y = SpawnY + 1000 },
                        eligible[2] with { X = SpawnX + (chainTargets ? 2 : 4), Y = SpawnY },
                        eligible[3] with { X = SpawnX + (chainTargets ? 3.5f : 12), Y = SpawnY }]
                    : [eligible[0] with { X = SpawnX + targetOffsetX, Y = SpawnY },
                        eligible[1] with { X = SpawnX + 1000, Y = SpawnY + 1000 }]
            };
            Scene = ZoneSceneRuntime.CreateSharedScene(Map, Clock, new(SpawnRadius: 20, DespawnRadius: 25, TickMilliseconds: 10000), new HitRandom());
            var actors = World.Snapshot().Actors;
            TargetActorId = actors.Single(actor => actor.PlacementId == eligible[0].ClientId).ActorId;
            HiddenActorId = actors.Single(actor => actor.PlacementId == eligible[1].ClientId).ActorId;
            if (sweepTargets)
            {
                NearbyActorId = actors.Single(actor => actor.PlacementId == eligible[2].ClientId).ActorId;
                OutsideActorId = actors.Single(actor => actor.PlacementId == eligible[3].ClientId).ActorId;
            }
        }
        public string RawProfile()
        {
            using var connection = BusinessDatabase.Open(Target, readOnly: true);
            using var query = connection.CreateCommand(); query.CommandText = "SELECT profile_json FROM character_profile_snapshots WHERE character_id=@character;";
            query.Parameters.AddWithValue("@character", Character.Id);
            return (string)query.ExecuteScalar()!;
        }
        public long Scalar(string sql)
        {
            using var connection = new SqliteConnection($"Data Source={DatabasePath};Mode=ReadOnly"); connection.Open();
            using var query = connection.CreateCommand(); query.CommandText = sql; return Convert.ToInt64(query.ExecuteScalar());
        }
        public void Execute(string sql)
        {
            using var connection = new SqliteConnection($"Data Source={DatabasePath}"); connection.Open();
            using var command = connection.CreateCommand(); command.CommandText = sql; command.ExecuteNonQuery();
        }
        public void SetAxeDurability(ushort durability) => Execute("UPDATE inventory_items SET durability=" + durability + " WHERE template_id=" + WeaponTemplateId + ";");
        public void SetTargetEffects(SceneKnownEnchantState state)
            => SetSceneEffects(TargetActorId, state);
        public void SetSceneSourceEffects(SceneKnownEnchantState state)
            => SetSceneEffects(Fury!.OwnLease.ActorId, state);
        private void SetSceneEffects(uint actorId, SceneKnownEnchantState state)
        {
            // Controlled test-only injection into this isolated incarnation.
            // There is no public common-effect registration adapter yet; this
            // verifies its qualification boundary rather than inventing one.
            var gate = typeof(SharedSceneInstance).GetField("gate", PrivateInstance)!.GetValue(World)!;
            lock (gate)
            {
                var entries = (IDictionary)typeof(SharedSceneInstance).GetField("actors", PrivateInstance)!.GetValue(World)!;
                var entry = entries[actorId]!;
                entry.GetType().GetProperty("KnownEnchants")!.SetValue(entry, state);
            }
        }
    }

    private sealed class Clock : TimeProvider
    {
        private long ticks;
        private readonly DateTimeOffset origin = DateTimeOffset.UtcNow;
        public override DateTimeOffset GetUtcNow() => origin.AddTicks(ticks);
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => ticks;
        public void AdvanceTo(TimeSpan time)
        {
            Require(time.Ticks >= ticks, "The test clock must move forward."); ticks = time.Ticks;
        }
    }
    private sealed class HitRandom : ICandidateOrdinaryMeleeRandom { public int Next(int maximum) => maximum / 2; }
    private sealed class WearRandom : ICandidateOrdinaryMeleeRandom
    {
        public int Calls { get; private set; }
        public int Next(int maximum) { Require(maximum == 100, "Weapon wear requested a different probability domain."); Calls++; return 0; }
    }
    private sealed class CountingEquipmentAdapter(IPlayerEquipmentContributionAdapter actual) : IPlayerEquipmentContributionAdapter
    {
        public int RebuildCalls { get; private set; }
        public bool TryCreateContribution(MainWeaponDefinition definition, InventoryItem instance,
            out MainWeaponAttributeContribution? contribution, out string? reason)
            => actual.TryCreateContribution(definition, instance, out contribution, out reason);
        public bool TryRebuild(CharacterInitialProfile profile, InventorySnapshot inventory,
            WeaponAttributePercentages? activeAttributePercentages,
            out StrengtheningAttributeProjection? projection, out string? reason)
        {
            RebuildCalls++;
            return actual.TryRebuild(profile, inventory, activeAttributePercentages, out projection, out reason);
        }
        public bool TryCreateUnarmed(CharacterInitialProfile profile, InventorySnapshot inventory,
            WeaponAttributePercentages? activeAttributePercentages,
            out PlayerUnarmedCombatCapability? capability, out string? reason)
            => actual.TryCreateUnarmed(profile, inventory, activeAttributePercentages, out capability, out reason);
    }
    private sealed class Transport(TcpClient client, TcpClient accepted, GameConnection connection,
        Peer peer, ZoneSession session, WearRandom wear) : IAsyncDisposable
    {
        private readonly CancellationTokenSource timeout = new(TimeSpan.FromSeconds(30));
        public WearRandom Wear { get; } = wear;
        public PlayerWeaponResourceReceipt ReadEquipment() => (PlayerWeaponResourceReceipt)typeof(ZoneSession)
            .GetMethod("ReadCombatEquipment", PrivateInstance)!.Invoke(session, [0f])!;
        public ScenePlayerLease Lease => (ScenePlayerLease)typeof(ZoneSession).GetField("sceneLease", PrivateInstance)!.GetValue(session)!;
        public static async Task<Transport> Open(Fixture f, PlayerReviveServices? revive = null,
            AdventureRoadServices? adventureRoad = null, CharacterStatPointStore? statPoints = null)
        {
            var listener = new TcpListener(IPAddress.Loopback, 0); listener.Start();
            try
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
                var accept = listener.AcceptTcpClientAsync(timeout.Token); var client = new TcpClient();
                await client.ConnectAsync(IPAddress.Loopback, ((IPEndPoint)listener.LocalEndpoint).Port, timeout.Token);
                var accepted = await accept; var connection = new GameConnection(accepted.GetStream());
                var handshake = connection.HandshakeAsync(timeout.Token);
                var peer = await Peer.OpenAsync(client.GetStream(), timeout.Token); await handshake;
                var session = new ZoneSession(f.Character, f.Progress, f.Inventory, [], sceneMap: f.Map,
                    skillCatalog: f.Skills, sharedSceneDefinition: f.Scene, combatStore: new(f.Target),
                    mainWeaponCatalog: f.Weapons, weaponResources: f.WeaponResources, targetSkills: f.Services,
                    playerCombatCatalog: f.OrdinaryCombat,
                    locationStore: revive is null ? null : new(f.Target), reviveServices: revive, adventureRoad: adventureRoad,
                    statPoints: statPoints);
                var wear = new WearRandom();
                typeof(ZoneSession).GetField("resourceRandom", PrivateInstance)!.SetValue(session, wear);
                return new(client, accepted, connection, peer, session, wear);
            }
            finally { listener.Stop(); }
        }
        public async Task<IReadOnlyList<byte[]>> Enter()
        {
            // Outer ticket authentication is covered by LocalServer tests.
            // Its native S12767 starts the actual ZoneSession initialization.
            await connection.SendAsync(ZonePackets.AuthenticationReady(), timeout.Token);
            Require((await peer.ReadAsync(timeout.Token)).SequenceEqual(ZonePackets.AuthenticationReady()), "Native Zone authentication-ready framing changed.");
            var entered = new List<byte[]>();
            await Request(new PacketWriter(43672).Build()); entered.Add(await peer.ReadAsync(timeout.Token));
            foreach (var id in ZoneInitializationPackets.RequestSequence)
            {
                await Request(new PacketWriter(id).Build()); var reply = await peer.ReadAsync(timeout.Token);
                Require(Id(reply) == ZoneInitializationPackets.ResponseMessage(id), "Current Zone initialization lost its serial response."); entered.Add(reply);
            }
            await Request(new PacketWriter(15433).Build()); entered.AddRange(await Drain()); return entered;
        }
        public Task Skill(ushort skill, uint target, ushort flags = 0) => Request(new PacketWriter(CombatRequests.TargetedSkillMessage).U16(skill).U32(target).U16(flags).Build());
        public Task CenteredSkill(ushort skill, ushort flags = 1) => Request(new PacketWriter(CombatRequests.CenteredSkillMessage).U16(skill).U32(0).U16(flags).Build());
        public Task Ordinary(uint target) => Request(new PacketWriter(CombatRequests.OrdinaryAttackMessage).U32(target).Byte(0).Build());
        public Task Move(InventoryAddress source, InventoryAddress target) => Request(new PacketWriter(InventoryRequests.MoveMessage)
            .U16(source.Kind).U16(source.Slot).U16(source.Group).U16(target.Kind).U16(target.Slot).U16(target.Group).Build());
        public async Task Request(byte[] packet)
        {
            await peer.SendAsync(packet, timeout.Token);
            var received = await connection.ReceiveAsync(timeout.Token) ?? throw new IOException("The test request stream closed.");
            var reader = new PacketReader(received); var id = reader.U16();
            Require(await session.HandleAsync(id, reader, connection, timeout.Token), "The actual ZoneSession did not handle its native request.");
        }
        public async Task Refresh()
        {
            var runtime = (ZoneSceneRuntime)typeof(ZoneSession).GetField("scene", PrivateInstance)!.GetValue(session)!;
            Require(await runtime.RefreshAsync(connection, timeout.Token), "The actual Session scene lease expired.");
        }
        public void SetSelfEffects(SceneKnownEnchantState state) => typeof(ZoneSession).GetField("knownSelfEffects", PrivateInstance)!.SetValue(session, state);
        public void SetRegisteredValues(IReadOnlyDictionary<ushort, ushort> values) => typeof(ZoneSession).GetField("registeredSkills", PrivateInstance)!.SetValue(session, values);
        public IReadOnlyDictionary<ushort, ushort> RegisteredValues() =>
            (IReadOnlyDictionary<ushort, ushort>)typeof(ZoneSession).GetField("registeredSkills", PrivateInstance)!.GetValue(session)!;
        public void ValidateProgressProfile(CharacterInitialProfile proposed) => session.ValidatePlayerProgressProfile(proposed);
        public async Task<PlayerProgressCommit<T>?> CommitProgress<T>(
            Func<SharedSceneActor, float, ScenePersistedHealth<T>> persist,
            Func<PlayerProgressCommit<T>, IReadOnlyList<byte[]>> packets, bool alreadyLocked = false,
            bool progressPublisher = false)
        {
            Func<PlayerProgressCommit<T>, CancellationToken, Task> publish = async (commit, token) =>
            {
                if (progressPublisher)
                    await PlayerProgressPublisher.PublishAsync(connection, checked((uint)session.CharacterId),
                        checked((uint)session.CharacterId), commit.Before, commit.Profile, token,
                        abilities: commit.NewAbilities, updatedAbilities: commit.UpdatedAbilities);
                else foreach (var packet in packets(commit)) await connection.SendAsync(packet, token);
            };
            if (!alreadyLocked) return await session.CommitPlayerProgressAsync(persist, publish, timeout.Token);
            // Simulate a future HandleCoreAsync reward handler: operationGate
            // is already held, so entering the public wrapper would deadlock.
            var gate = (SemaphoreSlim)typeof(ZoneSession).GetField("operationGate", PrivateInstance)!.GetValue(session)!;
            await gate.WaitAsync(timeout.Token);
            try
            {
                return await (Task<PlayerProgressCommit<T>?>)typeof(ZoneSession)
                    .GetMethod("CommitPlayerProgressCoreAsync", PrivateInstance)!.MakeGenericMethod(typeof(T))
                    .Invoke(session, [persist, publish, timeout.Token, null])!;
            }
            finally { gate.Release(); }
        }
        public async Task<IReadOnlyList<byte[]>> Drain()
        {
            await connection.SendAsync(new PacketWriter(ushort.MaxValue).Build(), timeout.Token);
            var packets = new List<byte[]>();
            while (true) { var packet = await peer.ReadAsync(timeout.Token, includeEconomicNotifications: true); if (Id(packet) == ushort.MaxValue) return packets; packets.Add(packet); }
        }
        public async ValueTask DisposeAsync()
        {
            await timeout.CancelAsync(); await session.DisposeAsync(); await connection.DisposeAsync();
            accepted.Dispose(); client.Dispose(); timeout.Dispose();
        }
    }
    private static void Require(bool valid, string reason) { if (!valid) throw new InvalidOperationException(reason); }
}
