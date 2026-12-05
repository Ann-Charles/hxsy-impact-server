using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;

namespace Impact.Server.Persistence;

public sealed record EquipmentEidolonScore(uint PartnerClientId, uint Score);
public sealed record EquipmentEligibilitySnapshot(uint BodyType, IReadOnlyList<EquipmentEidolonScore> Eidolons)
{
    public EquipmentEligibilitySnapshot Freeze()
    {
        if (BodyType > 3 || Eidolons.Select(e => e.PartnerClientId).Distinct().Count() != Eidolons.Count)
            throw new InvalidDataException("Equipment eligibility facts are invalid or duplicated.");
        return this with { Eidolons = Array.AsReadOnly(Eidolons.ToArray()) };
    }
}

internal static partial class EquipmentQualificationStore
{
    internal static void Validate(ItemDefinition definition, CharacterInitialProfile profile,
        InventorySnapshot inventory, EquipmentEligibilitySnapshot? eligibility, ClientEquipmentScoreCatalog? catalog)
        => ValidateScores(definition, catalog, () => catalog!.Calculate(profile, inventory), eligibility?.Eidolons);

    private static void ValidateScores(ItemDefinition definition, ClientEquipmentScoreCatalog? catalog,
        Func<uint> equipmentScore, IReadOnlyList<EquipmentEidolonScore>? eidolons)
    {
        if (definition.ScoreQualificationReference == 0 && definition.RequiredTotalEidolonScore <= 0) return;
        if (catalog is null)
            throw new InventoryOperationException(InventoryError.EquipmentUnverified, $"client_id={definition.Id}: score catalog unavailable.");
        if (definition.ScoreQualificationReference == -1)
            Require(equipmentScore(), definition.RequiredQualificationScore, definition.Id, "equipment-score");
        if (definition.ScoreQualificationReference <= 0 && definition.RequiredTotalEidolonScore <= 0) return;
        uint id = definition.ScoreQualificationReference > 0 ? checked((uint)definition.ScoreQualificationReference) : 0;
        if (id != 0 && !catalog.ContainsPartner(id))
            throw new InventoryOperationException(InventoryError.EquipmentUnverified, $"client_id={definition.Id}: missing C_Partner client_id={id}.");
        if (eidolons is null)
            throw new InventoryOperationException(InventoryError.EquipmentUnverified, $"client_id={definition.Id}: owned eidolon qualification snapshot unavailable.");
        uint total = 0; uint? selected = null;
        foreach (var eidolon in eidolons)
        {
            total = unchecked(total + eidolon.Score);
            if (eidolon.PartnerClientId == id) selected = eidolon.Score;
        }
        if (id != 0)
        {
            if (selected is null)
                throw new InventoryOperationException(InventoryError.RequirementNotMet, $"client_id={definition.Id}: partner={id} not owned.");
            Require(selected.Value, definition.RequiredQualificationScore, definition.Id, $"partner={id}-score");
        }
        Require(total, definition.RequiredTotalEidolonScore, definition.Id, "total-eidolon-score");
    }
}
