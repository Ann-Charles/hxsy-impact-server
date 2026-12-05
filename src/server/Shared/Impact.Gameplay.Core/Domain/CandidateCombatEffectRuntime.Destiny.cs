namespace Impact.Server.Domain;

public sealed record CandidateStarballCast(uint Selector, int Gain, int Points, int BaseDurationTenths);

public sealed partial class CandidateCombatEffectRuntime
{
    internal const uint StarballClassMask = 0x80000;
    internal const int MaximumDestiny = 12; // Current C_Spell selector33 tooltips and PlanetaryWnd.

    internal bool CanCastStarball(CombatEffectEntity entity, CandidateStarballCast cast, TimeSpan now)
        => owners.TryGetValue(entity, out var owner) && (owner.ProfessionMask & StarballClassMask) != 0
            && !IsOwnerReserved(entity) && (cast.Selector is 33 or 34
                || cast.Selector is 35 or 36 && owner.DestinyBlockedUntil <= now
                    && cast.Points > 0 && cast.Points == owner.DestinyPoints && cast.BaseDurationTenths > 0);

    internal void CommitStarballCast(CombatEffectEntity entity, CandidateStarballCast cast, TimeSpan now)
    {
        RequireNoBatchCommit();
        if (!CanCastStarball(entity, cast, now)) throw new InvalidDataException("starball-cast-resource-stale");
        var next = owners[entity].Fork();
        if (cast.Selector == 33 && next.DestinyBlockedUntil <= now)
            next.DestinyPoints = Math.Clamp(checked(next.DestinyPoints + cast.Gain), 0, MaximumDestiny);
        else if (cast.Selector is 35 or 36)
        {
            next.DestinyPoints = 0;
            next.DestinyBlockedUntil = now + TimeSpan.FromMilliseconds(checked(cast.BaseDurationTenths * 200L));
        }
        PublishOwner(entity, next); revision++;
    }

    internal CandidateEffectBatchProposal PrepareStarballBatch(IEnumerable<CandidateCombatEffectApplication> applications,
        TimeSpan now, CombatEffectEntity entity, CandidateStarballCast cast,
        IReadOnlyList<CandidateCombatEffectApplication>? selfAttributes = null)
        => PrepareBatchCore(applications, now, work =>
        {
            if (!work.Owners.TryGetValue(entity, out var owner) || (owner.ProfessionMask & StarballClassMask) == 0
                || cast.Selector is not (35 or 36) || cast.Points <= 0 || owner.DestinyPoints < cast.Points
                || owner.DestinyBlockedUntil > now) throw new Gap("starball-release-resource-unavailable");
            owner = work.Write(entity);
            owner.DestinyPoints -= cast.Points;
            owner.DestinyBlockedUntil = now + TimeSpan.FromMilliseconds(checked(cast.BaseDurationTenths * 200L));
        }, selfAttributes);

    private void AdvanceDestiny(Owner owner, TimeSpan now)
    {
        if ((owner.ProfessionMask & StarballClassMask) == 0 || owner.DestinyPeriodTenths <= 0
            || owner.DestinyGain <= 0 || owner.NextDestinyAt > now) return;
        var period = TimeSpan.FromMilliseconds(owner.DestinyPeriodTenths * 100L);
        var steps = checked((long)((now - owner.NextDestinyAt).Ticks / period.Ticks) + 1);
        // Suppressed time never becomes a burst of queued resource gains.
        if (owner.DestinyBlockedUntil <= now)
        {
            var eligibleStart = owner.NextDestinyAt > owner.DestinyBlockedUntil ? owner.NextDestinyAt : owner.DestinyBlockedUntil;
            var eligible = eligibleStart <= now ? (now - eligibleStart).Ticks / period.Ticks + 1 : 0;
            owner.DestinyPoints = (int)Math.Min(MaximumDestiny, owner.DestinyPoints + Math.Min(MaximumDestiny, eligible) * owner.DestinyGain);
        }
        owner.NextDestinyAt += TimeSpan.FromTicks(checked(steps * period.Ticks));
    }

    private (int Gain, int Period) DestinyPassive(PlayerBattleAttributeSnapshot? attributes)
    {
        var sources = attributes?.Channels.GetValueOrDefault("profession.destiny-period-gain")?.Sources ?? [];
        var gain = checked((int)sources.Sum(c => c.Value));
        var periods = sources.Where(c => c.Value != 0).Select(c => programs(c.EffectId).Program?.Definition.PeriodTenths ?? 0).Distinct().ToArray();
        if (gain != 0 && (periods.Length != 1 || periods[0] is 0 or > 32767u))
            throw new InvalidDataException("destiny-passive-period-owner-unavailable");
        return (gain, gain == 0 ? 0 : checked((int)periods[0]));
    }

    private void GainDestinyOnce(Work work, CombatEffectEntity caster, CombatEffectEntity target,
        CandidateEffectDestinyGainCommand command, CandidateCombatEffectInstance? parent, TimeSpan now)
    {
        if (caster != target || !work.Owners.TryGetValue(target, out var owner)
            || (owner.ProfessionMask & StarballClassMask) == 0 || parent?.ExpiresAt is not { } expiry
            || expiry <= now || command.MaximumLifetimeTenths <= 0
            || expiry - now > TimeSpan.FromMilliseconds(command.MaximumLifetimeTenths * 100L)
            || ProgramOf(parent) is not { } program
            || !CandidateStarballResourceCapabilities.IsFiniteOwnerTerminal(program, command.MaximumLifetimeTenths))
            throw new Gap("destiny-once-finite-self-terminal-unqualified");
        owner = work.Write(target);
        // Explicit terminal restoration is distinct from passive growth. It
        // pays once even during the ordinary release growth suppression, while
        // retaining that gate unless its own reset command explicitly clears it.
        owner.DestinyPoints = (int)Math.Clamp((long)owner.DestinyPoints + command.Gain, 0, MaximumDestiny);
    }
}
