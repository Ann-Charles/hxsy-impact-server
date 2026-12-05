namespace Impact.Server.Domain;

// Current7021 tests name stop-movement/action/all-action families. This local
// polling policy uses accepted position changes and actual Started actions;
// raw child duration/cooldown/check interval remain independent inputs.
public sealed record CandidateEffectActivityChildCommand(int Slot, byte Selector, uint ChildId,
    int DurationTenths, int CooldownTenths, int CheckPeriodTenths) : CandidateEffectOnceCommand(Slot);
internal sealed record CandidateEffectActivitySnapshot(long MovementSequence, long ActionSequence, bool Alive);

public sealed partial class CandidateCombatEffectRuntime
{
    private sealed record ActivityCheck(CandidateEffectActivityChildCommand Command, TimeSpan NextAt,
        TimeSpan CooldownUntil, long MovementSequence, long ActionSequence);

    private CandidateEffectActivitySnapshot ReadActivity(CombatEffectEntity bearer)
        => publishingScene is SharedSceneInstance scene && scene.ReadEffectActivity(bearer) is { } activity
            ? activity : throw new Gap("activity-child-authoritative-player-source-unavailable");

    private void RegisterActivityCheck(Work work, CombatEffectEntity bearer, CandidateCombatEffectInstance? parent,
        CandidateEffectActivityChildCommand command, TimeSpan now)
    {
        if (parent is null) throw new Gap("activity-child-instance-lifetime-required");
        var activity = ReadActivity(bearer);
        work.Write(bearer).ActivityChecks[(parent.InstanceId, command.SourceSlot)] = new(command,
            now + TimeSpan.FromMilliseconds(command.CheckPeriodTenths * 100L), now,
            activity.MovementSequence, activity.ActionSequence);
    }

    private void AdvanceActivityChecks(Work work, CombatEffectEntity bearer, TimeSpan now)
    {
        var owner = work.Write(bearer);
        if (!owner.ActivityChecks.Values.Any(value => value.NextAt <= now)) return;
        var activity = ReadActivity(bearer);
        foreach (var (key, state) in owner.ActivityChecks.Where(value => value.Value.NextAt <= now).ToArray())
        {
            if (!owner.Effects.TryGetInstance(key.Instance, out var parent)
                || parent.ExpiresAt is { } expiry && expiry <= now)
            { owner.ActivityChecks.Remove(key); continue; }
            var moved = activity.MovementSequence != state.MovementSequence;
            var acted = activity.ActionSequence != state.ActionSequence;
            var condition = state.Command.Selector switch { 1 => !moved, 2 => acted, 3 => moved || acted, _ => false };
            var eligible = activity.Alive && condition && now >= state.CooldownUntil;
            owner.ActivityChecks[key] = state with
            {
                NextAt = now + TimeSpan.FromMilliseconds(state.Command.CheckPeriodTenths * 100L),
                CooldownUntil = eligible ? now + TimeSpan.FromMilliseconds(state.Command.CooldownTenths * 100L) : state.CooldownUntil,
                MovementSequence = activity.MovementSequence, ActionSequence = activity.ActionSequence
            };
            if (!eligible || !work.Owners.ContainsKey(parent.Caster)) continue;
            var previousSpell = work.SpellSource; var previousOrigin = work.SkillOrigin;
            work.SpellSource = owner.PeriodicSpells.GetValueOrDefault(parent.InstanceId);
            work.SkillOrigin = owner.SkillOrigins.GetValueOrDefault(parent.InstanceId);
            try
            {
                _ = Apply(work, state.Command.ChildId, parent.Caster, bearer, parent.Level, 1,
                    state.Command.DurationTenths, now);
            }
            finally { work.SpellSource = previousSpell; work.SkillOrigin = previousOrigin; }
            owner = work.Write(bearer); // The child can remove its original parent.
        }
    }
}

public sealed partial class SharedSceneInstance
{
    internal CandidateEffectActivitySnapshot? ReadEffectActivity(CombatEffectEntity bearer)
    {
        lock (gate)
            return TryControlOwner(bearer, out var entry) && entry!.Actor.Kind == SceneActorKind.Player
                ? new(entry.MovementActivitySequence, entry.ActionActivitySequence, entry.Actor.IsAlive) : null;
    }

    private void RecordStartedPlayerActivity(ScenePlayerLease player)
    {
        if (TryPlayer(player, out var entry)) entry.ActionActivitySequence = checked(entry.ActionActivitySequence + 1);
    }
}
