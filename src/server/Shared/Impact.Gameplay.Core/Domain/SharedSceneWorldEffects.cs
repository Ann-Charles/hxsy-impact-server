namespace Impact.Server.Domain;

public sealed record SceneWorldEffectEvent(long Sequence, TimeSpan At, CombatEffectEntity Source,
    CombatEffectEntity Owner, ScenePoint Position, ushort Action, ushort Speed, TimeSpan? FloatDuration)
{
    public CandidateEffectScreenMessageCommand? ScreenMessage { get; init; }
    public CandidateEffectSpellPresentationCommand? SpellPresentation { get; init; }
    public SceneEventAction? ScriptPresentation { get; init; }
    public string? ActorDialogue { get; init; }
    public SceneActorPresentation? ActorPresentation { get; init; }
    public uint? MovementStartAction { get; init; }
    public uint? MovementEndAction { get; init; }
    public uint? MovementActionVisual { get; init; }
    public uint? PlayerSkillCastId { get; init; }
    public JumpMotion? AirMotion { get; init; }
    public CandidateActiveAirMotion? ActiveAirMotion { get; init; }
    public SceneVictimFloatTrajectory? VictimFloatTrajectory { get; init; }
    public long? VictimFloatGeneration { get; init; }
    public string? VictimFloatEndReason { get; init; }
    public bool AuthoritativeRelocation { get; init; }
}
public sealed record SceneActorPresentation(int EffectId, short Bone);

public sealed partial class SharedSceneInstance
{
    private readonly SceneCollisionMap? sceneCollision;
    private readonly string sceneCollisionIssue;
    private readonly Queue<SceneWorldEffectEvent> worldEffectEvents = new();
    private long worldEffectSequence;
    private Func<CandidateEffectSummonCommand, LocalScenePlacement?>? prepareEffectSummon;
    private Action<uint, CandidateEffectSummonCommand>? registerEffectSummon;
    private Action<uint>? retireEffectSummon;
    private readonly HashSet<uint> effectSummonPlacements = new();
    private readonly Dictionary<uint, SceneBiologyDefinition> effectSummonDefinitions = new();
    public void ConfigureEffectSummons(Func<CandidateEffectSummonCommand, LocalScenePlacement?> prepare,
        Action<uint, CandidateEffectSummonCommand> register, Action<uint> retire)
    {
        lock (gate)
        {
            RequireNoHealthTransaction();
            if (prepareEffectSummon is not null) throw new InvalidOperationException("Effect summon owner already registered.");
            prepareEffectSummon = prepare; registerEffectSummon = register; retireEffectSummon = retire;
        }
    }

    public bool CanPrepareWorldEffectActions(IReadOnlyList<CandidateEffectWorldAction> actions)
    {
        lock (gate)
        {
            RequireNoHealthTransaction(); UpdateActors();
            return TryPrepareWorldEffects(actions, out _);
        }
    }
    private sealed record PreparedWorldEffect(CombatEffectEntity Source, CombatEffectEntity Owner,
        ScenePoint Position, ushort Action, ushort Speed, TimeSpan? FloatDuration, TimeSpan Until)
    {
        public MapSceneEventProductionSlot? SceneEventSlot { get; set; }
        public ItemSceneEventReference? SceneEvent { get; init; }
        public CandidateEffectScreenMessageCommand? ScreenMessage { get; init; }
        public string? ActorDialogue { get; init; }
        public CandidateEffectSpellPresentationCommand? SpellPresentation { get; init; }
        public SceneActorPresentation? ActorPresentation { get; init; }
        public CandidateEffectSummonCommand? Summon { get; init; }
        public LocalScenePlacement? SummonPlacement { get; init; }
        public CandidateEffectOnceCommand? ProfessionResource { get; init; }
        public CandidateCooldownResetCommandSource? CooldownResetSource { get; init; }
        public SceneMonsterSkillAction? ForcedSummonSkill { get; init; }
        public CombatEffectEntity? SummonAttackTarget { get; init; }
        public CandidateCombatEffectApplication? AreaChild { get; init; }
        public CandidateActiveAirMotion? ActiveAirMotion { get; init; }
        public SceneVictimFloatTrajectory? VictimFloatTrajectory { get; init; }
        public string? VictimFloatRetirementReason { get; init; }
        public JumpMotion? AirMotion { get; init; }
        public CandidateEffectTauntCommand? Taunt { get; init; }
        public CandidateEffectCharmCommand? Charm { get; init; }
        public int? ThreatDelta { get; init; }
        public LinkedField? GroundField { get; init; }
        public bool RetireEmitter { get; init; }
        public bool RetireOwnedTrap { get; init; }
        public IReadOnlyList<RetiredOwnedPeriodicCapture> RetiredPeriodics { get; init; } = [];
    }

