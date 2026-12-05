namespace Impact.Server.Domain;

/// <summary>
/// A lease-local V15 candidate effect owner. SharedScene calls every method
/// under its existing gate and performs the emitted HP/attribute/packet work.
/// Definitions and known effect state are supplied explicitly by the current
/// canonical catalog and common effect owner.
/// </summary>
public sealed class CandidatePlayerFuryResources
{
    private readonly CandidateFuryState state;
    private readonly CurrentFuryDefinition definition;
    private CurrentFuryTierDefinition? activeTier;
    private TimeSpan? nextPeriodicAt;
    private readonly Dictionary<uint, TimeSpan> transitionCooldowns = new();
    private bool executingHit;
    private Guid? lastTriggeredAction;

    public CandidatePlayerFuryResources(CurrentFuryDefinition definition, CandidateFuryPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(policy);
        if (definition.Tiers.Count != 4 || !definition.Tiers.Select(tier => tier.EffectId)
                .SequenceEqual(policy.TierEffectIds))
            throw new ArgumentException("The Fury policy must use the current canonical family in tier order.");
        this.definition = definition;
        state = new(policy);
    }

    public int Value => state.Value;
    public float ActiveAttackPercent => activeTier?.AttackPercent ?? 0;
    public CandidateFuryReceivedRates? ReceivedRates => activeTier?.ReceivedRates;
    public uint? ActiveTierEffectId => activeTier?.EffectId;
    public TimeSpan? NextTickAt => state.NextTickAt;

    // Resolving known absence is real pre-execution qualification, not a
    // guessed omission of any child macro (including Impact's extra 7004).
    public bool TryQualifyKnownSelf(SceneKnownEnchantState self, out string? reason)
    {
        foreach (var tier in definition.Tiers)
        {
            if (!tier.PeriodicSelf.Condition.TryEvaluate(self, out var satisfied))
            {
                reason = "unknown-self-enchant-state";
                return false;
            }
            if (satisfied)
            {
                reason = "fury-periodic-child-condition-satisfied-needs-full-child-consumer";
                return false;
            }
        }
        reason = null;
        return true;
    }

    public CandidateFuryResourceUpdate OnCast(int delta, TimeSpan actualNow) =>
        Update(state.OnCast(delta, actualNow), Array.Empty<CandidateFuryEffectCommand>(), Array.Empty<uint>());

    public bool TryTick(TimeSpan actualNow, SceneKnownEnchantState self,
        out CandidateFuryResourceUpdate? update, out string? reason, int actorDecayOverride = 0)
    {
        update = null;
        if (!TryQualifyKnownSelf(self, out reason)) return false;
        var suppressed = new List<uint>();
        if (activeTier is { } periodicTier && nextPeriodicAt is { } periodicDue && actualNow >= periodicDue)
        {
            // AF7090 actually attempts the self child. Its start condition
            // fails before registration, once/periodic execution, or visuals.
            suppressed.Add(periodicTier.PeriodicSelf.ChildEffectId);
            nextPeriodicAt = actualNow + TimeSpan.FromMilliseconds(periodicTier.PeriodTenths * 100L);
        }
        var present = activeTier is null ? new HashSet<uint>() : new HashSet<uint> { activeTier.EffectId };
        var transition = state.Tick(actualNow, present, actorDecayOverride);
        if (transition is null && suppressed.Count == 0) return true;
        var commands = new List<CandidateFuryEffectCommand>();
        if (transition?.RemoveTierEffectId is { } remove && activeTier?.EffectId == remove)
        {
            commands.Add(new(remove, false));
            activeTier = null;
            nextPeriodicAt = null;
        }
        if (transition?.AddTierEffectId is { } add)
        {
            var selected = definition.Tiers.Single(tier => tier.EffectId == add);
            // B52290 same conflict group/priority/level replaces the old
            // instance before applying the new one. Current official captures
            // independently show remove-old then add-new for this family.
            if (activeTier is { } previous)
                commands.Add(new(previous.EffectId, false));
            activeTier = selected;
            nextPeriodicAt = actualNow + TimeSpan.FromMilliseconds(selected.PeriodTenths * 100L);
            commands.Add(new(add, true));
        }
        update = transition is null
            ? new(Value, false, commands.AsReadOnly(), suppressed.AsReadOnly(), ActiveAttackPercent, ReceivedRates, NextTickAt)
            : Update(transition, commands.AsReadOnly(), suppressed.AsReadOnly());
        return true;
    }

