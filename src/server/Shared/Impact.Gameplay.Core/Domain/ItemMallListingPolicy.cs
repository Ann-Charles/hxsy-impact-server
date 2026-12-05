namespace Impact.Server.Domain;

public static class ItemMallListingPolicy
{
    public static string? ExclusionReason(ItemDefinition item, bool? iconPresent)
    {
        string[] retiredMarkers = ["废弃", "廢棄", "弃用", "棄用"];
        if (retiredMarkers.Any(marker => item.Name.Contains(marker, StringComparison.Ordinal) ||
            item.SourceName.Contains(marker, StringComparison.Ordinal))) return "retired-name";
        if (string.IsNullOrWhiteSpace(item.Name)) return "empty-name";
        // .58 mall tiles pass alternate-template ID zero to the dynamic weapon-appearance setter.
        if (item.ItemType == 36) return "dynamic-icon-template-unresolved";
        if (string.IsNullOrWhiteSpace(item.IconReference)) return "empty-icon-reference";
        if (iconPresent is null) return "icon-index-evidence-missing";
        return iconPresent.Value ? null : "icon-resource-missing";
    }
}