    // V15 DistanceGoto geometry, constrained by the current scene's SMP grid
    // and native XY domain. Every displacement uses the same swept segment.
    private bool TryPrepareWorldEffects(IReadOnlyList<CandidateEffectWorldAction> actions,
        out IReadOnlyList<PreparedWorldEffect> prepared, bool sceneEventsPersisted = false,
        CandidateEffectBatchProposal? effectProposal = null)
    {
        var result = new List<PreparedWorldEffect>();
        var positions = new Dictionary<CombatEffectEntity, ScenePoint>();
        var movementSequences = new Dictionary<CombatEffectEntity, long>();
        var floatDeadlines = new Dictionary<CombatEffectEntity, TimeSpan>();
        var activeFlights = new Dictionary<CombatEffectEntity, CandidateActiveAirMotion>();
        var victimFloats = new Dictionary<CombatEffectEntity, SceneVictimFloatTrajectory?>();
        var floatGenerations = new Dictionary<CombatEffectEntity, long>();
        var summonCount = 0;
        var shurikenValues = new Dictionary<ScenePlayerLease, int>();
        prepared = [];
        foreach (var input in actions)
        {
            if (!TryControlOwner(input.Caster, out var caster) || !TryControlOwner(input.Target, out var victim)) return false;
            if (!caster!.Actor.IsAlive || !victim!.Actor.IsAlive) continue;
            var source = positions.GetValueOrDefault(input.Caster, caster.Actor.Position);
            var target = positions.GetValueOrDefault(input.Target, victim.Actor.Position);
            if (input.Command is CandidateEffectRetireEmitterCommand retire)
            {
                if (retire.OwnedTrap is { } trap)
                {
                    if (input.Caster == input.Target || !ValidateOwnedTrapRetirement(trap, retire.Runtime, input.Target)) return false;
                    result.Add(new(input.Caster, input.Target, target, 0, 0, null, elapsed)
                    { RetireOwnedTrap = true, RetiredPeriodics = effectProposal is null ? []
                        : PrepareRetiredOwnedPeriodics(effectProposal, trap, victim) });
                    continue;
                }
                if (input.Caster != input.Target || victim.FixedEmitter is not { } emitter || retire.Runtime != emitter.Runtime
                    || !effectSummonPlacements.Contains(victim.Actor.PlacementId) || ActorReserved(victim)) return false;
                result.Add(new(input.Caster, input.Target, target, 0, 0, null, elapsed) { RetireEmitter = true });
                continue;
            }
            if (input.Command is CandidateEffectActorPresentationCommand attached)
            {
                if (attached.EffectId <= 0 || attached.Bone < 0) return false;
                result.Add(new(input.Caster, input.Target, target, 0, 0, null, elapsed)
                    { ActorPresentation = new(attached.EffectId, attached.Bone) });
                continue;
            }
            if (input.Command is CandidateEffectSpellPresentationCommand presentation)
            {
                if (caster.Actor.Kind != SceneActorKind.Player) return false;
                result.Add(new(input.Caster, input.Caster, source, 0, 0, null, elapsed) { SpellPresentation = presentation });
                continue;
            }
            if (input.Command is CandidateEffectPetAttributesCommand) continue; // consumed with the matching birth below
            if (input.Command is CandidateEffectGroundFieldCommand field)
            {
                var staged = result.Count(item => item.Source == input.Caster && item.GroundField is not null);
                var preparedField = PrepareTriggeredGroundField(input.Caster, input.Target, source, target, field, staged);
                if (preparedField is null) return false;
                result.Add(new(input.Caster, input.Target, target, 0, 0, null, elapsed) { GroundField = preparedField });
                continue;
            }
            if (input.Command is CandidateEffectTauntCommand taunt)
            {
                if (victim.Actor.Kind != SceneActorKind.Biology || taunt.Runtime is null
                    || taunt.SourceInstance is null || input.Caster == input.Target) return false;
                result.Add(new(input.Caster, input.Target, target, 0, 0, null, elapsed) { Taunt = taunt });
                continue;
            }
            if (input.Command is CandidateEffectCharmCommand charm)
            {
                if (caster.Actor.Kind != SceneActorKind.Player || CharmableBiology(victim) != true
                    || charm.Runtime is null || charm.SourceInstance is null
                    || victim.Actor.Level > charm.MaximumLevel || input.Caster == input.Target) return false;
                result.Add(new(input.Caster, input.Target, target, 0, 0, null, elapsed) { Charm = charm });
                continue;
            }
            if (input.Command is CandidateEffectThreatCommand threat)
            {
                if (victim.Actor.Kind != SceneActorKind.Biology || input.Caster == input.Target) return false;
                result.Add(new(input.Caster, input.Target, target, 0, 0, null, elapsed) { ThreatDelta = threat.Amount });
                continue;
            }
            if (input.Command is CandidateEffectPetAttackCommand instruction)
            {
                if (caster.Actor.Kind != SceneActorKind.Player || !victim.Actor.IsOffensiveTarget
                    || victim.Actor.Kind != SceneActorKind.Biology || victim.IsMovingInvulnerable) return false;
                var pets = PlayerCommandSummons(input.Caster, instruction);
                if (pets.Length == 0) return false;
                foreach (var pet in pets)
                    result.Add(new(input.Caster, new(pet.Actor.ActorId, pet.Incarnation), pet.Actor.Position, 0, 0, null, elapsed)
                    { SummonAttackTarget = input.Target });
                continue;
            }
            if (input.Command is CandidateEffectForcedSkillCommand forced)
            {
                if (victim.Summon is null || victim.Placement?.MonsterSkills is null) return false;
                var definition = effectSummonDefinitions.GetValueOrDefault(victim.Actor.PlacementId);
                var forcedAction = definition is null ? null : forced.Resolve(definition, victim.Actor.Level);
                if (forcedAction is null) return false;
                result.Add(new(input.Caster, input.Target, target, 0, 0, null, elapsed) { ForcedSummonSkill = forcedAction });
                continue;
            }
            if (input.Command is CandidateEffectAreaChildCommand child)
            {
                if (pendingAreaChildren.Count + result.Count >= 4096) return false;
                result.Add(new(input.Caster, input.Target, target, 0, 0, null, elapsed) { AreaChild = child.Application });
                continue;
            }
            if (input.Command is CandidateEffectShurikenEnergyCommand shuriken)
            {
                var lease = new ScenePlayerLease(input.Caster.ActorId, input.Caster.Incarnation);
                if (caster.Actor.Kind != SceneActorKind.Player || !playerShuriken.TryGetValue(lease, out var energy)) return false;
                var value = shurikenValues.GetValueOrDefault(lease, energy.Energy);
                if (shuriken.Delta < 0 && value < -shuriken.Delta) continue;
                shurikenValues[lease] = Math.Clamp(value + shuriken.Delta, 0, 5);
                result.Add(new(input.Caster, input.Caster, source, 0, 0, null, elapsed) { ProfessionResource = shuriken });
                continue;
            }
            if (input.Command is CandidateEffectHolySwordChargeCommand or CandidateEffectCooldownResetCommand or CandidateEffectCooldownShiftCommand)
            {
                if (victim.Actor.Kind != SceneActorKind.Player || victim.Token is not { } token) return false;
                if (input.Command is CandidateEffectHolySwordChargeCommand
                    && !playerHolySword.ContainsKey(new(input.Target.ActorId, token))) return false;
                result.Add(new(input.Caster, input.Target, target, 0, 0, null, elapsed)
                { ProfessionResource = input.Command, CooldownResetSource = input.CooldownResetSource });
                continue;
            }
            if (input.Command is CandidateEffectSummonCommand summon)
            {
                if ((!summon.IsOwned && caster.Actor.Kind != SceneActorKind.Player) || prepareEffectSummon is null || registerEffectSummon is null || summon.Count is < 1 or > 10
                    || summon.LifetimeTenths < 0 || summon.PresentationEffectId < 0 || prepareEffectSummon(summon) is not { } placement
                    || placement.InitialMaxHp is null or 0 || placement.InitialLevel is null or 0
                    || placement.DeathCleanupProfile is null || placement.GeneratorProfile is not null) return false;
                summonCount += summon.Count;
                if (summonCount > 64 || nextBiologyActorId + (ulong)summonCount > (ulong)uint.MaxValue + 1
                    || nextTemporaryPlacementId < summonCount
                    || actors.Values.Count(e => e.SummonExpiresAt is not null) + summonCount > 1024) return false;
                var position = summon.AtCaster ? source : target;
                if (!Finite(position)) return false;
                if (summon.FixedEmitterProfile is not null && (summon.OwnerRuntime is null || summon.SourceInstanceId is null
                    || summon.SourceEffectId == 0 || summon.OwnedOwner != input.Caster
                    || caster.Actor.OffensiveCache is null || MapActorRetiring(caster))) return false;
                if (summon.IsOwned)
                {
                    if (!TryControlOwner(summon.OwnedOwner, out var summonOwner)
                        || summonOwner!.Actor.Kind != SceneActorKind.Player || summon.OwnerRuntime is null) return false;
                    if (summon.BirthSource is not { } birthSource
                        || !summon.OwnerRuntime.ValidateOwnedSummonBirthSource(birthSource, summon, input.Caster, input.Target)) return false;
                    var stagedBirthEffects = result.Where(e => e.SummonPlacement is not null)
                        .Sum(e => e.SummonPlacement!.MonsterSkills?.CandidateBirthEffects.Count * e.Summon!.Count ?? 0);
                    if (pendingAreaChildren.Count + stagedBirthEffects
                        + (placement.MonsterSkills?.CandidateBirthEffects.Count ?? 0) * summon.Count > 4096) return false;
                    if (summon.OwnedType is >= 11 and <= 14)
                    {
                        var existing = summon.RequiredDistinctSelections > 0 ? 0 : actors.Values.Count(e => e.Actor.IsAlive && e.Summon is { } owned
                            && owned.Owner == new ScenePlayerLease(summon.OwnedOwner.ActorId, summon.OwnedOwner.Incarnation)
                            && owned.BirthType == summon.OwnedType && owned.EffectId == summon.SourceEffectId);
                        var staged = result.Where(e => e.Summon is { IsOwned: true } s && s.OwnedOwner == summon.OwnedOwner
                            && s.OwnedType == summon.OwnedType && s.SourceEffectId == summon.SourceEffectId).Sum(e => e.Summon!.Count);
                        if (existing + staged + summon.Count > (summon.RequiredDistinctSelections > 0 ? summon.RequiredDistinctSelections : 6)) return false;
                    }
                    var rates = actions.Where(a => a.Caster == summon.OwnedOwner)
                        .Select(a => a.Command).OfType<CandidateEffectPetAttributesCommand>()
                        .Where(a => a.SourceEffectId == summon.SourceEffectId).SelectMany(a => a.Rates).ToArray();
                    if (rates.Length == 0) rates = new int[6]; // no inheritance command means template axes only
                    try { if (!summon.PassiveFollower) placement = PrepareOwnedSummonStats(summonOwner, placement, rates, summon.Definition); }
                    catch (InvalidDataException error)
                    { Console.WriteLine($"owned summon birth refused: template={summon.Definition.ClientId}, reason={error.Message}"); return false; }
                }
                result.Add(new(input.Caster, input.Target, position, 0, 0, null, elapsed)
                { Summon = summon, SummonPlacement = placement with { Position = position } });
                continue;
            }
            if (input.Command is CandidateEffectScreenMessageCommand message)
            {
                if (victim.Actor.Kind != SceneActorKind.Player || message.TextId == 0 || message.Text.Length is 0 or > 1024
                    || message.Text.Contains('\0')) return false;
                result.Add(new(input.Caster, input.Target, target, 0, 0, null, elapsed) { ScreenMessage = message });
                continue;
            }
            if (input.Command is CandidateEffectSayCommand say)
            {
                result.Add(new(input.Caster, input.Target, target, 0, 0, null, elapsed) { ActorDialogue = say.Text });
                continue;
            }
            if (input.Command is CandidateEffectSceneEventCommand trigger)
            {
                var lease = new ScenePlayerLease(input.Caster.ActorId, input.Caster.Incarnation);
                if (mapSceneEventProduction && mapRetiringPlayers.Contains(lease)) continue;
                if (scriptSource is null || trigger.MapId != scriptSource.MapClientId) continue;
                if (caster.Actor.Kind != SceneActorKind.Player || input.Target != input.Caster
                    || !PlayerEventPrepared(lease, trigger.MapId, trigger.EventId)) return false;
                result.Add(new(input.Caster, input.Caster, source, 0, 0, null, elapsed)
                { SceneEvent = new(trigger.MapId, trigger.EventId) });
                continue;
            }
            if (input.Command is CandidateEffectTraceFloatCommand traceFloat)
            {
                if (input.Caster != input.Target || activeFlights.ContainsKey(input.Target)) return false;
                CandidateActiveAirMotion motion;
                try { motion = PrepareTraceFloat(victim, traceFloat); }
                catch (Exception error) when (error is ArgumentException or InvalidDataException or OverflowException)
                {
                    combatEffectFaults.Enqueue(new(++combatEffectFaultSequence, elapsed,
                        $"active-life-float-trace-preparation: slot={traceFloat.SourceSlot}, instance={traceFloat.SourceInstance}, reason={error.Message}")
                        { Owners = [input.Caster, input.Target] });
                    while (combatEffectFaults.Count > CombatJournalLimit) combatEffectFaults.Dequeue();
                    return false;
                }
                activeFlights[input.Target] = motion;
                victimFloats[input.Target] = null;
                result.Add(new(input.Caster, input.Target, target, 0, 0, null, motion.Until) { ActiveAirMotion = motion });
                continue;
            }
            if (input.Command is CandidateEffectActiveFloatCommand activeFloat)
            {
                if (activeFloat.Duration <= TimeSpan.Zero || !double.IsFinite(activeFloat.Duration.TotalSeconds)) return false;
                CandidateActiveAirMotion motion;
                try { motion = PrepareActiveFloat(victim, activeFloat, activeFlights.GetValueOrDefault(input.Target)); }
                catch (Exception error) when (error is ArgumentException or InvalidDataException or OverflowException)
                {
                    combatEffectFaults.Enqueue(new(++combatEffectFaultSequence, elapsed,
                        $"active-air-preparation: slot={activeFloat.SourceSlot}, instance={activeFloat.SourceInstance}, reason={error.Message}")
                    { Owners = [input.Caster, input.Target] });
                    while (combatEffectFaults.Count > CombatJournalLimit) combatEffectFaults.Dequeue();
                    return false;
                }
                activeFlights[input.Target] = motion;
                victimFloats[input.Target] = null;
                result.Add(new(input.Caster, input.Target, target, 0, 0, null, motion.Until) { ActiveAirMotion = motion });
                continue;
            }
            if (input.Command is CandidateEffectFloatDownCommand)
            {
                var flight = activeFlights.GetValueOrDefault(input.Target) ?? victim.ActiveAirMotion;
                if (flight is not null && flight.Until > elapsed)
                {
                    var diving = flight.Dive(elapsed);
                    activeFlights[input.Target] = diving;
                    result.Add(new(input.Caster, input.Target, target, 0, 0, null, diving.Until)
                    { ActiveAirMotion = diving, AirMotion = diving.MotionAt(elapsed) });
                }
                else if (floatDeadlines.GetValueOrDefault(input.Target, victim.NativeFloatUntil) > elapsed)
                {
                    floatDeadlines[input.Target] = elapsed;
                    victimFloats[input.Target] = null;
                    result.Add(new(input.Caster, input.Target, target, 0, 0, TimeSpan.Zero, elapsed)
                    { AirMotion = new(0, 0, -1, 6), VictimFloatRetirementReason = "float-down" });
                }
                continue;
            }
            if (input.Command is CandidateEffectFloatCommand floating)
            {
                if (floating.Duration <= TimeSpan.Zero || !double.IsFinite(floating.Duration.TotalSeconds)) return false;
                // V15 accumulation0 adds the remaining float time. The 2s
                // threshold scales the removal deadline to 3/4 of the total.
                var previous = floatDeadlines.GetValueOrDefault(input.Target, victim.NativeFloatUntil);
                var duration = floating.Duration + (previous > elapsed ? previous - elapsed : TimeSpan.Zero);
                var until = elapsed + (duration.TotalSeconds >= 2 ? duration * .75 : duration);
                floatDeadlines[input.Target] = until;
                var previousTrajectory = victimFloats.TryGetValue(input.Target, out var staged) ? staged : victim.VictimFloatTrajectory;
                var generation = checked(floatGenerations.GetValueOrDefault(input.Target, victim.VictimFloatGeneration) + 1);
                var movementSequence = movementSequences.GetValueOrDefault(input.Target, victim.MovementActivitySequence);
                SceneVictimFloatTrajectory trajectory;
                try
                {
                    trajectory = PrepareVictimFloatTrajectory(victim, input.Caster, target, floating, duration, until,
                        previousTrajectory, generation, movementSequence,
                        movementSequence == victim.MovementActivitySequence && target == victim.Actor.Position,
                        activeFlights.ContainsKey(input.Target));
                }
                catch (Exception error) when (error is ArgumentException or OverflowException) { return false; }
                floatGenerations[input.Target] = generation;
                victimFloats[input.Target] = trajectory;
                result.Add(new(input.Caster, input.Target, target, 0, 0, duration, until) { VictimFloatTrajectory = trajectory });
                continue;
            }
            if (input.Command is not CandidateEffectDisplacementCommand move
                || move.Action is < 101 or > 111 || move.Speed is < 1 or > 999
                || !float.IsFinite(move.Distance) || !float.IsFinite(move.Offset)) return false;
            CombatEffectEntity owner;
            ScenePoint from, other, destination;
            var action = move.Action;
            var anchor = move.TargetAnchor;
            if (anchor is not null && (move is not { Distance: 0, Offset: 0, MoveCaster: false, Action: 102, Speed: 100 }
                || !ValidateLinkedTargetAnchor(anchor, input.Caster, input.Target))) return false;
            if (move.Distance == 0)
            {
                owner = move.MoveCaster ? input.Caster : input.Target;
                from = move.MoveCaster ? source : target;
                other = anchor?.Position ?? (move.MoveCaster ? target : source);
                if (input.Caster == input.Target) continue;
                var dx = other.X - from.X; var dy = other.Y - from.Y;
                var distance = MathF.Sqrt(dx * dx + dy * dy);
                if (action == 110)
                {
                    var direction = HeadingDirection(victim, target);
                    destination = new(other.X - direction.X * move.Offset, other.Y - direction.Y * move.Offset);
                }
                else if (distance == 0) destination = other;
                else
                {
                    var travel = (distance <= 2 ? distance * .5f : distance - 1.6f) - move.Offset;
                    destination = new(from.X + dx / distance * travel, from.Y + dy / distance * travel);
                }
            }
            else
            {
                owner = move.MoveCaster ? input.Caster : input.Target;
                from = move.MoveCaster ? source : target;
                other = move.MoveCaster ? target : source;
                var entry = move.MoveCaster ? caster : victim;
                var direction = HeadingDirection(entry, from);
                var amount = move.Distance;
                var dx = other.X - from.X; var dy = other.Y - from.Y;
                var distance = MathF.Sqrt(dx * dx + dy * dy);
                if (action == 105 && owner != (move.MoveCaster ? input.Target : input.Caster))
                {
                    if (distance != 0) direction = new(-dx / distance, -dy / distance);
                }
                else if (action == 109 && distance != 0)
                {
                    direction = new(dx / distance, dy / distance);
                    if (amount < distance) { amount = distance - amount; action = 102; }
                    else
                    {
                        amount -= distance;
                        if (amount < 1.5f) continue;
                        direction = new(-direction.X, -direction.Y); action = 104;
                    }
                }
                destination = new(from.X + direction.X * amount, from.Y + direction.Y * amount);
            }
            var moved = actors[owner.ActorId];
            if (action != 105 && (!MovementAllowed(moved.CombatControls)
                || elapsed < floatDeadlines.GetValueOrDefault(owner, moved.NativeFloatUntil))) continue;
            if (!float.IsFinite(destination.X) || !float.IsFinite(destination.Y)) return false;
            destination = new(MathF.Round(Math.Clamp(destination.X, 0, ushort.MaxValue / 16f) * 16) / 16,
                MathF.Round(Math.Clamp(destination.Y, 0, ushort.MaxValue / 16f) * 16) / 16);
            if (sceneCollision is null)
            {
                combatEffectFaults.Enqueue(new(++combatEffectFaultSequence, elapsed,
                    $"{sceneCollisionIssue}: scene={Key.MapId}, actor={owner.ActorId}, slot={move.SourceSlot}")
                { Owners = [input.Caster, input.Target] });
                while (combatEffectFaults.Count > CombatJournalLimit) combatEffectFaults.Dequeue();
                return false;
            }
            destination = sceneCollision.ClipMove(from, destination).Position;
            if (destination == from) continue;
            // Current mode105 renderer fixes speed125; mode108 uses DWORD2.
            var seconds = Math.Sqrt(LocalScenePatrolPosition.DistanceSquared(from, destination)) / (action == 105 ? 125 : move.Speed);
            var untilMove = elapsed + TimeSpan.FromSeconds(seconds);
            positions[owner] = destination;
            // Entry.Actor advances this once for each actually changed XY on
            // commit. Preserve that staged order even if a later move returns
            // to the original point; endpoint equality cannot restore support.
            movementSequences[owner] = checked(movementSequences.GetValueOrDefault(owner, moved.MovementActivitySequence) + 1);
            victimFloats[owner] = null;
            result.Add(new(input.Caster, owner, destination, action, move.Speed, null, untilMove));
        }
        prepared = result.AsReadOnly();
        return true;
    }

