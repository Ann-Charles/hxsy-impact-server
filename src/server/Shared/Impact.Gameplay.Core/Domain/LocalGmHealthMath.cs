namespace Impact.Server.Domain;

// The compatibility and remote Map source use the same assignment/damage
// semantics. Damage observes the actual god flag; explicit kill remains valid.
public static class LocalGmHealthMath
{
    public static uint Calculate(string command, long? value, uint currentHp, uint maxHp, bool godMode)
    {
        if (currentHp == 0) throw new Impact.Server.Hosting.LocalGmException("The character is dead; use revive first.");
        var hp = command switch
        {
            "hp" => checked((uint)value!.Value),
            "hppct" => value == 0 ? 0 : (uint)Math.Max(1UL, (ulong)maxHp * (ulong)value!.Value / 100),
            "damage" => CombatHealthMath.Damage(currentHp, godMode ? 0 : (uint)Math.Min(uint.MaxValue, (ulong)value!.Value)).CurrentHp,
            "heal" => maxHp,
            "kill" => 0u,
            _ => throw new Impact.Server.Hosting.LocalGmException("Unsupported health command.", 400)
        };
        if (hp > maxHp) throw new Impact.Server.Hosting.LocalGmException($"HP must be between 0 and {maxHp}.", 400);
        return hp;
    }
}
