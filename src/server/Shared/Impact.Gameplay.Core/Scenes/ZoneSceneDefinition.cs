using Impact.Server.Domain;
using System.Collections.Concurrent;

namespace Impact.Server.Hosting;

public sealed record ZoneScenePresentation(uint PictureId, LocalSceneInteraction Interaction, bool PatrolEnabled = false,
    bool DeathCleanupQualified = false)
{
    public SceneActorPresentation? BirthPresentation { get; init; }
    public ushort? IdleMotion { get; init; }
    public float ModelScale { get; init; } = 1;
}

/// <summary>One compiled map and authoritative instance shared by its connection views.</summary>
public sealed class ZoneSceneDefinition
{
    public SharedSceneInstance World { get; }
    public LocalScenePolicy Policy { get; }
    private readonly Func<LocalScenePolicy>? runtimePolicy;
    public LocalScenePolicy RuntimePolicy => runtimePolicy?.Invoke() ?? Policy;
    private readonly ConcurrentDictionary<uint, ZoneScenePresentation> appearances;
    private readonly ConcurrentDictionary<uint, SceneBiologyDefinition> temporaryDefinitions = new();
    private readonly Func<SceneBiologyDefinition, SceneMonsterSkillProfile?>? monsterSkills;
    private readonly ConcurrentDictionary<uint, SceneBiologyPlayerCombatProfile> combatProfiles = new();
    private readonly ConcurrentDictionary<uint, CandidatePlayerMeleeTarget> furyTargets = new();
    private readonly ConcurrentDictionary<uint, bool> nativeMapMarkers = new();
    internal bool HasNativeMapMarker(uint biologyId) => nativeMapMarkers.ContainsKey(biologyId);
    public IReadOnlyDictionary<uint, SceneBiologyPlayerCombatProfile> CombatProfiles => combatProfiles;
    public IReadOnlyDictionary<uint, CandidatePlayerMeleeTarget> FuryTargets => furyTargets;
    internal void RegisterDefinition(SceneBiologyDefinition definition)
    {
        if (definition.ClientId <= ushort.MaxValue && definition.MapIconKeys.Count > 0)
            nativeMapMarkers.TryAdd(definition.ClientId, true);
        if (SceneBiologyPlayerCombatProfile.TryCreate(definition, out var combat, out _))
        {
            combatProfiles.TryAdd(definition.ClientId, combat);
            if (CandidateFuryAreaTargetPolicy.TryQualify(definition, out _))
                furyTargets.TryAdd(definition.ClientId, combat.Attributes);
        }
    }

    public IReadOnlyDictionary<uint, ZoneScenePresentation> AppearanceByPlacement => appearances;
    public int PlacementCount => AppearanceByPlacement.Count - World.InactiveActivityPlacementCount;
    private readonly int skippedPlacementCount;
    public int SkippedPlacementCount => skippedPlacementCount + World.InactiveActivityPlacementCount;
    public int ActivityManagedPlacementCount => World.ActivityManagedPlacementCount;
    public int InactiveActivityPlacementCount => World.InactiveActivityPlacementCount;
    public int OffensiveTargetPlacementCount => appearances.Values.Count(value => value.Interaction.IsOffensiveTarget);
    public int DeferredPlacementCount { get; }
    public int PatrolPlacementCount { get; }
    public IReadOnlyDictionary<SceneSpawnDisposition, int> SpawnDispositionCounts { get; }

    internal ZoneSceneDefinition(SharedSceneInstance world, LocalScenePolicy policy,
        IReadOnlyDictionary<uint, ZoneScenePresentation> appearanceByPlacement, int skippedPlacementCount,
        int patrolPlacementCount, IReadOnlyList<ScenePlacementDecision> decisions,
        Func<SceneBiologyDefinition, SceneMonsterSkillProfile?>? monsterSkills = null,
        Func<LocalScenePolicy>? runtimePolicy = null)
    {
        World = world;
        this.monsterSkills = monsterSkills;
        Policy = policy;
        this.runtimePolicy = runtimePolicy;
        appearances = new(appearanceByPlacement);
        this.skippedPlacementCount = skippedPlacementCount;
        DeferredPlacementCount = decisions.Count(decision => !decision.SpawnEligible);
        PatrolPlacementCount = patrolPlacementCount;
        SpawnDispositionCounts = new System.Collections.ObjectModel.ReadOnlyDictionary<SceneSpawnDisposition, int>(
            decisions.GroupBy(decision => decision.SpawnDisposition)
                .ToDictionary(group => group.Key, group => group.Count()));
        World.ConfigureEffectSummons(PrepareEffectSummon, RegisterEffectSummon,
            placementId => appearances.TryRemove(placementId, out _));
    }

