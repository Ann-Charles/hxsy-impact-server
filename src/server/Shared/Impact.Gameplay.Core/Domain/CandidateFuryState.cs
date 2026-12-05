namespace Impact.Server.Domain;

public sealed class CandidateFuryPolicy
{
    public int DecayPerTick { get; }
    public IReadOnlyList<uint> TierEffectIds { get; }
    public string DecayEvidence { get; }
    public string TierEvidence { get; }

    public CandidateFuryPolicy(int decayPerTick, IReadOnlyList<uint> tierEffectIds,
        string decayEvidence, string tierEvidence)
    {
        if (decayPerTick is < 0 or > short.MaxValue || tierEffectIds.Count != 4
            || tierEffectIds.Any(id => id == 0) || tierEffectIds.Distinct().Count() != 4
            || string.IsNullOrWhiteSpace(decayEvidence) || string.IsNullOrWhiteSpace(tierEvidence))
            throw new ArgumentException("Fury requires an evidenced decay and four distinct current tier effects.");
        DecayPerTick = decayPerTick;
        TierEffectIds = Array.AsReadOnly(tierEffectIds.ToArray());
        DecayEvidence = decayEvidence;
        TierEvidence = tierEvidence;
    }
}

public sealed record CandidateFuryTransition(int PreviousValue, int CurrentValue,
    bool NotifyCurrentValue, TimeSpan? NextTickAt, uint? AddTierEffectId = null,
    uint? RemoveTierEffectId = null)
{
    public bool ValueChanged => PreviousValue != CurrentValue;
}

// V15 algorithm candidate, keyed by the caller's current player lease. No IDA
// offsets, protocol IDs, actor IDs or unknown current effect IDs live here.
// SharedScene owns the synchronization and applies tier commands to its common
// effect consumer; this object owns only the fury value and one timer deadline.
public sealed class CandidateFuryState(CandidateFuryPolicy policy)
{
    public const int Maximum = 100;
    public static readonly TimeSpan TickDelay = TimeSpan.FromSeconds(1);
    public CandidateFuryPolicy Policy { get; } = policy ?? throw new ArgumentNullException(nameof(policy));
    public int Value { get; private set; }
    public TimeSpan? NextTickAt { get; private set; }

    // Called after successful CastTest, before downstream impact. An existing
    // fury timer does not block another cast or move its existing deadline.
    // GetFury adds the signed key0 first value and clips only the upper bound.
    public CandidateFuryTransition OnCast(int delta, TimeSpan actualNow)
    {
        var previous = Value;
        var sum = checked((long)Value + delta);
        Value = sum > 99 ? Maximum : checked((int)sum);
        NextTickAt ??= actualNow + TickDelay;
        // Ordinary increases become visible through the timer notification.
        // The cap branch publishes immediately; repeated unchanged100 is
        // suppressed as the local notification policy, without rejecting cast.
        return new(previous, Value, sum > 99 && previous != Value, NextTickAt);
    }

    // One actual execution, even if the scheduler was late. The next event is
    // actualNow+1s rather than replaying every missed wall-clock interval.
    // Ordering follows FuryTime: tier based on pre-decay value, then decay.
    public CandidateFuryTransition? Tick(TimeSpan actualNow, IReadOnlySet<uint> presentEffectIds,
        int actorDecayOverride = 0)
    {
        ArgumentNullException.ThrowIfNull(presentEffectIds);
        if (NextTickAt is not { } due || actualNow < due) return null;
        var previous = Value;
        uint? add = null;
        uint? remove = null;
        if (unchecked((uint)previous) <= 20)
        {
            var first = Policy.TierEffectIds[0];
            if (presentEffectIds.Contains(first)) remove = first;
        }
        else if (previous is >= 21 and <= Maximum)
        {
            var tier = (previous - 21) / 20;
            var selected = Policy.TierEffectIds[tier];
            if (!presentEffectIds.Contains(selected)) add = selected;
        }
        if (unchecked((short)previous) > 0)
        {
            // The V15 actor EF override has priority; zero selects the formula
            // default (native signed16). The current EF mapping is the caller's
            // responsibility, not an invented stat field in this component.
            var decay = actorDecayOverride != 0 ? actorDecayOverride : unchecked((short)Policy.DecayPerTick);
            Value = checked((int)Math.Max(0L, (long)Value - decay));
        }
        NextTickAt = actualNow + TickDelay;
        return new(previous, Value, previous != Value, NextTickAt, add, remove);
    }

    // Local lifecycle policy for death/new lease. Common effect lifecycle owns
    // the removal of its tier instances; this does not persist account state.
    public CandidateFuryTransition Reset()
    {
        var previous = Value;
        Value = 0;
        NextTickAt = null;
        return new(previous, 0, previous != 0, null);
    }
}
