namespace Impact.Server.Domain;

// Current .58 bit45 is a candidate force-back mapping: both current player
// descriptions that explicitly promise a back hit carry it. A C_ definition
// need not have a client-side decision consumer; current server S_ data is not
// available. This is an adopted mapping, not proof of the official algorithm.
// V15 uses another bit (54); never read that old bit from current definitions.
public static class CandidateBackAttack
{
    public const ulong CurrentForceBackFlag = 1UL << 45;

    public static bool Qualify(CurrentTargetedSkillDefinition spell, ScenePoint caster,
        ScenePoint target, ScenePoint targetForward)
    {
        if (spell.Kind != 2) return false;
        if ((spell.DefinitionFlags & CurrentForceBackFlag) != 0) return true;
        var dx = caster.X - target.X; var dy = caster.Y - target.Y;
        var length = Math.Sqrt((double)dx * dx + (double)dy * dy);
        var forwardLength = Math.Sqrt((double)targetForward.X * targetForward.X + (double)targetForward.Y * targetForward.Y);
        if (length == 0 || forwardLength == 0) return false;
        // V15 IsTargetFaceBack 9C6CC0: strict +/-1.256636 radians.
        var rearCosine = -(dx * (double)targetForward.X + dy * (double)targetForward.Y) / (length * forwardLength);
        return rearCosine > Math.Cos(1.256636);
    }

    // V15 AA346B/AA34B3 -> qword1121A00 = 1.5, cvttsd2si.
    // A candidate business coefficient, not an Impact protocol/parameter fact.
    public static int Apply(int damage, bool backAttack) => backAttack && damage > 0
        ? checked((int)(damage * 1.5d)) : damage;
}
