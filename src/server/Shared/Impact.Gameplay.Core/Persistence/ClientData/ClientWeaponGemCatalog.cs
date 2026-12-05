using System.Collections.Concurrent;
using System.Globalization;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

public sealed record WeaponGemDefinition(uint Id, ulong Flags, byte RequiredLevel, byte MaximumLevel,
    uint ActiveWeaponClass, EquipmentAttributeValues Attributes, IReadOnlyList<uint> EffectIds);

// Current type119 item family and C_Level column81; no mission/item whitelist.
public sealed class ClientWeaponGemCatalog
{
    private readonly ClientResourceCatalog resources;
    private readonly ConcurrentDictionary<uint, WeaponGemDefinition> definitions = new();
    private readonly Lazy<int[]> requirements;
    private readonly Lazy<uint[]> classes;
    public ClientWeaponGemCatalog(ClientResourceCatalog resources)
    {
        this.resources = resources;
        requirements = new(LoadRequirements);
        classes = new(() => new ClientWeaponExpertCatalog(resources).Definitions.Values
            .Select(d => d.ClassMask).Where(mask => mask != 0).Distinct().Order().ToArray());
    }
    public ushort Capacity => checked((ushort)requirements.Value.Length);
    public WeaponGemDefinition Get(uint id) => definitions.GetOrAdd(id, Load);
    public int TotalExpertLevels(CharacterInitialProfile profile)
    {
        profile.WeaponExpert.Validate();
        // Native1403CA320: every eligible weapon/branch defaults to level1,
        // including an unselected or not-yet-materialized route.
        return classes.Value.Sum(mask => profile.WeaponExpert.Weapons.TryGetValue(mask, out var branches)
            ? branches.Sum(branch => (int)branch.Level) : 2);
    }
    public void RequireSlot(CharacterInitialProfile profile, ushort slot)
    {
        if (!CharacterFeatures.Has(profile, CharacterFeatures.WeaponGems))
            throw new InvalidDataException("weapon-gem-feature-not-unlocked-by-reward");
        if (slot >= Capacity || TotalExpertLevels(profile) < requirements.Value[slot])
            throw new InvalidDataException("weapon-gem-slot-expert-level-locked");
    }
    public bool Active(CharacterInitialProfile profile, WeaponGemDefinition definition) => definition.ActiveWeaponClass == 0
        || definition.ActiveWeaponClass == profile.ClassMask;
    public void RequireItem(CharacterInitialProfile profile, InventoryItem item)
    {
        var definition = Get(item.TemplateId);
        if (item.Quantity != 1 || profile.Level < definition.RequiredLevel
            || definition.MaximumLevel != 0 && profile.Level > definition.MaximumLevel)
            throw new InvalidDataException("weapon-gem-item-level-or-quantity-invalid");
        if (item.ExpiresUtcSeconds != 0)
            throw new InvalidDataException("weapon-gem-timed-instance-needs-expiry-producer");
    }
    private int[] LoadRequirements()
    {
        if (resources.GetSourceInfo("C_Level.ini") is not { ColumnCount: 102 } source
            || source.Sha256 != ClientLevelFieldEvidence.SourceSha256)
            throw new InvalidDataException("Weapon gem slot C_Level source differs.");
        var rows = resources.GetAll("C_Level.ini").Where(row => Int(row.Fields[80]) > 0)
            .Select(row => (Key: Int(row.Fields[0]), Value: Int(row.Fields[80]))).OrderBy(row => row.Key).ToArray();
        if (rows.Length == 0 || rows.Length > short.MaxValue
            || !rows.Select(row => row.Key).SequenceEqual(Enumerable.Range(1, rows.Length)))
            throw new InvalidDataException("Weapon gem slot requirements are missing or noncontiguous.");
        return rows.Select(row => row.Value).ToArray();
    }
    private WeaponGemDefinition Load(uint id)
    {
        if (resources.GetSourceInfo("C_Item.ini") is not { ColumnCount: 69 } source
            || source.Sha256 != "b0e4d02ebec315a7e7be6c46248681aff31b05cdc77fa1225afc70083fe494fa")
            throw new InvalidDataException("Weapon gem item source differs.");
        var rows = resources.GetByClientId("C_Item.ini", id);
        if (rows.Count != 1 || rows[0].Fields.Length != 69 || Int(rows[0].Fields[8]) != 119)
            throw new InvalidDataException($"weapon-gem/{id}: missing current type119 definition");
        var f = rows[0].Fields;
        var profession = Int(f[33]);
        if (profession is < 0 or > 21 || Int(f[37]) != 0
            || Enumerable.Range(46, 5).Any(i => Int(f[i]) != 0))
            throw new InvalidDataException($"weapon-gem/{id}: additional template inputs need mapping");
        // Match the existing equipment base-stat conversion. Current source rows
        // include decimal base values; integer-only parsing rejects that family.
        var axes = Enumerable.Range(40, 6).Select(i => string.IsNullOrWhiteSpace(f[i]) ? 0
            : checked((int)decimal.Parse(f[i], NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture))).ToArray();
        return new(id, string.IsNullOrWhiteSpace(f[10]) ? 0 : ulong.Parse(f[10], CultureInfo.InvariantCulture),
            checked((byte)Int(f[13])), checked((byte)Int(f[14])), profession == 0 ? 0 : 1u << (profession - 1),
            new(axes[0], axes[1], axes[2], axes[3], axes[4], axes[5]),
            Array.AsReadOnly(f[22].Split(';', StringSplitOptions.RemoveEmptyEntries).Select(v => checked((uint)Int(v))).ToArray()));
    }
    private static int Int(string raw) => string.IsNullOrWhiteSpace(raw) ? 0 : int.Parse(raw, CultureInfo.InvariantCulture);
}
