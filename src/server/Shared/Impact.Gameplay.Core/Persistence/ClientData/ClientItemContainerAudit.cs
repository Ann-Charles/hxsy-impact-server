using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

public sealed record ItemContainerCoverage(uint ItemId, string ItemSource, string ItemType,
    string? RewardSource, bool Supported, bool AllWeapons, int RewardEntries, string? Diagnostic)
{
    public string DisplayName { get; init; } = "";
    public string RewardKinds { get; init; } = "";
}

public static class ClientItemContainerAudit
{
    // Bounded source reads; only box families enter business qualification.
    // This report never becomes a second gameplay definition source.
    public static IReadOnlyList<ItemContainerCoverage> Read(ClientResourceCatalog resources, bool equipmentRelated = false)
    {
        var current = resources.GetAll("C_Item.ini").Where(r => r.ClientId.HasValue)
            .GroupBy(r => r.ClientId!.Value).ToDictionary(g => g.Key, g => (Source: "C_Item.ini", Row: g.First()));
        foreach (var group in resources.GetAll("C_ItemMall.ini").Where(r => r.ClientId.HasValue).GroupBy(r => r.ClientId!.Value))
            current[group.Key] = ("C_ItemMall.ini", group.First());
        var use = new ClientItemUseCatalog(resources);
        return current.OrderBy(p => p.Key).Where(p => p.Value.Row.Fields.Length == 69
                && (equipmentRelated ? RelatedName(p.Value.Row.Fields[7]) : p.Value.Row.Fields[8] is "62" or "85" or "104"))
            .Select(p =>
            {
                var plan = use.Plan(p.Key, ItemUseRequestKind.Batch);
                var box = plan.RewardContainer;
                return new ItemContainerCoverage(p.Key, p.Value.Source, p.Value.Row.Fields[8], box?.Source, box is not null,
                    box is not null && box.Rewards.All(r => r.Equipment is { ItemType: >= 7 and <= 27 }),
                    box?.Rewards.Count ?? 0, plan.Diagnostic ?? (box is null ? $"route={plan.Route}: not an item container" : null))
                {
                    DisplayName = p.Value.Row.Fields[7],
                    RewardKinds = box is null ? "" : string.Join(',', box.Rewards.Select(r => r.Equipment?.ItemType switch
                    { >= 7 and <= 27 => "weapon", >= 1 and <= 6 => "armor", >= 37 and <= 39 => "accessory", _ => "static-item" }).Distinct())
                };
            }).ToArray();
    }

    // Name search scopes a research report only; gameplay uses resource
    // capabilities and validates every reward, never names or an ID list.
    private static bool RelatedName(string name) => new[] { "武器", "防具", "饰品", "飾品", "首饰", "首飾" }.Any(name.Contains)
        && new[] { "箱", "盒", "礼包", "禮包" }.Any(name.Contains);
}