    private LocalScenePlacement? PrepareEffectSummon(CandidateEffectSummonCommand command)
    {
        var definition = command.Definition;
        var type = LocalSceneInteraction.FromDefinition(definition).Type;
        if (command.FixedEmitterProfile is { BirthEffectEmitterOnly: true, Attacker: null, Gaps.Count: 0 } emitter)
        {
            if (command.IsOwned || type != 4 || definition.TemplateCategory is null || command.LifetimeTenths <= 0
                || emitter.BiologyId != definition.ClientId || emitter.AiId != definition.TemplateAiClientId
                || emitter.Actions.Count != 0 || emitter.CandidateBirthEffects.Count == 0 || emitter.Effects is null
                || definition.TemplateMaxHp is null or 0 || definition.TemplateLevel is null or 0) return null;
            return SceneDefinitionFactory.CreateBiologyPlacement(new("fixed-effect-emitter", null, -1, definition.ClientId,
                "0", 0, 0, definition, null, [], null), 0, null, false, null, emitter)
                with { IsOffensiveTarget = false, AiProfile = null, AutomaticCombatProfile = null, DeathCleanupProfile = new(false) };
        }
        if (command.PassiveFollower)
        {
            if (!command.IsOwned || command.OwnedType is not (5 or 6) || type is not (3 or 4 or 5)
                || definition.TemplateMaxHp is null or 0 || definition.TemplateLevel is null or 0
                || LocalSceneAppearance.PictureId(definition) is null) return null;
            var followerSkills = new SceneMonsterSkillProfile(definition.ClientId, definition.TemplateAiClientId ?? 0,
                [], new Dictionary<ushort, SceneMonsterSkillAction>(), null, SceneBiologyPlayerCombatProfile.GetBodyRadius(definition), []);
            return SceneDefinitionFactory.CreateBiologyPlacement(new("effect-follower", null, -1, definition.ClientId,
                "0", 0, 0, definition, null, [], null), 0, null, false, null, followerSkills)
                with { IsOffensiveTarget = false, AiProfile = null, AutomaticCombatProfile = null, DeathCleanupProfile = new(false) };
        }
        if ((!command.IsOwned ? type is not (2 or 3 or 5) : type != 4) || definition.TemplateMaxHp is null or 0 || definition.TemplateLevel is null or 0
            || LocalSceneAppearance.PictureId(definition) is null
            || !command.IsOwned && SceneBiologyDeathCleanupProfile.Create(definition, allowToolTargets: true) is null) return null;
        var skills = monsterSkills?.Invoke(definition);
        if (command.IsOwned)
        {
            // Pet AI/timelines are the same current resources; the scene uses
            // a friendly owner/target policy instead of monster aggro.
            if (!command.UseTemplateBirthEffects && skills is not null)
                skills = skills with { CandidateBirthEffects = [] };
            var idle = skills is { IdleOwned: true, Gaps.Count: 0, Phases.Count: 3, Actions.Count: 0,
                    CandidateBirthEffects.Count: 0, KnownSkillIds.Count: 0, WhiffSkills.Count: 0 }
                && skills.BiologyId == definition.ClientId && skills.AiId == definition.TemplateAiClientId
                && definition.TemplateCategory == 6 && definition.RawFields.Count == 71
                && definition.RawFields.Skip(29).Take(3).All(value => value is "" or "0");
            if (type != 4 || skills?.Attacker is null
                || skills.Actions.Count == 0 && skills.CandidateBirthEffects.Count == 0 && !idle
                || skills.CandidateBirthEffects.Any(id => skills.Effects?.Programs(id).Program is not { Gaps.Count: 0 }))
            {
                Console.WriteLine($"owned summon profile refused: template={definition.ClientId}, ai={definition.TemplateAiClientId}, "
                    + $"actions={skills?.Actions.Count}, birth={skills?.CandidateBirthEffects.Count}, idle={idle}, "
                    + $"reason={(skills is null ? "current-owned-ai-profile-unavailable" : skills.Gaps.Count != 0
                        ? string.Join(';', skills.Gaps) : "no-qualified-action-birth-or-idle-owned-shape")}");
                return null;
            }
            var petPlacement = SceneDefinitionFactory.CreateBiologyPlacement(new("owned-effect-summon", null, -1, definition.ClientId,
                "0", 0, 0, definition, null, [], null), 0, null, false, null, skills);
            return petPlacement with
            {
                IsOffensiveTarget = false,
                AiProfile = null,
                AutomaticCombatProfile = null,
                DeathCleanupProfile = new(false),
                MonsterSkills = skills
            };
        }
        var placement = SceneDefinitionFactory.CreateBiologyPlacement(new("effect-summon", null, -1, definition.ClientId,
            "0", 0, 0, definition, null, [], null), 0, null, false, null, skills);
        // An ordinary summoned monster retains the existing AI/combat owner;
        // unresolved combat inputs must not turn it into an inert prop.
        return type == 5 && (placement.AiProfile is null || placement.AutomaticCombatProfile is null
            && skills?.Actions.Count is not > 0) ? null : placement;
    }

    private void RegisterEffectSummon(uint placementId, CandidateEffectSummonCommand command)
    {
        var definition = command.Definition;
        RegisterDefinition(definition);
        temporaryDefinitions.TryAdd(definition.ClientId, definition);
        var model = LocalSceneAppearance.SelectModel(definition)
            ?? throw new InvalidDataException("Summon model candidate and scale are unavailable.");
        appearances.TryAdd(placementId, new(model.PictureId,
            LocalSceneInteraction.FromDefinition(definition), false, true) { ModelScale = model.Scale });
    }

    public SceneBiologyDefinition? GetTemporaryDefinition(uint biologyId) => temporaryDefinitions.GetValueOrDefault(biologyId);

    public void InstallEidolon(ScenePlayerLease owner, EidolonSceneChange change,
        EidolonSceneAppearance? appearance, uint cooldownTenths, SceneMapActionReservation reservation)
        => World.InstallMapEidolon(owner, change, appearance, cooldownTenths, id =>
        {
            if (!appearances.TryAdd(id, new(appearance!.PictureId, new(5, 0), false, false)))
                throw new InvalidDataException("Eidolon scene placement identity collision.");
        }, reservation);

    public PreparedTemporaryBiology PrepareTemporaryBiology(SceneBiologyDefinition definition, SceneMonsterSkillProfile? skills = null)
    {
        var interaction = LocalSceneInteraction.FromDefinition(definition);
        if (!interaction.IsOffensiveTarget || definition.TemplateMaxHp is null or 0 || definition.TemplateLevel is null or 0
            || !SceneBiologyDefinition.SupportsTemplateLevel(definition.ClientId)
            || LocalSceneAppearance.SelectModel(definition) is not { } model
            || SceneBiologyDeathCleanupProfile.Create(definition) is null)
            throw new InvalidDataException($"C_Biology.ini/{definition.ClientId}: missing qualified monster type, model, HP, level or death lifecycle.");
        var placement = SceneDefinitionFactory.CreateBiologyPlacement(new("GM", null, -1, definition.ClientId,
            "0", 0, 0, definition, null, [], null), 0, null, false, null, skills ?? monsterSkills?.Invoke(definition));
        return new(definition, placement, new(model.PictureId, interaction, false, true) { ModelScale = model.Scale });
    }

    public IReadOnlyList<SharedSceneActor> InstallTemporaryBiology(ScenePlayerLease source, PreparedTemporaryBiology prepared,
        int count, SceneMapActionReservation? commonReservation = null)
        => World.SpawnTemporaryBiology(source, prepared.Placement, count, id =>
        {
            RegisterDefinition(prepared.Definition);
            temporaryDefinitions.TryAdd(prepared.Definition.ClientId, prepared.Definition);
            if (!appearances.TryAdd(id, prepared.Presentation))
                throw new InvalidDataException("Temporary scene presentation identity collision.");
        }, commonReservation);

    public IReadOnlyList<SharedSceneActor> SpawnTemporaryBiology(ScenePlayerLease source, SceneBiologyDefinition definition,
        int count, SceneMonsterSkillProfile? skills = null) => InstallTemporaryBiology(source,
            PrepareTemporaryBiology(definition, skills), count);
}

public sealed record PreparedTemporaryBiology(SceneBiologyDefinition Definition, LocalScenePlacement Placement,
    ZoneScenePresentation Presentation);