    private static ScenePoint HeadingDirection(Entry entry, ScenePoint from)
    {
        if (entry.Actor.PatrolMotion is { IsMoving: true } motion)
        {
            var dx = motion.Goal.X - from.X; var dy = motion.Goal.Y - from.Y;
            var length = MathF.Sqrt(dx * dx + dy * dy);
            if (length > 0) return new(dx / length, dy / length);
        }
        // Retain the last accepted movement/cast direction across stop input.
        return entry.FacingDirection;
    }

    private void CommitWorldEffects(IReadOnlyList<PreparedWorldEffect> effects, bool sceneEventsPersisted = false,
        uint? movementAnimationSelector = null, uint? playerSkillCastId = null, uint? movementActionVisual = null)
    {
        var replacedSummonFamilies = new HashSet<(CombatEffectEntity Owner, ushort Type, uint Group)>();
        foreach (var effect in effects)
        {
            if (effect.GroundField is { } field)
            {
                linkedFields.Add(field with { Parent = field.Parent with { CastId = checked(++this.playerSkillCastId) },
                    VisualKey = checked(0x70000000u + (uint)Interlocked.Increment(ref nextLinkedFieldVisual)) });
                continue;
            }
            if (effect.AreaChild is { } child)
            {
                if (combatEffectOwners.TryGetValue(effect.Source, out var runtime)) pendingAreaChildren.Enqueue(new(runtime, child));
                else throw new InvalidDataException("Committed area child has no effect runtime owner.");
                continue;
            }
            if (!TryControlOwner(effect.Owner, out var entry) || !entry!.Actor.IsAlive) continue;
            if (effect.RetireEmitter) { RetireFixedEmitter(entry); continue; }
            if (effect.RetireOwnedTrap)
            {
                InstallRetiredOwnedPeriodics(effect.RetiredPeriodics);
                RetireOwnedSummon(entry);
                Console.WriteLine($"[{DateTimeOffset.Now:O}] owned trap retired: actor=0x{entry.Actor.ActorId:X8}, "
                    + $"incarnation={entry.Incarnation:N}, source={entry.Summon?.EffectId}, at={elapsed.TotalSeconds:F3}, "
                    + $"slot={entry.Summon?.BirthCommand?.SourceSlot}, invocation={entry.Summon?.BirthSource?.Invocation:N}, "
                    + $"independent={entry.Summon?.IndependentLifetime}, sourceInstance={entry.Summon?.SourceInstanceId:N}");
                continue;
            }
            if (effect.Charm is { } charm)
            { InstallSceneCharm(effect.Source, effect.Owner, charm); continue; }
            if (effect.Taunt is { Runtime: { } tauntRuntime, SourceInstance: { } tauntInstance })
            {
                entry.ForcedTargets.RemoveAll(value => value.Owner == effect.Owner && value.Instance == tauntInstance);
                entry.ForcedTargets.Add(new(effect.Source, effect.Owner, tauntRuntime, tauntInstance));
                var identity = new SceneOrdinaryAiTargetIdentity(effect.Source.ActorId, effect.Source.Incarnation);
                entry.Threats[identity] = Math.Max(1, entry.Threats.Count == 0 ? 0 : entry.Threats.Values.Max());
                continue;
            }
            if (effect.ThreatDelta is { } threatDelta)
            {
                var identity = new SceneOrdinaryAiTargetIdentity(effect.Source.ActorId, effect.Source.Incarnation);
                entry.Threats[identity] = ApplyCombatThreatDelta(entry.Threats.GetValueOrDefault(identity), threatDelta);
                continue;
            }
            if (effect.SummonAttackTarget is { } attackTarget)
            {
                entry.Summon!.CommandedTarget = attackTarget;
                entry.Summon.Cast = null; entry.Summon.NextAt = elapsed;
                continue;
            }
            if (effect.ForcedSummonSkill is { } forcedSkill)
            {
                entry.Summon!.Forced = forcedSkill; entry.Summon.ForcedTarget = effect.Source;
                entry.Summon.Cast = null; entry.Summon.NextAt = elapsed; continue;
            }
            if (effect.ActorPresentation is { } attached)
            {
                worldEffectEvents.Enqueue(new(++worldEffectSequence, elapsed, effect.Source, effect.Owner,
                    effect.Position, 0, 0, null) { ActorPresentation = attached });
                while (worldEffectEvents.Count > CombatJournalLimit) worldEffectEvents.Dequeue();
                continue;
            }
            if (effect.SpellPresentation is { } presentation)
            {
                worldEffectEvents.Enqueue(new(++worldEffectSequence, elapsed, effect.Source, effect.Owner,
                    effect.Position, 0, 0, null)
                { SpellPresentation = presentation });
                while (worldEffectEvents.Count > CombatJournalLimit) worldEffectEvents.Dequeue();
                continue;
            }
            if (effect.ProfessionResource is { } resource)
            {
                var lease = new ScenePlayerLease(effect.Owner.ActorId, effect.Owner.Incarnation);
                if (resource is CandidateEffectHolySwordChargeCommand charge)
                {
                    var owner = playerHolySword[lease];
                    owner.Value = (int)Math.Clamp((long)owner.Value + charge.Delta, 0, 1000); version++;
                }
                else if (resource is CandidateEffectShurikenEnergyCommand shuriken)
                    ChangePlayerShuriken(lease, shuriken.Delta);
                else if (resource is CandidateEffectCooldownResetCommand reset)
                    foreach (var skill in reset.Skills) ResetPlayerSkillCooldown(lease, skill, effect.CooldownResetSource);
                else if (resource is CandidateEffectCooldownShiftCommand shift)
                {
                    foreach (var key in playerSkillCooldowns.Keys.Where(k => k.Item1 == lease).ToArray())
                        playerSkillCooldowns[key] = playerSkillCooldowns[key] + TimeSpan.FromMilliseconds(shift.Tenths * 100L) is var next
                            && next > elapsed ? next : elapsed;
                    ShiftPlayerSkillRepeatWindows(lease, shift.Tenths);
                }
                continue;
            }
            if (effect.Summon is { } summon)
            {
                var placement = effect.SummonPlacement!;
                TryControlOwner(effect.Source, out var caster);
                if (summon.RequiredDistinctSelections > 0
                    && replacedSummonFamilies.Add((summon.OwnedOwner, summon.OwnedType, summon.TemplateGroup)))
                    foreach (var old in actors.Values.Where(e => e.Actor.IsAlive && e.Summon is { } owned
                        && owned.Owner == new ScenePlayerLease(summon.OwnedOwner.ActorId, summon.OwnedOwner.Incarnation)
                        && owned.BirthType == summon.OwnedType && owned.TemplateGroup == summon.TemplateGroup).ToArray())
                        RetireOwnedSummon(old);
                if (summon.IsOwned && summon.OwnedType is not (>= 11 and <= 14))
                    foreach (var old in actors.Values.Where(e => e.Actor.IsAlive && e.Summon is { } owned
                        && owned.Owner == new ScenePlayerLease(summon.OwnedOwner.ActorId, summon.OwnedOwner.Incarnation)
                        && OwnedSummonSlot(owned.BirthType) == OwnedSummonSlot(summon.OwnedType)).ToArray())
                        RetireOwnedSummon(old);
                for (var i = 0; i < summon.Count; i++)
                {
                    while (generators.ContainsKey(nextTemporaryPlacementId)
                        || actors.Values.Any(e => e.Actor.PlacementId == nextTemporaryPlacementId)) nextTemporaryPlacementId--;
                    var instance = placement with { PlacementId = nextTemporaryPlacementId-- };
                    registerEffectSummon!(instance.PlacementId, summon);
                    effectSummonPlacements.Add(instance.PlacementId);
                    if (summon.IsOwned) effectSummonDefinitions[instance.PlacementId] = summon.Definition;
                    var ai = instance.AiProfile is { } profile ? new SceneOrdinaryAiController(instance, profile, policy) : null;
                    var born = AddBiology(instance, instance.InitialLevel!.Value, instance.InitialMaxHp!.Value, ai, null);
                    born.RewardOwnerCharacterId = caster!.CharacterId;
                    if (summon.FixedEmitterProfile is not null)
                    {
                        born.RewardOwnerCharacterId = null;
                        born.FixedEmitter = new(new(effect.Source.ActorId, effect.Source.Incarnation), summon.OwnerRuntime!,
                            summon.SourceEffectId, summon.SourceInstanceId!.Value, caster.Actor.OffensiveCache!,
                            elapsed + TimeSpan.FromMilliseconds(summon.LifetimeTenths * 100L));
                        // AddBiology installs the real incarnation only. As
                        // with generator births, enqueue its complete current
                        // birth graph after this already committed world cut;
                        // execution stays in the bounded scene birth queue.
                        QueueScriptBirthEffects(born);
                        Console.WriteLine($"[{DateTimeOffset.Now:O}] fixed effect emitter born: actor=0x{born.Actor.ActorId:X8}, "
                            + $"incarnation={born.Incarnation:N}, template={born.Actor.BiologyId}, level={born.Actor.Level}, "
                            + $"owner=0x{effect.Source.ActorId:X8}/{effect.Source.Incarnation:N}, source={summon.SourceEffectId}, "
                            + $"instance={summon.SourceInstanceId:N}, until={born.FixedEmitter.Until.TotalSeconds:F3}");
                    }
                    if (summon.IsOwned)
                    {
                        TryControlOwner(summon.OwnedOwner, out var ownedPlayer);
                        born.RewardOwnerCharacterId = ownedPlayer!.CharacterId;
                        born.Actor = born.Actor with { OwnerActorId = summon.OwnedOwner.ActorId };
                        born.Summon = new(new(summon.OwnedOwner.ActorId, summon.OwnedOwner.Incarnation), summon.SourceEffectId,
                            summon.OwnerRuntime!, instance.MonsterSkills!)
                        {
                            LastMotionAt = elapsed,
                            BirthType = summon.OwnedType,
                            TemplateGroup = summon.TemplateGroup,
                            LifetimeOwner = summon.LifetimeOwner,
                            SourceInstanceId = summon.SourceInstanceId,
                            BirthSource = summon.BirthSource,
                            BirthCommand = summon,
                            IndependentLifetime = summon.IndependentLifetime,
                            BornAt = elapsed,
                            Stationary = !summon.PassiveFollower && (summon.OwnedType is 8 or 12 || summon.Definition.TemplateCategory == 6),
                            PassiveFollower = summon.PassiveFollower
                        };
                        var petEntity = new CombatEffectEntity(born.Actor.ActorId, born.Incarnation);
                        foreach (var effectId in instance.MonsterSkills!.CandidateBirthEffects)
                            pendingAreaChildren.Enqueue(new(summon.OwnerRuntime!,
                                new(effectId, petEntity, petEntity, born.Actor.Level, 1, -2), ownedBirth: true));
                    }
                    // Positive tenths retain current input precision. V15's
                    // whole-second Timer truncation is not a wire requirement.
                    born.SummonExpiresAt = summon.LifetimeTenths == 0 ? TimeSpan.MaxValue
                        : elapsed + TimeSpan.FromMilliseconds(summon.LifetimeTenths * 100L);
                    if (summon.IsOwned)
                        Console.WriteLine($"[{DateTimeOffset.Now:O}] owned summon born: actor=0x{born.Actor.ActorId:X8}, "
                            + $"incarnation={born.Incarnation:N}, template={born.Actor.BiologyId}, owner=0x{summon.OwnedOwner.ActorId:X8}/{summon.OwnedOwner.Incarnation:N}, "
                            + $"source={summon.SourceEffectId}, slot={summon.SourceSlot}, invocation={summon.BirthSource!.Invocation:N}, "
                            + $"independent={summon.IndependentLifetime}, sourceInstance={summon.SourceInstanceId:N}, until={born.SummonExpiresAt?.TotalSeconds:F3}");
                    if (summon.PresentationEffectId > 0)
                    {
                        worldEffectEvents.Enqueue(new(++worldEffectSequence, elapsed, effect.Source,
                            new(born.Actor.ActorId, born.Incarnation), born.Actor.Position, 0, 0, null)
                        { ActorPresentation = new(summon.PresentationEffectId, summon.PresentationBone) });
                        while (worldEffectEvents.Count > CombatJournalLimit) worldEffectEvents.Dequeue();
                    }
                }
                continue;
            }
            if (effect.ActorDialogue is { } dialogue)
            {
                worldEffectEvents.Enqueue(new(++worldEffectSequence, elapsed, effect.Source, effect.Owner,
                    effect.Position, 0, 0, null) { ActorDialogue = dialogue });
                while (worldEffectEvents.Count > CombatJournalLimit) worldEffectEvents.Dequeue();
                continue;
            }
            if (effect.ScreenMessage is { } message)
            {
                worldEffectEvents.Enqueue(new(++worldEffectSequence, elapsed, effect.Source, effect.Owner,
                    effect.Position, 0, 0, null)
                { ScreenMessage = message });
                while (worldEffectEvents.Count > CombatJournalLimit) worldEffectEvents.Dequeue();
                continue;
            }
            if (effect.SceneEvent is { } sceneEvent)
            {
                if (!sceneEventsPersisted)
                {
                    if (mapSceneEventProduction)
                        ConsumeMapSceneEventSlot(effect.SceneEventSlot
                            ?? throw new InvalidOperationException("Committed effect lacks its admitted scene event slot."));
                    else
                    {
                        var lease = new ScenePlayerLease(effect.Owner.ActorId, effect.Owner.Incarnation);
                        QueueProducedPlayerSceneEvent(lease, sceneEvent, effect.Source.Incarnation);
                    }
                }
                continue;
            }
            if (effect.ActiveAirMotion is { } active)
            {
                RetireVictimFloatTrajectory(entry, "active-motion-replaced", publish: false);
                entry.ActiveAirMotion = active;
                entry.AirHeightReportedAt = null;
                if (active.TraceCapture is { } trace)
                    Console.WriteLine($"[{DateTimeOffset.Now:O}] player trace float committed: cast={activePlayerSelfSkillCut?.Plan.CastId}, "
                        + $"source=0x{effect.Owner.ActorId:X8}/{effect.Owner.Incarnation:N}, "
                        + $"target=0x{trace.Selection.Target.ActorId:X8}/{trace.Selection.Target.Incarnation:N}, "
                        + $"selectionGeneration={trace.Selection.Generation}, trajectoryGeneration={trace.Trajectory.Generation}, "
                        + $"sampleAt={active.StartedAt.TotalSeconds:R}, height={active.HeightOrigin:R}, parameter={active.Parameter:R}, "
                        + $"activation={active.ActivationParameter:R}, anchor={active.SupportFrame?.Anchor}, "
                        + $"frameOwner={active.SupportFrame?.GroundedOwner}, frameGeneration={active.SupportFrame?.GroundedGeneration}, "
                        + $"policy={SceneAirSupportFrame.Policy}, until={active.Until.TotalSeconds:R}");
                RecordWorldEffect(effect.Source, effect.Owner, effect.Position, 0, 0, null,
                    airMotion: effect.AirMotion, activeAirMotion: active);
                version++;
                continue; // Active flight permits movement; do not apply victim-control cancellation.
            }
            long? retiredGeneration = null;
            if (effect.VictimFloatRetirementReason is { } retirement)
            {
                retiredGeneration = entry.VictimFloatTrajectory?.Generation;
                RetireVictimFloatTrajectory(entry, retirement, publish: false);
            }
            if (effect.FloatDuration is not null)
            {
                entry.NativeFloatUntil = effect.Until;
                if (effect.VictimFloatTrajectory is { } trajectory)
                {
                    if (entry.VictimFloatTrajectory is { } previousTrajectory)
                        deferredVictimFloatProjections.Remove((previousTrajectory.Owner, previousTrajectory.Generation));
                    entry.VictimFloatTrajectory = trajectory;
                    entry.VictimFloatGeneration = trajectory.Generation;
                    Console.WriteLine($"[{DateTimeOffset.Now:O}] victim float committed: owner=0x{trajectory.Owner.ActorId:X8}/{trajectory.Owner.Incarnation:N}, "
                        + $"source=0x{trajectory.Source.ActorId:X8}/{trajectory.Source.Incarnation:N}, generation={trajectory.Generation}, "
                        + $"at={trajectory.StartedAt.TotalSeconds:R}, controlUntil={trajectory.ControlUntil.TotalSeconds:R}, landingAt={trajectory.LandingAt.TotalSeconds:R}, "
                        + $"origin={trajectory.HeightOrigin:R}, parameter={trajectory.InitialParameter:R}, anchor={trajectory.Anchor}, "
                        + $"movementSequence={trajectory.MovementSequence}, frame={trajectory.SupportFrame is not null}, policy={SceneAirSupportFrame.Policy}, issue={trajectory.FrameIssue}");
                }
            }
            else
            {
                RetireVictimFloatTrajectory(entry, "forced-support-movement");
                entry.ForcedMoveUntil = effect.Until;
                entry.Ai?.ApplyDisplacement(ActorAge(entry), effect.Position);
                if (entry.Ai is null) entry.Patrol?.ApplyDisplacement(ActorAge(entry), effect.Position);
                entry.Actor = entry.Actor with
                {
                    Position = effect.Position,
                    PatrolMotion = entry.Ai?.Motion ?? entry.Patrol?.Motion ?? entry.Actor.PatrolMotion
                };
            }
            if (entry.Token is { } token && (effect.Owner != effect.Source || effect.FloatDuration is not null))
            {
                var lease = new ScenePlayerLease(entry.Actor.ActorId, token);
                playerOrdinaryAttacks.Remove(lease);
                // A foreign ground move interrupts the action without adding
                // a Float/NoMagic counter. Preserve its actual committed cause
                // rather than trying to infer it later from control state.
                CancelPlayerTargetSkill(lease, effect.FloatDuration is null
                    ? "skill-interrupted-by-forced-movement" : null);
            }
            else if (effect.FloatDuration is not null)
            { entry.PendingAttack = null; entry.AutomaticAttack = null; CancelMonsterSkill(entry); }
            SetActorMovementBlocked(entry, true);
            entry.Actor = entry.Actor with { MovementStopSequence = entry.Actor.MovementStopSequence + 1 };
            var castMovement = effect.Action is 102 or 108 && effect.Source == effect.Owner
                && entry.Actor.Kind == SceneActorKind.Player && movementAnimationSelector is not null;
            RecordWorldEffect(effect.Source, effect.Owner, effect.Position,
                castMovement && effect.Action == 102 ? (ushort)106 : effect.Action, effect.Speed, effect.FloatDuration,
                castMovement ? movementAnimationSelector : null, castMovement ? uint.MaxValue : null,
                effect.Source == effect.Owner && entry.Actor.Kind == SceneActorKind.Player ? playerSkillCastId : null,
                airMotion: effect.AirMotion, movementActionVisual: castMovement ? movementActionVisual : null,
                victimFloatTrajectory: effect.VictimFloatTrajectory, victimFloatGeneration: retiredGeneration,
                victimFloatEndReason: effect.VictimFloatRetirementReason);
            version++;
        }
    }

