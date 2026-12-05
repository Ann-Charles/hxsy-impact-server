using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Microsoft.Data.Sqlite;

internal static class MainWeaponResourceTests
{
    internal static void Run()
    {
        var canonical = Path.Combine("work", "runtime", "sqlite", "impact_client_18_0_1_58.db");
        if (!File.Exists(canonical)) return;
        const string game = "21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2";
        const string index = "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388";
        var resources = new ClientResourceCatalog(canonical, game, index);
        var items = new ClientItemCatalog(new ClientDataCatalog(canonical, game, index), resources);
        var weapons = new ClientMainWeaponCatalog(resources);
        var definition = weapons.GetDefinition(10002);
        Require(definition is
        {
            Attack: 142, EquipmentWave: 0, BaseRange: 2, AttackIntervalTenths: 26,
            MaximumDurability: 100
        } && definition.Percentages.Critical == 3
            && definition.HasStrengtheningDefinition && definition.StrengthMilestones.Count == 6
            && definition.StrengthMilestones.Take(4).Select(item => item.EffectId).SequenceEqual(new uint[] { 40031, 40032, 40033, 40034 }),
            "The real native starter axe, base effect and inactive milestones did not qualify.");
        Require(items.GetItem(10002) is { EquipmentSlot: 5, EquipmentGroup: 0, WireUsesDurability: true },
            "The native axe cannot enter its real group0/slot5.");
        var path = Path.Combine("work", "tmp", "tests", "weapon-" + Guid.NewGuid().ToString("N"), "business.db");
        var characters = new CharacterStore(path); characters.Initialize();
        var account = characters.GetOrCreateLocalAccount("weapon-test");
        var character = characters.Create(account, 0, "武器测试", 4, new byte[32]);
        var progress = new CharacterProgressStore(path); progress.GetOrCreate(character);
        var inventory = new InventoryStore(path, items.GetItem);
        inventory.EnsureInitial(account, character.Id, "weapon-test", [new(0, 4), new(1, 18, InventoryContainerKind.Equipment)],
            [new(0, 0, 10002, 1)]);
        inventory.Move(account, character.Id, new(0, 0), new(1, 5), 1);
        var store = new PlayerWeaponResourceStore(path, weapons);
        var equipped = store.Recalculate(account, character.Id);
        var capability = equipped.Capability;
        Require(capability is { ActionId: 1320, FinalMagicDamage: 332 }
            && capability.Weapon.Field58 == 100
            && equipped.Profile.DerivedField72 == 332 && equipped.Profile.DerivedField76 == 190
            && equipped.Profile.DerivedField60 == 25 && capability.MeetsSkillWeapon(4, 1),
            "Equipped axe did not produce its typed ordinary/magic inputs.");
        Require(new ClientPlayerOrdinaryCombatCatalog(resources).TryCreateQualified(equipped.Profile,
            new byte[32], capability!.Attacker, capability.SourceCache, capability.ActionId,
            capability.EffectiveBaseRange, 0.4f, 0.4f, out var ordinary, out var motionReason)
            && ordinary is { } && ordinary.Action.Timeline.ActionId == 1320,
            "Actual equipped axe KFM/Motion could not provide its ordinary cuts: " + motionReason);
        Require(weapons.TryCreate(equipped.Profile, equipped.After, new(5, 0, 0, 0, 0, 0),
            out var boosted, out _) && boosted.FinalMagicDamage == 349
            && boosted.Profile.DerivedField76 == 199,
            "Active Attack percentage was not composed once over the equipped base contributions.");
        Require(ClientMainWeaponCatalog.ComposeSkillAttacker(capability, 5).FinalMagicDamage == 349
            && capability.AttackComposition is { MainAttackBeforePercentage: 332, SubAttackBeforePercentage: 190 },
            "Skill effect composition did not retain its pre-percentage inputs.");
        Require(ClientMainWeaponCatalog.TryComposeSkillAttacker(capability, 4, 1, 5, out var selected, out _)
            && selected.FinalMagicDamage == 349
            && ClientMainWeaponCatalog.TryComposeSkillAttacker(capability, 0, 1, 0, out _, out _),
            "The skill-mask selector lost its live main hand or no-weapon-requirement branch.");
        Require(!ClientMainWeaponCatalog.TryComposeSkillAttacker(capability, 8, 1, 0, out _, out _)
            && !ClientMainWeaponCatalog.TryComposeSkillAttacker(capability, 4, 2, 0, out _, out _)
            && !ClientMainWeaponCatalog.TryComposeSkillAttacker(capability, 4, 1, float.NaN, out _, out _),
            "A mismatched skill mask, stale level or invalid percentage gained a selected weapon attacker.");
        var pending = capability with
        {
            UnappliedEffects = [new(capability.Weapon.InstanceId, weapons.GetDefinition(110196)!.BaseEffects
                .Single(effect => effect.EffectId == 76934 && effect.MacroId == 2043))]
        };
        Require(!ClientMainWeaponCatalog.TryComposeSkillAttacker(pending, 4, 1, 0, out _, out _),
            "An unconsumed source macro gained an outgoing skill capability.");
        Require(!new ClientMainWeaponCatalog(resources, new PendingContributionAdapter(pending.UnappliedEffects[0]))
            .TryCreate(equipped.Profile, equipped.After, out _, out _),
            "The starter-only calculator discarded an incomplete adapter's unconsumed effect.");
        // Only the isolated test character is changed. No real account/profile DB is opened.
        Execute(path, "UPDATE inventory_items SET durability=1; UPDATE character_progress SET profile_json=json_set(profile_json,'$.FutureWeaponField',73); INSERT OR REPLACE INTO character_currency_balances SELECT character_id,0,1,23,0 FROM character_progress;");
        var almostBroken = store.Recalculate(account, character.Id).Capability!;
        var broken = store.CommitOrdinary(account, character.Id, almostBroken, new FixedRandom(0));
        Require(broken.DurabilityChanged && broken.AttributesChanged && broken.After.Items.Single().Durability == 0
            && broken.After.Items.Single().Field58 == 100
            && broken.Profile.DerivedField72 == 190 && broken.Profile.DerivedField60 == 20
            && broken.Capability is { FinalMagicDamage: 190, ActionId: 1020, EffectiveBaseRange: 2 }
            && !broken.Capability.MeetsSkillWeapon(4, 1), "Last durability point did not atomically remove weapon stats/skill qualification.");
        Require(!ClientMainWeaponCatalog.TryComposeSkillAttacker(broken.Capability!, 4, 1, 0, out _, out _)
            && ClientMainWeaponCatalog.TryComposeSkillAttacker(broken.Capability!, 0, 1, 0, out var noRequirement, out _)
            && noRequirement.FinalMagicDamage == 190,
            "Broken weapon qualification confused a family requirement with the native mask0 branch.");
        Require(Scalar(path, "SELECT json_extract(profile_json,'$.FutureWeaponField') FROM character_progress;") == 73
            && Scalar(path, "SELECT balance FROM character_currency_balances WHERE ledger_kind=0 AND currency_key=1;") == 23,
            "Durability composition lost unrelated profile/currency fields.");
        try { store.CommitOrdinary(account, character.Id, almostBroken, new FixedRandom(0)); }
        catch (InvalidDataException)
        {
            Require(inventory.Get(account, character.Id).Items.Single().Durability == 0, "Stale weapon mutation changed inventory.");
            return;
        }
        throw new InvalidOperationException("A stale weapon capability was accepted.");
    }

    private sealed class FixedRandom(int value) : ICandidateOrdinaryMeleeRandom
    {
        public int Next(int exclusiveMaximum) => value;
    }
    private sealed class PendingContributionAdapter(UnappliedEquipmentEffect effect) : IMainWeaponContributionAdapter
    {
        public bool TryCreateContribution(MainWeaponDefinition definition, InventoryItem instance,
            out MainWeaponAttributeContribution? contribution, out string? reason)
        {
            contribution = new(definition.Attack, 0, 0, definition.EquipmentWave, definition.BaseRange,
                definition.AttackIntervalTenths, definition.Percentages, definition.Provenance)
            { UnappliedEffects = [effect] };
            reason = null;
            return true;
        }
    }
    private static void Execute(string path, string sql)
    {
        using var connection = new SqliteConnection($"Data Source={path}"); connection.Open();
        using var command = connection.CreateCommand(); command.CommandText = sql; command.ExecuteNonQuery();
    }
    private static long Scalar(string path, string sql)
    {
        using var connection = new SqliteConnection($"Data Source={path}"); connection.Open();
        using var command = connection.CreateCommand(); command.CommandText = sql; return (long)command.ExecuteScalar()!;
    }
    private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
}
