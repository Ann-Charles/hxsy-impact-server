namespace Impact.Server.Domain;

public sealed record EquipmentSetReward(int RequiredPieces, uint ItemId);
public sealed record EquipmentSetDefinition(uint Id, string Name, IReadOnlyList<IReadOnlyList<uint>> MemberGroups,
    IReadOnlyList<EquipmentSetReward> Rewards);
public sealed record EquipmentSetActivation(uint SetId, string Name, int EquippedPieces, EquipmentSetReward Reward,
    IReadOnlyList<long> InstanceIds);
public sealed record EquipmentSetAttributeContribution(EquipmentSetActivation Activation, EquipmentAttributeValues Attributes,
    IReadOnlyList<EquipmentEffectMacro> Effects)
{
    public AttributeSource Source => new(AttributeSourceKind.Equipment,
        $"set/{Activation.SetId}/pieces/{Activation.Reward.RequiredPieces}");
}
