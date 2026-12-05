using System.Buffers.Binary;
using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static class PlayerAttributeProducerIntegrationTests
{
    public static Task Run()
    {
        var resources = new ClientResourceCatalog("work/runtime/sqlite/impact_client_18_0_1_58.db",
            ClientPlayerAttributeCatalog.CurrentGameSha256, ClientPlayerAttributeCatalog.CurrentPackageIndexSha256);
        var items = new ClientItemCatalog(new(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256), resources);
        var catalog = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new(resources));
        CheckEquipmentSets(catalog, resources, items);
        var armor = StarterInventory.ForClass(4).Select((e, i) => new InventoryItem(i + 2, 1, 1,
            e.Slot, e.TemplateId, 1, e.Durability, e.BindFlags, e.Field58)).ToArray();
        var axe = new InventoryItem(1, 1, 1, 5, 10002, 1, 100, Field58: 100)
        { StrengthLevel = 1, StrengthMultiplier = 1.02f, StrengthPotential = 300 };
        var inventory = new InventorySnapshot([new(0, 30), new(1, 18, InventoryContainerKind.Equipment)], armor.Append(axe).ToArray());
        var rebuilt = catalog.Rebuild(CharacterInitialProfile.Create(4) with { CurrentHp = 100 }, inventory);
        var plan = rebuilt.Profile.AttributeBuildPlan!;
        var ordered = new PlayerAttributeFactory(31, PlayerAttributeMacroFactory.QualifiedDefinitions);
        var orders = Enumerable.Range(0, 3).Select(i => new AttributeSource(AttributeSourceKind.Equipment, "order/" + i)).ToArray();
        PlayerAttributeSourceUpdate Ordered(int index, float value) => new(orders[index],
            [ordered.Create(orders[index], 0, "basic.rate.attack", value, PlayerAttributeBuildPlan.Add) with { EvaluationOrder = index }]);
        ordered.ApplyBatch([Ordered(0, 0.000001f), Ordered(1, 0.000001f), Ordered(2, 50)]);
        var orderedBits = BitConverter.SingleToUInt32Bits((float)ordered.ReadSnapshot(DateTimeOffset.UnixEpoch).Channels["basic.rate.attack"].Value);
        ordered.RemoveSource(orders[0]);
        ordered.ApplyBatch([Ordered(0, 0.000001f)]);
        Require(orderedBits == 0x42480001 && BitConverter.SingleToUInt32Bits((float)ordered.ReadSnapshot(DateTimeOffset.UnixEpoch)
            .Channels["basic.rate.attack"].Value) == orderedBits, "Source replacement changed the qualified float32 equipment evaluation order.");
        var factory = plan.CreateFactory(17);
        var start = factory.ReadSnapshot(DateTimeOffset.UnixEpoch);
        Require(start.CanCalculateCombat && start.Offensive == rebuilt.OffensiveCache && start.Defensive == rebuilt.DefensiveCache
            && start.Core!.MainWeaponAttack == 335 && start.Core.PanelProfile!.CurrentHp == 100, "Unified native equipment output changed.");
        Require(factory.ReadSources(AttributeSourceKind.Equipment).Count == 4
            && factory.ReadSources(AttributeSourceKind.Progression).SequenceEqual(new[] { PlayerAttributeBuildPlan.LevelSource, PlayerAttributeBuildPlan.PointsSource })
            && start.Channels["weapon.main-attack"].Sources.Single().Source == new AttributeSource(AttributeSourceKind.Equipment, "equipped/1"),
            "Equipment instances, level or allocated points lost independent source identity.");
        Require(!plan.Publish(factory).Published && ReferenceEquals(start, factory.ReadSnapshot(DateTimeOffset.UnixEpoch))
            && catalog.Rebuild(rebuilt.Profile, inventory).Profile == rebuilt.Profile, "Repeated input rebuilt/stacked the same source.");
        var json = JsonSerializer.Serialize(rebuilt.Profile);
        Require(!json.Contains("AttributeBuildPlan", StringComparison.Ordinal)
            && JsonSerializer.Deserialize<CharacterInitialProfile>(json)!.AttributeBuildPlan is null,
            "Transient actor contributions leaked into profile persistence.");
        var durableOnly = rebuilt.Profile with { AttributeBuildPlan = null };
        Require(durableOnly == rebuilt.Profile && durableOnly.AttributeBuildPlan is null && rebuilt.Profile.AttributeBuildPlan is not null,
            "Runtime plan changed profile value equality or a clone changed the original plan.");
        var nakedInventory = inventory with { Items = [] };
        var firstClass = catalog.Rebuild(CharacterInitialProfile.Create(1), nakedInventory).Profile.AttributeBuildPlan!.CreateFactory(19);
        var firstClassFrame = firstClass.ReadSnapshot(DateTimeOffset.UnixEpoch);
        var secondClass = catalog.Rebuild(CharacterInitialProfile.Create(2), nakedInventory).Profile.AttributeBuildPlan!;
        Require(secondClass.Publish(firstClass).Published && firstClass.ReadSnapshot(DateTimeOffset.UnixEpoch).Core!.PanelProfile!.ClassMask == 2
            && firstClassFrame.Core!.PanelProfile!.ClassMask == 1, "Equal naked numeric values retained a stale class qualification context.");
        var secondaryDefinition = resources.GetAll("C_Item.ini").Where(r => r.ClientId.HasValue && r.Fields[8] == "7"
            && r.Fields[13] is "" or "0" or "1").OrderBy(r => r.ClientId)
            .Select(r => items.GetItem(r.ClientId!.Value)).First(d => d is { EquipmentSlot: 5 } && d.AllowsEquipmentSlot(6))!;
        var secondary = new InventoryItem(9, 1, 1, 6, secondaryDefinition.Id, 1, secondaryDefinition.InitialDurability,
            Field58: secondaryDefinition.InitialDurability);
        var dual = catalog.Rebuild(rebuilt.Profile with { SecondaryClassMask = 1 }, inventory with { Items = inventory.Items.Append(secondary).ToArray() });
        var dualSnapshot = dual.Profile.AttributeBuildPlan!.CreateFactory(17).ReadSnapshot(DateTimeOffset.UnixEpoch);
        Require(dualSnapshot.Core!.MainWeaponAttack == start.Core!.MainWeaponAttack
            && dualSnapshot.Core.SubWeaponAttack > start.Core.SubWeaponAttack
            && dualSnapshot.Channels["weapon.sub-attack"].Sources.Single().Source.Instance == "equipped/9",
            "Secondary weapon attack leaked into the main weapon channel.");

        var buff = new AttributeSource(AttributeSourceKind.Buff, "test/temporary");
        var expires = DateTimeOffset.UnixEpoch.AddSeconds(10);
        var update = new PlayerAttributeSourceUpdate(buff,
            [factory.Create(buff, 0, "basic.flat.attack", 3, PlayerAttributeBuildPlan.Add, expires),
                factory.Create(buff, 1, "basic.rate.attack", 5, PlayerAttributeBuildPlan.Add, expires),
                factory.Create(buff, 2, "basic.rate.hp", 5, PlayerAttributeBuildPlan.Add, expires)]);
        factory.ApplyBatch([update]);
        var boosted = factory.ReadSnapshot(DateTimeOffset.UnixEpoch);
        Require(boosted.Core!.MainWeaponAttack == 355 && boosted.Core.PanelProfile!.DerivedAttributePercentages!.Attack == 5
            && boosted.Channels["basic.flat.attack"].Sources.Any(s => s.Source == buff), "Buff did not compile into the shared core/panel output.");
        var rates = PlayerPanelAttributePackets.DerivedAttributeRates(17, boosted.Core!.PanelProfile!);
        Require(BitConverter.UInt32BitsToSingle(BinaryPrimitives.ReadUInt32LittleEndian(rates[0].AsSpan(8))) == 5,
            "Panel rate output does not describe the compiled snapshot.");
        Require(factory.ReadSnapshot(expires).Core!.MainWeaponAttack == 335 && start.Core!.MainWeaponAttack == 335,
            "Expiry required a combat rebuild or mutated the previous immutable frame.");

        var upgraded = catalog.Rebuild(rebuilt.Profile with { Level = 2,
            Provenance = PlayerEquipmentAttributeBaseline.LevelGrowthProfileProvenance, EquipmentAttributeBaseline = null }, inventory);
        var revision = factory.ReadSnapshot(DateTimeOffset.MaxValue).Revision;
        upgraded.Profile.AttributeBuildPlan!.Publish(factory);
        var level2 = factory.ReadSnapshot(DateTimeOffset.UnixEpoch);
        Require(level2.Revision == revision + 1 && level2.Core!.Level == 2 && start.Core!.Level == 1
            && factory.ReadSources(AttributeSourceKind.Buff).Contains(buff)
            && level2.Channels["baseline.level"].Sources.Count == 1, "Level replacement lost Buffs or published intermediate levels.");
        var removed = catalog.Rebuild(upgraded.Profile, inventory with { Items = armor });
        removed.Profile.AttributeBuildPlan!.Publish(factory);
        var unarmed = factory.ReadSnapshot(DateTimeOffset.UnixEpoch);
        Require(factory.ReadSources(AttributeSourceKind.Equipment).Count == 3
            && !factory.ReadSources(AttributeSourceKind.Equipment).Contains(new(AttributeSourceKind.Equipment, "equipped/1"))
            && unarmed.Channels["basic.rate.attack"].Sources.Where(s => s.Value != 0).Single().Source == buff
            && unarmed.Core!.PanelProfile!.CurrentHp == 100,
            "Unequip removed another producer or healed the character.");
        var badSources = removed.Profile.AttributeBuildPlan.Sources.Select(s => s.Source == PlayerAttributeBuildPlan.LevelSource
            ? s with { Contributions = s.Contributions.Select(c => c.Definition.Id == "baseline.attack" ? c with { Value = int.MaxValue } : c).ToArray() } : s);
        var bad = new PlayerAttributeBuildPlan(removed.Profile, badSources);
        try { bad.Publish(factory); throw new InvalidOperationException("Overflowing source batch was accepted."); }
        catch (OverflowException) { }
        Require(ReferenceEquals(unarmed, factory.ReadSnapshot(DateTimeOffset.UnixEpoch)), "Failed compilation published a source or compiler.");

        var clock = new Clock();
        var world = new SharedSceneInstance(new("S002"), [], clock);
        var pending = catalog.Rebuild(rebuilt.Profile, inventory with
        { Items = inventory.Items.Select(i => i with { StrengthLevel = 30, StrengthMultiplier = 1.6f }).ToArray() });
        var pendingLease = world.RegisterPlayer(18, 18, new(0, 0), pending.Profile.CurrentHp, pending.Profile.MaxHp,
            pending.Profile.Level, pending.DefensiveCache, offensiveCache: pending.OffensiveCache, attributeProfile: pending.Profile);
        Require(world.ReadPlayerAttributes(pendingLease) is { CanCalculateCombat: false, Core.PanelProfile: not null },
            "Pending equipment effects hid the known panel core or acquired combat qualification.");
        var lease = world.RegisterPlayer(17, 17, new(0, 0), rebuilt.Profile.CurrentHp, rebuilt.Profile.MaxHp,
            rebuilt.Profile.Level, rebuilt.DefensiveCache, offensiveCache: rebuilt.OffensiveCache, attributeProfile: rebuilt.Profile);
        var liveSource = world.PlayerBuffAttributeSource(lease, BuffAttributeProducer.ItemRecovery, "test")!;
        Require(world.ApplyPlayerBuffAttributeSnapshot(lease, BuffAttributeProducer.ItemRecovery, 1,
            [new(liveSource, update.Contributions.Select(c => c with { Source = liveSource }).ToArray())]), "Live producer rejected a qualified source.");
        var live = world.ReadPlayerAttributes(lease)!;
        Require(live.CanCalculateCombat && live.Core!.MainWeaponAttack == 355 && live.Core.PanelProfile!.DerivedField72 == 355,
            "Scene did not expose the same compiled Buff/equipment/level snapshot.");
        Require(world.Snapshot().Actors.Single(a => a.ActorId == lease.ActorId).MaxHp == live.Core!.MaxHp,
            "Live Buff maximum HP remained in the snapshot without updating authoritative health.");
        var request = new PlayerMeleeDamageRequest(rebuilt.MainWeapon!.Attacker with { EquipmentWave = 0 }, new(1, 1, 0, 0),
            CandidatePlayerMeleeBranch.NormalPlayerToOrdinaryBiologyEmptyCombatEffects, CandidatePlayerMeleeParameters.V15Defaults,
            new(live, new(SkillElement: 0, TargetAttribute: 0, TargetCategory: "ordinary"), clock.GetUtcNow()));
        var result = CombatDamageCalculator.Resolve(request, new HitRandom());
        Require(result.ResolvedDamage == 355, "Combat used the persisted equipment-only cache instead of the compiled snapshot.");
        Require(world.TryCommitPlayerHealth(lease, _ =>
        {
            Require(world.ValidatePlayerAttributeProfile(lease, upgraded.Profile), "Live level source preflight failed.");
            return new ScenePersistedHealth<bool>(true, upgraded.Profile.CurrentHp, upgraded.Profile.MaxHp, upgraded.Profile);
        }, out _), "Live committed level did not publish its independent source.");
        var grown = world.ReadPlayerAttributes(lease)!;
        Require(grown.Core!.Level == 2 && grown.Channels["basic.rate.attack"].Sources.Any(s => s.Source == liveSource)
            && live.Core!.Level == 1 && grown.Core.PanelProfile!.CurrentHp == 100, "Live level publication removed Buffs or healed the player.");
        Require(world.Snapshot().Actors.Single(a => a.ActorId == lease.ActorId).MaxHp == grown.Core.MaxHp,
            "Growth published the durable-only limit over an active Buff.");
        clock.Advance(TimeSpan.FromSeconds(10));
        Require(world.ReadPlayerAttributes(lease)!.Core!.MainWeaponAttack == upgraded.OffensiveCache.WeaponDamage1,
            "Live expiry left the old Buff core active or restored an old level.");
        VerifyHealingMacro(resources, plan);
        return Task.CompletedTask;
    }

    private static void VerifyHealingMacro(ClientResourceCatalog resources, PlayerAttributeBuildPlan plan)
    {
        var definitions = new ClientCombatEffectCatalog(resources);
        var current = definitions.Get(51708).Definition!;
        var definition = current with { Macros = current.Macros.Where(m => m.Kind == 2039).ToArray(), EventMacroSlots = [] };
        var commands = new ClientEffectCommandFactory(definitions, new CurrentSkillEffectCatalog(resources));
        Require(definition.Macros.Count == 1 && commands.Compile(definition).Gaps.Count == 0,
            "Current profession2039 outgoing healing did not decode.");
        var factory = plan.CreateFactory(77);
        var baseline = factory.ReadSnapshot(DateTimeOffset.UnixEpoch).Core!.HealingPercent!.Value;
        var source = new AttributeSource(AttributeSourceKind.Buff, "test/healing2039");
        var projection = PlayerAttributeMacroFactory.Project(definition, source, factory, DateTimeOffset.UnixEpoch.AddSeconds(2));
        Require(projection.Complete, "Current2039 projection was rejected.");
        factory.ApplyBatch([new(source, projection.Contributions)]);
        var active = factory.ReadSnapshot(DateTimeOffset.UnixEpoch);
        Require(active.Core!.HealingPercent == baseline + 5 && active.Core.PanelProfile!.DerivedField56 == baseline + 5,
            "Outgoing healing was not consumed by the common compiled combat/panel core.");
        var periodic = new CandidateEffectPeriodicHealthAction(1, 51708, 10, 100, 100, 1, null) { EffectKind = 1 };
        var heal = CombatDamageCalculator.Resolve(new PeriodicHealthDamageRequest(periodic, 1,
            new(active, new(SkillElement: 0), DateTimeOffset.UnixEpoch)), new HitRandom());
        Require(heal.SignedChange == CombatDamageMath.Round(10f * (baseline + 5) / 100f),
            "Periodic healing bypassed the compiled outgoing-healing value.");
        Require(factory.ReadSnapshot(DateTimeOffset.UnixEpoch.AddSeconds(2)).Core!.HealingPercent == baseline,
            "Expired2039 retained its healing contribution.");
        foreach (var (input, bounded) in new[] { (-500m, -100f), (999m, 500f) })
        {
            var macro = new CurrentCombatEffectMacro(2, 2039,
                [input.ToString(System.Globalization.CultureInfo.InvariantCulture), "0", "0", "0", "0", "0"],
                new(2039, [input, 0, 0, 0, 0, 0]));
            var boundedProjection = PlayerAttributeMacroFactory.Project(definition with { Macros = [macro] }, source, factory);
            Require(boundedProjection.Complete, "Signed-short healing boundary did not decode.");
            factory.ApplyBatch([new(source, boundedProjection.Contributions)]);
            Require(factory.ReadSnapshot(DateTimeOffset.UnixEpoch).Core!.HealingPercent == Math.Max(0f, baseline + bounded),
                "Healing command failed its V15 per-layer bounds or the current nonnegative total policy.");
        }
        var received = definitions.Get(120729).Definition!;
        received = received with { Macros = received.Macros.Where(m => m.Kind == 2039).ToArray(), EventMacroSlots = [] };
        var rejected = commands.Compile(received);
        Require(rejected.Gaps.Count != 0 && rejected.BasicAttributes.Count == 0,
            "Received-healing suppression was silently treated as an outgoing bonus or omitted.");
    }

    private static void CheckEquipmentSets(ClientStrengtheningAttributeCatalog catalog, ClientResourceCatalog resources, ClientItemCatalog items)
    {
        // Current set5: two ordinary armor templates; static2081 applies while
        // unsupported2038 stays pending, rather than qualifying a partial set.
        var group = new InventoryContainer(1, 18, InventoryContainerKind.Equipment);
        var armor = new uint[] { 10079, 10080 }.Select((id, index) =>
        {
            var item = items.GetItem(id)!;
            return new InventoryItem(index + 1, 1, group.Id, item.EquipmentSlot!.Value, id, 1, item.InitialDurability,
                Field58: item.WireUsesDurability ? ItemDurability.InitialMaximum(item) : (ushort)1);
        }).ToArray();
        var inventory = new InventorySnapshot([new(0, 30), group], armor);
        var profile = CharacterInitialProfile.Create(4) with { Level = 18, EquipmentAttributeBaseline = null,
            Provenance = PlayerEquipmentAttributeBaseline.LevelGrowthProfileProvenance };
        var rebuilt = catalog.Rebuild(profile, inventory);
        var tier = rebuilt.SetContributions.Single();
        Require(tier.Activation.SetId == 5 && tier.Activation.Reward.RequiredPieces == 2 && tier.Activation.EquippedPieces == 2,
            "Equipped current set members did not activate their two-piece reward.");
        var factory = rebuilt.Profile.AttributeBuildPlan!.CreateFactory(29);
        var frame = factory.ReadSnapshot(DateTimeOffset.UnixEpoch);
        Require(frame.Totals.Any(total => total.Sources.Any(source => source.Source == tier.Source && source.EffectId != 0 && source.Value != 0))
            && rebuilt.UnappliedEffects.Any(effect => effect.SetId == 5 && effect.RequiredPieces == 2 && effect.RewardItemId == tier.Activation.Reward.ItemId),
            "Set static contributions or source-specific unresolved effects were lost.");
        Require(!rebuilt.Profile.AttributeBuildPlan.Publish(factory).Published, "Rebuilding a set stacked its reward.");
        var buff = new AttributeSource(AttributeSourceKind.Buff, "test/set-retained");
        factory.ApplyBatch([new(buff, [factory.Create(buff, 0, "basic.flat.hp", 10, PlayerAttributeBuildPlan.Add)])]);
        var unequipped = catalog.Rebuild(rebuilt.Profile, inventory with { Items = [armor[0], armor[1] with { ContainerId = 0, Slot = 0 }] });
        unequipped.Profile.AttributeBuildPlan!.Publish(factory);
        Require(unequipped.SetContributions.Count == 0 && !factory.ReadSources(AttributeSourceKind.Equipment).Contains(tier.Source)
            && factory.ReadSources(AttributeSourceKind.Buff).Contains(buff), "Unequip retained a set tier or removed another producer.");
        var setCatalog = new ClientEquipmentSetCatalog(resources);
        var parts = armor.Select(item => catalog.BuildItem(profile, group, item)).ToArray();
        Require(setCatalog.Activate([parts[0], parts[1] with { Active = false }]).Count == 0,
            "An inactive/broken member still counted toward a set.");
        // Exercise sparse cumulative thresholds using the actual four-member
        // set200 layout, without granting its separate unmapped item types.
        var multi = setCatalog.GetDefinitions().Single(set => set.Id == 200);
        var four = multi.MemberGroups.SelectMany(ids => ids).Select((id, index) => parts[0] with
        { Item = parts[0].Item with { InstanceId = index + 1, TemplateId = id } }).ToArray();
        var active = setCatalog.Activate(four).Where(set => set.SetId == multi.Id).ToArray();
        Require(active.Select(set => set.Reward.RequiredPieces).SequenceEqual(new[] { 2, 4 })
            && setCatalog.Activate(four.Take(3).ToArray()).Where(set => set.SetId == multi.Id)
                .Select(set => set.Reward.RequiredPieces).SequenceEqual(new[] { 2 }),
            "Higher set tiers replaced earlier tiers or compacted an empty reward slot.");
    }

    private static void Require(bool condition, string reason) { if (!condition) throw new InvalidOperationException(reason); }
    private sealed class HitRandom : ICandidateOrdinaryMeleeRandom { public int Next(int maximum) => maximum - 1; }
    private sealed class Clock : TimeProvider
    {
        private long ticks;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => ticks;
        public override DateTimeOffset GetUtcNow() => DateTimeOffset.UnixEpoch.AddTicks(ticks);
        public void Advance(TimeSpan duration) => ticks += duration.Ticks;
    }
}
