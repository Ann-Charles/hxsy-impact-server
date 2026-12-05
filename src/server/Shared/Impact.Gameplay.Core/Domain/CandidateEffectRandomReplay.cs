namespace Impact.Server.Domain;

// One pending scene cut retains its random decisions while an actual effect
// participant is reserved. Requalification reads current HP/effects without
// drawing another outcome on every scheduler tick.
internal sealed class CandidateEffectRandomReplay
{
    private sealed class Recipient
    {
        internal readonly List<(int Bound, int Value)> Decisions = [];
        internal int Cursor;
    }
    private readonly Dictionary<CombatEffectEntity, Recipient> recipients = [];
    private CombatEffectEntity selected;
    private int count;
    internal void BeginAttempt()
    { selected = default; foreach (var recipient in recipients.Values) recipient.Cursor = 0; }
    internal void SelectRecipient(CombatEffectEntity recipient) => selected = recipient;
    internal int Next(int bound, Func<int, int> draw)
    {
        if (!recipients.TryGetValue(selected, out var recipient)) recipients.Add(selected, recipient = new());
        if (recipient.Cursor < recipient.Decisions.Count)
        {
            var retained = recipient.Decisions[recipient.Cursor++];
            if (retained.Bound != bound) throw new InvalidDataException("effect-deferred-random-domain-changed");
            return retained.Value;
        }
        if (count >= 4096) throw new InvalidDataException("effect-deferred-random-budget-exceeded");
        var value = draw(bound);
        if (value < 0 || value >= bound) throw new InvalidDataException("effect-random-provider-outside-domain");
        recipient.Decisions.Add((bound, value)); recipient.Cursor++; count++;
        return value;
    }
}