    private void AdvanceWorldEffects()
    {
        // Retire before aura/periodic dispatch, even when no pet skill scheduler
        // is running (stationary traps can have no ordinary AI action).
        RetireInvalidOwnedSummons();
        RetireInvalidFixedEmitters();
        AdvanceEidolons();
        foreach (var entry in actors.Values.ToArray())
        {
            if (ActorClockReserved(entry)) continue;
            AdvanceActiveAirMotion(entry);
            AdvanceVictimFloatTrajectory(entry);
            if (entry.NativeFloatUntil == TimeSpan.Zero || elapsed < entry.NativeFloatUntil && entry.Actor.IsAlive) continue;
            entry.NativeFloatUntil = TimeSpan.Zero;
            var owner = new CombatEffectEntity(entry.Actor.ActorId, entry.Token ?? entry.Incarnation);
            if (entry.VictimFloatGeneration == 0)
                RecordWorldEffect(owner, owner, entry.Actor.Position, 0, 0, TimeSpan.Zero);
        }
    }

    private void RecordWorldEffect(CombatEffectEntity source, CombatEffectEntity owner, ScenePoint position,
        ushort action, ushort speed, TimeSpan? floating, uint? movementStartAction = null, uint? movementEndAction = null,
        uint? playerSkillCastId = null, JumpMotion? airMotion = null, CandidateActiveAirMotion? activeAirMotion = null,
        uint? movementActionVisual = null, bool authoritativeRelocation = false,
        SceneVictimFloatTrajectory? victimFloatTrajectory = null, long? victimFloatGeneration = null, string? victimFloatEndReason = null)
    {
        var sequence = checked(++worldEffectSequence);
        if (victimFloatTrajectory is { } launched)
        {
            victimFloatTrajectory = launched with { WorldEventSequence = sequence };
            if (TryControlOwner(owner, out var entry) && ReferenceEquals(entry!.VictimFloatTrajectory, launched))
                entry.VictimFloatTrajectory = victimFloatTrajectory;
        }
        worldEffectEvents.Enqueue(new(sequence, elapsed, source, owner, position, action, speed, floating)
        {
            MovementStartAction = movementStartAction,
            MovementEndAction = movementEndAction,
            PlayerSkillCastId = playerSkillCastId,
            AirMotion = airMotion,
            ActiveAirMotion = activeAirMotion,
            VictimFloatTrajectory = victimFloatTrajectory,
            VictimFloatGeneration = victimFloatGeneration,
            VictimFloatEndReason = victimFloatEndReason,
            MovementActionVisual = movementActionVisual,
            AuthoritativeRelocation = authoritativeRelocation
        });
        while (worldEffectEvents.Count > CombatJournalLimit) worldEffectEvents.Dequeue();
    }

