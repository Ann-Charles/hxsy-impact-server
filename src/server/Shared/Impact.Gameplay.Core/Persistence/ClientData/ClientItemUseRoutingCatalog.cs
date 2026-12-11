using System.Globalization;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

public sealed partial class ClientItemUseCatalog
{
    private readonly System.Collections.Concurrent.ConcurrentDictionary<(uint Id, ItemUseRequestKind Request), Lazy<ItemUsePlan>> usePlans = new();
    // Classification retains every effect/slot even when execution is unsupported.
    // Contents use S46230 first, then the current static equipment source.
    public ItemUseInspection Inspect(uint itemId)
    {
        var rows = resources.GetByClientId("C_ItemMall.ini", itemId);
        var source = "C_ItemMall.ini";
        if (rows.Count == 0) { source = "C_Item.ini"; rows = resources.GetByClientId(source, itemId); }
        return InspectRows(itemId, source, rows, id => ResolveUseEffect(source, id));
    }

    // Coverage is a bounded bulk read, not thousands of independent SQL lookups.
    // Normal gameplay continues to resolve only the requested definition.
    public IReadOnlyList<ItemUseInspection> ReadUseInventory()
    {
        var items = resources.GetAll("C_Item.ini").Where(r => r.ClientId.HasValue)
            .GroupBy(r => r.ClientId!.Value).ToDictionary(g => g.Key, g => (Source: "C_Item.ini", Rows: g.ToArray()));
        foreach (var group in resources.GetAll("C_ItemMall.ini").Where(r => r.ClientId.HasValue).GroupBy(r => r.ClientId!.Value))
            items[group.Key] = ("C_ItemMall.ini", group.ToArray());
        var effects = resources.GetAll("C_Enchant.ini").Where(r => r.ClientId.HasValue)
            .GroupBy(r => r.ClientId!.Value).ToDictionary(g => g.Key, g => g.ToArray());
        var mallEffects = resources.GetAll("C_ItemMallEnchant.ini").Where(r => r.ClientId.HasValue)
            .GroupBy(r => r.ClientId!.Value).ToDictionary(g => g.Key, g => g.ToArray());
        return items.OrderBy(p => p.Key).Where(p => p.Value.Rows.Any(r => r.Fields.Length == 69 &&
                ulong.TryParse(r.Fields[10], NumberStyles.None, CultureInfo.InvariantCulture, out var flags) && (flags & 1) != 0))
            .Select(p => InspectRows(p.Key, p.Value.Source, p.Value.Rows, id =>
                p.Value.Source == "C_ItemMall.ini" && mallEffects.TryGetValue(id, out var mall) ? mall : effects.GetValueOrDefault(id) ?? []))
            .ToArray();
    }

    private static ItemUseInspection InspectRows(uint itemId, string source,
        IReadOnlyList<ClientResourceRow> rows, Func<uint, IReadOnlyList<ClientResourceRow>> getEffects)
    {
        if (rows.Count != 1 || rows[0].Fields.Length != 69)
            return Missing(rows.Count == 0 ? "missing-item" : "ambiguous-or-malformed-item");
        var row = rows[0]; var f = row.Fields;
        try
        {
            var type = checked((uint)Unsigned(f[8]));
            var flags = Unsigned(f[10]);
            var inspected = new List<ItemUseEffectInspection>();
            var issues = new List<string>();
            var seen = new HashSet<uint>();
            foreach (var text in f[22].Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                var id = checked((uint)Unsigned(text));
                if (id == 0) continue;
                var es = getEffects(id);
                string? diagnostic = null;
                var kinds = new List<uint>(); var duration = "";
                if (!seen.Add(id)) diagnostic = "duplicate-effect";
                else if (es.Count != 1 || es[0].Fields.Length != 63) diagnostic = "missing-or-ambiguous-effect";
                else
                {
                    var ef = es[0].Fields; duration = ef[37];
                    for (var slot = 0; slot < 4; slot++)
                    {
                        if (!uint.TryParse(ef[9 + slot * 7].Length == 0 ? "0" : ef[9 + slot * 7],
                            NumberStyles.None, CultureInfo.InvariantCulture, out var kind))
                        { diagnostic = "invalid-effect-macro"; break; }
                        if (kind != 0) kinds.Add(kind);
                    }
                }
                inspected.Add(new(id, kinds.AsReadOnly(), duration, diagnostic));
                if (diagnostic is not null) issues.Add($"effect={id}:{diagnostic}");
            }
            var families = inspected.Count > 0 ? ItemUseFamily.EffectGraph : ItemUseFamily.None;
            if (inspected.Any(e => e.MacroKinds.Contains(8006u) || e.MacroKinds.Contains(2916u))) families |= ItemUseFamily.PersonalCurrency;
            if (inspected.Any(e => e.MacroKinds.Contains(9002u))) families |= ItemUseFamily.WeaponClassReset;
            // Current .58 fortune preview consumers140930F10/1409311F0.
            if (type == 62) families |= ItemUseFamily.RewardContainer;
            if (type is 85 or 104) families |= ItemUseFamily.OptionalRewardContainer;
            if (families == ItemUseFamily.None) families = ItemUseFamily.NativeSubsystem;
            return new(itemId, source, row.SourceRow, type, flags, checked((uint)Unsigned(f[11])),
                checked((uint)Unsigned(f[18])), checked((uint)Unsigned(f[19])),
                checked((uint)Unsigned(f[20])), checked((ushort)Unsigned(f[21])),
                checked((int)Unsigned(f[27])), (flags & 2) != 0 ? ItemUseConsumption.ReusableCandidate : ItemUseConsumption.ConsumeOne,
                families, inspected.AsReadOnly(), Array.AsReadOnly(f[33..37]),
                issues.Count == 0 ? null : string.Join(';', issues));
        }
        catch (Exception error) when (error is FormatException or OverflowException)
        { return Missing("malformed-use-field"); }

        ItemUseInspection Missing(string reason) => new(itemId, source, rows.Count == 1 ? rows[0].SourceRow : 0,
            0, 0, 0, 0, 0, 0, 0, 0, ItemUseConsumption.ConsumeOne, ItemUseFamily.None, [], [],
            $"item={itemId},source={source}:{reason}");
    }

