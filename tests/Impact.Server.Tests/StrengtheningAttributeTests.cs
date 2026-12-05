using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;
using Microsoft.Data.Sqlite;

internal static class StrengtheningAttributeTests
{
    internal static async Task Run()
    {
        var instance = new InventoryItem(1, 1, 1, 5, 10002, 1, 100, Field58: 100)
        { StrengthLevel = 1, StrengthMultiplier = 1.02f };
        var factors = StrengtheningAttributeFactors.FromLocalInstance(instance);
        Require(factors.PackedState == 2052 && factors.QualityPercent == 100 && factors.AdditionPercent == 2
            && factors.MainAttributeIncrement(142) == 3, "Current packed addition rate or single-item rounding differs.");
        Require(new StrengtheningAttributeFactors(1, 100, 10).MainAttributeIncrement(15) == 2,
            "Native half rounding must be away from zero.");
        var six = new EquipmentAttributeValues(15, 25, 35, 45, 55, 65);
        // Native f32 (110-100)*0.01 is slightly below0.1: 15*delta
        // lands below1.5, so preserve the actual stages instead of decimal math.
        Require(six.ApplyQuality(110, 111, 112, 113, 114, 115) == new EquipmentAttributeValues(16, 28, 39, 51, 63, 75)
            && six.ApplyQuality(0, 100, 0, 100, 0, 100) == six,
            "Independent quality axes or neutral zero/100 differ from the current consumer.");
        var qualityFactors = StrengtheningAttributeFactors.FromLocalInstance(instance, 120);
        var strengthFirst = EquipmentAttributeValues.Zero with
        { Attack = 142 + qualityFactors.MainAttributeIncrement(142) };
        Require(qualityFactors.PackedState == factors.PackedState && qualityFactors.MainAttributeIncrement(142) == 3
            && strengthFirst.ApplyQuality(120, 100, 100, 100, 100, 100).Attack == 174
            && (six with { Attack = 20 }).ApplyQuality(120, 100, 100, 100, 100, 100, six).Attack == 23,
            "Quality overwrote packed strengthening rate or changed native stage/basis rounding.");
        var potential = instance with { StrengthLevel = 0, StrengthMultiplier = 1f, StrengthPotential = 1000 };
        Require(StrengtheningAttributeFactors.FromLocalInstance(potential).MainAttributeIncrement(142) == 0,
            "Failed-attempt potential changed attributes.");
        Expect<InvalidDataException>(() => StrengtheningAttributeFactors.FromLocalInstance(instance with { StrengthMultiplier = float.NaN }));
        Expect<InvalidDataException>(() => StrengtheningAttributeFactors.FromLocalInstance(potential with { StrengthMultiplier = 1.02f }));

        var reference = Path.Combine(Directory.GetCurrentDirectory(), "work/runtime/sqlite/impact_client_18_0_1_58.db");
        if (!File.Exists(reference)) return;
        const string game = PlayerCombatCacheSnapshot.ClientSha256;
        const string index = "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388";
        var resources = new ClientResourceCatalog(reference, game, index);
        var items = new ClientItemCatalog(new ClientDataCatalog(reference, game, index), resources);
        var weapons = new ClientMainWeaponCatalog(resources);
        var catalog = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, weapons);
        var initial = CharacterInitialProfile.Create(4) with
        { CurrentHp = 123, ExtendedProperties = new Dictionary<ushort, ulong> { [1] = 456 } };
        var armor = StarterInventory.ForClass(4).Select((e, i) => new InventoryItem(i + 2, 1, 1, e.Slot,
            e.TemplateId, 1, e.Durability, e.BindFlags, e.Field58)).ToArray();
        InventorySnapshot Snapshot(params InventoryItem[] extra) => new(
            [new(0, 30), new(1, 15, InventoryContainerKind.Equipment)], armor.Concat(extra).ToArray());
        var plain = catalog.Rebuild(initial, Snapshot(instance with { StrengthLevel = 0, StrengthMultiplier = 1f }));
        Require(plain.Profile.DerivedField72 == 332 && plain.Profile.DerivedField76 == 190
            && plain.Profile.DerivedField36 == 58 && plain.Profile.MaxHp == 351,
            "Current plain weapon/starter baseline differs.");
        var swordId = resources.GetAll("C_Item.ini").Where(row => row.ClientId is not null && row.Fields[8] == "7" &&
            row.Fields[9] == "9" && row.Fields[13] == "1" && row.Fields[15] is "" or "0" && row.Fields[16] is "" or "0")
            .OrderBy(row => row.ClientId).First().ClientId!.Value;
        var swordDefinition = items.GetItem(swordId)!;
        var sword = new InventoryItem(99, 1, 1, 6, swordId, 1, swordDefinition.InitialDurability,
            Field58: swordDefinition.InitialDurability);
        var dualProfile = initial with { SecondaryClassMask = 1 };
        var dual = catalog.Rebuild(dualProfile, Snapshot(instance with { StrengthLevel = 0, StrengthMultiplier = 1f }, sword));
        Require(dual.Profile.DerivedField72 == plain.Profile.DerivedField72 &&
            dual.Profile.DerivedField76 == plain.Profile.DerivedField76 + dual.Contributions.Single(c => c.Item.Slot == 6).Attributes.Attack &&
            dual.OffensiveCache.WeaponDamage2 == dual.Profile.DerivedField76,
            "Secondary weapon attack leaked into the main weapon branch or was omitted from its cache.");
        foreach (var type in new[] { 6, 37, 38, 39 })
        {
            StrengthenedEquipmentDefinition? definition = null;
            foreach (var row in resources.GetAll("C_Item.ini").Where(row => row.ClientId is not null && row.Fields[8] == type.ToString()
                && items.GetItem(row.ClientId!.Value) is { EquipmentSlot: not null, RequiredLevel: <= 75 }))
            {
                try { definition = catalog.GetDefinition(row.ClientId!.Value); break; }
                catch (InvalidDataException) { } // An unmapped template stays rejected; select a qualified canonical fixture.
            }
            Require(definition is { Kind: StrengthEquipmentKind.Accessory }, $"No current type{type} accessory was qualified.");
            var item = items.GetItem(definition!.ItemId)!;
            var accessory = new InventoryItem(100 + type, 1, 1, item.EquipmentSlot!.Value, item.Id, 1, item.InitialDurability,
                Field58: item.WireUsesDurability ? item.InitialDurability : (ushort)1) { AttributeQuality = ItemAttributeQuality.Baseline };
            Require(catalog.BuildItem(initial with { Level = 100 }, Snapshot().Containers[1], accessory).Definition.Kind == StrengthEquipmentKind.Accessory,
                $"Current type{type} accessory did not share the qualified attribute consumer.");
            var accessoryPlain = catalog.BuildItem(initial with { Level = 100 }, Snapshot().Containers[1], accessory);
            var accessoryStrength = catalog.BuildItem(initial with { Level = 100 }, Snapshot().Containers[1],
                accessory with { StrengthLevel = 1, StrengthMultiplier = 1.2f });
            Require(accessoryStrength.Attributes.Attack >= accessoryPlain.Attributes.Attack
                && accessoryStrength.Attributes.MaxHp > accessoryPlain.Attributes.MaxHp
                && accessoryStrength.Attributes.Critical == accessoryPlain.Attributes.Critical
                && accessoryStrength.Attributes.Defence == accessoryPlain.Attributes.Defence,
                $"Current type{type} independent accessory attack/HP strengthening differs.");
            Require(catalog.BuildItem(initial with { Level = 100 }, Snapshot().Containers[1],
                accessory with { StrengthLevel = 1, StrengthMultiplier = 1.2f, QualityCode = 0 }).Attributes == accessoryStrength.Attributes,
                "Native quality override0 did not fall back to template quality.");
        }
        Require(new StrengtheningAttributeFactors(1, 100, 20).AccessoryIncrement(24, 42, 94)
            == new EquipmentAttributeValues(5, 0, 0, 8, 0, 0), "Accessory formula level4/P725 reference stages differ.");
        var enhanced = catalog.Rebuild(plain.Profile, Snapshot(instance));
        Require(enhanced.Profile.DerivedField72 == 335 && enhanced.MainWeapon!.Weapon == instance
            && enhanced.OffensiveCache.WeaponDamage1 == 335 && enhanced.DefensiveCache.Defence == 58
            && enhanced.Profile.CurrentHp == 123 && enhanced.Profile.ExtendedProperties[1] == 456,
            "Strengthening did not enter caches or modified HP/currency.");
        var repeated = catalog.Rebuild(enhanced.Profile, Snapshot(instance));
        Require(repeated.Profile == enhanced.Profile && repeated.OffensiveCache == enhanced.OffensiveCache,
            "Rebuild accumulated yesterday's strengthened attributes.");
        var qualityItem = instance with
        { AttributeQuality = new(120, 119, 118, 117, 116, 115), QualityCode = 4, BindFlags = 1, StrengthPotential = 77 };
        var qualityProjection = catalog.Rebuild(initial, Snapshot(qualityItem));
        var qualityContribution = qualityProjection.Contributions.Single(c => c.Item.Slot == 5);
        Require(qualityContribution.Attributes.Attack == 174 && qualityProjection.Profile.DerivedField72 == 364
            && qualityContribution.Factors is { QualityPercent: 120, AdditionPercent: 2 }
            && qualityContribution.Item == qualityItem
            && catalog.Rebuild(qualityProjection.Profile, Snapshot(qualityItem)).Profile == qualityProjection.Profile,
            "Instance quality was replaced, composed in the wrong order or accumulated during rebuild.");
        Require(!catalog.TryRebuild(initial, Snapshot(qualityItem with
        { QualityCombos = new(new(uint.MaxValue, 110), default, default, default) }), out _, out var comboReason)
            && comboReason!.Contains("combo", StringComparison.Ordinal),
            "Unmapped combination effects were silently omitted from a qualified combat projection.");
        var qualityAdapter = new ClientMainWeaponStrengtheningAdapter(resources, items.GetItem);
        Require(qualityAdapter.TryRebuild(initial, Snapshot(qualityItem), new(8, 0, 0, 0, 0, 0), out var qualityCombat, out _)
            && qualityCombat.Profile.DerivedField72 == 393 && qualityCombat.MainWeapon!.Attacker.FinalMeleeDamage == 393,
            "Qualified combat adapter lost real quality or reapplied it after actor percentages.");
        var nativeArmor = armor[0] with
        {
            StrengthLevel = 1,
            StrengthMultiplier = 1.6f,
            AttributeQuality = new(110, 111, 112, 113, 120, 115)
        };
        var armorPart = catalog.BuildItem(initial, Snapshot().Containers[1], nativeArmor);
        Require(armorPart.Factors.QualityPercent == 120
            && armorPart.Definition.BaseAttributes.Defence == 17 && armorPart.Attributes.Defence == 35,
            "Armor strengthening used attack quality instead of independent defence quality.");
        var failed = catalog.Rebuild(initial, Snapshot(potential));
        Require(failed.Profile.DerivedField72 == 332 && failed.MainWeapon is not null,
            "Nonzero potential blocked a valid weapon.");
        var high = instance with { StrengthLevel = 30, StrengthMultiplier = 1.6f };
        var highProjection = catalog.Rebuild(initial, Snapshot(high));
        Require(highProjection.Contributions.Single(c => c.Item.Slot == 5).Attributes.Attack == 227
            && highProjection.Contributions.Single(c => c.Item.Slot == 5).Effects.Any(e => e.EffectId == 42898)
            && highProjection.Profile.DerivedField52 == 10 && highProjection.Profile.MaxHp > initial.MaxHp,
            "Current +25/+30 milestones did not reach the rebuilt attributes.");
        var improvedArmor = armor.Select(i => i with { StrengthLevel = 30, StrengthMultiplier = 1.6f }).ToArray();
        var armorProjection = catalog.Rebuild(initial, new(Snapshot().Containers, improvedArmor));
        Require(armorProjection.Profile.DerivedField36 == 81 && armorProjection.UnappliedEffects.All(e => e.Macro.MacroId != 2044)
            && armorProjection.UnappliedEffects.Any(e => e.Macro.MacroId == 2123),
            "Armor increments were not summed once, or auxiliary effects were silently dropped.");
        var broken = catalog.Rebuild(enhanced.Profile, Snapshot(instance with { Durability = 0 }));
        Require(broken.Profile.DerivedField72 == 190 && broken.MainWeapon is not null
            && !broken.MainWeapon.MeetsSkillWeapon(4, 1), "Broken weapon still contributed or passed skill durability.");
        Require(!catalog.TryRebuild(initial, new(Snapshot().Containers, armor.Append(instance).Append(instance).ToArray()), out _, out _),
            "Duplicate equipped address was accepted.");
        CheckStore(catalog, items);
        CheckCombinations(resources, items, catalog, initial, armor);
        await CheckNativeStrengthening(resources, items);
    }

    private static void CheckCombinations(ClientResourceCatalog resources, ClientItemCatalog items,
        ClientStrengtheningAttributeCatalog catalog, CharacterInitialProfile profile, InventoryItem[] armor)
    {
        var adapter = new ClientMainWeaponStrengtheningAdapter(resources, items.GetItem);
        var weapons = new ClientMainWeaponCatalog(resources, adapter);
        InventorySnapshot Snapshot(InventoryItem axe) => new([new(0, 30), new(1, 18, InventoryContainerKind.Equipment)],
            armor.Append(axe).ToArray());
        // Actual purchase saved values, copied into an isolated in-memory input.
        var axe = new InventoryItem(7, 1, 1, 5, 110178, 1, 100, Field58: 100)
        {
            QualityCode = 4,
            AttributeQuality = new(117, 120, 117, 118, 113, 113),
            QualityCombos = new(new(2165, 0), new(753, 110), new(378, 119), default)
        };
        Require(weapons.TryCreate(profile, Snapshot(axe), out var combat, out var reason), reason ?? "Real combo axe did not qualify.");
        var part = combat!.EquipmentContributions.Single(c => c.Item.Slot == 5);
        Require(part.Attributes == new EquipmentAttributeValues(166, 5, 4, 0, 0, 0)
            && part.QualityContributions.Count == 3 && part.AttackAttribute == 1
            && combat.AttackAttribute == 1 && combat.CandidateOrdinaryAttackType == 0x08000001
            && combat.Attacker.FinalMeleeDamage == 356 && combat.Attacker.FinalCritical == 9
            && combat.Profile.DerivedField80 == 8 && combat.Profile.DerivedField60 == 25
            && combat.CanResolveOutgoingCombat && combat.CanResolveIncomingCombat
            && ClientMainWeaponCatalog.ComposeSkillAttacker(combat).FinalMagicDamage == 356,
            $"Actual 110178 composition differs: stats={part.Attributes}, damage={combat.Attacker.FinalMeleeDamage}, " +
            $"critical={combat.Attacker.FinalCritical}, speed={combat.Profile.DerivedField80}, clock={combat.Profile.DerivedField60}, " +
            $"element={combat.AttackAttribute}, pending={combat.UnappliedEffects.Count}.");
        Require(catalog.Rebuild(profile, Snapshot(axe)).Profile == combat.Profile
            && weapons.TryCreate(combat.Profile, Snapshot(axe), out var repeated, out _)
            && repeated.Profile == combat.Profile, "Combo full/adapter projection differs or accumulated attributes.");
        var enhanced = catalog.Rebuild(profile, Snapshot(axe with { StrengthLevel = 1, StrengthMultiplier = 1.02f }));
        Require(enhanced.Contributions.Single(c => c.Item.Slot == 5).Attributes == new EquipmentAttributeValues(170, 5, 4, 0, 0, 0),
            "Combo contributions changed the template strengthening basis or six-quality stage.");
        var pools = new ClientItemQualityCatalog(resources);
        var candidates = pools.GetCandidates(9, 3, 1, 0).Concat(pools.GetCandidates(9, 3, 1, 1)).ToArray();
        Require(candidates.Length == 19, "Current equipment shop native pool changed.");
        foreach (var candidate in candidates)
            Require(weapons.TryCreate(profile, Snapshot(axe with
            {
                AttributeQuality = ItemAttributeQuality.Baseline,
                QualityCombos = new(new(candidate.ReferenceId, 120), default, default, default)
            }), out _, out reason),
                $"Current shop combo {candidate.ReferenceId} did not qualify: {reason}");
        // Actual canonical nonzero effect reference: duplicate slots insert the
        // effect only once, independently of their instance ratio.
        var effectAxe = axe with
        {
            AttributeQuality = ItemAttributeQuality.Baseline,
            QualityCombos = new(new(2101, 120), new(2101, 110), default, default)
        };
        Require(weapons.TryCreate(profile, Snapshot(effectAxe), out var effected, out reason)
            && effected.AttackComposition!.NativePercentages.Attack == 2
            && effected.AttackComposition.NativePercentages.Speed == 1
            && effected.EquipmentContributions.Single(c => c.Item.Slot == 5).Effects.Count(e => e.EffectId == 40111) == 1,
            "Nonzero combo percentage effect was ignored, ratio-scaled or applied twice: " + reason);
        var activeRates = new WeaponAttributePercentages(8, 7, 6, 5, 4, 3);
        var expectedRates = new WeaponAttributePercentages(10, 10, 7, 8, 4, 3);
        Require(adapter.TryRebuild(profile, Snapshot(effectAxe), activeRates, out var combined, out reason)
            && combined.Profile.DerivedAttributePercentages == expectedRates
            && combined.MainWeapon?.Profile.DerivedAttributePercentages == expectedRates
            && combined.Profile.DerivedField72 == 365,
            "The complete percentage profile lost permanent equipment rates or used an incremental active-only update: " + reason);
        Require(adapter.TryRebuild(combined!.Profile, Snapshot(effectAxe), activeRates, out var repeatedActive, out _)
            && repeatedActive.Profile.DerivedAttributePercentages == expectedRates
            && repeatedActive.Profile == combined.Profile
            && adapter.TryRebuild(combined.Profile, Snapshot(effectAxe), null, out var expired, out _)
            && expired.Profile.DerivedAttributePercentages == new WeaponAttributePercentages(2, 3, 1, 3, 0, 0)
            && expired.Profile == effected!.Profile,
            "Rebuild accumulated percentage caches or erased permanent equipment rates after active effects expired.");
        Require(weapons.TryCreate(profile, Snapshot(axe with { Durability = 0 }), out var broken, out _)
            && broken.AttackAttribute == 0 && broken.Attacker.FinalMeleeDamage == 190,
            "Broken quality weapon retained element or attribute contributions.");
    }

    private static async Task CheckNativeStrengthening(ClientResourceCatalog resources, ClientItemCatalog items)
    {
        var path = Path.Combine(Directory.GetCurrentDirectory(), "work/tmp/tests", Guid.NewGuid().ToString("N"), "native-axe-strengthening.db");
        var characters = new CharacterStore(path);
        characters.Initialize();
        var account = characters.GetOrCreateLocalAccount("native-axe-strengthening-test");
        var character = characters.Create(account, 0, "斧强化短检", 4, new byte[32]);
        var progress = new CharacterProgressStore(path);
        progress.GetOrCreate(character);
        var inventory = new InventoryStore(path, items.GetItem);
        var native = new ClientStrengtheningCatalog(resources, items.GetItem);
        Require(items.GetItem(10002) is { WireUsesDurability: true, InitialDurability: 100 }
            && native.GetMaterial(11028) is { EquipmentKind: StrengthEquipmentKind.Weapon },
            "Canonical axe/material definitions differ from the current mapped input.");
        inventory.EnsureInitial(account, character.Id, "native-axe-strengthening-test",
            [new(0, 30), new(1, 15, InventoryContainerKind.Equipment)],
            [new(1, 5, 10002, 1), new(0, 0, 11028, 3)]);
        using var connection = new SqliteConnection($"Data Source={path};Foreign Keys=True");
        connection.Open();
        void Sql(string sql)
        {
            using var command = connection.CreateCommand();
            command.CommandText = sql;
            command.ExecuteNonQuery();
        }
        Sql("UPDATE strengthening_levels SET success_basis_points=10000,gold_cost=7,multiplier_basis_points=10200 WHERE target_level=1;");
        await using var configuration = new StrengtheningConfiguration(path, false);
        var store = new StrengtheningStore(path, inventory, native.GetEquipment, native.GetMaterial, configuration, () => 0);
        var gold = store.EnsureInitialGold(account, character.Id).ExtendedProperties[1];
        foreach (var state in new[]
        {
            "field58=0,durability=100,quantity=1", "field58=100,durability=0", "field58=100,durability=32768",
            "field58=100,durability=101", "field58=100,durability=100,quantity=2"
        })
        {
            Sql($"UPDATE inventory_items SET {state} WHERE template_id=10002;");
            Expect<StrengtheningOperationException>(() => store.Strengthen(account, character.Id, new(1, 5), new(0, 0), 1));
            Require(inventory.Get(account, character.Id).Items.Single(i => i.TemplateId == 11028).Quantity == 3
                && progress.GetOrCreate(character).ExtendedProperties[1] == gold,
                "Rejected native equipment consumed a scroll or gold.");
        }
        Sql("UPDATE inventory_items SET field58=100,durability=100,quantity=1 WHERE template_id=10002;");
        var result = store.Strengthen(account, character.Id, new(1, 5), new(0, 0), 1);
        Require(result.Equipment is { StrengthLevel: 1, StrengthPotential: 0, Field58: 100, Durability: 100, Quantity: 1 }
            && result.GoldSpent == 7 && result.Profile.ExtendedProperties[1] == gold - 7
            && inventory.Get(account, character.Id).Items.Single(i => i.TemplateId == 11028).Quantity == 2,
            "Real count/durability fields were lost or axe strengthening did not commit atomically.");
        characters.Initialize();
        var saved = inventory.Get(account, character.Id).Items.Single(i => i.TemplateId == 10002);
        Require(saved == result.Equipment, "Reconnect lost real axe strengthening state.");
        var slot = InventoryPackets.SlotUpdate(new(1, 0, 5), saved, items.GetItem);
        var reader = new PacketReader(slot);
        Require(reader.U16() == 17962 && reader.U16() == 1 && reader.U16() == 0 && reader.U16() == 5
            && reader.U32() == 10002 && reader.U16() == 100 && reader.U16() == 100,
            "Native axe slot/count/durability encoding differs.");
        reader.String(); reader.Byte();
        Require(reader.Raw(7).SequenceEqual(new byte[] { 1, 0, 1, 0x48, 0, 0, 0 })
            && reader.U32() == uint.MaxValue && reader.U32() == 2052
            && reader.U32() == 0x64646464 && reader.U32() == 0x00006464 && reader.U16() == 1,
            "Real axe packed rate or quality bytes differ.");
        reader.End();
        var reconnect = new PacketReader(InventoryPackets.EquipmentState(new(
            [new(1, 15, InventoryContainerKind.Equipment)], [saved]), items.GetItem));
        Require(reconnect.U16() == 4480 && reconnect.Byte() == 2 && reconnect.Byte() == 0 && reconnect.U32() == 32
            && reconnect.Raw(slot.Length - 8).AsSpan().SequenceEqual(slot.AsSpan(8)),
            "Real axe reconnect and mutation packets use different instance fields.");
    }

    private static void CheckStore(ClientStrengtheningAttributeCatalog catalog, ClientItemCatalog items)
    {
        var directory = Path.Combine(Directory.GetCurrentDirectory(), "work/tmp/tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "strengthening-attributes.db");
        var characters = new CharacterStore(path);
        characters.Initialize();
        var account = characters.GetOrCreateLocalAccount("strengthening-attribute-test");
        var character = characters.Create(account, 0, "强化属性测试", 4, new byte[32]);
        var progress = new CharacterProgressStore(path);
        progress.GetOrCreate(character);
        var inventory = new InventoryStore(path, items.GetItem);
        inventory.EnsureInitial(account, character.Id, "strengthening-attribute-test",
            [new(0, 30), new(1, 15, InventoryContainerKind.Equipment)],
            StarterInventory.ForClass(4).Select(e => new InitialInventoryItem(1, e.Slot, e.TemplateId, 1,
                e.BindFlags, e.Field58)).Append(new(1, 5, 10002, 1)).ToArray());
        var store = new StrengtheningAttributeStore(path, catalog);
        using var connection = new SqliteConnection($"Data Source={path};Foreign Keys=True");
        connection.Open();
        using (var setup = connection.CreateCommand())
        {
            setup.CommandText = """
                UPDATE inventory_items SET strength_level=1,strength_multiplier=1.02,
                    quality_code=4,attribute_quality=$quality,strength_potential=77,bind_flags=17 WHERE template_id=10002;
                UPDATE character_vitals SET current_hp=123;
                UPDATE character_progress SET profile_json=json_set(profile_json,'$.FutureField','preserved');
                INSERT OR REPLACE INTO character_currency_balances SELECT character_id,0,1,456,0 FROM character_progress;
                """;
            setup.Parameters.AddWithValue("$quality", checked((long)new ItemAttributeQuality(120, 119, 118, 117, 116, 115).Packed));
            setup.ExecuteNonQuery();
        }
        var instanceBefore = inventory.Get(account, character.Id).Items.Single(i => i.TemplateId == 10002);
        using (var transaction = connection.BeginTransaction())
        {
            using var promote = connection.CreateCommand();
            promote.Transaction = transaction;
            promote.CommandText = "UPDATE inventory_items SET strength_level=2,strength_multiplier=1.04 WHERE template_id=10002;";
            promote.ExecuteNonQuery();
            var receipt = store.RecalculateInTransaction(connection, transaction, account, character.Id);
            Require(receipt.AttributesChanged && receipt.Projection.Profile.DerivedField72 == 369,
                "Transactional rebuild did not save strengthened attributes.");
            transaction.Rollback();
        }
        Require(progress.GetOrCreate(character).DerivedField72 == 190
            && progress.GetOrCreate(character).DerivedAttributePercentages is null,
            "Rolled-back rebuild leaked into profile or its qualified percentage cache.");
        var committed = store.Recalculate(account, character.Id);
        Require(committed.AttributesChanged && committed.Projection.Profile.DerivedField72 == 364
            && committed.Inventory.Items.Single(i => i.TemplateId == 10002) == instanceBefore
            && inventory.Get(account, character.Id).Items.Single(i => i.TemplateId == 10002) == instanceBefore
            && !store.Recalculate(account, character.Id).AttributesChanged,
            "Persistent rebuild is not idempotent.");
        Require(progress.GetOrCreate(character).CurrentHp == 123 && progress.GetOrCreate(character).ExtendedProperties[1] == 456,
            "Attribute persistence reset HP/currency.");
        var permanentRates = new WeaponAttributePercentages(0, 3, 0, 3, 0, 0);
        Require(progress.GetOrCreate(character).DerivedAttributePercentages == permanentRates,
            "Reopened profile lost the qualified permanent six-axis percentages.");
        using (var dropRates = connection.CreateCommand())
        {
            dropRates.CommandText = "UPDATE character_progress SET profile_json=json_remove(profile_json,'$.DerivedAttributePercentages');";
            dropRates.ExecuteNonQuery();
        }
        var repairedRates = store.Recalculate(account, character.Id);
        Require(repairedRates.AttributesChanged && repairedRates.Projection.Profile.DerivedField72 == 364
            && progress.GetOrCreate(character).DerivedAttributePercentages == permanentRates
            && !store.Recalculate(account, character.Id).AttributesChanged,
            "Missing legacy percentage metadata was not restored independently of unchanged final attributes.");
        using var check = connection.CreateCommand();
        check.CommandText = "SELECT json_extract(profile_json,'$.FutureField') FROM character_progress;";
        Require((string)check.ExecuteScalar()! == "preserved", "Attribute update discarded unknown JSON fields.");
        Expect<InvalidDataException>(() => store.Recalculate(account + 100, character.Id));
    }

    private static void Expect<T>(Action action) where T : Exception
    {
        try { action(); } catch (T) { return; }
        throw new InvalidOperationException($"Expected {typeof(T).Name}.");
    }
    private static void Require(bool value, string message)
    { if (!value) throw new InvalidOperationException(message); }
}
