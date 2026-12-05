using System.Globalization;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

public sealed class ClientEidolonComboCatalog(ClientResourceCatalog resources)
{
    private readonly ClientDefinitionCache<(uint Partner, uint Weapon), EidolonComboBinding?> bindings = new();
    private readonly ClientDefinitionCache<ushort, bool> referencedSkills = new();
    private readonly Lazy<IReadOnlyList<ClientResourceRow>> rows = new(() =>
    {
        if (resources.GetSourceInfo(ClientEidolonComboFieldEvidence.Source) is not { ColumnCount: 12 } source
            || source.Sha256 != ClientEidolonComboFieldEvidence.Sha256)
            throw new InvalidDataException("C_PartnerCombo.ini: current source identity/layout unavailable.");
        return resources.GetAll(source.Name);
    });

    // Defines the resource family only. It grants no skill registration or cast.
    public bool ReferencesSkill(ushort skill)
        => referencedSkills.Get(skill, key => rows.Value.Any(row => row.Fields.Length == 12 && row.Fields.Skip(3)
            .Any(vector => vector.Split(';', StringSplitOptions.RemoveEmptyEntries)
                .Contains(key.ToString(CultureInfo.InvariantCulture), StringComparer.Ordinal))));

    public EidolonComboBinding? GetBase(uint partner, uint weaponClass, out string? reason)
    {
        var binding = bindings.Get((partner, weaponClass), key => ReadBase(key.Partner, key.Weapon));
        reason = binding is null ? $"C_PartnerCombo.ini/partner{partner}/weapon{weaponClass}: unique current base combo unavailable" : null;
        return binding;
    }

    private EidolonComboBinding? ReadBase(uint partner, uint weaponClass)
    {
        var selected = rows.Value.Where(row => row.Fields.Length == 12
            && Number(row.Fields[1]) == weaponClass && Number(row.Fields[2]) == partner).ToArray();
        if (selected.Length != 1 || weaponClass == 0 || (weaponClass & (weaponClass - 1)) != 0) return null;
        var ids = selected[0].Fields[3].Split(';', StringSplitOptions.RemoveEmptyEntries);
        if (ids.Length == 0) return null;
        var skill = Number(ids[0]);
        if (skill is 0 or > ushort.MaxValue) return null;
        // Current partner object initializes variant+544/rank+632 to zero.
        // No persisted variant/rank exists yet: select base vector member0.
        return new(selected[0].ClientKey, partner, weaponClass, (ushort)skill, ClientEidolonComboFieldEvidence.Sha256);
    }

    private static uint Number(string value) => uint.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var result)
        ? result : throw new InvalidDataException($"C_PartnerCombo.ini: invalid original integer '{value}'.");
}
