using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Microsoft.Data.Sqlite;

internal static class MainWeaponStrengtheningIntegrationTests
{
    internal static void Run()
    {
        var canonical = "work/runtime/sqlite/impact_client_18_0_1_58.db";
        if (!File.Exists(canonical)) return;
        const string game = PlayerCombatCacheSnapshot.ClientSha256;
        const string index = "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388";
        var resources = new ClientResourceCatalog(canonical, game, index);
        var items = new ClientItemCatalog(new ClientDataCatalog(canonical, game, index), resources);
        var adapter = new ClientMainWeaponStrengtheningAdapter(resources, items.GetItem);
        var weapons = new ClientMainWeaponCatalog(resources, adapter);
        var armor = StarterInventory.ForClass(4).Select((e, i) => new InventoryItem(i + 2, 1, 1,
            e.Slot, e.TemplateId, 1, e.Durability, e.BindFlags, e.Field58)).ToArray();
        var axe = new InventoryItem(1, 1, 1, 5, 10002, 1, 100, Field58: 100)
        { StrengthLevel = 1, StrengthMultiplier = 1.02f, StrengthPotential = 300 };
        var containers = new InventoryContainer[] { new(0, 30), new(1, 18, InventoryContainerKind.Equipment) };
        InventorySnapshot Snapshot(InventoryItem weapon, bool highArmor = false) => new(containers,
            armor.Select(i => highArmor ? i with { StrengthLevel = 30, StrengthMultiplier = 1.6f } : i).Append(weapon).ToArray());
        var profile = CharacterInitialProfile.Create(4) with { CurrentHp = 100 };
        Require(weapons.TryCreate(profile, Snapshot(axe), out var low, out var reason)
            && low.FinalMagicDamage == 335 && low.Weapon.StrengthPotential == 300,
            "The live weapon bridge still rejects a supported strengthened/potential instance: " + reason);
        Require(adapter.TryCreateContribution(weapons.GetDefinition(10002)!, axe,
            out var single, out _) && single!.Attack == 145, "Single-instance strength contribution did not qualify.");
        var high = axe with { StrengthLevel = 30, StrengthMultiplier = 1.6f };
        var active = new WeaponAttributePercentages(5, 0, 0, 0, 0, 0);
        Require(weapons.TryRebuildEquipment(profile, Snapshot(high, true), null, out var native, out reason), reason ?? "Native equipment rebuild failed.");
        Require(weapons.TryRebuildEquipment(native!.Profile, Snapshot(high, true), active, out var boosted, out reason), reason ?? "Fury equipment rebuild failed.");
        var composition = boosted!.MainWeapon!.AttackComposition!;
        Require(composition.MainAttackBeforePercentage == 417 && composition.NativePercentages.Attack > 0
            && composition.ActivePercentages.Attack == 5
            && boosted.Profile.DerivedField36 == 81 && boosted.Profile.DerivedField52 == 10
            && boosted.Profile.MaxHp > profile.MaxHp && boosted.Profile.CurrentHp == 100,
            "Strength/native percentages/Fury/HP/defence/hit did not share the complete pre-percent equipment projection.");
        Require(boosted.UnappliedEffects.All(e => e.Macro.MacroId != 2044)
            && boosted.UnappliedEffects.Any(e => e.Macro.MacroId == 2123)
            && boosted.MainWeapon.UnappliedEffects.SequenceEqual(boosted.UnappliedEffects)
            && boosted.MainWeapon.EquipmentContributions.Count == 4,
            "Unmapped armor effects or complete current contributions were silently dropped.");
        Require(weapons.TryRebuildEquipment(boosted.Profile, Snapshot(high, true), active, out var repeat, out _)
            && repeat.Profile == boosted.Profile, "Fury was multiplied into an already-final cache on the next rebuild.");
        Require(!weapons.TryCreate(boosted.Profile, Snapshot(high, true), active, out _, out reason)
            && reason!.Contains("macro2123", StringComparison.Ordinal), "Unapplied armor effects were treated as empty for outgoing combat.");
        Expect<InvalidDataException>(() => ClientMainWeaponCatalog.ComposeSkillAttacker(boosted.MainWeapon));
        var supported = axe with { StrengthLevel = 20, StrengthMultiplier = 1.4f };
        Require(weapons.TryCreate(profile, Snapshot(supported), active, out var supportedCapability, out reason)
            && ClientMainWeaponCatalog.ComposeSkillAttacker(supportedCapability).FinalMagicDamage == supportedCapability.Profile.DerivedField72
            && supportedCapability.CanResolveOutgoingCombat && supportedCapability.CanResolveIncomingCombat,
            "Known weapon milestone percentages did not reach the qualified ordinary/skill attacker: " + reason);
        var unarmedInventory = new InventorySnapshot(containers,
            armor.Select(i => i with { StrengthLevel = 4, StrengthMultiplier = 1.08f }).ToArray());
        Require(weapons.TryCreateUnarmed(profile, unarmedInventory, active, out var unarmed, out reason)
            && unarmed.ActionId == 1020 && unarmed.EffectiveBaseRange == 2
            && unarmed.DefensiveCache.Defence == 61 && unarmed.Attacker.FinalMeleeDamage == 199
            && unarmed.AttackComposition.MainAttackBeforePercentage == 190,
            "Supported strengthened armor without a main weapon still uses the old exact-starter guard: " + reason);
        Require(!weapons.TryCreateUnarmed(profile, unarmedInventory with
        { Items = armor.Select(i => i with { StrengthLevel = 30, StrengthMultiplier = 1.6f }).ToArray() },
            active, out _, out var armorReason) && armorReason!.Contains("macro2123", StringComparison.Ordinal)
            && !armorReason.Contains("macro2044", StringComparison.Ordinal),
            "Unarmed pending armor was admitted or a mapped critical channel remained falsely pending.");
        CheckStore(items, weapons, active, boosted);
    }

