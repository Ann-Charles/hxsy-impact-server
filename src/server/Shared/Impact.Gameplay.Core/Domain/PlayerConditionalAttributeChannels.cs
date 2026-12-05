namespace Impact.Server.Domain;

// Current C_Enchant selectors and Impact .58 panel keys. Formula stages are
// explicitly V15 candidates; selector4 and unrelated effect families stay gaps.
public static class PlayerConditionalAttributeChannels
{
    public const string Evidence = "Impact58 C_Enchant a3573239eb099f00801f26212613ad35fc53e0eae695b09fc05a11cfed5bffb4, current selector fixtures and UI1406CD270; V15 qualified combat candidate";
    public static string? Category(int selector) => selector switch
    { 0 => null, 1 => "elite", 2 => "boss", 3 => "hostile-player", _ => throw new InvalidDataException("attribute-category-selector-unmapped") };
    public static int CategoryPanelIndex(int selector) => selector switch
    { 0 => 0, 1 => 2, 2 => 1, 3 => 3, _ => throw new InvalidDataException("attribute-category-selector-unmapped") };
    public static string WeaponId(string channel, int type) => $"combat.weapon.{channel}.{type}";
    public static IReadOnlyList<PlayerAttributeDefinition> Definitions { get; } = Build();

    private static IReadOnlyList<PlayerAttributeDefinition> Build()
    {
        var rows = new List<PlayerAttributeDefinition>();
        void Add(string id, AttributeStage stage, AttributeCondition condition, CombatAttributeRole role, int? key = null)
            => rows.Add(new(id, null, stage, AttributeUnit.PercentagePoints, condition, true, Evidence, key, CombatRole: role));
        for (int selector = 0; selector <= 3; selector++)
        {
            var category = Category(selector); var panel = CategoryPanelIndex(selector);
            Add($"combat.critical-chance.{selector}", AttributeStage.Critical, new(TargetCategory: category),
                CombatAttributeRole.CriticalChance, 1079 + 4 * panel);
            if (selector != 0) Add($"combat.critical-damage.{selector}", AttributeStage.Critical, new(TargetCategory: category),
                CombatAttributeRole.CriticalDamage, 1080 + 4 * panel);
            Add($"combat.received-critical-chance.{selector}", AttributeStage.IncomingDamage, new(AttackerCategory: category),
                CombatAttributeRole.ReceivedCriticalChance, 1245 + 3 * panel);
            Add($"combat.received-critical-damage.{selector}", AttributeStage.IncomingDamage, new(AttackerCategory: category),
                CombatAttributeRole.ReceivedCriticalDamage, 1246 + 3 * panel);
            Add($"combat.received-damage.{selector}", AttributeStage.IncomingDamage, new(AttackerCategory: category),
                CombatAttributeRole.ReceivedDamageRate, 1244 + 3 * panel);
            rows.Add(new($"combat.received-periodic-damage.{selector}", null, AttributeStage.IncomingDamage,
                AttributeUnit.PercentagePoints, new(AttackerCategory: category), true,
                Evidence + "; V152034 p2 mask8 applies only to the periodic attack basis, independently of HurtType16",
                CombatRole: CombatAttributeRole.ReceivedPeriodicDamageRate));
            rows.Add(new($"combat.received-dot-damage.{selector}", null, AttributeStage.IncomingDamage,
                AttributeUnit.PercentagePoints, new(AttackerCategory: category), true,
                Evidence + "; V152054 mask16 applies to the final DOT, separate from2034 mask8 attack basis",
                CombatRole: CombatAttributeRole.ReceivedDotDamageRate));
        }
        for (int type = 7; type <= 27; type++)
        {
            Add(WeaponId("damage", type), AttributeStage.OutgoingDamage, new(WeaponType: type),
                CombatAttributeRole.WeaponDamageRate, 1118 + 3 * (type - 7));
            Add(WeaponId("critical-chance", type), AttributeStage.Critical, new(WeaponType: type),
                CombatAttributeRole.WeaponCriticalChance, 1119 + 3 * (type - 7));
            Add(WeaponId("critical-damage", type), AttributeStage.Critical, new(WeaponType: type),
                CombatAttributeRole.WeaponCriticalDamage, 1120 + 3 * (type - 7));
        }
        return rows.AsReadOnly();
    }
}