    // The callback includes the entire area target scan and effect HP commits.
    // It must remain inside this guard: CEnchantMgr.OnAttack B50E70 suppresses
    // nested same-source triggers while the outer batch runs. Event type1 also
    // inserts its instance into the action's already-triggered set. The shared
    // planner supplies one action token for all slices, including a miss.
    public bool ExecuteOutgoingAttack(Guid actionToken, TimeSpan actualNow,
        ICandidateOrdinaryMeleeRandom random, Func<CandidateFuryAreaDamageRequest, bool> execute)
    {
        ArgumentNullException.ThrowIfNull(execute);
        var prepared = PrepareOutgoingAttack(actionToken, actualNow, random);
        return prepared is not null && CommitOutgoingAttack(prepared, execute);
    }

    // Probability is fixed without publishing a trigger/cooldown or changing
    // the effect owner. The retained Map action installs this exact proposal.
    public CandidateFuryAttackPreparation? PrepareOutgoingAttack(Guid actionToken, TimeSpan actualNow,
        ICandidateOrdinaryMeleeRandom random)
    {
        ArgumentNullException.ThrowIfNull(random);
        if (actionToken == Guid.Empty) throw new ArgumentException("A native attack action token is required.", nameof(actionToken));
        if (executingHit || lastTriggeredAction == actionToken
            || activeTier is not { OnAttack: { } hit } tier) return null;
        if (transitionCooldowns.TryGetValue(tier.EffectId, out var due) && actualNow < due) return null;
        var roll = random.Next(100);
        if (roll is < 0 or >= 100) throw new InvalidOperationException("Out-of-bound Fury probability roll.");
        return roll >= hit.ProbabilityPercent ? null : new(actionToken, actualNow, new(tier.EffectId, hit));
    }

    public bool CommitOutgoingAttack(CandidateFuryAttackPreparation prepared,
        Func<CandidateFuryAreaDamageRequest, bool> execute)
    {
        ArgumentNullException.ThrowIfNull(prepared); ArgumentNullException.ThrowIfNull(execute);
        var hit = prepared.Request.Definition;
        if (executingHit || lastTriggeredAction == prepared.ActionToken || activeTier is not { } tier
            || tier.EffectId != prepared.Request.SourceTierEffectId || tier.OnAttack != hit)
            throw new InvalidDataException("Fury fixed outgoing proposal changed before installation.");
        executingHit = true;
        try
        {
            var success = execute(prepared.Request);
            if (success) lastTriggeredAction = prepared.ActionToken;
            if (success && hit.TransitionCooldownTenths > 0)
                transitionCooldowns[prepared.Request.SourceTierEffectId] = prepared.PreparedAt + TimeSpan.FromMilliseconds(hit.TransitionCooldownTenths * 100L);
            return success;
        }
        finally { executingHit = false; }
    }

    public CandidateFuryResourceUpdate Reset()
    {
        var transition = state.Reset();
        var commands = activeTier is null ? Array.Empty<CandidateFuryEffectCommand>() :
            new[] { new CandidateFuryEffectCommand(activeTier.EffectId, false) };
        activeTier = null;
        nextPeriodicAt = null;
        transitionCooldowns.Clear();
        lastTriggeredAction = null;
        executingHit = false;
        return Update(transition, commands, Array.Empty<uint>());
    }

    private CandidateFuryResourceUpdate Update(CandidateFuryTransition transition,
        IReadOnlyList<CandidateFuryEffectCommand> commands, IReadOnlyList<uint> suppressed) =>
        new(transition.CurrentValue, transition.NotifyCurrentValue, commands, suppressed,
            ActiveAttackPercent, ReceivedRates, transition.NextTickAt);
}

public sealed record CandidateFuryAttackPreparation(Guid ActionToken, TimeSpan PreparedAt,
    CandidateFuryAreaDamageRequest Request);
