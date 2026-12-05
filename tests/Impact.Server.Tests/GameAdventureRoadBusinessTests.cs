using Impact.Map.Runtime;
using Impact.Persistence.Contracts;
using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static class GameAdventureRoadBusinessTests
{
    internal static Task Run()
    {
        const string unused = "work/tmp/adventure-road-modern-business-20261017/no-storage.db";
        var resources = new ClientResourceCatalog(ClientResourceIdentity.DatabasePath(Directory.GetCurrentDirectory()),
            ClientPlayerAttributeCatalog.CurrentGameSha256, ClientPlayerAttributeCatalog.CurrentPackageIndexSha256);
        var items = new ClientItemCatalog(new(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256), resources);
        var main = new ClientMainWeaponCatalog(resources, new ClientMainWeaponStrengtheningAdapter(resources, items.GetItem));
        var attributes = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, main);
        var growth = new CharacterExperienceStore(new(resources), attributes);
        var weapons = new PlayerWeaponResourceStore(unused, main);
        var catalog = new ClientAdventureRoadCatalog(resources, new(resources));
        var effects = new ClientAdventureRoadEffectCatalog(resources);
        var business = new GameAdventureRoadBusiness(new(new(unused, catalog, weapons), effects));
        var inventory = new InventorySnapshot([new(0, 30), new(1, 32, InventoryContainerKind.Equipment)], []);
        var character = new Character(1, 1, 0, "adventure-road-business", 131072, new byte[32]);
        var before = growth.PreviewSetLevel(CharacterInitialProfile.Create(131072), inventory, 13).Durable;
        Require(before.AdventureRoadNodes.SequenceEqual(new uint[] {40}), "Expected only the free center before allocation.");
        var learned = Plan(before, AdventureRoadPackets.LearnRequest, Learn(49, 58, 57, 66));
        Require(learned.Profile.AdventureRoadNodes.Order().SequenceEqual(new uint[] {40, 49, 57, 58, 66})
            && catalog.Get(131072).Budget(learned.Profile.Level) - learned.Profile.AdventureRoadNodes.Count == 0,
            "The screenshot's four connected nodes did not consume exactly the available budget.");
        Require(before.AdventureRoadNodes.SequenceEqual(new uint[] {40}), "Planning changed the live source before common completion.");
        Require(learned.Result.Profile.AdventureRoadNodes.Count == 0
            && learned.Result.AttributeSources.Count(s => s.Source.Instance.StartsWith("adventure-road/", StringComparison.Ordinal)) == 5,
            "Map did not receive five source-owned contributions independently from Game's node facts.");
        var transported = MapAssetProjection.Freeze(ArchiveJson.DeserializeValue<MapAssetView>(ArchiveJson.ToElement(learned.Result)));
        var frame = transported.Profile.AttributeBuildPlan!.CreateFactory(1).ReadSnapshot(DateTimeOffset.UtcNow);
        Require(frame.Skills.Level(131072) == 3 && frame.Channels.Values.Any(t =>
            t.Sources.Any(row => row.Source == ClientAdventureRoadEffectCatalog.Source(131072, 49))),
            "The Map value boundary lost center levels or the new node's attribute contribution.");
        var savedNodes = ArchiveJson.DeserializeValue<uint[]>(ArchiveJson.ToElement(learned.Profile.AdventureRoadNodes));
        Require(savedNodes.SequenceEqual(learned.Profile.AdventureRoadNodes), "Archive node facts did not round-trip.");
        var replay = Plan(learned.Profile, AdventureRoadPackets.LearnRequest, Learn(49, 58, 57, 66));
        Require(!replay.Changed && replay.Profile.AdventureRoadNodes.SequenceEqual(learned.Profile.AdventureRoadNodes),
            "Repeating the accepted allocation changed its source or consumed another revision.");
        Reject(before, AdventureRoadPackets.LearnRequest, Learn(49, 49));
        Reject(before, AdventureRoadPackets.LearnRequest, Learn(0));
        Reject(learned.Profile, AdventureRoadPackets.LearnRequest, Learn(67));
        Reject(before, AdventureRoadPackets.LearnRequest, new PacketWriter(0).U16(2).U32(49).Build()[2..]);
        Reject(before, AdventureRoadPackets.ResetRequest, [1]);
        // Purchased unknown nodes must still reject before admitting anything.
        var unsupported = catalog.Get(131072).Nodes.Keys.Where(p => p != 40).FirstOrDefault(position =>
        {
            try { effects.RequireLearnable(before with { Level = 99, AdventureRoadNodes = [40, position] }); return false; }
            catch (InvalidDataException error) { return error.Message.StartsWith("adventure-road-node-effects-unavailable", StringComparison.Ordinal); }
        });
        if (unsupported != 0) Reject(before with { Level = 99 }, AdventureRoadPackets.LearnRequest, Learn(unsupported));

        var rich = learned.Profile with { ExtendedProperties = new Dictionary<ushort, ulong> { [1] = 1_000_000 } };
        var reset = Plan(rich, AdventureRoadPackets.ResetRequest, []);
        var cost = catalog.ResetGold(rich.Level);
        Require(reset.Profile.AdventureRoadNodes.SequenceEqual(new uint[] {40})
            && reset.Profile.ExtendedProperties[1] == 1_000_000 - cost
            && reset.Result.AttributeSources.Count(s => s.Source.Instance.StartsWith("adventure-road/", StringComparison.Ordinal)) == 1,
            "Reset failed to replace the entire source set and debit canonical currency atomically.");
        var again = Plan(reset.Profile, AdventureRoadPackets.ResetRequest, []);
        Require(!again.Changed && again.Profile.ExtendedProperties[1] == reset.Profile.ExtendedProperties[1],
            "An empty reset charged or published another durable revision.");
        if (cost != 0) Reject(learned.Profile with { ExtendedProperties = new Dictionary<ushort, ulong> { [1] = 0 } },
            AdventureRoadPackets.ResetRequest, []);
        Require(!File.Exists(unused), "The modern planner opened business storage.");
        return Task.CompletedTask;

        CharacterAssetMutation<MapAssetView> Plan(CharacterInitialProfile profile, ushort message, byte[] body)
        {
            var packet = new PacketWriter(message).Raw(body).Build();
            Require(MapGameBusinessMessages.Contains(packet) && GameAdventureRoadBusiness.Handles(message)
                && !MapBusinessSourcePolicy.IsAssetObservation(packet), "Map/Game allocation used an unsupported or observational route.");
            var context = new CharacterAssetMutationContext(new(inventory, profile, 1, 5, 0),
                () => throw new InvalidOperationException(), () => throw new InvalidOperationException(), _ => false, _ => false);
            var facts = new MapGameBusinessFacts(Math.Min(17u, profile.MaxHp), profile.MaxHp, profile.MaxHp,
                profile.Level, 25, 1000, 1, new(0, 0), SceneKnownEnchantState.KnownEmpty, []);
            var result = business.Plan(message, new(body), context, character, facts);
            Require(result.Result.BusinessFrames[^1].SequenceEqual(AdventureRoadPackets.State(result.Profile.AdventureRoadNodes)),
                "Successful response did not replace the client's full committed node selection.");
            return result;
        }
        void Reject(CharacterInitialProfile profile, ushort message, byte[] body)
        {
            try { Plan(profile, message, body); }
            catch (InvalidDataException error)
            {
                var frames = GameAdventureRoadBusiness.Rejected(message, profile, error);
                Require(frames[0].SequenceEqual(RequestFailurePackets.Failure(message))
                    && frames[1].SequenceEqual(AdventureRoadPackets.State(profile.AdventureRoadNodes)),
                    "Rejection did not undo the client's unsaved node preview.");
                return;
            }
            throw new InvalidOperationException("Invalid adventure road request succeeded.");
        }
    }
    private static byte[] Learn(params uint[] positions)
    {
        var writer = new PacketWriter(0).U16(checked((ushort)positions.Length));
        foreach (var position in positions) writer.U32(position);
        return writer.Build()[2..];
    }
    private static void Require(bool value, string message)
    { if (!value) throw new InvalidOperationException(message); }
}
