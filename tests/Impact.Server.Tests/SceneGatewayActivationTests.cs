using Impact.Map.Runtime;
using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;
using Impact.Server.Persistence;
using Impact.Server.Domain.Quests;
using Impact.Persistence.Contracts;

internal static class SceneGatewayActivationTests
{
    internal static object VerifyCanonical(ClientResourceCatalog resources)
    {
        var scenes = new ClientQuestSceneEventCatalog(resources);
        var row = resources.GetSceneSection("S002", "gateway_area").Single(r => r.ClientId == 11);
        Require(row.Fields[4] == "-1" && ClientSceneGatewayEventSlots.TryRead(row.Fields, out var slots)
            && slots is [{ Kind: 0, EventId: 107 }], "Signed absent gateway slot blocked the real current interaction.");
        var gateway = scenes.Gateways.Get(2).Gateways.Single(g => g.Id == 11);
        Require(gateway.RequiresNativeActivation && gateway.InteractionKeyRaw == 90112 && gateway.EventId == 107,
            "Current interaction source became an automatic gateway or lost its raw key.");
        var automaticRow = resources.GetSceneSection("S002", "gateway_area").Single(r => r.ClientId == 1);
        var automatic = scenes.Gateways.Get(2).Gateways.Single(g => g.Id == 1);
        Require(automaticRow.Fields[4] == "-1" && !automatic.RequiresNativeActivation && automatic.EventId == 101,
            "The typed signed absent second slot was accepted only for interactions and rejected again for automatic areas.");
        Require(scenes.GetForMap(2, 101).Graph is not null,
            "Current automatic screen-message area lost its existing complete typed graph.");
        var wire = new PacketWriter(SceneGatewayActivationPackets.RequestMessage).U16(107).U16(11074).U32(0).Build();
        Require(MapGameBusinessMessages.Contains(wire), "Current native gateway request is not routed to Map/Game business.");
        var input = SceneGatewayActivationPackets.ReadFrame(wire);
        Require(scenes.Gateways.QualifyNative(2, gateway.Center, input, scenes) == gateway,
            "Current native confirmation failed its exact canonical geometry/selected-node admission.");
        var graph = scenes.GetForMap(2, 107).Graph!;
        Require(graph.Events.Values.SelectMany(e => e.Branches).SelectMany(b => b.Conditions)
                .OfType<ScenePlayerEventCondition>().Any(c => c.Macro == "Event_If_MissionCheck" && c.Second == 3258)
            && graph.Events.Values.SelectMany(e => e.Branches).SelectMany(b => b.Actions)
                .OfType<ScenePlayerTransport>().Any(t => t.MapId == 11074 && t.AreaId == 21 && t.SourceMode == 53),
            "Canonical cave task condition or mode53 transfer was bypassed.");
        var program = graph.Events[107];
        var first = Select(609, (3255, QuestStatus.Active));
        var second = Select(609, (3255, QuestStatus.Completed));
        var cave = Select(11074, (3258, QuestStatus.Active));
        Require(first != second && cave != first && cave != second, "Current role stages collapsed distinct native gateway branches.");
        Refuse(() => Select(609, (3258, QuestStatus.Active)));
        Refuse(() => Select(11074, (3255, QuestStatus.Active)));
        Refuse(() => Select(11074, (3255, QuestStatus.Active), (3258, QuestStatus.Active)));
        Refuse(() => Select(11074, (3258, QuestStatus.Completed)));
        var identity = Guid.NewGuid();
        var origin = new MapSceneEventOrigin(Guid.NewGuid(), MapSceneEventOriginKind.Runtime, 2, 107, 0, 0)
        { OriginIdentity = identity, NativeGatewaySelection = new(11, 11074, 0, cave) };
        var retained = CharacterQuestAssetState.Empty with { SceneEventProgress =
            [new CharacterSceneEventAssetProgress(origin, MapSceneEventProgression.Start(origin, 1000)).Freeze()] };
        var restored = ArchiveJson.DeserializeValue<CharacterQuestAssetState>(ArchiveJson.ToElement(retained)).NormalizeScenePendingSources();
        Require(restored.PendingSceneEvents.Count == 0 && restored.SceneEventProgress.Single().Origin == origin,
            "Save/restore or compact queue conversion discarded the fixed native gateway selection.");
        Require(CharacterQuestAssetStore.DecodeNativeGatewaySelection(CharacterQuestAssetStore.EncodeNativeGatewaySelection(
            origin.NativeGatewaySelection)!) == origin.NativeGatewaySelection,
            "The actual PG selection-column codec lost its selected node/activation/branch source.");
        Refuse(() => SceneGatewaySelectionPolicy.Validate(program, origin.NativeGatewaySelection! with { SelectedNode = 609 }));
        Refuse(() => scenes.Gateways.QualifyNative(2, new(gateway.Center.X + gateway.Radius + 1, gateway.Center.Y), input, scenes));
        Refuse(() => scenes.Gateways.QualifyNative(2, gateway.Center, input with { SelectedNode = 2 }, scenes));
        Refuse(() => scenes.Gateways.QualifyNative(2, gateway.Center, input with { RootEvent = 108 }, scenes));
        Refuse(() => scenes.Gateways.QualifyNative(2, gateway.Center, input with { ActivationKind = 1 }, scenes));
        var unsupportedMode = SceneGatewayActivationPackets.ReadFrame(new PacketWriter(22457).U16(107).U16(11074).U32(1).Build());
        Require(unsupportedMode.ActivationKind == 1, "Wire parsing discarded an unsupported raw activation kind.");
        Refuse(() => scenes.Gateways.QualifyNative(2, gateway.Center, unsupportedMode, scenes));
        Require(scenes.QualifyMissionEntry(2, gateway.Center, new Dictionary<uint, SceneGeneratorState>()).All(g => g.Id != gateway.Id),
            "A confirmation-only gateway was executed as automatic arrival.");
        var exit = scenes.Gateways.Get(11074).Gateways.Single(g => g.EventId == 101);
        Require(!exit.RequiresNativeActivation && scenes.GetForMap(11074, 101).Graph!.Events.Values.SelectMany(e => e.Branches)
            .SelectMany(b => b.Actions).OfType<ScenePlayerTransport>().Any(t => t.MapId == 2 && t.AreaId == 25),
            "Current cave exit lost its ordinary geometry producer or canonical destination.");
        return new { Map = 2, Gateway = 11, Root = 107, SelectedNode = 11074, ActivationKind = 0,
            SignedSentinel = true, NativeConfirmationOnly = true, GeometryAndNodeGuards = true,
            OriginalMissionPredicateRetained = true, ExitAutomatic = true,
            OriginalSelectedBranch = true, AmbiguousRoleBranchesRejected = true, CodecAndNormalizeRetainSelection = true,
            Boundary = "Canonical admission/codec/shared business membership only; live native Map→Game and cave combat remain separate." };

        int Select(ushort node, params (uint Mission, QuestStatus Status)[] facts)
        {
            var stages = facts.ToDictionary(p => p.Mission, p => p.Status);
            return SceneGatewaySelectionPolicy.Select(program, node, condition => condition is ScenePlayerEventCondition
                { Macro: "Event_If_MissionCheck" } role && role.First switch
                {
                    26 => stages.GetValueOrDefault(role.Second) is QuestStatus.Active or QuestStatus.Ready,
                    27 => stages.GetValueOrDefault(role.Second) == QuestStatus.Completed,
                    28 => stages.GetValueOrDefault(role.Second) != QuestStatus.Completed,
                    _ => false
                });
        }
    }
    private static void Refuse(Action action)
    { try { action(); } catch (InvalidDataException) { return; } throw new InvalidDataException("Unqualified native gateway source was accepted."); }
    private static void Require(bool condition, string message)
    { if (!condition) throw new InvalidDataException(message); }
}