    public ItemUsePlan Plan(uint itemId, ItemUseRequestKind request) =>
        usePlans.GetOrAdd((itemId, request), key => new Lazy<ItemUsePlan>(() => BuildPlan(key.Id, key.Request))).Value;

    private ItemUsePlan BuildPlan(uint itemId, ItemUseRequestKind request)
    {
        if (request is not (ItemUseRequestKind.Normal or ItemUseRequestKind.Batch))
            return new(ItemUseRoute.Unsupported, null, null, $"item={itemId}:invalid-request-kind");
        var inspection = Inspect(itemId);
        if ((inspection.Families & ItemUseFamily.WeaponClassReset) != 0)
        {
            var reset = LookupWeaponClassReset(itemId);
            if (request == ItemUseRequestKind.Normal && reset.Definition is { } definition)
                return new(ItemUseRoute.WeaponClassReset, null, null, null) { WeaponClassReset = definition };
            return new(ItemUseRoute.Unsupported, null, null,
                Diagnostic(request == ItemUseRequestKind.Batch ? "weapon-class-reset-requires-single-use" : reset.Diagnostic!));
        }
        if (inspection.ItemType is 62 or 104)
        {
            try
            {
                var box = containers.Get(itemId);
                if (box.RequiresSelection && request != ItemUseRequestKind.Batch)
                    return new(ItemUseRoute.Unsupported, null, null, Diagnostic("type104 selection uses current C5016"));
                return new(ItemUseRoute.RewardContainer, null, null, null) { RewardContainer = box };
            }
            catch (Exception error) when (error is InvalidDataException or FormatException or OverflowException)
            { return new(ItemUseRoute.Unsupported, null, null, Diagnostic(error.Message)); }
        }
        var currency = LookupBatch(itemId);
        if (currency.Definition is { } award)
            return request == ItemUseRequestKind.Batch && !award.AllowsBatch
                ? new(ItemUseRoute.Unsupported, null, null, Diagnostic("currency-requires-normal-use"))
                : new(ItemUseRoute.PersonalCurrency, null, award, null);
        if (request == ItemUseRequestKind.Normal)
        {
            if (ReadNativeWindow(itemId) is { } window)
                return new(ItemUseRoute.NativeWindow, null, null, null) { NativeWindow = window };
            var self = LookupSelfEventItem(itemId);
            if (self.Definition is { } selfEvent)
                return new(selfEvent.RequiresSceneEvents ? ItemUseRoute.SelfEvent : ItemUseRoute.SelfBuff,
                    null, null, null) { SelfEvent = selfEvent };
            var tool = LookupTargetTool(itemId);
            if (tool.Definition is { } target) return new(ItemUseRoute.TargetTool, null, null, null) { TargetTool = target };
            var recovery = Lookup(itemId);
            if (recovery.Definition is { } hp) return new(ItemUseRoute.HpRecovery, hp, null, null);
            return new(ItemUseRoute.Unsupported, null, null,
                Diagnostic($"normal={recovery.UnsupportedReason};currency={currency.UnsupportedReason};{tool.Diagnostic};{self.Diagnostic}"));
        }
        return new(ItemUseRoute.Unsupported, null, null, Diagnostic($"batch={currency.UnsupportedReason}"));

        string Diagnostic(string reason)
        {
            var item = Inspect(itemId);
            return $"item={itemId},source={item.Source},row={item.SourceRow},type={item.ItemType},families={item.Families}:{reason}" +
                (item.Diagnostic is null ? "" : $";{item.Diagnostic}");
        }
    }
}
