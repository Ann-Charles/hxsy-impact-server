using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;

namespace Impact.Server.Hosting;

// C_Spell original32 selects a resource hook; it is not a class-mask or a
// separate damage executor. V15 A9DE20 is the selector1 Fury reference.
public interface IPlayerSkillProfessionHook
{
    uint Selector { get; }
    bool TryPrepare(CharacterInitialProfile profile, ClientSpellVariableData variables,
        bool furyOwnerQualified, out int furyDelta);
}

public sealed class PlayerSkillFuryHook : IPlayerSkillProfessionHook
{
    public uint Selector => 1;
    public bool TryPrepare(CharacterInitialProfile profile, ClientSpellVariableData variables,
        bool furyOwnerQualified, out int furyDelta)
    {
        furyDelta = 0;
        if (profile.ClassMask != 4 || !furyOwnerQualified || variables.Variables.Count != 1
            || !variables.Variables.TryGetValue(0, out var values) || values.Count != 1) return false;
        furyDelta = values[0];
        return true;
    }
}

// Impact .58 original32=8 and SpellVariable key1 reference the burst
// definition. Preparing an ordinary cast must not spend Fury or require a
// filled Holy Sword meter. The scene owns charge admission and consumption.
public sealed class PlayerSkillHolySwordHook : IPlayerSkillProfessionHook
{
    public uint Selector => 8;
    public bool TryPrepare(CharacterInitialProfile profile, ClientSpellVariableData variables,
        bool furyOwnerQualified, out int furyDelta)
    {
        furyDelta = 0;
        return ((profile.ClassMask | profile.SecondaryClassMask) & 4096) != 0
            && variables.Variables.Count == 1
            && variables.Variables.TryGetValue(1, out var values) && values.Count == 1
            && values[0] is > 0 and <= ushort.MaxValue;
    }
}

public sealed class PlayerSkillTachiHook : IPlayerSkillProfessionHook
{
    public uint Selector => 7;
    public bool TryPrepare(CharacterInitialProfile profile, ClientSpellVariableData variables,
        bool furyOwnerQualified, out int furyDelta)
    {
        furyDelta = 0;
        return ((profile.ClassMask | profile.SecondaryClassMask) & 1024) != 0
            && variables.Variables.Count == 1 && variables.Variables.TryGetValue(0, out var values)
            && values.Count == 1 && values[0] is >= 0 and <= 100;
    }
}

public sealed class PlayerSkillShurikenHook : IPlayerSkillProfessionHook
{
    public uint Selector => 9;
    public bool TryPrepare(CharacterInitialProfile profile, ClientSpellVariableData variables,
        bool furyOwnerQualified, out int furyDelta)
    {
        furyDelta = 0;
        return ((profile.ClassMask | profile.SecondaryClassMask) & 8192) != 0
            && variables.Variables.Keys.All(k => k <= 3)
            && variables.Variables.TryGetValue(0, out var cost) && cost.Count == 1 && cost[0] is >= 1 and <= 5
            && variables.Variables.TryGetValue(1, out var effect) && effect.Count == 1 && effect[0] is > 0 and <= ushort.MaxValue
            && (!variables.Variables.TryGetValue(2, out var duration) || duration.Count == 1 && duration[0] >= 0)
            && (!variables.Variables.TryGetValue(3, out var caster) || caster.Count == 1 && caster[0] is 0 or 1);
    }
}

