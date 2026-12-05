using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;

internal static class AllProfessionMainWeaponCombatTests
{
    internal static Task Run()
    {
        const string game = "21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2";
        const string index = "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388";
        var canonical = Path.Combine("work", "runtime", "sqlite", "impact_client_18_0_1_58.db");
        if (!File.Exists(canonical)) return Task.CompletedTask;
        var resources = new ClientResourceCatalog(canonical, game, index);
        var catalog = new ClientMainWeaponCatalog(resources);
        var rows = resources.GetAll("C_Item.ini");
        int[] actions = [1120,
            1220,
            1320,
            1420,
            1520,
            1620,
            1720,
            1820,
            1920,
            7002,
            7102,
            7202,
            7302,
            7402,
            7502,
            7602,
            7702,
            7802,
            7902,
            4701,
            8301];
        for (var type = 7; type <= 27; type++)
        {
            var mask = 1u << (type - 7);
            var row = rows.Where(row => row.ClientId is not null && row.Fields[8] == type.ToString() &&
                row.Fields[9] == "9" && row.Fields[13] is "" or "0" or "1" && row.Fields[68] == mask.ToString() &&
                row.Fields[15] is "" or "0" && row.Fields[16] is "" or "0")
                .OrderByDescending(row => row.ClientId == 110196).ThenBy(row => row.ClientId).First();
            catalog.TryGetDefinition(row.ClientId!.Value, out var definition, out var reason);
            Require(definition is not null && definition.ItemType == type && definition.WeaponClassMask == mask &&
                definition.TemplateClassMask == mask && definition.OrdinaryActionId == actions[type - 7],
                $"Current family {type}/{row.ClientId} failed its real template/class/action mapping: {reason}");
            Require(definition!.Attack == Parse(row.Fields[40]) && definition.BaseAttributes ==
                new EquipmentAttributeValues(Parse(row.Fields[40]), Parse(row.Fields[41]), Parse(row.Fields[42]),
                    Parse(row.Fields[43]), Parse(row.Fields[44]), Parse(row.Fields[45])),
                "An additional source attribute was silently removed from a weapon definition.");
            Require(definition.BaseRange == Parse(row.Fields[38]) &&
                definition.AttackIntervalTenths == Parse(row.Fields[39]) &&
                definition.MaximumDurability == Parse(row.Fields[53]),
                "The family mapping changed the source range, clock or maximum durability.");
        }
        var cannon = catalog.GetDefinition(110196);
        Require(cannon is { OrdinaryActionId: 8301, BaseRange: 25, Attack: 136 } &&
            cannon.BaseEffects.Any(effect => effect.EffectId == 76934 && effect.MacroId == 2043 && effect.Arguments[0] == 5),
            "The live source cannon was remapped to an axe action or lost its unconsumed source macro.");
        Require(cannon!.NativeParameters[1] == "1" && cannon.HasStrengtheningDefinition &&
            cannon.StrengthMilestones.All(milestone => milestone.EffectId != 1),
            "A later-family generic parameter was incorrectly interpreted as a strengthening effect ID.");
        Require(catalog.GetDefinition(10004)!.BaseEffects.Any(effect => effect.MacroId == 2051),
            "An unmapped healing-related source effect was discarded instead of retained.");
        Require(CurrentMainWeaponActions.ClassMask(6) == 0 && CurrentMainWeaponActions.ClassMask(28) == 0 &&
            CurrentMainWeaponActions.OrdinaryActionId(6) == 0 && CurrentMainWeaponActions.OrdinaryActionId(28) == 0,
            "An unknown ordinary weapon family acquired a default action or class bit.");
        return Task.CompletedTask;
    }

    private static int Parse(string raw) => string.IsNullOrEmpty(raw) ? 0 : int.Parse(raw);

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
