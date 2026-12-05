using System.Globalization;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

// Current six magic-bullet carriers are selected by their complete public
// graph shape: a common7011 consumption child, native2302 presentation for a
// dual-pistol skill and a unique same-icon hostile child-only wrapper. No
// sampled effect ID, translated name, CSV or successful-test list is a source.
public sealed class ClientDualPistolCatalog(ClientResourceCatalog resources)
{
    private readonly Lazy<CurrentDualPistolMagazineDefinition> definition = new(() => Load(resources));
    public CurrentDualPistolMagazineDefinition Definition => definition.Value;

    private static CurrentDualPistolMagazineDefinition Load(ClientResourceCatalog resources)
    {
        if (resources.GameSha256 != ClientSpellRootFieldEvidence.GameSha256
            || resources.PackageIndexSha256 != ClientSpellRootFieldEvidence.PackageIndexSha256
            || resources.GetSourceInfo("C_Spell.ini")?.Sha256 != ClientSpellRootFieldEvidence.SourceSha256
            || resources.GetSourceInfo("C_Enchant.ini") is not { ColumnCount: 63 } source)
            throw new InvalidDataException("dual-pistol-current-source-identity-unavailable");
        var period = new ClientParameterCatalog(resources).GetNumericValue(423);
        if (period != Math.Truncate(period) || period is < 1 or > short.MaxValue)
            throw new InvalidDataException("dual-pistol-fill-period-current-parameter423-unavailable");
        var spells = new ClientSkillCatalog(resources);
        bool IsPistol(ushort skill) => spells.GetByClientId(skill)?.ClassMask == 16;
        var rows = resources.GetAll("C_Enchant.ini");
        var effects = new ClientCombatEffectCatalog(resources);
        var carriers = rows.Where(row => row.Fields.Length == 63 && row.Fields[7] == "1"
            && Enumerable.Range(0, 4).Any(slot => row.Fields[9 + 7 * slot] == "7011")
            && Enumerable.Range(0, 4).Any(slot => row.Fields[9 + 7 * slot] == "2302"))
            .Select(row => effects.Get(row.ClientId ?? 0).Definition)
            .Where(effect => effect is { Kind: 1, PeriodTenths: 0 } && effect.EventMacroSlots.Count == 0
                && effect.Macros.Where(macro => macro.Kind == 2302).All(macro =>
                    ushort.TryParse(macro.RawParameters[0], NumberStyles.None, CultureInfo.InvariantCulture, out var skill)
                    && IsPistol(skill)))
            .Select(effect => effect!).ToArray();
        var candidates = new List<(CurrentCombatEffectDefinition Carrier, uint Child, int Duration)>();
        foreach (var carrier in carriers)
        {
            var consumes = carrier.Macros.Where(macro => macro.Kind == 7011).ToArray();
            if (consumes is not [var consume] || consume.Command?.Parameters is not { Count: 6 } p
                || p[0] is <= 0 or > uint.MaxValue || p[0] != decimal.Truncate(p[0])
                || p.Skip(1).Take(4).Any(value => value != 0)
                || p[5] is < 1 or > short.MaxValue || p[5] != decimal.Truncate(p[5])) continue;
            if (effects.Get((uint)p[0]).Definition is null) throw new InvalidDataException("dual-pistol-consumption-child-missing");
            candidates.Add((carrier, (uint)p[0], (int)p[5]));
        }
        var families = candidates.GroupBy(value => (value.Child, value.Duration))
            .Where(group => group.Count() == 6 && group.Select(value => value.Carrier.RawFields[1])
                .Distinct(StringComparer.Ordinal).Count() == 6).ToArray();
        if (families is not [var family]) throw new InvalidDataException("dual-pistol-six-carrier-family-missing-or-ambiguous");
        var bullets = family.OrderBy(value => value.Carrier.EffectId).Select(value =>
        {
            var icon = value.Carrier.RawFields[1];
            var wrappers = rows.Where(row => row.Fields.Length == 63 && row.Fields[7] == "2" && row.Fields[1] == icon)
                .Select(row => effects.Get(row.ClientId ?? 0).Definition)
                .Where(effect => effect is { Kind: 2, PeriodTenths: 0, Macros.Count: > 0 }
                    && effect.EventMacroSlots.Count == 0 && effect.Macros.All(macro => macro.Kind is 1081 or 1082))
                .Select(effect => effect!).ToArray();
            if (wrappers is not [var wrapper]) throw new InvalidDataException("dual-pistol-hit-wrapper-missing-or-ambiguous/" + icon);
            return new CurrentDualPistolBullet(value.Carrier.EffectId, wrapper.EffectId, icon, value.Child, value.Duration,
                value.Carrier.Macros.Single(macro => macro.Kind == 7011).SourceSlot);
        }).ToArray();
        return new(4, (int)period, Array.AsReadOnly(bullets),
            $"Current Impact GunTacticWnd14097D330: four slots, parameter423*0.1s; C_Enchant {source.Sha256}; "
            + "six unique same-icon self/target graph families, common7011 consumption child. "
            + "Server FIFO/equal-weight fill and cast-scoped carrier are explicit local policies, not official formulas.");
    }
}
