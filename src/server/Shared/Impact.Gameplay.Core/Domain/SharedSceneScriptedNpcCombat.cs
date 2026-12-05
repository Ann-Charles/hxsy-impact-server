namespace Impact.Server.Domain;

public sealed partial class SharedSceneInstance
{
    private sealed class ScriptedNpcCombat
    {
        internal OwnedCast? Cast;
        internal TimeSpan NextAt;
    }
    private readonly Dictionary<Guid, ScriptedNpcCombat> scriptedNpcCombat = new();

    private int DispatchScriptedNpcSkills()
    {
        var completed = 0;
        foreach (var source in actors.Values.Where(entry => entry.Actor.IsAlive && entry.Summon is null
            && entry.Placement?.MonsterSkills is not null
            && entry.Placement.AiProfile is not null).ToArray())
        {
            if (ActorClockReserved(source) || source.IsMovingInvulnerable
                || !source.CombatControls.IsComplete || source.Placement!.AiProfile!.CandidateFlags.NoAttack
                || source.CombatControls.Counts.GetValueOrDefault(CandidateEffectControl.NoAttack) > 0
                || source.CombatControls.Counts.GetValueOrDefault(CandidateEffectControl.NoMagic) > 0)
            { if (scriptedNpcCombat.TryGetValue(source.Incarnation, out var interrupted)) interrupted.Cast = null; continue; }
            var enemy = SelectEnemy(source, source.Ai?.State.TargetIdentity);
            if (enemy is null || !actors.TryGetValue(enemy.ActorId, out var victim)
                || victim.Actor.Kind != SceneActorKind.Biology || ActorClockReserved(victim))
            { if (scriptedNpcCombat.TryGetValue(source.Incarnation, out var stale)) stale.Cast = null; continue; }
            if (scriptedNpcMelee.ContainsKey(source.Incarnation)) continue;
            var profile = source.Placement!.MonsterSkills!;
            if (profile.Attacker is null || profile.Effects is not { } effects) continue;
            if (!scriptedNpcCombat.TryGetValue(source.Incarnation, out var state))
                scriptedNpcCombat.Add(source.Incarnation, state = new());
            try
            {
                if (state.Cast is null)
                {
                    if (elapsed < state.NextAt) continue;
                    var phase = CandidateMonsterSkillSchedule.SelectPhase(profile.Phases, 100f * source.Actor.CurrentHp / source.Actor.MaxHp);
                    source.MonsterSkillSchedule.ObservePhase(phase);
                    if (phase < 0 || !AdvanceMonsterStage(source, profile, phase)) continue;
                    var action = SelectMonsterSkill(source, profile, phase, candidate =>
                    {
                        var range = candidate.Definition.MaximumRange + (profile.BodyRadius ?? 0) + (victim.Placement?.BodyRadius ?? 0);
                        return float.IsFinite(range) && range >= 0 && LocalScenePatrolPosition.DistanceSquared(
                            source.Actor.Position, victim.Actor.Position) <= range * range;
                    }, out var dialogue);
                    if (action is null) continue;
                    if (action.EffectGaps.Count != 0) throw new InvalidDataException(string.Join(';', action.EffectGaps));
                    RecordMonsterDialogue(source, dialogue);
                    source.MonsterCooldowns[checked((ushort)action.Definition.SkillId)] = elapsed + action.Cooldown;
                    if (action.Definition.SharedCooldownKey != 0)
                        source.MonsterGroupCooldowns[action.Definition.SharedCooldownKey] = elapsed + action.Cooldown;
                    state.Cast = new(action, Entity(victim), checked(++nextMonsterCastId), elapsed, victim.Actor.Position)
                        { Origin = source.Actor.Position };
                    RecordScriptedNpcSkill(source, state.Cast, SceneOrdinaryCombatEventKind.Started, 0, null);
                }
                var cast = state.Cast;
                if (cast.Target != Entity(victim)) { state.Cast = null; continue; }
                if (elapsed < cast.Started + cast.Action.Preparation + cast.Action.Hits[cast.Slice]) continue;
                if (!TrySelectCombatEffectRuntime(effects.Key, random => CreateOrdinarySpellEffectRuntime(effects.Programs, random), out var runtime))
                    throw new InvalidDataException("Scripted NPC common effect runtime unavailable.");
                if (!TryCommitBiologySkillSlice(source, victim, profile, runtime!, cast, cast.Action.IsOwnedUtility,
                    null, out var health, out _)) continue;
                if (!cast.LinearBlocked)
                    RecordScriptedNpcSkill(source, cast, SceneOrdinaryCombatEventKind.CutCommitted, cast.Slice, health);
                completed++;
                if (++cast.Slice == cast.Action.Hits.Count)
                {
                    state.NextAt = cast.Started + (cast.Action.End > cast.Action.Cooldown ? cast.Action.End : cast.Action.Cooldown);
                    state.Cast = null;
                }
            }
            catch (IOException) { }
            catch (Exception error) when (error is InvalidDataException or ArgumentException or InvalidOperationException or OverflowException)
            {
                var reason = $"scripted-npc-combat: actor={source.Actor.ActorId},incarnation={source.Incarnation:N},template={source.Actor.BiologyId}: {error.Message}";
                combatEffectFaults.Enqueue(new(++combatEffectFaultSequence, elapsed, reason) { Owners = [Entity(source), Entity(victim)] });
                while (combatEffectFaults.Count > CombatJournalLimit) combatEffectFaults.Dequeue();
                Console.WriteLine(reason); state.Cast = null; state.NextAt = elapsed + TimeSpan.FromSeconds(1);
            }
        }
        foreach (var id in scriptedNpcCombat.Keys.Where(id => !actors.Values.Any(entry => entry.Incarnation == id && entry.Actor.IsAlive)).ToArray())
            scriptedNpcCombat.Remove(id);
        return completed;
    }

    private void RecordScriptedNpcSkill(Entry source, OwnedCast cast, SceneOrdinaryCombatEventKind kind, int slice, SceneHealthChange? health)
    {
        monsterSkillEvents.Enqueue(new(++monsterSkillSequence, elapsed, source.Actor.ActorId, source.Incarnation,
            new(cast.Target.ActorId, cast.Target.Incarnation), cast.CastId, cast.Action, cast.Aim, kind, slice,
            cast.Result?.Outcome ?? CandidateOrdinaryMeleeOutcome.Hit, checked((int)(health?.ActualDamage ?? 0)), health)
            { TargetIsBiology = true });
        while (monsterSkillEvents.Count > CombatJournalLimit) monsterSkillEvents.Dequeue();
    }
}
