namespace Impact.Server.Domain.Quests;

// Handlers consume an authoritative snapshot from the owning session/transaction.
// Raw client claims must never be used as facts such as kills or inventory ownership.
public sealed record QuestContext(long AccountId, long CharacterId, IReadOnlyDictionary<string, long> Facts)
{
    public QuestNativeFacts? Native { get; init; }
}
public sealed record QuestEffect(string Kind, IReadOnlyList<string> Arguments);
public sealed record QuestDiagnostic(QuestPhase Phase, int Slot, string Name, string Reason);

public sealed class QuestRuleHandler
{
    public required Func<QuestInstruction, string?> Validate { get; init; }
    public Func<QuestDefinition, QuestInstruction, string?>? ValidateDefinition { get; init; }
    public Func<QuestInstruction, QuestContext, bool>? Evaluate { get; init; }
    public Func<QuestInstruction, QuestContext, IReadOnlyList<QuestEffect>>? PlanEffects { get; init; }
    public Func<QuestInstruction, QuestContext, IReadOnlyList<QuestEffect>>? PlanCompletionEffects { get; init; }
    public Func<QuestInstruction, QuestContext, IReadOnlyList<QuestEffect>>? PlanAcceptanceEffects { get; init; }
}

public sealed class QuestRules
{
    private readonly Dictionary<(QuestPhase, string), QuestRuleHandler> handlers = [];

    public void Register(QuestPhase phase, string name, QuestRuleHandler handler)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(handler);
        if (phase is QuestPhase.AcceptCondition or QuestPhase.Objective ? handler.Evaluate is null : handler.PlanEffects is null)
            throw new ArgumentException("Handler must implement the matching phase.");
        handlers.Add((phase, name), handler);
    }

    public IReadOnlyList<QuestDiagnostic> Check(QuestDefinition definition)
    {
        var errors = new List<QuestDiagnostic>();
        foreach (var phase in Enum.GetValues<QuestPhase>())
        {
            if (!definition.Scripts.TryGetValue(phase, out var script))
            {
                errors.Add(new(phase, -1, "", "Missing phase."));
                continue;
            }
            CheckScript(phase, script);
        }
        CheckScript(QuestPhase.RewardAction, definition.CompletionItemCleanup);
        return errors.AsReadOnly();

        void CheckScript(QuestPhase phase, QuestScript script)
        {
            if (script.Error is not null) errors.Add(new(phase, -1, "", script.Error));
            else if (phase == QuestPhase.Objective && script.Instructions.Count == 0)
                errors.Add(new(phase, -1, "", "Empty goals require an explicit completion policy."));
            foreach (var instruction in script.Instructions)
            {
                if (!handlers.TryGetValue((phase, instruction.Name), out var handler))
                    errors.Add(new(phase, instruction.Slot, instruction.Name, "Unverified/unsupported macro."));
                else if (handler.Validate(instruction) is { } error)
                    errors.Add(new(phase, instruction.Slot, instruction.Name, error));
                else if (handler.ValidateDefinition?.Invoke(definition, instruction) is { } definitionError)
                    errors.Add(new(phase, instruction.Slot, instruction.Name, definitionError));
            }
        }
    }

    internal bool Evaluate(QuestDefinition definition, QuestPhase phase, QuestContext context) =>
        (phase == QuestPhase.Objective ? QuestNativeRules.RegisteredObjectives(definition) : definition.Scripts[phase].Instructions)
            .All(instruction => handlers[(phase, instruction.Name)].Evaluate!(instruction, context));

    internal IReadOnlyList<QuestEffect> Plan(QuestDefinition definition, QuestPhase phase, QuestContext context) =>
        definition.Scripts[phase].Instructions.SelectMany(instruction => handlers[(phase, instruction.Name)].PlanEffects!(instruction, context))
            .Select(effect => new QuestEffect(effect.Kind, Array.AsReadOnly(effect.Arguments.ToArray()))).ToList().AsReadOnly();

    internal IReadOnlyList<QuestEffect> PlanCompletion(QuestDefinition definition, QuestContext context) =>
        QuestNativeRules.RegisteredObjectives(definition)
            .SelectMany(instruction => handlers[(QuestPhase.Objective, instruction.Name)].PlanCompletionEffects?.Invoke(instruction, context) ?? [])
            .Concat(PlanItemCleanup(definition, context))
            .Select(effect => new QuestEffect(effect.Kind, Array.AsReadOnly(effect.Arguments.ToArray()))).ToList().AsReadOnly();
    internal IReadOnlyList<QuestEffect> PlanItemCleanup(QuestDefinition definition, QuestContext context) =>
        definition.CompletionItemCleanup.Instructions.SelectMany(instruction =>
            handlers[(QuestPhase.RewardAction, instruction.Name)].PlanEffects!(instruction, context)).ToArray();
    internal IReadOnlyList<QuestEffect> PlanAcceptance(QuestDefinition definition, QuestContext context) =>
        definition.Scripts[QuestPhase.Objective].Instructions
            .SelectMany(i => handlers[(QuestPhase.Objective, i.Name)].PlanAcceptanceEffects?.Invoke(i, context) ?? [])
            .Select(e => new QuestEffect(e.Kind, Array.AsReadOnly(e.Arguments.ToArray()))).ToList().AsReadOnly();
}
