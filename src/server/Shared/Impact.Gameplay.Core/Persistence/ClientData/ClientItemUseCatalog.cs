using System.Collections.Concurrent;
using System.Globalization;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

/// <summary>
/// Lazily resolves fixed HP-over-time and immediate personal-currency families from reference data.
/// Unsupported definitions are cached with an explicit diagnostic instead of being guessed usable.
/// </summary>
public sealed partial class ClientItemUseCatalog(ClientResourceCatalog resources, ClientFortuneBagCatalog? fortune = null,
    ClientItemCatalog? itemCatalog = null)
{
    private readonly ClientItemRewardContainerCatalog containers = new(resources, fortune, itemCatalog);
    private readonly ClientDivinePointAccumulationCatalog divinePoints = new(resources,
        itemCatalog ?? new(new ClientDataCatalog(resources), resources));
    // Zero-based indexes into the preserved raw source columns. Only confirmed meanings
    // receive names; the remaining 69/63 fields stay available in the reference database.
    private static class ItemColumns
    {
        public const int Type = 8;             // source col9
        public const int UsageFlags = 10;     // col11, QWORD definition+392
        public const int TargetMode = 11;     // col12, definition+400
        public const int RequiredLevel = 13;  // col14, definition+406
        public const int CastTime = 18;       // col19, definition+420
        public const int CooldownUnit = 19;   // col20, definition+424
        public const int CooldownValue = 20;  // col21, definition+428
        public const int CooldownGroup = 21;  // col22, definition+432
        public const int EffectIds = 22;      // col23, vector definition+440
        public const int ClassMask = 68;      // col69
    }

    private static class EffectColumns
    {
        public const int FirstMacroKind = 9;  // source col10, first of four 7-field macros
        public const int HpMinimum = 10;      // col11, confirmed fixed family3002
        public const int HpMaximum = 11;      // col12
        public const int OtherParameters = 12;
        public const int DurationSeconds = 37; // col38, definition+184; bounded family only
    }

    private const uint PotionType = 57;
    private const ulong OrdinaryUseFlag = 1;
    private const uint FixedHpRecoveryMacro = 3002;
    private const int TickMilliseconds = 1000;
    private const int MaximumTicks = 3600;
    private readonly ConcurrentDictionary<uint, Lazy<ItemUseLookupResult>> items = new();
    private readonly ConcurrentDictionary<uint, Lazy<EffectResult>> effects = new();
    private readonly ConcurrentDictionary<uint, Lazy<ItemBatchUseLookupResult>> batchItems = new();

    public ItemBatchUseDefinition? GetBatchByClientId(uint itemId) => LookupBatch(itemId).Definition;

    public ItemBatchUseLookupResult LookupBatch(uint itemId) => batchItems.GetOrAdd(itemId,
        id => new Lazy<ItemBatchUseLookupResult>(() => LoadBatchItem(id))).Value;

    private ItemBatchUseLookupResult LoadBatchItem(uint itemId)
    {
        var itemSource = "C_ItemMall.ini";
        var rows = resources.GetByClientId(itemSource, itemId);
        if (rows.Count == 0) { itemSource = "C_Item.ini"; rows = resources.GetByClientId(itemSource, itemId); }
        if (rows.Count == 0) return BatchUnsupported(itemId, "missing-item");
        if (rows.Count != 1) return BatchUnsupported(itemId, "ambiguous-item");
        var fields = rows[0].Fields;
        if (itemId == 0 || fields.Length != 69) return BatchUnsupported(itemId, "malformed-item-layout");
        try
        {
            // Current fixed macro8006 capability. C5016 separately requires
            // stack>1/cast0/cooldown0; normal C21783 can use the common cast/CD path.
            if (Unsigned(fields[ItemColumns.Type]) != PotionType) return BatchUnsupported(itemId, "unsupported-batch-item-type");
            if ((Unsigned(fields[ItemColumns.UsageFlags]) & OrdinaryUseFlag) == 0) return BatchUnsupported(itemId, "missing-use-flag");
            if ((Unsigned(fields[ItemColumns.UsageFlags]) & 2) != 0) return BatchUnsupported(itemId, "reusable-currency-not-supported");
            if (Unsigned(fields[ItemColumns.TargetMode]) is not (1 or 2)) return BatchUnsupported(itemId, "unconfirmed-target-kind");
            var lifetimeUnit = checked((ushort)Unsigned(fields[25]));
            var lifetimeValue = checked((uint)Unsigned(fields[26]));
            if (lifetimeUnit != 0 || lifetimeValue != 0)
            {
                if (lifetimeUnit is < 4 or > 6 || lifetimeValue == 0)
                    return BatchUnsupported(itemId, "currency-item-lifetime-activation-producer-unavailable");
                _ = ItemLifetime.DurationSeconds(lifetimeUnit, lifetimeValue);
            }
            if (Number(fields[23]) != 0 || Number(fields[24]) != 0)
                return BatchUnsupported(itemId, "currency-item-effect-lifetime-input-unmapped");
            if (Number(fields[15]) != 0 || Number(fields[16]) != 0 || Number(fields[59]) != 0 || Number(fields[60]) != 0)
                return BatchUnsupported(itemId, "currency-item-extra-qualification-unmapped");
            var cast = checked((ushort)Unsigned(fields[ItemColumns.CastTime]));
            if (cast > short.MaxValue || itemId >= 0x80000000) return BatchUnsupported(itemId, "currency-cast-domain");
            var unitMilliseconds = Unsigned(fields[ItemColumns.CooldownUnit]) switch
            { 0 or 1 => 100L, 2 => 1000L, 3 => 60000L, 4 => 3600000L, 5 => 86400000L, _ => 0L };
            if (unitMilliseconds == 0) return BatchUnsupported(itemId, "unconfirmed-cooldown-unit");
            var cooldown = checked((int)(checked((long)Unsigned(fields[ItemColumns.CooldownValue])) * unitMilliseconds));
            var group = checked((ushort)Unsigned(fields[ItemColumns.CooldownGroup]));
            if (group == ushort.MaxValue) return BatchUnsupported(itemId, "unsupported-cooldown-group");
            var stack = checked((int)Unsigned(fields[27])); // col28, definition+480
            if (stack is < 1 or > ushort.MaxValue) return BatchUnsupported(itemId, "unsupported-batch-stack");
            // Col34..37 feed parameters0..3 at 1411E6360/1411E60E0. The quantity route
            // requires parameter1=0. Other nonzero controls are not silently discarded here.
            for (var index = 33; index <= 36; index++)
                if (fields[index].Split(';', StringSplitOptions.RemoveEmptyEntries).Any(value => Unsigned(value) != 0))
                    return BatchUnsupported(itemId, "unsupported-batch-item-control");
            var level = checked((byte)Unsigned(fields[ItemColumns.RequiredLevel]));
            var classMask = checked((uint)Unsigned(fields[ItemColumns.ClassMask]));
            var ids = new HashSet<uint>();
            var awards = new List<ItemCurrencyAward>();
            foreach (var value in fields[ItemColumns.EffectIds].Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                var effectId = checked((uint)Unsigned(value));
                if (effectId == 0) continue;
                if (!ids.Add(effectId)) return BatchUnsupported(itemId, "duplicate-effect");
                var effectRows = ResolveUseEffect(itemSource, effectId);
                if (effectRows.Count != 1) return BatchUnsupported(itemId, effectRows.Count == 0
                    ? "missing-effect-definition" : "ambiguous-effect-definition");
                var effect = effectRows[0].Fields;
                if (effect.Length != 63) return BatchUnsupported(itemId, "malformed-effect-layout");
                if (Unsigned(effect[37]) != 0) return BatchUnsupported(itemId, "unsupported-batch-effect-duration");
                if (effect[41].Split(';', StringSplitOptions.RemoveEmptyEntries).Any(value => Number(value) != 0))
                    return BatchUnsupported(itemId, "currency-effect-event-producer-unavailable");
                var countBefore = awards.Count;
                // Current C_Enchant has four (kind + six float parameters) groups, col10..37.
                for (var macro = 0; macro < 4; macro++)
                {
                    var first = 9 + macro * 7;
                    var kind = Unsigned(effect[first]);
                    if (kind == 0)
                    {
                        if (Enumerable.Range(first + 1, 6).Any(index => Number(effect[index]) != 0))
                            return BatchUnsupported(itemId, "unsupported-additional-effect-parameter");
                        continue;
                    }
                    if (kind == 8028) return BatchUnsupported(itemId, "server-account-wallet-producer-unavailable");
                    if (kind is not (8006 or 2916)) return BatchUnsupported(itemId, $"unsupported-currency-effect-macro={kind}");
                    var currency = Number(effect[first + 1]);
                    var amount = Number(effect[first + 2]);
                    var accumulates = kind == 2916;
                    if (accumulates)
                    {
                        // Current args are normal/golden values. V15 AE8210
                        // chooses the first positive branch, never both.
                        if (currency > 0) { amount = currency; currency = 11; }
                        else if (amount > 0) currency = 18;
                        else return BatchUnsupported(itemId, "divine-crystal-has-no-positive-award");
                    }
                    if (currency != decimal.Truncate(currency) || amount != decimal.Truncate(amount) ||
                        currency < 1 || currency > ushort.MaxValue || amount < 1 || amount > 1_000_000_000)
                        return BatchUnsupported(itemId, "unsupported-batch-currency-award");
                    if (Enumerable.Range(first + 3, 4).Any(index => Number(effect[index]) != 0))
                        return BatchUnsupported(itemId, "unsupported-additional-effect-parameter");
                    var key = checked((ushort)currency);
                    // Current 140533FF0 supplies coin-map UI caps. The V15 fixed
                    // GainCoin flow blocks DKP accumulation for11/18; family,
                    // shared and XP producers remain distinct from macro8006.
                    var currencyMapping = CurrentCurrencies.Get(key);
                    var parameterId = currencyMapping is { SupportsFixedItemAward: true }
                        ? currencyMapping.UiMaximumParameterClientId : 0u;
                    if (parameterId == 0) return BatchUnsupported(itemId, "unsupported-batch-currency-ledger");
                    var limits = resources.GetByClientId("C_Parameter.ini", parameterId);
                    if (limits.Count != 1 || limits[0].Fields.Length != 3)
                        return BatchUnsupported(itemId, "missing-currency-limit");
                    var limitValue = Number(limits[0].Fields[1]);
                    if (limitValue < 1 || limitValue > int.MaxValue || limitValue != decimal.Truncate(limitValue))
                        return BatchUnsupported(itemId, "unsupported-currency-limit");
                    var limit = checked((uint)limitValue);
                    if (!accumulates && amount > limit) return BatchUnsupported(itemId, "currency-award-exceeds-limit");
                    awards.Add(new(key, checked((uint)amount), limit) { AccumulatesDivinePoints = accumulates });
                }
                if (awards.Count == countBefore) return BatchUnsupported(itemId, "missing-effect");
            }
            if (awards.Count == 0) return BatchUnsupported(itemId, "missing-effect");
            if (awards.Any(a => a.AccumulatesDivinePoints) && awards.Any(a => !a.AccumulatesDivinePoints))
                return BatchUnsupported(itemId, "mixed-divine-credit-policy-unmapped");
            DivinePointAccumulationDefinition? accumulation = null;
            if (awards.Any(a => a.AccumulatesDivinePoints))
            {
                try { accumulation = divinePoints.Get(); }
                catch (InvalidDataException error) { return BatchUnsupported(itemId, error.Message); }
            }
            return new(itemId, new(itemId, level, classMask, stack, awards.AsReadOnly())
            { CastTenths = cast, CooldownKey = group == 0 ? 0x80000000u | itemId : group,
                CooldownMilliseconds = cooldown, DivinePointAccumulation = accumulation }, null);
        }
        catch (Exception error) when (error is FormatException or OverflowException)
        {
            return BatchUnsupported(itemId, "malformed-batch-field");
        }
    }

    private static ItemBatchUseLookupResult BatchUnsupported(uint id, string reason) => new(id, null, reason);

    public ItemUseDefinition? GetByClientId(uint itemId) => Lookup(itemId).Definition;

    public ItemUseLookupResult Lookup(uint itemId) => items.GetOrAdd(itemId,
        id => new Lazy<ItemUseLookupResult>(() => LoadItem(id))).Value;

    private ItemUseLookupResult LoadItem(uint itemId)
    {
        // .58 loads the shared C_ItemMall layout after C_Item; match ClientItemCatalog precedence.
        var rows = resources.GetByClientId("C_ItemMall.ini", itemId);
        if (rows.Count == 0) rows = resources.GetByClientId("C_Item.ini", itemId);
        if (rows.Count == 0) return Unsupported(itemId, "missing-item");
        if (rows.Count != 1) return Unsupported(itemId, "ambiguous-item");
        var fields = rows[0].Fields;
        if (itemId == 0 || fields.Length != 69) return Unsupported(itemId, "malformed-item-layout");
        try
        {
            // parser 1411E6360: col9 type, col11 QWORD flags, col19 cast time (+420).
            // 1404BFD30 selects use on flags bit0; this implementation supports only potion type57.
            if (Unsigned(fields[ItemColumns.Type]) != PotionType) return Unsupported(itemId, "unconfirmed-item-type");
            if ((Unsigned(fields[ItemColumns.UsageFlags]) & OrdinaryUseFlag) == 0) return Unsupported(itemId, "missing-use-flag");
            if (Unsigned(fields[ItemColumns.CastTime]) != 0) return Unsupported(itemId, "unsupported-cast-time");
            // Ordinary use supports only the native self/no-target paths, not targeted spells.
            if (Unsigned(fields[ItemColumns.TargetMode]) is not (1 or 2)) return Unsupported(itemId, "unconfirmed-target-kind");
            for (var index = 33; index <= 36; index++)
                if (fields[index].Split(';', StringSplitOptions.RemoveEmptyEntries).Any(value => Unsigned(value) != 0))
                    return Unsupported(itemId, "unsupported-item-control");
            var level = checked((byte)Unsigned(fields[ItemColumns.RequiredLevel]));
            var classMask = checked((uint)Unsigned(fields[ItemColumns.ClassMask]));

            // 140C42DD0(kind1) converts col20/21 into seconds and uses col22 as the shared key.
            var unit = Unsigned(fields[ItemColumns.CooldownUnit]);
            var unitMilliseconds = unit switch
            {
                0 or 1 => 100L,
                2 => 1000L,
                3 => 60000L,
                4 => 3600000L,
                5 => 86400000L,
                _ => 0L
            };
            if (unitMilliseconds == 0) return Unsupported(itemId, "unconfirmed-cooldown-unit");
            var cooldown = checked((int)(checked((long)Unsigned(fields[ItemColumns.CooldownValue])) * unitMilliseconds));
            var group = checked((ushort)Unsigned(fields[ItemColumns.CooldownGroup]));
            if (group == 0 || group == ushort.MaxValue) return Unsupported(itemId, "unsupported-cooldown-group");

            var effectIds = new List<uint>();
            foreach (var value in fields[ItemColumns.EffectIds].Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                var id = checked((uint)Unsigned(value));
                // The native item reader discards zero effect IDs.
                if (id == 0) continue;
                // Ordinary BuffWnd uses positive signed effect keys. Negative enhanced-effect
                // encodings are a different native path and must fail before item consumption.
                if (id > int.MaxValue) return Unsupported(itemId, "unconfirmed-effect-identity");
                if (effectIds.Contains(id)) return Unsupported(itemId, "duplicate-effect");
                effectIds.Add(id);
            }
            if (effectIds.Count == 0) return Unsupported(itemId, "missing-effect");
            var recovery = new List<HpRecoveryEffect>();
            foreach (var id in effectIds)
            {
                var effect = effects.GetOrAdd(id, key => new Lazy<EffectResult>(() => LoadEffect(key))).Value;
                if (effect.Definition is null) return Unsupported(itemId, effect.Reason!);
                recovery.Add(effect.Definition);
            }
            return new(itemId, new(itemId, level, classMask, group, cooldown, recovery.AsReadOnly())
            { Consumption = (Unsigned(fields[ItemColumns.UsageFlags]) & 2) != 0
                ? ItemUseConsumption.ReusableCandidate : ItemUseConsumption.ConsumeOne }, null);
        }
        catch (Exception error) when (error is FormatException or OverflowException)
        {
            return Unsupported(itemId, "malformed-item-field");
        }
    }

    private EffectResult LoadEffect(uint effectId)
    {
        var rows = resources.GetByClientId("C_Enchant.ini", effectId);
        if (rows.Count == 0) return new(null, "missing-effect-definition");
        if (rows.Count != 1) return new(null, "ambiguous-effect-definition");
        var fields = rows[0].Fields;
        if (fields.Length != 63) return new(null, "malformed-effect-layout");
        try
        {
            // reader14121AFC0 consumes four seven-field macros: u32 kind and six floats.
            // Col38 is the bounded duration. T_Enchant_cn confirms 3002/35001..7 recover
            // the fixed col11/12 HP amount each second, not all ticks immediately.
            if (Unsigned(fields[EffectColumns.FirstMacroKind]) != FixedHpRecoveryMacro) return new(null, "unsupported-effect-macro");
            var minimum = Number(fields[EffectColumns.HpMinimum]);
            var maximum = Number(fields[EffectColumns.HpMaximum]);
            if (minimum <= 0 || minimum != maximum || minimum != decimal.Truncate(minimum))
                return new(null, "unsupported-recovery-amount");
            var amount = checked((uint)minimum);
            for (var index = EffectColumns.OtherParameters; index < EffectColumns.DurationSeconds; index++)
                if (Number(fields[index]) != 0) return new(null, "unsupported-additional-effect-parameter");
            var ticks = checked((int)Unsigned(fields[EffectColumns.DurationSeconds]));
            if (ticks < 1 || ticks > MaximumTicks) return new(null, "unsupported-effect-duration");
            // One-second scheduling and the finite-duration limit are explicit local policies
            // for this confirmed family; unknown effect kinds do not run through this handler.
            return new(new(effectId, amount, ticks, TickMilliseconds), null);
        }
        catch (Exception error) when (error is FormatException or OverflowException)
        {
            return new(null, "malformed-effect-field");
        }
    }

    private static ItemUseLookupResult Unsupported(uint id, string reason) => new(id, null, reason);
    private static ulong Unsigned(string value) => string.IsNullOrWhiteSpace(value) ? 0 :
        ulong.Parse(value, NumberStyles.None, CultureInfo.InvariantCulture);
    private static decimal Number(string value) => string.IsNullOrWhiteSpace(value) ? 0 :
        decimal.Parse(value, NumberStyles.Float, CultureInfo.InvariantCulture);
    private sealed record EffectResult(HpRecoveryEffect? Definition, string? Reason);
}