public sealed class PlayerSkillProfessionHooks
{
    private readonly IReadOnlyDictionary<uint, IReadOnlyList<IPlayerSkillProfessionHook>> hooks;
    public PlayerSkillProfessionHooks(IEnumerable<IPlayerSkillProfessionHook>? hooks = null)
        => this.hooks = (hooks ?? [new PlayerSkillFuryHook(), new PlayerSkillBookVoidHook(2), new PlayerSkillBookVoidHook(3), new PlayerSkillHolySwordHook(), new PlayerSkillTachiHook(), new PlayerSkillShurikenHook(), new PlayerSkillWhipHook(),
            new PlayerSkillDualPistolHook(), new PlayerSkillLanceHook(10), new PlayerSkillLanceHook(27),
            new PlayerSkillResonanceStringHook(10), new PlayerSkillResonanceStringHook(27),
            new PlayerSkillDragonPuppetHook(0), new PlayerSkillRepeatWindowHook(),
            .. Enumerable.Range(11, 17).Select(value => new PlayerSkillDragonPuppetHook((uint)value)),
            new PlayerSkillDragonStaffHook(30), new PlayerSkillDragonStaffHook(31), new PlayerSkillDragonStaffHook(32),
            new PlayerSkillCasterEffectHook(4, 8), new PlayerSkillCasterEffectHook(6, 128),
            new PlayerSkillStarballHook(33), new PlayerSkillStarballHook(34), new PlayerSkillStarballHook(35), new PlayerSkillStarballHook(36)])
            .GroupBy(hook => hook.Selector).ToDictionary(group => group.Key,
                group => (IReadOnlyList<IPlayerSkillProfessionHook>)Array.AsReadOnly(group.ToArray()));

    public bool TryPrepare(CharacterInitialProfile profile, ClientSpellVariableData? variables,
        bool furyOwnerQualified, out int furyDelta, out string? reason)
    {
        furyDelta = 0;
        reason = "current-skill-resource-selector-unavailable";
        if (variables is null) return false;
        if (variables.DefinitionSelectorRaw == 0 && variables.Variables.Count == 0)
        { reason = null; return true; }
        // All four current held vectors have an executor. The adapter below
        // separately qualifies every self-stage and release root; a populated
        // key0 or an additional key1 entry must never be silently omitted.
        if (PlayerSkillChargeVariables.IsComplete(variables)
            && (variables.WeaponClassMask == 0
                || (variables.WeaponClassMask & (profile.ClassMask | profile.SecondaryClassMask)) != 0))
        { reason = null; return true; }
        // Bounded keeping uses selector0/key0 for a duration. Timing consumes
        // it later; treating every populated vector as a resource hook rejects
        // the cast before the public keeping executor can run. Match the whole
        // mapped shape, retaining rejection of unrelated/extra parameters.
        if (variables.DefinitionSelectorRaw == 0 && (variables.DefinitionFlagsRaw & 0x1000000000UL) != 0
            && (variables.WeaponClassMask & (profile.ClassMask | profile.SecondaryClassMask)) != 0
            && variables.Variables.Count == 1 && variables.Variables.TryGetValue(0, out var maximum)
            && maximum.Count == 1 && maximum[0] is > 0 and <= short.MaxValue)
        { reason = null; return true; }
        // Selector numbers are shared by distinct current weapon families.
        // A complete class/variable shape selects a handler; the selector alone
        // must never grant one profession another profession's resource policy.
        if (!hooks.TryGetValue(variables.DefinitionSelectorRaw, out var candidates)) return false;
        var matched = false;
        foreach (var hook in candidates)
        {
            if (!hook.TryPrepare(profile, variables, furyOwnerQualified, out var delta)) continue;
            if (matched) { furyDelta = 0; reason = "current-skill-resource-family-ambiguous"; return false; }
            matched = true; furyDelta = delta;
        }
        if (!matched) return false;
        reason = null; return true;
    }
}
public sealed class PlayerSkillStarballHook(uint selector) : IPlayerSkillProfessionHook
{
    public uint Selector => selector;
    public bool TryPrepare(CharacterInitialProfile profile, ClientSpellVariableData variables, bool furyOwnerQualified, out int furyDelta)
    {
        furyDelta = 0;
        return (profile.ClassMask & 0x80000) != 0 && (selector == 33
            ? variables.Variables.Count == 1 && variables.Variables.TryGetValue(0, out var values)
                && values.Count == 1 && values[0] is >= 0 and <= 12
            : selector is 34 or 35 or 36 && variables.Variables.Count == 0);
    }
}
