using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class SharedScenePlayerTargetSkillTests
{
    public static async Task VerifyBasicBuffCore()
    {
        var resources = new ClientResourceCatalog("work/runtime/sqlite/impact_client_18_0_1_58.db",
            ClientPlayerAttributeCatalog.CurrentGameSha256, ClientPlayerAttributeCatalog.CurrentPackageIndexSha256);
        var items = new ClientItemCatalog(new(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256), resources);
        var attributes = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new(resources));
        var armor = StarterInventory.ForClass(4).Select((v, i) => new InventoryItem(i + 1, 1, 1,
            v.Slot, v.TemplateId, 1, v.Durability, v.BindFlags, v.Field58)).ToArray();
        var inventory = new InventorySnapshot([new(0, 30), new(1, 18, InventoryContainerKind.Equipment)], armor);
        var profile = attributes.Rebuild(CharacterInitialProfile.Create(4) with { CurrentHp = 100 }, inventory).Profile;
        var f = new Fixture();
        Require(f.World.TryCommitPlayerHealth(f.Player, _ => new ScenePersistedHealth<bool>(true,
            profile.CurrentHp, profile.MaxHp, profile), out _), "Basic Buff source plan did not bind.");
        var baseline = f.World.ReadPlayerAttributes(f.Player)!;
        var catalog = new ClientCombatEffectProgramCatalog(new(resources), new(resources));
        var sourceCatalog = new CurrentSkillEffectCatalog(resources);
        foreach (uint kind in new uint[] { 2085, 2043, 2091 })
        {
            var canonical = resources.GetAll("C_Enchant.ini").Where(r => r.ClientId.HasValue
                && r.Fields.Contains(kind.ToString(System.Globalization.CultureInfo.InvariantCulture)))
                .Select(r => sourceCatalog.Programs.Get(r.ClientId!.Value).Program)
                .First(p => p is { Gaps.Count: 0, GeneratedStart.Count: 0 } && p.BasicAttributes.Any(m => m.Kind == kind)
                    && p.BasicAttributes.All(m => m.Command!.Parameters.All(v => v is >= 0 and <= 20)));
            var factory = profile.AttributeBuildPlan!.CreateFactory(f.Player.ActorId);
            var source = new AttributeSource(AttributeSourceKind.Buff, "canonical/" + canonical!.Definition.EffectId);
            var basicDefinition = canonical.Definition with { Macros = canonical.BasicAttributes, EventMacroSlots = [] };
            var projection = PlayerAttributeMacroFactory.Project(basicDefinition, source, factory);
            Require(projection.Complete, "Canonical basic macro did not project.");
            factory.ApplyBatch([new(source, projection.Contributions)]);
            var known = new SceneKnownEnchantState(true, new Dictionary<uint, ushort> { [canonical.Definition.EffectId] = 1 });
            Require(!sourceCatalog.TryQualifyUnmodifiedSpellSource(known, out _, out _)
                && sourceCatalog.TryQualifyUnmodifiedSpellSource(known, out _, out _, factory.ReadSnapshot(f.Clock.GetUtcNow())),
                "Known basic source was rejected after compilation or admitted without its compiled source.");
            Console.WriteLine($"Canonical basic macro{kind}: effect{canonical.Definition.EffectId} qualified only with its real compiled contribution PASS.");
        }
        var template = catalog.Get(120679).Program!;
        CandidateCombatEffectProgram Basic(uint id, uint kind, params decimal[] args)
        {
            var raw = template.Definition.RawFields.ToArray(); raw[40] = "3";
            var macro = new CurrentCombatEffectMacro(1, kind,
                args.Select(a => a.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToArray(), new(kind, args));
            return template with
            {
                Definition = template.Definition with { EffectId = id, RawMaximumStack = 3, RawFields = raw, Macros = [macro] },
                Conditions = [], Start = [], Once = [], BasicAttributes = [macro]
            };
        }
        // Synthetic numeric inputs use current qualified macro kinds and the
        // canonical effect's complete lifecycle shape; no production ID exception.
        var programs = new[] { Basic(900001, 2085, 2, 3, 4, 5, 6, 7),
            Basic(900002, 2043, 5, 0, 0, 0, 0, 0), Basic(900003, 2091, 3, 0, 0, 0, 0, 0) }.ToDictionary(p => p.Definition.EffectId);
        var runtime = new CandidateCombatEffectRuntime(id => programs.TryGetValue(id, out var p) ? new(p, null) : catalog.Get(id),
            (_, _, _) => null, _ => 0, (_, _, _) => null);
        var owner = new CombatEffectEntity(f.Player.ActorId, f.Player.Token);
        runtime.RegisterOwner(owner, SceneKnownEnchantState.KnownEmpty);
        void Add(uint id, int duration = 20, bool restore = false)
        {
            var proposal = runtime.PrepareBatch([new(id, owner, owner, 1, 1, duration) { RestoreWithoutOnce = restore }], f.World.Snapshot().Elapsed);
            var bindings = proposal.Result.Transitions.Select(t =>
            {
                var instance = t.Change.After ?? t.Change.Before;
                return new CurrentEffectBuffBinding(instance.InstanceId, t.Owner, new(instance.Stack, 0, 3, 77, 0), 941, "Basic Buff macro fixture");
            }).ToArray();
            Require(f.World.TryCommitCombatEffectState(proposal, bindings), "Basic Buff batch rejected: "
                + string.Join(';', f.World.ReadCombatEffectFaults().Select(v => v.Reason)));
        }
        var ids = programs.Keys.ToArray();
        SharedSceneActor Actor() => f.World.Snapshot().Actors.Single(a => a.ActorId == f.Player.ActorId);
        async Task PanelCore(Transport view)
        {
            Require(await view.Refresh(), "Basic Buff panel refresh failed.");
            var packets = await view.Drain();
            var frame = f.World.ReadPlayerAttributes(f.Player)!;
            var expected = frame.Core!.PanelProfile! with { CurrentHp = Actor().CurrentHp };
            Require(packets.Any(p => p.SequenceEqual(InitialStatsPackets.DerivedStats(expected))),
                "S8825 differs from the exact battle core.");
            foreach (var rate in PlayerPanelAttributePackets.DerivedAttributeRates(f.Player.ActorId, expected))
                Require(packets.Any(p => p.SequenceEqual(rate)), "Basic panel rate differs from the same battle core.");
        }
        await using var view = await Transport.Open(f.Scene, f.Player);
        await PanelCore(view);
        foreach (var id in ids) Add(id);
        await PanelCore(view);
        var active = f.World.ReadPlayerAttributes(f.Player)!;
        Require(active.CanCalculateCombat && active.Core!.HitRatePercent == baseline.Core!.HitRatePercent + 3
            && active.Core.CriticalDamagePercent == baseline.Core.CriticalDamagePercent + 5
            && active.Core.MaxHp > baseline.Core.MaxHp && Actor().MaxHp == active.Core.MaxHp && Actor().CurrentHp == 100,
            "Basic Buffs did not rebuild hit/critical damage/HP or healed on a maximum increase.");
        int Scale(int? value, float rate) => (int)MathF.Round(value!.Value * (1 + rate / 100f), MidpointRounding.AwayFromZero);
        Require(active.Core!.MainWeaponAttack == Scale(baseline.Core!.MainWeaponAttack, 2)
            && active.Core.Critical == Scale(baseline.Core.Critical, 3) && active.Core.Speed == Scale(baseline.Core.Speed, 4)
            && active.Core.Defence == Scale(baseline.Core.Defence, 6) && active.Core.Dodge == Scale(baseline.Core.Dodge, 7),
            "An ordinary six-axis Buff was left as an unconsumed channel.");
        CombatDamageAttributes Frame(PlayerBattleAttributeSnapshot frame) => new(frame,
            new(SkillElement: 0, TargetAttribute: 0, TargetCategory: "ordinary"), f.Clock.GetUtcNow());
        var fake = new CandidatePlayerMeleeAttacker(1, 1, 0, 100, 0, 0, 0);
        var melee = CombatDamageCalculator.Resolve(new PlayerMeleeDamageRequest(fake, TargetAttributes,
            CandidatePlayerMeleeBranch.NormalPlayerToOrdinaryBiologyEmptyCombatEffects, CandidatePlayerMeleeParameters.V15Defaults, Frame(active)), new HitRandom());
        var magic = CombatDamageCalculator.Resolve(new PlayerSkillDamageRequest(new(1, 1, 1, 0, 100, 0, 0), TargetAttributes,
            new(100, 0, 0, 0, 0, 0, 0, 0, 0), CandidatePlayerTargetSkillBranch.NormalPlayerToOrdinaryBiologyEmptyCombatEffects,
            CandidatePlayerMeleeParameters.V15Defaults, Frame(active)), new HitRandom());
        var criticalDamage = (int)MathF.Round(active.Core.MainWeaponAttack!.Value * active.Core.CriticalDamagePercent!.Value / 100f,
            MidpointRounding.AwayFromZero);
        Require(melee.ResolvedDamage == criticalDamage && magic.ResolvedDamage == criticalDamage
            && magic.NonCriticalDamage == active.Core.MainWeaponAttack && magic.CriticalDamageFactor == active.Core.CriticalDamagePercent,
            $"Melee/skill damage reused the stale attacker cache or applied the Buff twice: melee={melee.ResolvedDamage}, magic={magic.ResolvedDamage}, core={active.Core.MainWeaponAttack}, outcome={magic.Outcome}.");
        Add(ids[0]);
        await PanelCore(view);
        Require(f.World.ReadPlayerAttributes(f.Player)!.Channels["basic.rate.attack"].Value == 4,
            "Stack replacement doubled the whole previous source rather than the current instance stack.");
        Require(f.World.ReconcilePlayerBuffAttributes(f.Player) && await view.Refresh() && (await view.Drain()).Count == 0,
            "Idempotent reconciliation republished/stacked an unchanged basic Buff.");
        await using (var restoredView = await Transport.Open(f.Scene, f.Player)) await PanelCore(restoredView);
        Require(f.World.TryCommitPlayerHealth(f.Player, a => new ScenePersistedHealth<bool>(true, a.MaxHp, a.MaxHp), out _),
            "Live HP cap fixture failed.");
        f.Clock.Advance(TimeSpan.FromSeconds(2));
        await PanelCore(view);
        var expired = f.World.ReadPlayerAttributes(f.Player)!;
        Require(expired.Core!.MainWeaponAttack == baseline.Core!.MainWeaponAttack && expired.Core.MaxHp == baseline.Core.MaxHp
            && Actor().CurrentHp == baseline.Core.MaxHp && Actor().MaxHp == baseline.Core.MaxHp
            && expired.Totals.All(t => t.Sources.All(s => s.Source.Kind != AttributeSourceKind.Buff)),
            "Expiry retained base contributions, stale HP limit or over-limit health.");
        var levelMacro = Basic(900004, 2082, 50, 50, 0, 50, 0, 0);
        programs.Add(900004, catalog.CommandFactory.Compile(levelMacro.Definition));
        Add(900004, 10);
        await PanelCore(view);
        var levelActive = f.World.ReadPlayerAttributes(f.Player)!;
        Require(levelActive.Core!.MainWeaponAttack == baseline.Core.MainWeaponAttack + 6
            && levelActive.Core.Critical == baseline.Core.Critical + 3
            && levelActive.Core.MaxHp == baseline.Core.MaxHp + 6 && Actor().CurrentHp == baseline.Core.MaxHp,
            "2082 failed the common level basis -> flat source -> battle/panel/HP pipeline.");
        Add(900004, 10);
        Require(f.World.ReadPlayerAttributes(f.Player)!.Channels["basic.flat.attack"].Value == 12,
            "2082 must stack an already rounded per-layer contribution.");
        f.Clock.Advance(TimeSpan.FromSeconds(1));
        await PanelCore(view);
        Require(f.World.ReadPlayerAttributes(f.Player)!.Core!.MainWeaponAttack == baseline.Core.MainWeaponAttack
            && Actor().MaxHp == baseline.Core.MaxHp, "2082 expiry failed common contribution rollback.");
        foreach (var id in ids) Add(id, -2, restore: true);
        await PanelCore(view);
        Require(f.World.TryCommitPlayerHealth(f.Player, a => new ScenePersistedHealth<bool>(true, 0, a.MaxHp), out _), "Basic Buff death failed.");
        await PanelCore(view);
        Require(Actor().CurrentHp == 0 && Actor().MaxHp == baseline.Core.MaxHp
            && f.World.ReadPlayerAttributes(f.Player)!.Core!.CriticalDamagePercent == baseline.Core.CriticalDamagePercent,
            "Death removed presentation but kept the basic contribution or revived on an HP rebuild.");
        var freshLease = f.World.RegisterPlayer(f.Player.ActorId, 1, new(0, 0), 100, profile.MaxHp,
            profile.Level, baseline.Defensive, offensiveCache: baseline.Offensive, attributeProfile: profile);
        var freshOwner = new CombatEffectEntity(freshLease.ActorId, freshLease.Token);
        Require(f.World.TryPrepareSpellParticipants(freshLease, runtime, out _), "New lease effect owner registration failed.");
        var restore = runtime.PrepareBatch(ids.Select(id => new CandidateCombatEffectApplication(id, freshOwner, freshOwner, 1, 1, 20)
            { RestoreWithoutOnce = true }), f.World.Snapshot().Elapsed);
        var restoreBindings = restore.Result.Transitions.Select(t =>
        {
            var instance = t.Change.After ?? t.Change.Before;
            return new CurrentEffectBuffBinding(instance.InstanceId, t.Owner, new(instance.Stack, 0, 3, 77, 0), 942, "New lease basic Buff restoration");
        }).ToArray();
        Require(f.World.TryCommitCombatEffectState(restore, restoreBindings), "New lease basic restoration failed.");
        var restored = f.World.ReadPlayerAttributes(freshLease)!;
        Require(f.World.ReadPlayerAttributes(f.Player) is null && restored.Core!.MaxHp > baseline.Core.MaxHp
            && restored.Core.HitRatePercent == baseline.Core.HitRatePercent + 3
            && restored.Core.CriticalDamagePercent == baseline.Core.CriticalDamagePercent + 5,
            "Restore reused the retired owner or failed to compile its complete basic source.");
        await using (var restoredView = await Transport.Open(f.Scene, freshLease))
        {
            Require(await restoredView.Refresh(), "New lease panel restoration failed.");
            var packets = await restoredView.Drain();
            Require(packets.Any(p => p.SequenceEqual(InitialStatsPackets.DerivedStats(restored.Core!.PanelProfile! with { CurrentHp = 100 }))),
                "New lease restored contribution did not publish its compiled core to the panel.");
        }
        Console.WriteLine("Basic Buff actual runtime: six-axis + hit/critical damage, one combat/panel frame, stacking, reconciliation, restore, expiry HP clamp and death PASS.");
    }
}
