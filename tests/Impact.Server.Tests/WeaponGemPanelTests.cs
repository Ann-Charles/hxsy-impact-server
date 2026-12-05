using System.Buffers.Binary;
using Impact.Map.Runtime;
using Impact.Persistence.Contracts;
using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static class WeaponGemPanelTests
{
    internal static Task Run()
    {
        var resources = new ClientResourceCatalog("work/runtime/sqlite/impact_client_18_0_1_58.db",
            ClientPlayerAttributeCatalog.CurrentGameSha256, ClientPlayerAttributeCatalog.CurrentPackageIndexSha256);
        var items = new ClientItemCatalog(new(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256), resources);
        var main = new ClientMainWeaponCatalog(resources, new ClientMainWeaponStrengtheningAdapter(resources, items.GetItem));
        var attributes = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, main);
        var gems = new ClientWeaponGemCatalog(resources);
        var inventory = new InventorySnapshot([new(0, 30), new(1, 32, InventoryContainerKind.Equipment), WeaponGemInventory.Container(gems.Capacity)], []);
        var growth = new CharacterExperienceStore(new(resources), attributes);
        var profile = CharacterFeatures.Grant(growth.PreviewSetLevel(CharacterInitialProfile.Create(4), inventory, 10).Durable,
            CharacterFeatures.WeaponGems);
        profile = profile with { StatPoints = profile.StatPoints.Allocate(0, 9, 0, 0) };
        var baseline = attributes.Rebuild(profile, inventory).Profile;
        var gem = InventoryItemFactory.CreateBase(items.GetItem(130101)!, 191) with
            { InstanceId = 900, ContainerId = WeaponGemInventory.ContainerId, Slot = 0 };
        var equipped = inventory with { Items = [gem] };
        var full = attributes.Rebuild(profile, equipped).Profile;
        var view = MapAssetProjection.CreateView(full, equipped, 1);
        var transported = MapAssetProjection.Freeze(ArchiveJson.DeserializeValue<MapAssetView>(ArchiveJson.ToElement(view)));
        Require(transported.Profile.NativePanelFlatAdjustments is null,
            "Game transferred a derived UI cache instead of its qualified sources.");
        var plan = transported.Profile.AttributeBuildPlan!;
        var factory = plan.CreateFactory(191);
        var source = new AttributeSource(AttributeSourceKind.Buff, "gem-panel-reproduction");
        var buff = new PlayerAttributeSourceUpdate(source,
            [factory.Create(source, 0, "basic.rate.attack", 25, PlayerAttributeMacroFactory.EquipmentAdd),
             factory.Create(source, 1, "basic.rate.hp", 20, PlayerAttributeMacroFactory.EquipmentAdd)]);
        Verify(baseline.AttributeBuildPlan!.CreateFactory(191).ReadSnapshot(DateTimeOffset.UnixEpoch).Core!.PanelProfile!,
            factory.ReadSnapshot(DateTimeOffset.UnixEpoch).Core!.PanelProfile!);
        plan.Publish(factory, [buff]);
        var nativeFactory = baseline.AttributeBuildPlan!.CreateFactory(191, [buff]);
        var buffed = factory.ReadSnapshot(DateTimeOffset.UnixEpoch).Core!.PanelProfile!;
        Verify(nativeFactory.ReadSnapshot(DateTimeOffset.UnixEpoch).Core!.PanelProfile!, buffed);
        Require(buffed.NativePanelFlatAdjustments!.Attack > full.NativePanelFlatAdjustments!.Attack,
            "Native display residual ignored the current point/rate stage.");
        baseline.AttributeBuildPlan!.Publish(factory); // Removes only the gem; the live Buff remains.
        var removed = factory.ReadSnapshot(DateTimeOffset.UnixEpoch).Core!.PanelProfile!;
        Require(removed.NativePanelFlatAdjustments == EquipmentAttributeValues.Zero,
            "Gem withdrawal retained a display-only residual.");
        Verify(removed, removed);
        var replacement = attributes.Rebuild(profile, equipped with { Items = [gem with { InstanceId = 901 }] }).Profile;
        replacement.AttributeBuildPlan!.Publish(factory);
        Verify(nativeFactory.ReadSnapshot(DateTimeOffset.UnixEpoch).Core!.PanelProfile!,
            factory.ReadSnapshot(DateTimeOffset.UnixEpoch).Core!.PanelProfile!);
        Console.WriteLine("Gem native panel residual: source transfer, six axes, point/rate composition, replacement and zero clearing passed.");
        return Task.CompletedTask;

        void Verify(CharacterInitialProfile native, CharacterInitialProfile total)
        {
            var frames = PlayerDerivedStatsPublisher.Prepare(191, total);
            Require(BinaryPrimitives.ReadUInt16LittleEndian(frames[0]) == InitialStatsPackets.DerivedStatsMessage,
                "The total combat statistics did not precede native panel updates.");
            var nativeAxes = Axes(native); var totalAxes = Axes(total);
            var seen = new Dictionary<ushort, float>();
            for (var i = 1; i < frames.Length; i++)
            {
                var reader = new PacketReader(frames[i]);
                Require(reader.U16() == ActorStatePackets.PropertyAbsoluteMessage && reader.U32() == 191,
                    "Native panel output changed its original actor or codec.");
                var key = reader.U16(); var value = BitConverter.UInt32BitsToSingle(reader.U32());
                Require(reader.Byte() == 0, "Native property tail changed."); reader.End();
                if (i == frames.Length - 1)
                    Require(key == PlayerPanelAttributePackets.FirstAttributeRateKey
                        && seen.TryGetValue(key, out var earlier) && value == earlier,
                        "Current client redraw-before-write requires a final repeated absolute key.");
                seen[key] = value;
            }
            for (var i = 0; i < 6; i++)
                Require(seen.TryGetValue((ushort)(PlayerPanelAttributePackets.FirstAttributeFlatKey + i), out var flat)
                    && nativeAxes[i] + flat == totalAxes[i], $"Native six-axis display lost or doubled gem axis{i}.");
            Require(PlayerOffensiveCacheSnapshot.TryCreate(total, out var offense) && offense.WeaponDamage1 == totalAxes[0],
                "Display residual was added to combat a second time.");
        }
    }

    private static uint[] Axes(CharacterInitialProfile value) =>
        [value.DerivedField72, value.DerivedField32, value.DerivedField80, value.MaxHp, value.DerivedField36, value.DerivedField40];
    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
}
