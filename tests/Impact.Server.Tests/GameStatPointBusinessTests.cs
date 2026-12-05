using Impact.Map.Runtime;
using Impact.Persistence.Contracts;
using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static class GameStatPointBusinessTests
{
    internal static Task Run()
    {
        const string unused = "work/tmp/stat-point-business-no-storage.db";
        var resources = new ClientResourceCatalog("work/runtime/sqlite/impact_client_18_0_1_58.db",
            ClientPlayerAttributeCatalog.CurrentGameSha256, ClientPlayerAttributeCatalog.CurrentPackageIndexSha256);
        var growth = new ClientCharacterGrowthCatalog(resources);
        var items = new ClientItemCatalog(new ClientDataCatalog(resources.DatabasePath,
            resources.GameSha256, resources.PackageIndexSha256), resources);
        var main = new ClientMainWeaponCatalog(resources, new ClientMainWeaponStrengtheningAdapter(resources, items.GetItem));
        var equipment = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, main);
        var xp = new CharacterExperienceStore(growth, equipment);
        var weapons = new PlayerWeaponResourceStore(unused, main);
        var business = new GameStatPointBusiness(new(unused, growth, resources, weapons));
        var inventory = new InventorySnapshot([new(0, 30), new(1, 32, InventoryContainerKind.Equipment)], []);
        var character = new Character(1, 1, 0, "stat-point-business", 4, new byte[32]);
        var before = xp.PreviewSetLevel(CharacterInitialProfile.Create(4), inventory, 8).Durable;
        Require(before.StatPoints.AttackRemaining == 7, "Screenshot level-eight budget is not seven points.");
        var allocated = Plan(before, PlayerStatPointPackets.AllocateRequest, [0, 7, 0, 0]);
        Require(allocated.Profile.StatPoints is { Damage: 7, AttackRemaining: 0 }
            && allocated.Profile.DerivedField72 > before.DerivedField72,
            "Modern Game allocation did not consume the budget and rebuild damage.");
        Require(allocated.Result.AttributeSources.Any(source => source.Source == PlayerAttributeBuildPlan.PointsSource)
            && allocated.Result.Profile.StatPoints == new PlayerStatPoints(),
            "Map must receive compiled contributions instead of owning a second point budget.");
        var retained = ArchiveJson.DeserializeValue<PlayerStatPoints>(ArchiveJson.ToElement(allocated.Profile.StatPoints));
        Require(retained == allocated.Profile.StatPoints, "The allocation did not survive the Archive value boundary.");
        var stable = weapons.ProjectSnapshot(allocated.Profile, inventory).Profile;
        Require(stable.StatPoints == allocated.Profile.StatPoints && stable.DerivedField72 == allocated.Profile.DerivedField72,
            "Permanent snapshot reconstruction dropped or duplicated allocated points.");
        Reject(allocated.Profile, PlayerStatPointPackets.AllocateRequest, [0, 1, 0, 0]);
        Reject(before, PlayerStatPointPackets.AllocateRequest, [2, 1, 0, 0]);
        Reject(before, PlayerStatPointPackets.AllocateRequest, [0, 1, 0]);
        Reject(before, PlayerStatPointPackets.AllocateRequest, [0, 0, 0, 0]);
        var rich = allocated.Profile with { ExtendedProperties = new Dictionary<ushort, ulong> { [1] = 1_000_000 } };
        var reset = Plan(rich, PlayerStatPointPackets.ResetRequest, [0]);
        var cost = ulong.Parse(resources.GetByClientId("C_Level.ini", rich.Level).Single().Fields[34]);
        Require(reset.Profile.StatPoints is { Damage: 0, AttackRemaining: 7 }
            && reset.Profile.ExtendedProperties[1] == 1_000_000 - cost
            && reset.Profile.DerivedField72 == before.DerivedField72,
            "Reset did not atomically replace the contribution and deduct the canonical cost.");
        var emptyReset = Plan(reset.Profile, PlayerStatPointPackets.ResetRequest, [0]);
        Require(emptyReset.Profile.ExtendedProperties[1] == reset.Profile.ExtendedProperties[1],
            "Resetting an empty side charged again.");
        if (cost != 0)
            Reject(allocated.Profile with { ExtendedProperties = new Dictionary<ushort, ulong> { [1] = 0 } },
                PlayerStatPointPackets.ResetRequest, [0]);
        var high = xp.PreviewSetLevel(before, inventory, 60).Durable;
        foreach (var side in new byte[] { 0, 1 })
        {
            var plan = Plan(high, PlayerStatPointPackets.AllocateRequest, [side, 1, 1, 1]);
            Require(side == 0 ? plan.Profile.StatPoints is { Damage: 1, Critical: 1, Speed: 1 }
                : plan.Profile.StatPoints is { Hp: 1, Defence: 1, Dodge: 1 }, "A six-axis allocation was lost.");
        }
        Require(!File.Exists(unused), "The Game stat point planner opened business storage.");
        Console.WriteLine("Modern stat point source routing, six axes, permanent rebuild, reset cost and rejection restoration passed.");
        return Task.CompletedTask;

        CharacterAssetMutation<MapAssetView> Plan(CharacterInitialProfile profile, ushort message, byte[] body)
        {
            Require(MapGameBusinessMessages.Contains(message) && GameStatPointBusiness.Handles(message),
                "The actual Map/Game native dispatch dropped the point request.");
            var packet = new PacketWriter(message).Raw(body).Build();
            Require(!MapBusinessSourcePolicy.IsAssetObservation(packet), "Point mutation used the non-freezing observation lane.");
            var context = new CharacterAssetMutationContext(new(inventory, profile, 1, 5, 0),
                () => throw new InvalidOperationException(), () => throw new InvalidOperationException(), _ => false, _ => false);
            var facts = new MapGameBusinessFacts(Math.Min(17u, profile.MaxHp), profile.MaxHp, profile.MaxHp,
                profile.Level, 25, 1000, 1, new(0, 0), SceneKnownEnchantState.KnownEmpty, []);
            var result = business.Plan(message, new(body), context, character, facts);
            Require(result.Result.BusinessFrames.TakeLast(2).Zip(GameStatPointBusiness.States(result.Profile.StatPoints))
                .All(pair => pair.First.SequenceEqual(pair.Second)), "Accepted native response did not replace both sides.");
            return result;
        }

        void Reject(CharacterInitialProfile profile, ushort message, byte[] body)
        {
            try { Plan(profile, message, body); }
            catch (InvalidDataException error)
            {
                var frames = GameStatPointBusiness.Rejected(message, profile.StatPoints, error);
                Require(frames[0].SequenceEqual(RequestFailurePackets.Failure(message))
                    && frames[1].SequenceEqual(PlayerStatPointPackets.State(profile.StatPoints, 0))
                    && frames[2].SequenceEqual(PlayerStatPointPackets.State(profile.StatPoints, 1)),
                    "Rejected allocation did not restore the original point UI.");
                return;
            }
            throw new InvalidOperationException("Invalid stat point operation succeeded.");
        }
    }

    private static void Require(bool value, string diagnostic)
    { if (!value) throw new InvalidOperationException(diagnostic); }
}
