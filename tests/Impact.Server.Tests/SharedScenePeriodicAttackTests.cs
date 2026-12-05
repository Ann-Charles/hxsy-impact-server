using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;
using Microsoft.Data.Sqlite;

internal static partial class SharedScenePlayerTargetSkillTests
{
    private static void VerifyPeriodicAttackTerms(ClientResourceCatalog resources, CharacterInitialProfile profile)
    {
        var now = DateTimeOffset.UnixEpoch;
        var factory = new PlayerAttributeFactory(1, PlayerAttributeMacroFactory.QualifiedDefinitions.Concat(BuffAttributeProjection.Definitions));
        factory.CompileCombatCore(_ => PlayerCombatAttributeCore.FromProfile(CharacterInitialProfile.Create(4)
            with { DerivedField32 = 0, DerivedField48 = 100 }) with { MainSkillAttack = 1000, MainWeaponType = 9 });
        var targetFactory = new PlayerAttributeFactory(2,
            BuffAttributeProjection.Definitions.Concat(PlayerAttributeMacroFactory.QualifiedDefinitions));
        var spell = new ClientTargetedSkillCatalog(resources).Get(51502, 1)!;
        var dot = new CandidateEffectPeriodicHealthAction(1, 51505, 100, -50, -50, 1, spell)
            { MinimumAttackRate = -5, MaximumAttackRate = -5, EffectKind = 2 };
        CandidatePeriodicHealthResult Calculate(CandidateEffectPeriodicHealthAction command, int defence = 0,
            ICandidateOrdinaryMeleeRandom? random = null) => CombatDamageCalculator.Resolve(new PeriodicHealthDamageRequest(command, 1,
                new(factory.ReadSnapshot(now), new(SkillElement: command.Spell!.Damage.Attribute,
                    SkillWeaponMask: command.Spell.WeaponMask, TargetCategory: "ordinary"), now),
                new(targetFactory.ReadSnapshot(now), new(AttackerCategory: "hostile-player"), now))
                { TargetCombat = new(1, 1, defence, 0) }, random ?? new PeriodicRandom());
        Require(Calculate(dot).SignedChange == -100 && Calculate(dot, 31).SignedChange == -90
            && Calculate(dot, 99999).SignedChange == -63, "Attack DOT lost defence/floor25 or changed signed endpoint rounding.");
        var hot = dot with { MinimumRate = 13, MaximumRate = 13, MinimumAttackRate = 1, MaximumAttackRate = 1,
            Stack = 3, EffectKind = 1 };
        var hotRandom = new PeriodicRandom();
        Require(Calculate(hot, 99999, hotRandom).SignedChange == 69 && hotRandom.Calls == 2,
            "HOT used defence, lost stack or drew a critical roll.");
        factory.CompileCombatCore(_ => PlayerCombatAttributeCore.FromProfile(CharacterInitialProfile.Create(4)
            with { DerivedField32 = 0, DerivedField48 = 100, DerivedField56 = 150 })
            with { MainSkillAttack = 1000, MainWeaponType = 9 });
        Require(Calculate(hot).SignedChange == 104, "Healing percentage must round after adding both stacked ranges.");
        factory.CompileCombatCore(_ => PlayerCombatAttributeCore.FromProfile(CharacterInitialProfile.Create(4)
            with { DerivedField32 = 10000, DerivedField48 = 150 }) with { MainSkillAttack = 1000, MainWeaponType = 9 });
        Require(Calculate(dot).SignedChange == -150 && Calculate(hot).SignedChange == 69,
            "Critical must apply to the combined DOT once and never the positive HOT.");
        factory.CompileCombatCore(_ => PlayerCombatAttributeCore.FromProfile(CharacterInitialProfile.Create(4)
            with { DerivedField32 = 0, DerivedField48 = 100 }) with { MainSkillAttack = 1000, MainWeaponType = 9 });
        var rangeRandom = new UpperPeriodicRandom();
        Require(Calculate(dot with { MinimumRate = -20, MaximumRate = -10, MinimumAttackRate = -5,
            MaximumAttackRate = -2, Stack = 2 }, random: rangeRandom).SignedChange == -60
            && rangeRandom.Bounds.SequenceEqual([21, 61, 10000]), "Two independent inclusive ranges were collapsed or rerolled.");
        var incoming = new AttributeSource(AttributeSourceKind.Buff, "mask8");
        targetFactory.ReplaceSource(incoming, [targetFactory.Create(incoming, 1, "buff.fury.received-mask8", -50,
            BuffAttributeProjection.Add)]);
        Require(Calculate(dot).SignedChange == -75
            && Calculate(dot with { MinimumAttackRate = 0, MaximumAttackRate = 0 }).SignedChange == -50,
            "Mask8 must affect only the attack basis, not the B5 or combined range.");
        targetFactory.ReplaceSource(incoming, []);
        var dotSource = new AttributeSource(AttributeSourceKind.Buff, "mask16");
        targetFactory.ReplaceSource(dotSource, [targetFactory.Create(dotSource, 1, "combat.received-dot-damage.0", 6,
            PlayerAttributeMacroFactory.EquipmentAdd)]);
        Require(Calculate(dot).SignedChange == -106 && Calculate(hot).SignedChange == 69,
            "2054 mask16 must multiply final DOT once and leave HOT unchanged.");
        Require(Calculate(dot with { MinimumAttackRate = 0, MaximumAttackRate = 0 }).SignedChange == -53,
            "2054 mask16 must also affect a pure B5 DOT without an attack term.");
        var siphonRandom = new PeriodicRandom();
        var siphon = dot with { MinimumAttackRate = 0, MaximumAttackRate = 0, CasterRecoveryRate = 3 };
        var siphonResult = Calculate(siphon, random: siphonRandom);
        Require(siphonResult.SignedChange == -53 && siphonResult.CasterRecovery == 2 && siphonRandom.Calls == 1,
            "3023 must use P2 as recovery, apply mask16 to B5 once and draw only the critical roll.");
        Require(Calculate(siphon with { CasterRecoveryRate = 500 }).CasterRecovery == 265,
            "Recovery percentages above100 were truncated to a probability.");
        targetFactory.ReplaceSource(dotSource, []);
        var weaponSource = new AttributeSource(AttributeSourceKind.Equipment, "weapon");
        factory.ReplaceSource(weaponSource, [factory.Create(weaponSource, 1, PlayerConditionalAttributeChannels.WeaponId("damage", 9),
            100, PlayerAttributeMacroFactory.EquipmentAdd)]);
        Require(Calculate(dot).SignedChange == -150 && Calculate(hot).SignedChange == 69,
            "Post-defence weapon stage was omitted from DOT or copied into HOT.");
        factory.ReplaceSource(weaponSource, []);
        ExpectPeriodicGap(() => Calculate(dot with { Spell = spell with { WeaponMask = 8 } }), "weapon-selection");
        ExpectPeriodicGap(() => CombatDamageCalculator.Resolve(new PeriodicHealthDamageRequest(dot, 1,
            new(factory.ReadSnapshot(now), new(SkillElement: spell.Damage.Attribute, SkillWeaponMask: spell.WeaponMask), now)),
            new PeriodicRandom()), "target-defence-owner");

        var catalog = new ClientCombatEffectProgramCatalog(new(resources), new(resources));
        var complete = catalog.Get(51606).Program!;
        var singleSlot = catalog.CommandFactory.Compile(complete.Definition with { Macros = [complete.Definition.Macros[0]] });
        Require(singleSlot.Gaps.Count == 0 && singleSlot.PeriodicHealth.Single().MinimumAttackRate == -5,
            "Canonical current compound3001 did not decode atomically.");
        var invalid = complete.Definition.Macros[0] with { Command = new(3001, [-66, -66, -5, 0, 0, 0]) };
        var rejected = catalog.CommandFactory.Compile(complete.Definition with { Macros = [invalid] });
        Require(rejected.Gaps.Count != 0 && rejected.PeriodicHealth.Count == 0, "A one-sided attack range partly emitted B5.");

        bool busy = false;
        var sceneRandom = new PeriodicRandom();
        var authority = ScenePlayerCombatAuthority.QualifiedRuntimeAttributes((_, before, hp) =>
        {
            if (busy) throw new SqliteException("additional HOT busy", 5);
            return new(true, hp, before.MaxHp);
        });
        var f = new Fixture(combatRandom: sceneRandom, combatAuthority: authority, periodicDefence: 31);
        var items = new ClientItemCatalog(new(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256), resources);
        var equipment = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new(resources));
        var inventory = StarterInventory.ForClass(4).Select((v, i) => new InventoryItem(i + 1, 1, 1,
            v.Slot, v.TemplateId, 1, v.Durability, v.BindFlags, v.Field58)).Append(new(99, 1, 1, 5, 10002, 1, 100, Field58: 100));
        profile = equipment.Rebuild(CharacterInitialProfile.Create(4) with { CurrentHp = profile.CurrentHp },
            new InventorySnapshot([new(0, 30), new(1, 18, InventoryContainerKind.Equipment)], inventory.ToArray())).Profile;
        Require(f.World.TryCommitPlayerHealth(f.Player, _ => new ScenePersistedHealth<bool>(true, profile.CurrentHp, profile.MaxHp, profile), out _),
            "Additional periodic fixture did not publish the real compiled attack.");
        var caster = new CombatEffectEntity(f.Player.ActorId, f.Player.Token);
        var victim = new CombatEffectEntity(f.Target.Actor.ActorId, f.Target.Incarnation);
        var template = catalog.Get(51505).Program!;
        var dotProgram = template with { Definition = template.Definition with { EffectId = 900046, ConflictGroup = 0, Flags = 0 },
            PeriodicHealth = [new(1, -50, -50, -5, -5)], PeriodicHealthBasis = _ => 100 };
        var hotProgram = dotProgram with { Definition = dotProgram.Definition with { EffectId = 900047, Kind = 1 },
            PeriodicHealth = [new(1, 13, 13, 1, 1)] };
        var graph = new Dictionary<uint, CandidateCombatEffectProgram> { [900046] = dotProgram, [900047] = hotProgram };
        var runtime = new CandidateCombatEffectRuntime(id => new(graph[id], null), (_, _, _) => null, _ => 0);
        runtime.RegisterOwner(caster, SceneKnownEnchantState.KnownEmpty); runtime.RegisterOwner(victim, SceneKnownEnchantState.KnownEmpty);
        var missing = runtime.PrepareBatch([new(900046, caster, victim, 1, 1, 10)], f.World.Snapshot().Elapsed);
        Require(!missing.Result.Accepted && runtime.Snapshot(victim).Count == 0, "Missing spell context granted a partial compound effect.");
        void Add(uint id, CombatEffectEntity owner)
        {
            var proposal = runtime.PrepareBatch([new CandidateCombatEffectApplication(id, caster, owner, 1, 1, 10)
                { SpellSource = f.Profile.Definition }], f.World.Snapshot().Elapsed);
            Require(f.World.TryCommitCombatEffectState(proposal), "Additional periodic scene grant failed.");
        }
        var before = f.Hp;
        Add(900046, victim); f.Clock.Advance(TimeSpan.FromSeconds(1)); _ = f.World.Snapshot();
        Require(f.Hp < before - 50 && runtime.Snapshot(victim).Count == 0
            && !f.World.ReadCombatEffectFaults().Any(), "Additional damage missed the shared HP or final expiry path: "
            + string.Join(';', f.World.ReadCombatEffectFaults().Select(v => v.Reason)) + ";core="
            + f.World.ReadPlayerAttributes(f.Player)!.Core!.MainWeaponType);
        Add(900047, caster);
        var selfBefore = f.World.Snapshot().Actors.Single(a => a.ActorId == caster.ActorId).CurrentHp;
        busy = true; f.Clock.Advance(TimeSpan.FromSeconds(1)); _ = f.World.Snapshot();
        int calls = sceneRandom.Calls;
        Require(f.World.Snapshot().Actors.Single(a => a.ActorId == caster.ActorId).CurrentHp == selfBefore,
            "Additional HOT published before storage success.");
        busy = false;
        var after = f.World.Snapshot();
        Require(after.Actors.Single(a => a.ActorId == caster.ActorId).CurrentHp > selfBefore + 13
            && sceneRandom.Calls == calls && runtime.Snapshot(caster).Count == 0,
            "Additional HOT failed storage retry, rerolled or duplicated its final tick.");
        Console.WriteLine("3001 attack DOT/HOT: defence/floor, stack, separate range draws, mask8/weapon isolation, context gaps and real HP/retry PASS.");
    }

    private sealed class UpperPeriodicRandom : ICandidateOrdinaryMeleeRandom
    {
        public List<int> Bounds { get; } = [];
        public int Next(int bound) { Bounds.Add(bound); return bound - 1; }
    }
    private static void ExpectPeriodicGap(Action action, string contains)
    {
        try { action(); } catch (InvalidDataException e) when (e.Message.Contains(contains, StringComparison.Ordinal)) { return; }
        throw new Exception("Missing periodic diagnostic: " + contains);
    }
}
