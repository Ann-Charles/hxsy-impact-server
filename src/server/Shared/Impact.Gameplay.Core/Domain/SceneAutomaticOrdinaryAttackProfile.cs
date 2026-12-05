namespace Impact.Server.Domain;

// Explicit local empty-effects, low-level, no-flight melee adaptation. Static
// KFM actions qualify a candidate; they do not prove a live native KF load.
public sealed class SceneAutomaticOrdinaryAttackProfile
{
    private SceneAutomaticOrdinaryAttackProfile(CandidateOrdinaryMeleeAttacker attacker,
        CandidateOrdinaryAttackInterval interval, IReadOnlyList<CandidateOrdinaryAttackSlices> actions)
    {
        Attacker = attacker;
        Interval = interval.Interval;
        Actions = actions;
    }

    public CandidateOrdinaryMeleeAttacker Attacker { get; }
    public TimeSpan Interval { get; }
    public IReadOnlyList<CandidateOrdinaryAttackSlices> Actions { get; }
    internal ushort RawInterval { get; private init; }
    internal int BaselineRecover { get; private init; }
    internal CandidateOrdinaryAttackInterval Timing(PlayerBattleAttributeSnapshot frame)
        => CandidateOrdinaryAttackTiming.CalculateInterval(RawInterval, frame.Core?.Biology?.Speed ?? BaselineRecover,
            Attacker.Level, frame.Channels.TryGetValue("combat.attack-speed-effect", out var effect) ? (float)effect.Value : 0,
            CandidateOrdinaryAttackTimingParameters.V15OrdinaryDefaults);
    public string Interpretation => "Explicit positive current KFM actions; V15 ordinary empty-effects formulas, local no-flight timing and base-family selection candidate.";

    public static SceneAutomaticOrdinaryAttackProfile? Create(SceneBiologyDefinition definition,
        SceneOrdinaryAiProfile? ai)
    {
        ArgumentNullException.ThrowIfNull(definition);
        if (LocalSceneInteraction.FromDefinition(definition).Type is not (4 or 5)
            || ai is null || ai.CandidateFlags.NoAttack || ai.CandidateFlags.NoMeleeAttack
            || definition.TemplateLevel is not (>= 1 and <= 100)
            || definition.CandidateCombat is not { SupportsOrdinaryTemplate: true, WaveRaw: 0 } source
            || definition.MotionModel is not { StaticModelLinkConfirmed: true } model
            || definition.ModelActions is not { } registry
            || registry.Source != model.ModelResource
            || definition.ModelMeleeTimelines is null) return null;
        try
        {
            var attributes = CandidateBiologyAttributeCalculator.Calculate(source, definition.TemplateLevel.Value,
                CandidateBiologyAttributeBranch.OrdinaryLowLevelEmptyCombatEffects,
                CandidateBiologyAttributeParameters.V15Defaults);
            var interval = CandidateOrdinaryAttackTiming.CalculateInterval(source.AttackIntervalRaw,
                attributes.FinalRecover, definition.TemplateLevel.Value, 0,
                CandidateOrdinaryAttackTimingParameters.V15OrdinaryDefaults);
            if (!interval.CanSchedulePositiveInterval) return null;
            var actions = new List<CandidateOrdinaryAttackSlices>();
            // Current default base array is 1020,1020,1120,1020. Qualify only
            // actual positive actions and complete current hit/end timelines.
            foreach (var action in new[] { 1020, 1120 })
            {
                if (registry.FindAction(action) is null) continue;
                var matching = definition.ModelMeleeTimelines.Where(t => t.ActionId == action
                    && t.ModelKey == model.ModelKey).ToArray();
                if (matching.Length != 1) continue;
                try
                {
                    var timeline = matching[0] with
                    {
                        InfoRawFields = Array.AsReadOnly(matching[0].InfoRawFields.ToArray()),
                        Keys = Array.AsReadOnly(matching[0].Keys.Select(k => k with
                        { RawFields = Array.AsReadOnly(k.RawFields.ToArray()) }).ToArray())
                    };
                    actions.Add(CandidateOrdinaryAttackTiming.CreateSlices(interval, timeline, TimeSpan.Zero,
                        CandidateMotionTimeQuantization.TruncateCurrentSecondsToV15Tenths));
                }
                catch (ArgumentException) { } // This action is unsupported; no default hit is fabricated.
            }
            if (actions.Count == 0) return null;
            var attacker = new CandidateOrdinaryMeleeAttacker(definition.TemplateLevel.Value,
                attributes.FinalAttack, attributes.FinalCritical, attributes.FinalCriticalDamagePercent,
                attributes.FinalHitRatePercent, 0);
            return new(attacker, interval, actions.AsReadOnly())
                { RawInterval = source.AttackIntervalRaw, BaselineRecover = attributes.FinalRecover };
        }
        catch (ArgumentException) { return null; }
        catch (InvalidOperationException) { return null; }
    }
}

