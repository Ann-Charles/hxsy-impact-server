using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;

internal static partial class FiveServiceLiveProtocolTests
{
    internal static async Task MountEquipmentOwnedProposal()
    {
        var evidence = Path.GetFullPath(Environment.GetEnvironmentVariable("HXSY_EXISTING_QUEST_EVIDENCE")
            ?? throw new InvalidDataException("Select the owned mount evidence directory."));
        Directory.CreateDirectory(evidence);
        var resources = Resources();
        var items = new ClientItemCatalog(new ClientDataCatalog(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256), resources);
        CharacterInitialProfile profile;
        InventorySnapshot inventory;
        await using (var settings = BusinessRuntimeSettings.Load(Directory.GetCurrentDirectory()))
        {
            var character = new CharacterStore(settings.Business).List(5537).Single(value => value.Id == 2969);
            Require(HasConfirmedArchiveRelease(settings.Business, character), "Owned mount proposal requires its actual Confirmed offline checkpoint.");
            using var db = BusinessDatabase.Open(settings.Business, readOnly: true);
            using var tx = db.BeginTransaction(deferred: true, readOnly: true);
            var context = new CharacterAssetReadContext(db, tx, character.AccountId, character.Id);
            profile = context.Profile;
            inventory = context.Inventory;
            tx.Commit();
        }
        var attributes = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new ClientMainWeaponCatalog(resources));
        var selected = inventory.Items.Single(value => items.GetItem(value.TemplateId)?.ItemType == 41);
        var equipment = inventory.Containers.Single(value => value.Kind == InventoryContainerKind.Equipment && value.GroupId == 0);
        var bag = inventory.Containers.Single(value => value.Id == selected.ContainerId);
        Require(bag.Kind == InventoryContainerKind.Bag && !inventory.Items.Any(value => value.ContainerId == equipment.Id && value.Slot == 16),
            "The actual retained reward is not in its expected unequipped checkpoint; nothing changed.");
        var baseline = attributes.Rebuild(profile, inventory);
        var mount = selected with { ContainerId = equipment.Id, Slot = 16 };
        var proposed = inventory with { Items = inventory.Items.Select(value => value.InstanceId == selected.InstanceId ? mount : value).ToArray() };
        var after = attributes.Rebuild(profile, proposed);
        var contribution = after.Contributions.Single(value => value.Item.InstanceId == selected.InstanceId);
        Require(contribution.Definition.Kind == StrengthEquipmentKind.Mount && contribution.Attributes == EquipmentAttributeValues.Zero
            && contribution.Effects.Count == 0 && contribution.Active, "Equipped ride source became an ordinary strengthened or permanent-effect item.");
        Require(after.Profile.DerivedField72 == baseline.Profile.DerivedField72 && after.Profile.MaxHp == baseline.Profile.MaxHp
            && after.Profile.DerivedField36 == baseline.Profile.DerivedField36 && after.Profile.DerivedField64 == baseline.Profile.DerivedField64,
            "Equipping an unmounted canonical ride changed combat HP/attack/defence or permanent movement speed.");
        Reject(() => attributes.BuildItem(profile, equipment, mount with { Quantity = 2 }));
        Reject(() => attributes.BuildItem(profile, equipment, mount with { Slot = 15 }));
        Reject(() => attributes.BuildItem(profile, equipment, mount with { StrengthLevel = 1 }));
        Reject(() => attributes.BuildItem(profile, equipment, mount with { Enchantments = default(ItemEnchantments) }));
        var supported = new List<uint>();
        var gaps = new List<object>();
        foreach (var row in resources.GetAll("C_Item.ini").Concat(resources.GetAll("C_ItemMall.ini"))
            .Where(row => row.Fields.Length == 69 && row.Fields[8] == "41").GroupBy(row => row.Fields[0]).Select(group => group.Key))
        {
            var id = uint.Parse(row, System.Globalization.CultureInfo.InvariantCulture);
            try
            {
                var definition = attributes.GetDefinition(id);
                Require(definition.Kind == StrengthEquipmentKind.Mount && definition.BaseAttributes == EquipmentAttributeValues.Zero
                    && definition.BaseEffects.Count == 0, "A canonical mount lost its dedicated source category.");
                supported.Add(id);
            }
            catch (Exception error) when (error is InvalidDataException or FormatException or OverflowException)
            { gaps.Add(new { Id = id, Diagnostic = error.Message }); }
        }
        Require(supported.Contains(selected.TemplateId), "The actual owned quest reward did not qualify in the common mount family.");
        Require(inventory.Items.Single(value => value.InstanceId == selected.InstanceId) == selected,
            "Detached equipment proposal modified its retained inventory input.");
        await File.WriteAllTextAsync(Path.Combine(evidence, "mount-equipment-owned.json"), JsonSerializer.Serialize(new
        {
            Character = selected.CharacterId, Template = selected.TemplateId, Instance = selected.InstanceId,
            profile.Level, EquippedSlot = mount.Slot, StaticSources = supported.Count + gaps.Count,
            QualifiedDefinitions = supported.Count, Diagnostics = gaps, UnmountedAttributesUnchanged = true,
            Boundary = "Actual retained owned inventory read only; canonical definition scan and detached full rebuild. No PG write, login, native equip or riding claim."
        }, new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine($"PASS actual owned mount rebuild; canonical family={supported.Count} qualified/{gaps.Count} diagnosed; no persistent change.");

        static void Reject(Action action)
        {
            try { action(); }
            catch (InvalidDataException) { return; }
            throw new InvalidOperationException("Malformed mount instance was accepted into its dedicated equipment category.");
        }
    }
}
