namespace Impact.Server.Domain;

public sealed record EquipmentQualityComboDefinition(uint ReferenceId, EquipmentAttributeValues Attributes,
    IReadOnlyList<(ushort NativeIndex, int Value)> AdditionalAttributes, uint EffectId, ushort AttackAttribute,
    string Provenance);

public sealed record EquipmentQualityComboContribution(byte Slot, ItemQualityCombo Instance,
    EquipmentQualityComboDefinition Definition, EquipmentAttributeValues Attributes);

public static class EquipmentQualityCombination
{
    // V15 4A9DA0 and current1404BE63C..67D: zero ratio means1;
    // each slot/attribute is rounded before it is added to the item cache.
    public static EquipmentAttributeValues Scale(EquipmentAttributeValues value, byte ratio)
    {
        float factor = ratio == 0 ? 1f : ratio * 0.01f;
        int Apply(int source) => checked((int)MathF.Round(source * factor, MidpointRounding.AwayFromZero));
        return new(Apply(value.Attack), Apply(value.Critical), Apply(value.Speed),
            Apply(value.MaxHp), Apply(value.Defence), Apply(value.Dodge));
    }
}
