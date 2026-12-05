using Impact.Server.Domain;
using Impact.Server.Persistence;

namespace Impact.Server.Hosting;

// Only captured Map values enter this calculation. Map requalifies and applies
// the full attribute plan at common completion; this class owns no live actor.
internal static class GameEquipmentProjection
{
    internal static (CharacterInitialProfile PersistentProfile, PlayerWeaponResourceReceipt Receipt) Recalculate(
        PlayerWeaponResourceStore weapons, CharacterInitialProfile profile,
        InventorySnapshot before, InventorySnapshot after, uint currentHp, uint runtimeMaxHp,
        uint committedMaxHp, float furyPercent)
    {
        if (runtimeMaxHp == 0 || currentHp > runtimeMaxHp || committedMaxHp != profile.MaxHp
            || !float.IsFinite(furyPercent))
            throw new CharacterAssetUnavailableException("map-equipment-health-observation-invalid");
        return weapons.RecalculateSnapshot(profile, before, after, Percentages(furyPercent),
            proposed => Math.Min(currentHp, proposed.MaxHp));
    }

    internal static WeaponAttributePercentages Percentages(float furyPercent)
    {
        if (!float.IsFinite(furyPercent)) throw new InvalidDataException("map-equipment-fury-observation-invalid");
        return new(furyPercent, 0, 0, 0, 0, 0);
    }
}
