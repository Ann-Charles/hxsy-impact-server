using System.Text.Json.Serialization;

namespace Impact.Server.Domain;

// Two independent earned budgets, six allocations; remaining is derived, never a second ledger.
public sealed record PlayerStatPoints(int EarnedAttack = 0, int EarnedDefence = 0,
    ushort Damage = 0, ushort Critical = 0, ushort Speed = 0,
    ushort Hp = 0, ushort Defence = 0, ushort Dodge = 0)
{
    [JsonIgnore] public int AttackUsed => Damage + Critical + Speed;
    [JsonIgnore] public int DefenceUsed => Hp + Defence + Dodge;
    [JsonIgnore] public int AttackRemaining => EarnedAttack - AttackUsed;
    [JsonIgnore] public int DefenceRemaining => EarnedDefence - DefenceUsed;

    public void Validate()
    {
        if (EarnedAttack is < 0 or > short.MaxValue || EarnedDefence is < 0 or > short.MaxValue
            || Damage > 99 || Critical > 99 || Speed > 99 || Hp > 99 || Defence > 99 || Dodge > 99
            || AttackRemaining < 0 || DefenceRemaining < 0)
            throw new InvalidDataException("stat-points-invalid-budget-or-allocation");
    }

    public PlayerStatPoints Reconcile(int attack, int defence, bool administrative = false)
    {
        var result = this with { EarnedAttack = attack, EarnedDefence = defence };
        // Explicit GM decrease policy: only reset a side whose allocation exceeds its new budget.
        if (administrative && result.AttackRemaining < 0) result = result.Reset(0);
        if (administrative && result.DefenceRemaining < 0) result = result.Reset(1);
        result.Validate();
        return result;
    }

    public PlayerStatPoints Allocate(byte side, byte first, byte second, byte third)
    {
        Validate();
        if (side > 1 || first + second + third == 0)
            throw new InvalidDataException("stat-points-invalid-allocation-request");
        var result = side == 0
            ? this with { Damage = checked((ushort)(Damage + first)), Critical = checked((ushort)(Critical + second)), Speed = checked((ushort)(Speed + third)) }
            : this with { Hp = checked((ushort)(Hp + first)), Defence = checked((ushort)(Defence + second)), Dodge = checked((ushort)(Dodge + third)) };
        result.Validate();
        return result;
    }

    public PlayerStatPoints Reset(byte side) => side switch
    {
        0 => this with { Damage = 0, Critical = 0, Speed = 0 },
        1 => this with { Hp = 0, Defence = 0, Dodge = 0 },
        _ => throw new InvalidDataException("stat-points-invalid-side")
    };
}
