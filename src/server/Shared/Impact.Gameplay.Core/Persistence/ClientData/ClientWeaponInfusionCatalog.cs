using System.Globalization;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

// Current Impact slot ordering and native expert-level gate. Combat mappings
// below retain original source ordinals until independently qualified.
public sealed class ClientWeaponInfusionCatalog(ClientResourceCatalog resources)
{
    private readonly ClientParameterCatalog parameters = new(resources);
    private readonly ClientDefinitionCache<uint, IReadOnlyList<uint>> partners = new();
    private readonly Lazy<int[]> requirements = new(() =>
    {
        if (resources.GetSourceInfo("C_Level.ini") is not { ColumnCount: 102 } source
            || source.Sha256 != ClientLevelFieldEvidence.SourceSha256)
            throw new InvalidDataException("weapon-infusion-level-source-differs");
        return Enumerable.Range(1, 24).Select(key =>
        {
            var row = resources.GetByClientId("C_Level.ini", checked((uint)key)).Single();
            return checked((int)Number(row.Fields[79]));
        }).ToArray();
    });

    public uint OpenMissionId => checked((uint)parameters.GetNumericValue(1173));

    public void RequireSlot(CharacterInitialProfile profile, ushort slot, ushort tier)
    {
        if (slot >= 8 || tier >= 3) throw new InvalidDataException("weapon-infusion-slot-out-of-range");
        profile.WeaponExpert.Validate();
        var total = profile.WeaponExpert.Weapons.TryGetValue(profile.ClassMask, out var branches)
            ? branches.Sum(branch => (int)branch.Level) : 2;
        // Native140E98640: table indices 1,3,2 correspond to UI columns0,1,2.
        var index = slot * 3 + (tier == 0 ? 0 : tier == 1 ? 2 : 1);
        if (total < requirements.Value[index])
            throw new InvalidDataException("weapon-infusion-slot-expert-level-locked");
    }

    public void RequirePartner(uint partner, byte star)
    {
        if (star is < 1 or > 4) throw new InvalidDataException("weapon-infusion-partner-star-out-of-range");
        _ = PartnerSources(partner);
    }

    public IReadOnlyList<uint> PartnerSources(uint partner) => partners.Get(partner, id =>
    {
        if (resources.GetSourceInfo("C_Partner.ini") is not { ColumnCount: 137 } source
            || source.Sha256 != ClientEidolonGrowthFieldEvidence.PartnerSha256)
            throw new InvalidDataException("weapon-infusion-partner-source-differs");
        var row = resources.GetByClientId("C_Partner.ini", id).SingleOrDefault()
            ?? throw new InvalidDataException($"weapon-infusion-partner-missing/{id}");
        var ids = row.Fields.Skip(132).Take(4).Select(Number).ToArray();
        if (ids.Length != 4 || ids.Any(key => key == 0 || resources.GetByClientId("C_PartnerSoulInfusion.ini", key)
            is not { Count: 1 })) throw new InvalidDataException($"weapon-infusion-partner-definitions-missing/{id}");
        return Array.AsReadOnly(ids);
    });

    private static uint Number(string raw) => string.IsNullOrWhiteSpace(raw) ? 0
        : uint.Parse(raw, NumberStyles.None, CultureInfo.InvariantCulture);
}
