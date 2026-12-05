using System.Collections.Concurrent;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

public sealed partial class ClientItemUseCatalog
{
    private readonly ConcurrentDictionary<uint, (WeaponClassResetDefinition? Definition, string? Diagnostic)> classResets = new();

    // Mall definitions resolve their own effect namespace first, with the same
    // ordinary Enchant fallback used by the equipment catalog. Never merge rows.
    private IReadOnlyList<ClientResourceRow> ResolveUseEffect(string itemSource, uint id)
    {
        if (itemSource == "C_ItemMall.ini")
        {
            var mall = resources.GetByClientId("C_ItemMallEnchant.ini", id);
            if (mall.Count != 0) return mall;
        }
        return resources.GetByClientId("C_Enchant.ini", id);
    }

    public (WeaponClassResetDefinition? Definition, string? Diagnostic) LookupWeaponClassReset(uint id) =>
        classResets.GetOrAdd(id, LoadWeaponClassReset);

    private (WeaponClassResetDefinition?, string?) LoadWeaponClassReset(uint id)
    {
        (WeaponClassResetDefinition?, string?) Reject(string why) => (null, $"item={id}:weapon-class-reset:{why}");
        try
        {
            var item = Inspect(id);
            if (item.Diagnostic is not null) return Reject(item.Diagnostic);
            if (id == 0 || item.ItemType != 57 || !item.HasUseFlag || item.TargetMode != 2
                || item.CastTimeRaw != 0 || item.CooldownValueRaw != 0 || item.CooldownGroup != 0
                || item.CooldownUnitRaw is not (0 or 1) || item.StackLimit is < 1 or > ushort.MaxValue
                || item.Effects.Count != 1 || item.ControlParametersRaw.Any(p => p.Split(';', StringSplitOptions.RemoveEmptyEntries).Any(v => Number(v) != 0)))
                return Reject("unqualified-self-use-controls-or-effect-count");
            var f = resources.GetByClientId(item.Source, id).Single().Fields;
            if (Number(f[23]) != 0 || Number(f[24]) != 0) return Reject("unmapped-item-effect-lifetime");
            var e = ResolveUseEffect(item.Source, item.Effects[0].EffectId).Single().Fields;
            if (Unsigned(e[7]) != 1 || Number(e[8]) != 0 || Number(e[37]) != 0
                || e[38..].Any(v => Number(v) != 0)) return Reject("unmapped-effect-kind-duration-or-tail");
            var count = 0;
            for (var slot = 0; slot < 4; slot++)
            {
                var start = 9 + slot * 7;
                var macro = Unsigned(e[start]);
                if (macro == 0)
                {
                    if (Enumerable.Range(start + 1, 6).Any(i => Number(e[i]) != 0)) return Reject($"empty-macro-arguments:slot={slot + 1}");
                    continue;
                }
                if (macro != 9002 || Number(e[start + 1]) != 2
                    || Enumerable.Range(start + 2, 5).Any(i => Number(e[i]) != 0))
                    return Reject($"unmapped-macro-or-selector:slot={slot + 1},macro={macro}");
                count++;
            }
            if (count != 1) return Reject("requires-exactly-one-secondary-reset-command");
            return (new(id, checked((byte)Unsigned(f[13])), checked((byte)Unsigned(f[14])),
                checked((uint)Unsigned(f[68])), item.StackLimit), null);
        }
        catch (Exception error) when (error is FormatException or OverflowException or InvalidOperationException)
        { return Reject("malformed-field:" + error.Message); }
    }
}
