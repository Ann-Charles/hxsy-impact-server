namespace Impact.Server.Domain;

// Independent draft. It reads actual supplied incarnations/positions, never
// creates actors or infers historical movement from a later position.
public sealed record CandidateOrbitTarget(CombatEffectEntity Entity, ScenePoint Position, float BodyRadius);
public sealed record CandidateOrbitContact(int Orb, int Lap, CombatEffectEntity Target, double AtSeconds);

public sealed class CandidateOrbitContactPlan
{
    private readonly CandidateOrbitSkillPattern pattern;
    private readonly ScenePoint center, direction;
    private readonly Dictionary<(int Orb, CombatEffectEntity Target), double> last = [];
    private readonly HashSet<(int Orb, int Lap, CombatEffectEntity Target)> completed = [];
    private readonly Queue<CandidateOrbitContact> pending = [];
    private double scannedThrough;
    public CandidateOrbitContact? Pending => pending.TryPeek(out var value) ? value : null;
    public bool HasPending => pending.Count != 0;

    public CandidateOrbitContactPlan(CandidateOrbitSkillPattern pattern, ScenePoint center, ScenePoint direction)
    {
        CandidateOrbitSkillGeometry.Validate(pattern);
        _ = CandidateOrbitSkillGeometry.Position(pattern, center, direction, 0, 0);
        this.pattern = pattern; this.center = center; this.direction = direction;
    }

    public void Capture(double untilSeconds, IReadOnlyList<CandidateOrbitTarget> targets)
    {
        if (HasPending) throw new InvalidOperationException("A captured orbit contact must settle before scanning a new frame.");
        if (targets.Count > 128 || targets.Select(target => target.Entity).Distinct().Count() != targets.Count)
            throw new InvalidDataException("orbit-contact-exact-recipient-budget-or-duplicate");
        var contacts = new List<CandidateOrbitContact>();
        var capturedLast = new Dictionary<(int Orb, CombatEffectEntity Target), double>();
        foreach (var sweep in CandidateOrbitSkillGeometry.Sweeps(pattern, scannedThrough, untilSeconds))
            for (var orb = 0; orb < pattern.OrbCount; orb++)
                foreach (var target in targets)
                {
                    if (completed.Contains((orb, sweep.Lap, target.Entity))) continue;
                    var from = sweep.FromSeconds;
                    if (last.TryGetValue((orb, target.Entity), out var previous))
                        from = Math.Max(from, previous + pattern.PeriodSeconds);
                    // A whole-period repeat may be proposed in a slow frame.
                    // A separate pending queue never rerolls a failed cut.
                    if (capturedLast.TryGetValue((orb, target.Entity), out var inFramePrevious))
                        from = Math.Max(from, inFramePrevious + pattern.PeriodSeconds);
                    if (from > sweep.ToSeconds) continue;
                    if (CandidateOrbitSkillGeometry.TryFirstContact(pattern, center, direction, orb,
                        target.Position, target.BodyRadius, sweep with { FromSeconds = from }, out var at))
                    {
                        if (contacts.Count >= 4096) throw new InvalidDataException("orbit-contact-frame-budget-exceeded");
                        contacts.Add(new(orb, sweep.Lap, target.Entity, at));
                        capturedLast[(orb, target.Entity)] = at;
                    }
                }
        foreach (var contact in contacts.OrderBy(contact => contact.AtSeconds).ThenBy(contact => contact.Orb)
            .ThenBy(contact => contact.Lap).ThenBy(contact => contact.Target.ActorId).ThenBy(contact => contact.Target.Incarnation))
            pending.Enqueue(contact);
        scannedThrough = untilSeconds;
    }

    // The scene owns its retained proposal/reservations. Calling this method
    // before that proposal actually commits is an error in its integration.
    public void SettleCommitted(CandidateOrbitContact expected)
    {
        if (!ReferenceEquals(Pending, expected))
            throw new InvalidDataException("orbit-contact-replaced-original-pending-cut");
        if (!completed.Add((expected.Orb, expected.Lap, expected.Target)))
            throw new InvalidDataException("orbit-contact-duplicate-committed-cut");
        last[(expected.Orb, expected.Target)] = expected.AtSeconds;
        pending.Dequeue();
    }

    public void DiscardUnavailable(CandidateOrbitContact expected)
    {
        if (!ReferenceEquals(Pending, expected))
            throw new InvalidDataException("orbit-contact-replaced-unavailable-incarnation");
        pending.Dequeue();
    }
}
