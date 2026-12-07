using System.Globalization;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

public sealed record CostumeEnchantmentCard(uint Id, uint Part, uint Mode, ushort ResultQuality,
    ushort MinimumLevel, ushort MaximumLevel, IReadOnlyList<uint> Effects);

// Current target eligibility140C69E30, request140C51F40 and instance14031F470/1404BE550.
// The two-slot replacement/transfer policy is a documented server candidate pending client acceptance.
public sealed class ClientCostumeEnchantmentCatalog(ClientResourceCatalog resources)
{
    private readonly ClientEquipmentQualityComboCatalog combos = new(resources);
    public string[] Fields(uint id)
    {
        string table = resources.GetByClientId("C_ItemMall.ini", id).Count > 0 ? "C_ItemMall.ini" : "C_Item.ini";
        var source = resources.GetSourceInfo(table); var rows = resources.GetByClientId(table, id);
        string hash = table == "C_Item.ini" ? "9b85412a4848bfc2ca30806ec82d946a95d4dea4e13eda179c7d879c91435f7e"
            : "fe3007da9123a5a15dd939ed92303b11e25ac2beb1d4094b1e2d7d898fb326be";
        if (resources.GameSha256 != ClientLevelFieldEvidence.GameSha256 || resources.PackageIndexSha256 != ClientLevelFieldEvidence.PackageIndexSha256
            || source is not { ColumnCount: 69 } || source.Sha256 != hash || rows.Count != 1 || rows[0].Fields.Length != 69 || rows[0].ClientId != id)
            throw new InvalidDataException($"costume-enchant/{table}/{id}: source-identity-unavailable");
        return rows[0].Fields;
    }
    public bool IsCard(uint id) => Number(Fields(id)[8]) == 64;
    public CostumeEnchantmentCard Card(uint id)
    {
        var f = Fields(id);
        if (Number(f[8]) != 64 || Number(f[11]) != 3 || Number(f[33]) > 2
            || Number(f[34]) != 0 || Number(f[36]) != 0 || Number(f[25]) != 0 || Number(f[26]) != 0)
            throw new InvalidDataException($"costume-enchant/{id}: type-target-mode-or-parameters-unmapped");
        return new(id, Number(f[9]), Number(f[33]), checked((ushort)Number(f[35])), checked((ushort)Number(f[13])),
            checked((ushort)Number(f[14])), f[22].Split(';', StringSplitOptions.RemoveEmptyEntries).Select(Number).Where(e => e > 0).ToArray());
    }
    public InventoryItem Apply(InventoryItem source, InventoryItem target, ushort level)
    {
        var card = Card(source.TemplateId); var f = Fields(target.TemplateId); var targetType = Number(f[8]);
        if (source.InstanceId == target.InstanceId || target.Quantity != 1 || source.Quantity < 1
            || level < card.MinimumLevel || card.MaximumLevel != 0 && level > card.MaximumLevel
            || Number(f[13]) < card.MinimumLevel || card.Part is >= 1 and <= 21 && card.Part != Number(f[9])
            || !(targetType is >= 31 and <= 36 || targetType == 64 && Number(f[33]) == 1 && card.Mode == 2))
            throw new InvalidDataException("costume-enchant-target-type-part-level-or-quantity-invalid");
        if (source.QualityCombos is { } extra && (extra.Slot2 != default || extra.Slot3 != default))
            throw new InvalidDataException("costume-enchant-source-more-than-two-combos-unmapped");
        var entry = new ItemEnchantment(source.TemplateId, source.QualityCombos?.Slot0 ?? default, source.QualityCombos?.Slot1 ?? default);
        ValidateCombo(entry.Combo0); ValidateCombo(entry.Combo1);
        var prior = target.Enchantments ?? default;
        if (card.Mode == 2)
        {
            if (source.Enchantments is { } nested && nested != default) throw new InvalidDataException("costume-enchant-modifier-nesting-unmapped");
            target = target with { Enchantments = prior with { Slot1 = entry } };
            if (targetType == 64 && card.ResultQuality != 0) target = target with { QualityCode = card.ResultQuality };
        }
        else
        {
            if (source.Enchantments is { } nested && nested.Slot0 != default) throw new InvalidDataException("costume-enchant-card-primary-nesting-unmapped");
            target = target with { Enchantments = new(entry, source.Enchantments?.Slot1 ?? prior.Slot1) };
        }
        return target;
    }
    public (EquipmentAttributeValues Attributes, IReadOnlyList<uint> Effects) Contributions(InventoryItem item)
    {
        var stats = EquipmentAttributeValues.Zero; var effects = new List<uint>();
        if (item.Enchantments is { } state)
            foreach (var entry in new[] { state.Slot0, state.Slot1 })
            {
                if (entry.TemplateId == 0)
                {
                    if (entry.Combo0 != default || entry.Combo1 != default) throw new InvalidDataException("costume-enchant-empty-entry-with-combos");
                    continue;
                }
                var card = Card(entry.TemplateId);
                var f = Fields(item.TemplateId);
                if (card.Part is >= 1 and <= 21 && card.Part != Number(f[9])) throw new InvalidDataException("costume-enchant-persisted-part-mismatch");
                effects.AddRange(card.Effects);
                foreach (var value in new[] { entry.Combo0, entry.Combo1 })
                {
                    ValidateCombo(value);
                    if (value.ReferenceId == 0) continue;
                    var combo = combos.GetDefinition(value.ReferenceId);
                    stats += EquipmentQualityCombination.Scale(combo.Attributes, value.Ratio);
                    if (combo.EffectId != 0) effects.Add(combo.EffectId);
                }
            }
        return (stats, effects.Distinct().ToArray());
    }
    private void ValidateCombo(ItemQualityCombo value)
    {
        if (value.ReferenceId == 0)
        {
            if (value.Ratio != 0) throw new InvalidDataException("costume-enchant-empty-combo-with-ratio");
            return;
        }
        var combo = combos.GetDefinition(value.ReferenceId);
        if (combo.AdditionalAttributes.Count != 0 || combo.AttackAttribute != 0) throw new InvalidDataException("costume-enchant-combo-extended-attributes-unmapped");
    }
    private static uint Number(string raw) => string.IsNullOrWhiteSpace(raw) ? 0 : uint.Parse(raw.Trim(), NumberStyles.None, CultureInfo.InvariantCulture);
}
