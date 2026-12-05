using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class AxeScytheMechanismTests
{
    public static void Run(ClientResourceCatalog resources)
    {
        if (Environment.GetEnvironmentVariable("HXSY_AXE_SCYTHE_ROAD_ONLY") == "1")
        { VerifyScytheRoad(resources); return; }
        var spells = new ClientTargetedSkillCatalog(resources);
        var effects = new ClientCombatEffectCatalog(resources);
        var programs = new ClientCombatEffectProgramCatalog(effects, new(resources));
        var profile = CharacterInitialProfile.Create(4);
        Require(PlayerOffensiveCacheSnapshot.TryCreate(profile, out var cache), "Axe source cache missing.");
        foreach (var skill in new ushort[] { 51506, 51511 })
        {
            var spell = spells.Get(skill, 1, out var reason);
            Require(spell is { IsActionlessSelfEffect: true, IsSelfEffectCast: true, AnimationSelector: 0, Damage.Attribute: 1 },
                $"Actionless current self root rejected or original element changed: {skill}: {reason}");
            Require(new ClientPlayerSkillTimingCatalog(resources).TryCreateQualified(profile, new byte[32], spell!,
                new(1, 1, 100, 0, 100, 0, 0), cache!, 0, 0,
                new(0, 0, 10, "Canonical actionless axe self-effect timing fixture"), out var timing, out reason)
                && timing is { HitOffsets.Count: 1, SelfEffects: null } && timing.HitOffsets[0] == TimeSpan.Zero,
                "Actionless root invented a model action or motion delay: " + reason);
            var lease = new ScenePlayerLease(1, Guid.NewGuid());
            var plan = new ScenePlayerTargetSkillPlan(lease, 1, lease.Token, 0, 1, new(10, 10), timing!, null, [], TimeSpan.Zero);
            // Native UI cooldown has its own codec; no S16863 action0 is sent.
            var packets = TargetedSkillEventPackets.FromEvent(new(1, TimeSpan.Zero,
                SceneOrdinaryCombatEventKind.Started, plan, -1, 0, null));
            Require(packets.Count == 2 && BitConverter.ToUInt16(packets[0]) == SkillCastPackets.StartMessage
                && BitConverter.ToUInt16(packets[1]) == SkillCooldownPackets.UpdateMessage,
                "Actionless self root lost start/cooldown or emitted an invalid actor action.");
            Require(programs.Get(skill).Program is { Gaps.Count: 0 }, "Axe periodic root remains incomplete: " + skill);
        }
        foreach (var skill in new ushort[] { 51514, 51107 })
        {
            var spell = effects.ReadTriggeredEffectOnlySpell(skill, 1);
            Require(spell.PairedChargeEffects is null && spell.EffectIds.Count == 0
                && (spell.Damage.AttackOffset != 0 || spell.Damage.Damage != 0),
                "Damage-only child was mistaken for a paired marker cast: " + skill);
        }
        Require(effects.ReadTriggeredEffectOnlySpell(51520, 1) is { TargetMode: 0, EffectIds: [51585] },
            "Specialized centered child lost its original51585 root while accepting ordinary damage-only1999.");
        Require(spells.Get(51107, 1) is null, "An internal unlearned area child became a public profession cast.");
        Require(programs.Get(51339).Program is { Gaps.Count: 0 } taunt
            && taunt.Once.OfType<CandidateEffectTauntCommand>().Count() == 1,
            "Scythe guardian charge lacks the shared taunt lifetime command.");
        var projected = PlayerAttributeMacroFactory.Project(effects.Get(51541).Definition!,
            new(AttributeSourceKind.Buff, "current51541"), new(1, PlayerAttributeMacroFactory.QualifiedDefinitions));
        Require(projected.Complete && projected.Contributions.Single(c => c.Definition.Id == "core.healing-rate").Value == -20
            && projected.Contributions.Single(c => c.Definition.Id == "core.received-healing-rate").Value == -20,
            "Current2039 outgoing and received healing were conflated or dropped.");
        Console.WriteLine("Axe/scythe actionless roots, damage-only1999, taunt and received healing: passed.");
        MapRuntimeProductionRetirementTests.ProfessionInitialization(resources).GetAwaiter().GetResult();
        VerifyFlatHpAndStormTransfer(resources);
        VerifyTauntScene(resources);
        VerifyWhirlwindScene(resources, 51506);
        VerifyWhirlwindScene(resources, 51511);
        VerifyAutomaticStormAttackEvents(resources);
        VerifyScytheSummonScene(resources);
        VerifySkillSourceMatrix(resources);
        VerifyScytheRoad(resources);
    }

    private static void VerifySkillSourceMatrix(ClientResourceCatalog resources)
    {
        var skills = new ClientSkillCatalog(resources);
        var experts = new ClientWeaponExpertEffectCatalog(resources);
        foreach (var mask in new uint[] { 4, 2048 })
        {
            var basics = skills.GetLevelAbilities(CharacterInitialProfile.Create(mask) with { Level = 85 });
            Console.WriteLine($"Current profession{mask} level85 basic grants: {string.Join(',', basics.Select(item => item.SkillId))}");
            foreach (short branch in new short[] { 0, 1 })
            foreach (ushort level in new ushort[] { 1, 29, 30, 59, 60, 89 })
            {
                var profile = CharacterInitialProfile.Create(mask) with { Level = 85,
                    WeaponExpert = new(branch, new Dictionary<uint, IReadOnlyList<WeaponExpertBranch>>
                    { [mask] = new[] { WeaponExpertBranch.Initial with { Level = level }, WeaponExpertBranch.Initial with { Level = level } } }, 0) };
                var projected = experts.Project(profile, new(1, PlayerAttributeMacroFactory.QualifiedDefinitions));
                var tier = level < 30 ? 0 : level < 60 ? 1 : 2;
                ushort[] expected = mask == 4
                    ? branch == 0 ? [51510, checked((ushort)(52873 + tier))] : tier == 2 ? [51509, 51511] : [51509]
                    : branch == 0 ? [52510, checked((ushort)(52845 + tier))] : tier == 2 ? [52511, 52513] : [52511];
                Require(projected.GrantedSkills.SetEquals(expected),
                    $"Current profession{mask} branch{branch} level{level} changed its actual grant vector.");
                var from = mask == 4 ? branch == 0 ? (ushort)51505 : tier == 2 ? (ushort)51506 : (ushort)0
                    : branch == 0 ? (ushort)52507 : tier == 2 ? (ushort)52505 : (ushort)0;
                var replacement = from == 0 ? (ushort)0 : expected.Last();
                Require(from == 0 ? projected.SwappedSkills.Count == 0
                    : projected.SwappedSkills.Count == 1 && projected.SwappedSkills.GetValueOrDefault(from) == replacement,
                    $"Current profession{mask} branch{branch} level{level} changed its replacement/withdrawal source.");
                Console.WriteLine($"Current profession{mask} expert branch{branch} level{level}: grants={string.Join(',', projected.GrantedSkills.Order())}; swaps={string.Join(',', projected.SwappedSkills.Select(pair => $"{pair.Key}->{pair.Value}"))}");
            }
        }
    }

    private static void Require(bool condition, string message)
    { if (!condition) throw new InvalidOperationException(message); }
}
