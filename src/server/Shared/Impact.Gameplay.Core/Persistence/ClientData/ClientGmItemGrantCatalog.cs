using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

// Acquisition deadlines are assigned by the common delivery planner after
// source qualification, never cached in a prepared GM prototype.
public sealed class ClientGmItemGrantCatalog(ClientItemCatalog items, ClientResourceCatalog resources)
{
    private readonly ClientEquipmentGenerationCatalog equipment = new(resources);

    public GmItemGrantDefinition Resolve(string source, string key, uint id)
    {
        var row = items.ResolveGrantSource(source, key, id);
        var definition = items.GetItem(id)!;
        // For ordinary self-use items these are effect-duration inputs, already
        // interpreted by the shared self-item catalog, not instance lifetime.
        // Creation does not certify that all effect macros can be executed.
        if (!string.IsNullOrWhiteSpace(row.Fields[24]) && row.Fields[24] != "0")
        {
            var effectDuration = definition.ItemType == 57
                ? CandidateItemEffectDuration.Resolve(row.Fields[23], row.Fields[24]) : 0;
            if (definition.ItemType != 57 || effectDuration is not (> 0 or -2))
                throw new InvalidDataException($"{source} client_key={key}: 原列25尚未接入该实例策略。");
        }
        ItemLifetime.RequireCreation(definition);
        if (definition.ItemType <= 0)
            throw new InvalidDataException($"{source} client_key={key}: item_type_raw无效，未发放。");
        if (definition.ItemType is >= 1 and <= 27 or >= 37 and <= 39)
        {
            var generation = equipment.GetDefinition(id);
            return new(definition, character => InventoryItemFactory.CreateEquipment(definition, generation, character), true);
        }
        // Non-ordinary equipment has no ordinary random affixes. Static use/effect data stays on the template.
        return new(definition, character => InventoryItemFactory.CreateBase(definition, character) with
        { QualityCode = definition.QualityCode, AttributeQuality = default(ItemAttributeQuality), QualityCombos = default(ItemQualityCombos) }, false);
    }

    // Revalidate fixed Game results without calling CreateEquipment/RNG in Archive.
    public void ValidatePrepared(GmItemGrantPreparedRequest prepared)
    {
        GmItemGrantStore.Validate(prepared.Request);
        var request = prepared.Request;
        var definition = Resolve(request.Source, request.ClientKey, request.ItemClientId);
        var values = prepared.Prototypes ?? throw new InvalidDataException("Prepared GM prototypes are required.");
        if (values.Length != (definition.Individual ? request.Quantity : 1))
            throw new InvalidDataException("Prepared GM prototype count differs from its canonical family.");
        var basis = InventoryItemFactory.CreateBase(definition.Item, request.CharacterId);
        if (!definition.Individual)
        {
            var expected = basis with { QualityCode = definition.Item.QualityCode,
                AttributeQuality = default(ItemAttributeQuality), QualityCombos = default(ItemQualityCombos) };
            if (values.Any(item => item != expected)) throw new InvalidDataException("Prepared static GM instance differs from its canonical source.");
            return;
        }
        var policy = equipment.GetDefinition(request.ItemClientId).Policy;
        foreach (var item in values)
        {
            if (item is null || item with { QualityCode = basis.QualityCode, AttributeQuality = basis.AttributeQuality,
                QualityCombos = basis.QualityCombos } != basis || item.QualityCode != policy.QualityCode
                || item.AttributeQuality is not { } quality || item.QualityCombos is not { } combos)
                throw new InvalidDataException("Prepared equipment changed its canonical identity/base state.");
            var attributes = new[] { quality.Attack, quality.Critical, quality.Speed, quality.MaxHp, quality.Defence, quality.Dodge };
            var ranges = new[] { policy.Attack, policy.Critical, policy.Speed, policy.MaxHp, policy.Defence, policy.Dodge };
            for (var index = 0; index < attributes.Length; index++)
                if (policy.GenerateAttributeQuality
                    ? attributes[index] < ranges[index].Minimum || attributes[index] > ranges[index].MaximumInclusive
                    : attributes[index] != 0)
                    throw new InvalidDataException("Prepared equipment attribute quality lies outside its canonical pool.");
            var keys = new HashSet<ushort>(); var zeroCount = 0; var randomCount = 0; var ended = false;
            foreach (var combo in new[] { combos.Slot0, combos.Slot1, combos.Slot2, combos.Slot3 })
            {
                if (combo.ReferenceId == 0)
                {
                    if (combo.Ratio != 0) throw new InvalidDataException("An empty fixed combo has a ratio.");
                    ended = true; continue;
                }
                if (ended) throw new InvalidDataException("Fixed equipment combos are not a contiguous result.");
                var randomized = combo.Ratio != 0;
                var candidates = randomized ? policy.Category1 : policy.Category0;
                var candidate = candidates.SingleOrDefault(c => c.ReferenceId == combo.ReferenceId);
                if (candidate is null || candidate.Weight <= 0 || !keys.Add(candidate.UniqueKey)
                    || randomized && (combo.Ratio < policy.ComboRatioMin || combo.Ratio >= policy.ComboRatioMaxExclusive))
                    throw new InvalidDataException("Prepared equipment combo lies outside its canonical pool.");
                if (randomized) randomCount++; else zeroCount++;
            }
            if (zeroCount > policy.Category0DrawCount || randomCount > policy.Category1DrawCount)
                throw new InvalidDataException("Prepared equipment exceeds its canonical combo draw count.");
        }
    }
}