    private static void CheckStore(ClientItemCatalog items, ClientMainWeaponCatalog weapons,
        WeaponAttributePercentages active, StrengtheningAttributeProjection expected)
    {
        var path = Path.Combine("work", "tmp", "tests", "weapon-strength-" + Guid.NewGuid().ToString("N"), "business.db");
        var characters = new CharacterStore(path); characters.Initialize();
        var account = characters.GetOrCreateLocalAccount("weapon-strength-integration-test");
        var character = characters.Create(account, 0, "强化武器整链测试", 4, new byte[32]);
        var progress = new CharacterProgressStore(path); progress.GetOrCreate(character);
        var inventory = new InventoryStore(path, items.GetItem);
        inventory.EnsureInitial(account, character.Id, "weapon-strength-integration-test",
            [new(0, 30), new(1, 18, InventoryContainerKind.Equipment)],
            StarterInventory.ForClass(4).Select(e => new InitialInventoryItem(1, e.Slot, e.TemplateId, 1, e.BindFlags, e.Field58))
                .Append(new(1, 5, 10002, 1)).ToArray());
        using var connection = new SqliteConnection($"Data Source={path};Foreign Keys=True"); connection.Open();
        using (var setup = connection.CreateCommand())
        {
            setup.CommandText = "UPDATE inventory_items SET strength_level=30,strength_multiplier=1.6; UPDATE character_vitals SET current_hp=100; UPDATE character_progress SET profile_json=json_set(profile_json,'$.FutureWeaponField',73); INSERT OR REPLACE INTO character_currency_balances SELECT character_id,0,1,777,0 FROM character_progress;";
            setup.ExecuteNonQuery();
        }
        var store = new PlayerWeaponResourceStore(path, weapons);
        var committed = store.Recalculate(account, character.Id, active);
        Require(committed.EquipmentProjection is not null && committed.Profile.DerivedField72 == expected.Profile.DerivedField72
            && committed.Profile.DerivedField36 == 81 && committed.Profile.DerivedField52 == 10
            && !store.Recalculate(account, character.Id, active).PersistentAttributesChanged,
            "Persistent complete cache rebuild did not preserve strength/Fury or idempotence.");
        using (var transaction = connection.BeginTransaction())
        {
            using var write = connection.CreateCommand(); write.Transaction = transaction;
            write.CommandText = "UPDATE inventory_items SET durability=0 WHERE template_id=10002;"; write.ExecuteNonQuery();
            var broken = store.RecalculateInTransaction(connection, transaction, account, character.Id, active);
            Require(broken.Capability is { ActionId: 1020 } && broken.Profile.DerivedField52 == 0,
                "Outer transaction did not rebuild the changed weapon before commit.");
            transaction.Rollback();
        }
        Require(progress.GetOrCreate(character).DerivedField52 == 10
            && inventory.Get(account, character.Id).Items.Single(i => i.TemplateId == 10002).Durability == 100,
            "Rolled-back instance/cache projection leaked.");
        // Ordinary combat is only qualified after every pending effect has an
        // implemented consumer. Keep the complete +30 projection/rollback above,
        // then exercise actual durability with known +20 weapon / +4 armor.
        using (var setup = connection.CreateCommand())
        {
            setup.CommandText = "UPDATE inventory_items SET strength_level=4,strength_multiplier=1.08; UPDATE inventory_items SET durability=1,strength_level=20,strength_multiplier=1.4 WHERE template_id=10002;";
            setup.ExecuteNonQuery();
        }
        var almostBroken = store.Recalculate(account, character.Id, active).Capability!;
        var ordinaryValidation = store.ValidateOrdinary(account, character.Id, almostBroken, active);
        Require(!ordinaryValidation.DurabilityChanged && !ordinaryValidation.AttributesChanged
            && ordinaryValidation.Before == ordinaryValidation.After
            && inventory.Get(account, character.Id).Items.Single(i => i.TemplateId == 10002).Durability == 1,
            "Pre-Fury ordinary validation prematurely consumed durability or attributes.");
        Expect<InvalidDataException>(() => store.ValidateOrdinary(account + 100, character.Id, almostBroken, active));
        var validation = store.CommitSkill(account, character.Id, almostBroken, active, 4);
        Require(!validation.DurabilityChanged && !validation.AttributesChanged
            && validation.Capability!.Weapon.Durability == 1, "Cast-time skill validation prematurely consumed durability or attributes.");
        Expect<InvalidDataException>(() => store.CommitSkill(account + 100, character.Id, almostBroken, active, 4));
        Expect<InvalidDataException>(() => store.CommitSkill(account, character.Id, almostBroken, active, 2));
        using (var write = connection.CreateCommand())
        { write.CommandText = "UPDATE inventory_items SET strength_potential=1 WHERE slot=2;"; write.ExecuteNonQuery(); }
        Expect<InvalidDataException>(() => store.CommitSkill(account, character.Id, almostBroken, active, 4));
        Expect<InvalidDataException>(() => store.ValidateOrdinary(account, character.Id, almostBroken, active));
        Require(inventory.Get(account, character.Id).Items.Single(i => i.TemplateId == 10002).Durability == 1,
            "Rejected changed armor snapshot consumed weapon durability.");
        using (var write = connection.CreateCommand())
        { write.CommandText = "UPDATE inventory_items SET strength_potential=0 WHERE slot=2;"; write.ExecuteNonQuery(); }
        var depleted = store.CommitSkillHit(account, character.Id, almostBroken, new FixedRandom(), active, 4);
        Require(depleted.DurabilityChanged && depleted.AttributesChanged && depleted.Profile.DerivedField52 == 0
            && depleted.Profile.DerivedField36 == 61 && depleted.Capability is { ActionId: 1020 }
            && depleted.EquipmentProjection!.UnappliedEffects.Count == 0,
            "First-hit final durability did not atomically remove every weapon milestone while retaining strengthened armor.");
        Expect<InvalidDataException>(() => store.CommitSkillHit(account, character.Id, almostBroken, new FixedRandom(), active, 4));
        var brokenValidation = store.ValidateOrdinary(account, character.Id, depleted.Capability!, active);
        Require(brokenValidation.Capability is { ActionId: 1020 }
            && !brokenValidation.DurabilityChanged && !brokenValidation.AttributesChanged,
            "A zero-durability ordinary fallback incorrectly used skill weapon qualification.");
        using (var write = connection.CreateCommand())
        { write.CommandText = "UPDATE inventory_items SET durability=1 WHERE template_id=10002;"; write.ExecuteNonQuery(); }
        var restored = store.Recalculate(account, character.Id, active).Capability!;
        store.ValidateOrdinary(account, character.Id, restored, active);
        var ordinaryRandom = new FixedRandom();
        var ordinaryWear = store.CommitOrdinary(account, character.Id, restored, ordinaryRandom, active);
        Require(ordinaryRandom.Calls == 1 && ordinaryWear.DurabilityChanged
            && ordinaryWear.Capability!.Weapon.Durability == 0,
            "Ordinary validation plus actual Character.Attack did not consume exactly one wear roll.");
        Expect<InvalidDataException>(() => store.ValidateOrdinary(account, character.Id, restored, active));
        using (var write = connection.CreateCommand())
        { write.CommandText = "DELETE FROM inventory_items WHERE template_id=10002;"; write.ExecuteNonQuery(); }
        var empty = store.Recalculate(account, character.Id, active);
        Require(weapons.TryCreateUnarmed(empty.Profile, empty.After, active, out var unarmed, out _),
            "Persisted qualified empty main hand did not create a capability.");
        var unarmedReceipt = store.CommitUnarmed(account, character.Id, unarmed!, active);
        Require(!unarmedReceipt.AttributesChanged && !unarmedReceipt.DurabilityChanged
            && unarmedReceipt.UnarmedCapability!.Attacker.FinalMeleeDamage == 199,
            "Unarmed complete-gear validation mutated resources or lost its actual attacker.");
        Expect<InvalidDataException>(() => store.CommitUnarmed(account + 100, character.Id, unarmed!, active));
        using (var write = connection.CreateCommand())
        { write.CommandText = "UPDATE inventory_items SET bind_flags=bind_flags|1 WHERE slot=2;"; write.ExecuteNonQuery(); }
        Expect<InvalidDataException>(() => store.CommitUnarmed(account, character.Id, unarmed!, active));
        using var check = connection.CreateCommand();
        check.CommandText = "SELECT json_extract(profile_json,'$.FutureWeaponField') FROM character_progress;";
        Require((long)check.ExecuteScalar()! == 73 && progress.GetOrCreate(character).ExtendedProperties[1] == 777
            && progress.GetOrCreate(character).CurrentHp == 100,
            "Full cache persistence reset unrelated future fields, currency or HP.");
    }

    private sealed class FixedRandom : ICandidateOrdinaryMeleeRandom
    {
        public int Calls { get; private set; }
        public int Next(int exclusiveMaximum) { Calls++; return 0; }
    }
    private static void Expect<T>(Action action) where T : Exception
    { try { action(); } catch (T) { return; } throw new InvalidOperationException($"Expected {typeof(T).Name}."); }
    private static void Require(bool condition, string detail) { if (!condition) throw new InvalidOperationException(detail); }
}
