using System.Buffers.Binary;
using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class SharedScenePlayerTargetSkillTests
{
    private static async Task VerifyBuffPanelPublication()
    {
        var resources = new ClientResourceCatalog("work/runtime/sqlite/impact_client_18_0_1_58.db",
            ClientPlayerAttributeCatalog.CurrentGameSha256, ClientPlayerAttributeCatalog.CurrentPackageIndexSha256);
        var programs = new ClientCombatEffectProgramCatalog(new(resources), new(resources));
        var f = new Fixture();
        var core = PlayerCombatAttributeCore.FromProfile(CharacterInitialProfile.Create(4));
        Require(f.World.TryCommitPlayerHealth(f.Player, a => new ScenePersistedHealth<bool>(true,
            a.CurrentHp, a.MaxHp, CharacterInitialProfile.Create(4) with { CurrentHp = a.CurrentHp }), out _), "Panel core fixture failed.");
        var factory = new PlayerAttributeFactory(f.Player.ActorId,
            PlayerAttributeMacroFactory.QualifiedDefinitions.Concat(BuffAttributeProjection.Definitions));
        factory.CompileCombatCore(_ => core);
        Require(f.World.BindPlayerAttributeFactory(f.Player, factory), "Panel fixture factory did not bind.");
        var passive = new AttributeSource(AttributeSourceKind.Passive, "adventure-road/panel-fixture");
        Require(f.World.ApplyPlayerAdventureRoadSources(f.Player, [new(passive,
            [factory.Create(passive, 0, "combat.against-target-element.4", 7, PlayerAttributeMacroFactory.EquipmentAdd)])]),
            "Permanent panel contribution failed.");
        var own = new CombatEffectEntity(f.Player.ActorId, f.Player.Token);
        var ice = programs.Get(120679).Program!;
        var fields = ice.Definition.RawFields.ToArray(); fields[40] = "3";
        ice = ice with { Definition = ice.Definition with { RawMaximumStack = 3, RawFields = fields }, Once = [] };
        var incoming = programs.Get(120675).Program! with { Once = [] };
        var runtime = new CandidateCombatEffectRuntime(id => id == ice.Definition.EffectId ? new(ice, null)
            : id == incoming.Definition.EffectId ? new(incoming, null) : programs.Get(id),
            (_, _, _) => null, _ => 0, (_, _, _) => null);
        runtime.RegisterOwner(own, SceneKnownEnchantState.KnownEmpty);
        IReadOnlyList<CurrentEffectBuffBinding> Bind(CandidateEffectBatchProposal proposal)
            => proposal.Result.Transitions.Select(t =>
            {
                var instance = t.Change.After ?? t.Change.Before;
                return new CurrentEffectBuffBinding(instance.InstanceId, t.Owner,
                    new(instance.Stack, 0, 3, 77, 0), 941, "Current canonical effect / explicit native fixture binding");
            }).ToArray();
        void Add(uint id, ushort stack, int duration)
        {
            var proposal = runtime.PrepareBatch([new(id, own, own, 1, stack, duration)], f.World.Snapshot().Elapsed);
            Require(f.World.TryCommitCombatEffectState(proposal, Bind(proposal)),
                "Panel Buff proposal did not commit: " + string.Join(';', f.World.ReadCombatEffectFaults().Select(v => v.Reason)));
        }
        await using var view = await Transport.Open(f.Scene, f.Player);
        Require(await view.Refresh(), "Panel view did not enter.");
        var initial = await view.Drain();
        Require(Panel(initial, 1098) == 7 && initial.All(p => !IsPanel(p, 1105)), "Initial passive panel state was lost.");
        Add(ice.Definition.EffectId, 2, 10);
        Require(await view.Refresh() && Panel(await view.Drain(), 1105) == 3,
            "Actual Start contribution was missing from panel or multiplied by declared stack.");
        Require(await view.Refresh() && (await view.Drain()).Count == 0, "Unchanged panel state was replayed.");
        Add(ice.Definition.EffectId, 1, 10);
        Require(await view.Refresh() && Panel(await view.Drain(), 1105) == 6, "Stack refresh did not replace the complete panel total.");
        Add(incoming.Definition.EffectId, 1, 20);
        Require(await view.Refresh() && Panel(await view.Drain(), 1266) == 3,
            "Incoming ice rate was omitted or conflated with outgoing ice damage.");
        await using (var restored = await Transport.Open(f.Scene, f.Player))
        {
            Require(await restored.Refresh(), "Restored panel view failed.");
            var packets = await restored.Drain();
            Require(Panel(packets, 1105) == 6 && Panel(packets, 1266) == 3 && Panel(packets, 1098) == 7,
                "New view did not restore its complete current active panel values.");
        }
        Require(f.World.TryCommitCombatEffectState(runtime.PrepareRemoval(own, [ice.Definition.EffectId]))
            && await view.Refresh(), "Explicit panel Buff removal failed.");
        var removed = await view.Drain();
        Require(Panel(removed, 1105) == 0 && removed.All(p => !IsPanel(p, 1098)),
            "Removal left stale ice damage or erased a permanent source.");
        f.Clock.Advance(TimeSpan.FromSeconds(2));
        Require(await view.Refresh() && Panel(await view.Drain(), 1266) == 0, "Expiry did not clear the incoming panel rate.");
        Add(ice.Definition.EffectId, 1, 10);
        Require(await view.Refresh() && Panel(await view.Drain(), 1105) == 3, "Death fixture Buff was not published.");
        Require(f.World.TryCommitPlayerHealth(f.Player, a => new ScenePersistedHealth<bool>(true, 0, a.MaxHp), out _)
            && await view.Refresh() && Panel(await view.Drain(), 1105) == 0,
            "Death removed the Buff without clearing its panel contribution.");
        Console.WriteLine("Formal panel view: passive + actual Buff ledger, stack replacement, incoming/outgoing separation, restore, expiry and death zero clearing PASS.");
    }

    private static bool IsPanel(byte[] packet, ushort key) => packet.Length == 13
        && Id(packet) == ActorStatePackets.PropertyAbsoluteMessage && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(6)) == key;
    private static float Panel(IReadOnlyList<byte[]> packets, ushort key)
        => BitConverter.UInt32BitsToSingle(BinaryPrimitives.ReadUInt32LittleEndian(packets.Single(p => IsPanel(p, key)).AsSpan(8)));
}
