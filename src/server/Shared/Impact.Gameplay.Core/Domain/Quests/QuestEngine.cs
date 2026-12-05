namespace Impact.Server.Domain.Quests;

public sealed record QuestProgress(uint MissionId, QuestStatus Status, long Revision);
public enum QuestOperation { Accept, Refresh, TurnIn }

public sealed class QuestPlan
{
    public QuestContext Context { get; }
    public uint MissionId { get; }
    public QuestOperation Operation { get; }
    public QuestProgress? Expected { get; }
    public QuestStatus Next { get; }
    public IReadOnlyList<QuestEffect> Effects { get; }

    internal QuestPlan(QuestContext context, uint missionId, QuestOperation operation,
        QuestProgress? expected, QuestStatus next, IReadOnlyList<QuestEffect> effects) =>
        (Context, MissionId, Operation, Expected, Next, Effects) = (context, missionId, operation, expected, next, effects);
}

public sealed record QuestPlanResult(QuestPlan? Plan, IReadOnlyList<QuestDiagnostic> Diagnostics, string? Rejection)
{
    public bool Success => Plan is not null;
}

public sealed class QuestEngine(QuestRules rules)
{
    // This AND policy and one-shot lifecycle are local policies, not a recovered universal client enum.
    // Instruction handlers must validate their own nested list/alternative semantics.
    public QuestPlanResult Plan(QuestDefinition definition, QuestContext context, QuestProgress? progress, QuestOperation operation)
    {
        if (context.AccountId <= 0 || context.CharacterId <= 0)
            throw new ArgumentOutOfRangeException(nameof(context));
        if (progress is not null && (progress.MissionId != definition.Id || progress.Revision <= 0))
            throw new InvalidDataException("Progress identity/revision differs.");
        if (context.Native is { } native && native.MissionId != definition.Id)
            throw new InvalidDataException("Native facts belong to another mission.");
        var diagnostics = rules.Check(definition);
        if (diagnostics.Count != 0) return new(null, diagnostics, "Unsupported or malformed mission.");
        switch (operation)
        {
            case QuestOperation.Accept:
                if (context.Native?.DisabledMissions.Contains(definition.Id) == true) return Reject("Mission branch is disabled.");
                if (progress is not null) return Reject("Mission already accepted or completed.");
                if (!rules.Evaluate(definition, QuestPhase.AcceptCondition, context)) return Reject("Prerequisites not met.");
                return Success(QuestStatus.Active, [.. rules.Plan(definition, QuestPhase.AcceptAction, context),
                    .. rules.PlanAcceptance(definition, context)]);
            case QuestOperation.Refresh:
                if (progress?.Status is not (QuestStatus.Active or QuestStatus.Ready)) return Reject("No active mission to refresh.");
                return Success(rules.Evaluate(definition, QuestPhase.Objective, context) ? QuestStatus.Ready : QuestStatus.Active, []);
            case QuestOperation.TurnIn:
                if (progress?.Status != QuestStatus.Ready) return Reject("Mission is not ready for delivery.");
                if (!rules.Evaluate(definition, QuestPhase.Objective, context)) return Reject("Goals no longer met.");
                // Reclaimed slots can receive this settlement's rewards;
                // cleanup must not take newly awarded identical templates.
                return Success(QuestStatus.Completed, [.. rules.PlanCompletion(definition, context),
                    .. rules.Plan(definition, QuestPhase.RewardAction, context),
                    .. definition.FeatureRewards.Select(feature => new QuestEffect(QuestNativeEffects.UnlockFeature, [feature]))]);
            default:
                throw new ArgumentOutOfRangeException(nameof(operation));
        }

        QuestPlanResult Reject(string reason) => new(null, [], reason);
        QuestPlanResult Success(QuestStatus next, IReadOnlyList<QuestEffect> effects) =>
            new(new QuestPlan(context, definition.Id, operation, progress, next, effects), [], null);
    }

    // Called inside the acceptance transaction AFTER all acceptance effects, using fresh facts.
    // A failed fact read or goal evaluation must roll back the acceptance effects as well.
    public QuestPlan FinalizeAcceptance(QuestDefinition definition, QuestContext context, QuestPlan acceptance)
    {
        if (acceptance.Operation != QuestOperation.Accept || acceptance.MissionId != definition.Id
            || acceptance.Context.AccountId != context.AccountId || acceptance.Context.CharacterId != context.CharacterId
            || context.Native is { } native && native.MissionId != definition.Id)
            throw new InvalidDataException("Acceptance identity differs.");
        return new(context, definition.Id, QuestOperation.Accept, acceptance.Expected,
            rules.Evaluate(definition, QuestPhase.Objective, context) ? QuestStatus.Ready : QuestStatus.Active, acceptance.Effects);
    }
}
