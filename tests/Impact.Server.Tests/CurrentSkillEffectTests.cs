using Impact.Server.Domain;

public static class CurrentSkillEffectTests
{
    public static Task Run()
    {
        var condition = new CandidateEnchantStackCondition(51545, 1, 1, true, false);
        Assert(condition.TryEvaluate(SceneKnownEnchantState.KnownEmpty, out var absent) && !absent,
            "Known absence must suppress the entire child before registration.");
        Assert(!condition.TryEvaluate(new(false, new Dictionary<uint, ushort>()), out _),
            "Unknown enchant state must not become known absence.");
        Assert(condition.TryEvaluate(new(true, new Dictionary<uint, ushort> { [51545] = 1 }), out var present) && present,
            "An actual matching stack must require the real child consumer.");
        Assert(condition.TryEvaluate(new(true, new Dictionary<uint, ushort> { [51545] = 2 }), out var different) && !different,
            "The native upper bound is part of the predicate.");
        var casterCondition = condition with { SubjectCaster = true };
        var unknown = new SceneKnownEnchantState(false, new Dictionary<uint, ushort>());
        var presentState = new SceneKnownEnchantState(true, new Dictionary<uint, ushort> { [51545] = 1 });
        Assert(!casterCondition.TryEvaluate(presentState, out _)
            && casterCondition.TryEvaluate(unknown, presentState, out var casterPresent) && casterPresent
            && casterCondition.TryEvaluate(presentState, SceneKnownEnchantState.KnownEmpty, out var casterAbsent) && !casterAbsent
            && !casterCondition.TryEvaluate(SceneKnownEnchantState.KnownEmpty, unknown, out _),
            "Caster predicates must use only the complete caster owner, without borrowing target state.");
        var absentCondition = condition with { RequirePresent = false };
        Assert(absentCondition.TryEvaluate(SceneKnownEnchantState.KnownEmpty, out var absentSatisfied) && absentSatisfied
            && absentCondition.TryEvaluate(presentState, out var presentSatisfied) && !presentSatisfied,
            "The negative stack predicate lost its native inversion.");
        return CurrentBiologyAttributeTests.Run();
    }

    private static void Assert(bool valid, string message)
    {
        if (!valid) throw new InvalidOperationException(message);
    }
}