    public bool OwnsWorldEffect(SceneWorldEffectEvent item)
    {
        lock (gate) return TryControlOwner(item.Owner, out _);
    }

    public bool CanExecuteSpellMovement(CandidateCombatEffectRuntime runtime, IEnumerable<uint> effectIds,
        CombatEffectEntity caster, CombatEffectEntity target)
    {
        lock (gate)
        {
            RequireNoHealthTransaction();
            if (!runtime.IsSceneBound || !runtime.CanPublishToScene(this) || !TryControlOwner(caster, out _)
                || !TryControlOwner(target, out _)) return false;
            var proposal = runtime.PrepareMovement(effectIds, caster, target, elapsed);
            return proposal.Result.Accepted && proposal.CanCommit && ValidateCombatEffectControlProposal(proposal)
                && TryPrepareWorldEffects(proposal.Result.WorldActions, out _);
        }
    }

    public bool TryExecuteSpellMovement(CandidateCombatEffectRuntime runtime, IEnumerable<uint> effectIds,
        CombatEffectEntity caster, CombatEffectEntity target, uint? animationSelector = null, uint? playerSkillCastId = null,
        uint? actionVisual = null)
    {
        lock (gate)
        {
            RequireNoHealthTransaction();
            if (!runtime.IsSceneBound || !runtime.CanPublishToScene(this) || !TryControlOwner(caster, out _)
                || !TryControlOwner(target, out _)) return false;
            var proposal = runtime.PrepareMovement(effectIds, caster, target, elapsed);
            return ValidateCombatEffectControlProposal(proposal)
                && TryCommitCombatEffects(proposal, () => { }, movementAnimationSelector: animationSelector,
                    playerSkillCastId: playerSkillCastId, movementActionVisual: actionVisual);
        }
    }
}
