using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class SharedScenePlayerTargetSkillTests
{
    public static async Task VerifyConditionalBuffCore()
    {
        var resources = new ClientResourceCatalog("work/runtime/sqlite/impact_client_18_0_1_58.db",
            ClientPlayerAttributeCatalog.CurrentGameSha256, ClientPlayerAttributeCatalog.CurrentPackageIndexSha256);
        var items = new ClientItemCatalog(new(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256), resources);
        var catalog = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new(resources));
        var armor = StarterInventory.ForClass(4).Select((e, i) => new InventoryItem(i + 2, 1, 1, e.Slot,
            e.TemplateId, 1, e.Durability, e.BindFlags, e.Field58));
        var inventory = new InventorySnapshot([new(0, 30), new(1, 18, InventoryContainerKind.Equipment)], armor.Append(
            new InventoryItem(1, 1, 1, 5, 10002, 1, 100, Field58: 100)).ToArray());
        var profile = catalog.Rebuild(CharacterInitialProfile.Create(4) with { CurrentHp = 100 }, inventory).Profile;
        var f = new Fixture();
        Require(f.World.TryCommitPlayerHealth(f.Player, _ => new ScenePersistedHealth<bool>(true, 100, profile.MaxHp, profile), out _),
            "Conditional Buff profile did not bind.");
        var baseline = f.World.ReadPlayerAttributes(f.Player)!;
        var template = new ClientCombatEffectProgramCatalog(new(resources), new(resources)).Get(120679).Program!;
        var raw = template.Definition.RawFields.ToArray(); raw[40] = "3";
        var macros = new CurrentCombatEffectMacro[]
        {
            new(1, 2167, ["3", "30", "0", "0", "0", "0"], new(2167, [3, 30, 0, 0, 0, 0])),
            new(2, 2041, ["15", "0", "0", "0", "0", "0"], new(2041, [15, 0, 0, 0, 0, 0])),
            new(3, 2034, ["-10", "0", "0", "0", "0", "0"], new(2034, [-10, 0, 0, 0, 0, 0]))
        };
        var program = template with { Definition = template.Definition with
            { EffectId = 900101, RawMaximumStack = 3, RawFields = raw, Macros = macros, EventMacroSlots = [] },
            Conditions = [], Start = [], Once = [], BasicAttributes = macros, Gaps = [], GeneratedStart = [] };
        var runtime = new CandidateCombatEffectRuntime(id => id == program.Definition.EffectId ? new(program, null) : new(null, "fixture"),
            (_, _, _) => null, _ => 0);
        var owner = new CombatEffectEntity(f.Player.ActorId, f.Player.Token);
        Require(f.World.TryPrepareSpellParticipants(f.Player, runtime, out _), "Conditional runtime owners did not register through scene.");
        void Add()
        {
            var proposal = runtime.PrepareBatch([new(program.Definition.EffectId, owner, owner, 1, 1, 10)], f.World.Snapshot().Elapsed);
            var bindings = proposal.Result.Transitions.Select(t =>
            {
                var instance = t.Change.After ?? t.Change.Before;
                return new CurrentEffectBuffBinding(instance.InstanceId, t.Owner, new(instance.Stack, 0, 3, 77, 0), 943, "Conditional fixture");
            }).ToArray();
            Require(f.World.TryCommitCombatEffectState(proposal, bindings), "Conditional Buff commit rejected.");
        }
        await using var view = await Transport.Open(f.Scene, f.Player);
        Require(await view.Refresh(), "Conditional panel view failed."); await view.Drain();
        Add();
        var active = f.World.ReadPlayerAttributes(f.Player)!;
        Require(active.CanCalculateCombat && active.Core!.MainSkillAttack > baseline.Core!.MainSkillAttack
            && active.ConditionalCombat.Outgoing(new(TargetCategory: "ordinary"), 9).CriticalChance == 1.5f
            && active.ConditionalCombat.Incoming(new()).Apply(100) == 90, "Runtime Buff did not publish compiled conditional combat rows.");
        Require(await view.Refresh(), "Conditional panel refresh failed.");
        var packets = await view.Drain();
        Require(packets.Any(p => p.SequenceEqual(PlayerPanelAttributePackets.ConditionalAttribute(f.Player.ActorId, 1124, 30)))
            && packets.Any(p => p.SequenceEqual(PlayerPanelAttributePackets.ConditionalAttribute(f.Player.ActorId, 1079, 1.5f)))
            && packets.Any(p => p.SequenceEqual(PlayerPanelAttributePackets.ConditionalAttribute(f.Player.ActorId, 1244, -10))),
            "Conditional runtime values did not reach exact native panel packets.");
        Add();
        var stacked = f.World.ReadPlayerAttributes(f.Player)!;
        Require(stacked.ConditionalCombat.Outgoing(new(TargetCategory: "ordinary"), 9).WeaponDamageRate == 60
            && stacked.ConditionalCombat.Incoming(new()).Apply(100) == 80, "Complete current stack was accumulated twice.");
        var expected = stacked.Core!.MainSkillAttack;
        Require(f.World.ReconcilePlayerBuffAttributes(f.Player) && f.World.ReadPlayerAttributes(f.Player)!.Core!.MainSkillAttack == expected,
            "Reconciliation stacked weapon contribution again.");
        Require(await view.Refresh(), "Stack panel refresh failed."); await view.Drain();
        f.Clock.Advance(TimeSpan.FromSeconds(1));
        Require(await view.Refresh(), "Expiry panel refresh failed.");
        packets = await view.Drain();
        var expired = f.World.ReadPlayerAttributes(f.Player)!;
        Require(expired.Core!.MainSkillAttack == baseline.Core!.MainSkillAttack
            && expired.ConditionalCombat.Incoming(new()).Apply(100) == 100
            && packets.Any(p => p.SequenceEqual(PlayerPanelAttributePackets.ConditionalAttribute(f.Player.ActorId, 1124, 0)))
            && packets.Any(p => p.SequenceEqual(PlayerPanelAttributePackets.ConditionalAttribute(f.Player.ActorId, 1244, 0))),
            "Runtime expiry retained battle or native panel contributions.");
        Console.WriteLine("Scene conditional Buff contribution, exact panel bytes, stack replacement, reconciliation and authoritative expiry PASS.");
    }
}
