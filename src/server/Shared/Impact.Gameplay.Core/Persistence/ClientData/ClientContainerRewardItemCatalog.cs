using System.Collections.Concurrent;
using System.Globalization;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

public sealed record ContainerRewardItemCreation(ItemDefinition Template, EquipmentGenerationDefinition? Equipment);

// Box rewards are items, not instructions to invoke their use effects. Only
// qualified inventory instances are created; special random/expiry state is
// not discarded to make a mixed bag partially grantable.
public sealed class ClientContainerRewardItemCatalog(ClientResourceCatalog resources, ClientItemCatalog items)
{
    private readonly ClientEquipmentGenerationCatalog equipment = new(resources);
    private readonly ConcurrentDictionary<uint, ContainerRewardItemCreation> definitions = new();
    public ContainerRewardItemCreation Get(uint id) => definitions.GetOrAdd(id, Load);

    private ContainerRewardItemCreation Load(uint id)
    {
        var source = "C_ItemMall.ini";
        var rows = resources.GetByClientId(source, id);
        if (rows.Count == 0) { source = "C_Item.ini"; rows = resources.GetByClientId(source, id); }
        var hash = source == "C_Item.ini" ? "b0e4d02ebec315a7e7be6c46248681aff31b05cdc77fa1225afc70083fe494fa"
            : "10e51760523777816f3f11e9375aea939242b6d38e4bea940927503c910789ba";
        if (resources.GetSourceInfo(source) is not { ColumnCount: 69 } info || info.Sha256 != hash
            || rows.Count != 1 || rows[0].Fields.Length != 69 || rows[0].ClientId != id)
            throw new InvalidDataException($"reward={id},source={source}: current item source differs.");
        var f = rows[0].Fields;
        var template = items.GetItem(id) ?? throw new InvalidDataException($"reward={id}: missing item template.");
        if (template.Id != id || template.ItemType <= 0 || template.MaxStack < 1)
            throw new InvalidDataException($"reward={id}: invalid item creation family or stack.");
        ItemLifetime.RequireCreation(template);
        if (template.ItemType is >= 1 and <= 27 or >= 37 and <= 39)
        {
            if (template.MaxStack != 1) throw new InvalidDataException($"reward={id}: ordinary equipment stack differs.");
            return new(template, equipment.GetDefinition(id));
        }
        var costume = template.ItemType is >= 31 and <= 36 or 119;
        // Current six-axis conversion excludes costume families; the existing
        // quest clone candidate keeps orange costumes as static instances.
        var staticOrangeCostume = costume && template.QualityCode == 3;
        var flags = f[10].Length == 0 ? 0UL : ulong.Parse(f[10], NumberStyles.None, CultureInfo.InvariantCulture);
        if (template.ItemType == 64 || (flags & (1UL << 8)) != 0 && !staticOrangeCostume
            || !costume && (template.WireUsesDurability || template.EquipmentSlot is not null))
            throw new InvalidDataException($"reward={id},type={template.ItemType}: random/special instance generation remains unmapped.");
        if (template.QualityCode is not (0 or 2 or 3 or 4 or 5 or 6))
            throw new InvalidDataException($"reward={id},quality={template.QualityCode}: static quality remains unmapped.");
        return new(template, null);
    }
}