// This capability is supplied by the owned server session, never by a wire
// request. Cache provenance is revalidated before each scheduled attack.
public sealed class ScenePlayerCombatAuthority
{
    private Func<long, SharedSceneActor, uint, ScenePersistedHealth<bool>>? runtimePersist;
    internal Action<SharedSceneActor>? HealthChanged { get; private set; }
    internal Action? RetireHealth { get; private set; }
    internal bool MemoryOwnedCombatResources { get; set; }
    internal bool MemoryOwnedHealth { get; private set; }

    public static ScenePlayerCombatAuthority BufferedRuntimeAttributes(Action<SharedSceneActor> changed,
        Action checkpoint, Action<uint> persisted, Action retire, Func<bool>? effectsQualified = null)
    {
        // Compatibility for older fixtures. A scene authority never owns a
        // persistence barrier or acknowledges an online HP database write.
        ArgumentNullException.ThrowIfNull(checkpoint); ArgumentNullException.ThrowIfNull(persisted);
        return BufferedRuntimeAttributes(changed, retire, effectsQualified);
    }

    public static ScenePlayerCombatAuthority BufferedRuntimeAttributes(Action<SharedSceneActor> changed,
        Action retire, Func<bool>? effectsQualified = null)
    {
        ArgumentNullException.ThrowIfNull(changed); ArgumentNullException.ThrowIfNull(retire);
        var authority = QualifiedRuntimeAttributes((_, actor, hp) =>
        {
            PlayerRuntimeHealth.FromActor(actor);
            if (hp > actor.MaxHp) throw new ArgumentOutOfRangeException(nameof(hp));
            return new(true, hp, actor.MaxHp);
        }, effectsQualified);
        authority.MemoryOwnedHealth = true;
        authority.HealthChanged = changed; authority.RetireHealth = retire;
        return authority;
    }
    internal ScenePersistedHealth<bool> PersistForActor(long characterId, SharedSceneActor actor, uint hp)
        => runtimePersist is { } commit ? commit(characterId, actor, hp)
            : Persist(characterId, actor.CurrentHp, actor.MaxHp, hp, actor.Attributes!.Defensive!);

    public static ScenePlayerCombatAuthority QualifiedRuntimeAttributes(
        Func<long, SharedSceneActor, uint, ScenePersistedHealth<bool>> persist, Func<bool>? effectsQualified = null)
    {
        ArgumentNullException.ThrowIfNull(persist);
        var authority = new ScenePlayerCombatAuthority((_, _, _, _, _) =>
            throw new InvalidDataException("runtime-health-authority-requires-qualified-actor"), effectsQualified);
        authority.runtimePersist = persist;
        return authority;
    }

    private ScenePlayerCombatAuthority(Func<long, uint, uint, uint, PlayerCombatCacheSnapshot, ScenePersistedHealth<bool>> persist,
        Func<bool>? effectsQualified)
    { Persist = persist; EffectsQualified = effectsQualified ?? (() => true); }
    internal Func<long, uint, uint, uint, PlayerCombatCacheSnapshot, ScenePersistedHealth<bool>> Persist { get; }
    internal Func<bool> EffectsQualified { get; }

    public static ScenePlayerCombatAuthority LocalLevelOneClass4(
        Func<long, uint, uint, uint, PlayerCombatCacheSnapshot, ScenePersistedHealth<bool>> persist,
        Func<bool>? effectsQualified = null)
        => QualifiedAttributes(persist, effectsQualified);

    public static ScenePlayerCombatAuthority QualifiedAttributes(
        Func<long, uint, uint, uint, PlayerCombatCacheSnapshot, ScenePersistedHealth<bool>> persist,
        Func<bool>? effectsQualified = null)
    {
        ArgumentNullException.ThrowIfNull(persist);
        return new(persist, effectsQualified);
    }

    internal static bool Qualifies(PlayerCombatCacheSnapshot? cache) => cache is { Level: >= 1 and <= 100 }
        && (cache.AttributeBaseline is not null || cache is
        { Level: 1, ProfileProvenance: PlayerCombatCacheSnapshot.SupportedProfileProvenance });
}
