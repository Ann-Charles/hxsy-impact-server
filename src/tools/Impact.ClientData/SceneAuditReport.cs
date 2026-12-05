using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence.ClientData;

internal static class SceneAuditReport
{
    public static object Build(SceneMapData map, string gameHash, string indexHash)
    {
        var clock = new AuditClock();
        var scene = ZoneSceneRuntime.CreateSharedScene(map, clock);
        var firstSnapshot = scene.World.Snapshot();
        var initial = firstSnapshot.Actors.ToDictionary(actor => actor.ActorId);
        var initialGenerators = scene.World.ReadGeneratorStates();
        var everMoved = new HashSet<uint>();
        var restObserved = new HashSet<uint>();
        IReadOnlyDictionary<uint, SharedSceneActor> later = initial;
        for (var tick = 0; tick < 600; tick++)
        {
            clock.Advance(TimeSpan.FromMilliseconds(500));
            later = scene.World.Snapshot().Actors.ToDictionary(actor => actor.ActorId);
            foreach (var actor in later.Values)
            {
                if (actor.Position != initial[actor.ActorId].Position) everMoved.Add(actor.PlacementId);
                if (actor.PatrolMotion is { IsMoving: false }) restObserved.Add(actor.PlacementId);
            }
        }
        var finalSnapshot = scene.World.Snapshot();
        var rows = map.Biology.Select(source =>
        {
            var decision = ScenePlacementPolicy.Evaluate(source);
            var interaction = LocalSceneInteraction.FromDefinition(source.Definition);
            var attributes = EmptyEffectAttributes(source.Definition, out var attributeIssue);
            var automaticCombat = SceneAutomaticOrdinaryAttackProfile.Create(source.Definition,
                SceneOrdinaryAiProfileFactory.CreateForPlacement(source));
            var sourceActors = initial.Values.Where(actor => actor.PlacementId == source.ClientId).ToArray();
            var actor = sourceActors.FirstOrDefault();
            var spawned = actor is not null;
            var moved = sourceActors.Any(actor => later[actor.ActorId].Position != actor.Position);
            var patrolEnabled = spawned && scene.AppearanceByPlacement[actor!.PlacementId].PatrolEnabled;
            if (moved && !decision.PatrolEligible)
                throw new InvalidDataException($"Placement {source.ClientKey} moved without patrol permission.");
            return new
            {
                placement = source.ClientKey,
                biologyId = source.BiologyClientId,
                source.SourceRow,
                source.Definition.DisplayName,
                spawnDefinition = source.SpawnDefinition,
                initialActorCount = sourceActors.Length,
                initialActors = sourceActors,
                candidateGeneratorProfile = CandidateSceneGeneratorProfile.Create(source),
                currentGeneratorPoints = source.Patrol is null ? null : CandidateSceneGeneratorProfile.ReadPoints(source.Patrol),
                runtimeGeneratorState = initialGenerators.GetValueOrDefault(source.ClientId ?? 0),
                source.Definition.TemplateAiClientId,
                source.Definition.TemplateAttackRange,
                source.Definition.TemplateAttackRangeWasEmpty,
                source.Definition.TemplateCategory,
                source.Definition.TemplateCategoryWasEmpty,
                source.Definition.TemplateFlags,
                source.Definition.TemplateFlagsWasEmpty,
                combatInputs = source.Definition.CandidateCombat is { } combat ? new
                {
                    combat.BiologyClientId,
                    combat.AttackIntervalRaw,
                    combat.AttackIntervalWasEmpty,
                    combat.AttackBaseRaw,
                    combat.AttackBaseWasEmpty,
                    combat.DefenceBaseRaw,
                    combat.DefenceBaseWasEmpty,
                    combat.CriticalRaw,
                    combat.CriticalWasEmpty,
                    combat.RecoverRaw,
                    combat.RecoverWasEmpty,
                    combat.CriticalDamageRaw,
                    combat.CriticalDamageWasEmpty,
                    combat.HitRaw,
                    combat.HitWasEmpty,
                    combat.WaveRaw,
                    combat.WaveWasEmpty,
                    combat.SupportsOrdinaryTemplate,
                    combat.ClientKey,
                    combat.SourceRow,
                    combat.SourceTable,
                    combat.SourceVersion,
                    combat.SourceSha256,
                    combat.ResourceHash,
                    combat.Interpretation
                } : null,
                motionModel = source.Definition.MotionModel,
                modelActionRegistry = source.Definition.ModelActions,
                automaticCombatCandidate = automaticCombat is null ? null : new
                {
                    automaticCombat.Interval,
                    actionIds = automaticCombat.Actions.Select(action => action.Timeline.ActionId).ToArray(),
                    automaticCombat.Interpretation
                },
                candidateEmptyEffectAttributes = attributes,
                candidateEmptyEffectAttributeIssue = attributeIssue,
                candidateAttackTiming = AttackTiming(source.Definition, attributes),
                deathCleanupCandidate = SceneBiologyDeathCleanupProfile.Create(source.Definition),
                meleeTimelines = source.Definition.ModelMeleeTimelines?.Select(timeline => new
                {
                    timeline.ModelKey,
                    timeline.ActionId,
                    timeline.DeclaredKeyCount,
                    timeline.AnimationName,
                    timeline.InfoClientKey,
                    timeline.InfoSourceRow,
                    timeline.SourceTable,
                    timeline.SourceVersion,
                    timeline.FormatVersion,
                    timeline.SourceSha256,
                    timeline.ResourceHash,
                    timeline.Interpretation,
                    keys = timeline.Keys.Select(key => new { key.TimeSeconds, key.Name, key.ClientKey, key.SourceRow })
                }),
                modelBounds = source.Definition.CandidateModelBounds is { } bounds ? new
                {
                    bounds.PictureId,
                    kind = bounds.Kind.ToString(),
                    bounds.ClientKey,
                    bounds.ModelFile,
                    bounds.CandidateRadius,
                    bounds.NativeValues,
                    bounds.SourceTable,
                    bounds.SourceVersion,
                    bounds.SourceRow,
                    bounds.SourceSha256,
                    interpretation = "Current original column8 / model field52 confirmed; V15 size-range geometry candidate."
                } : null,
                movementDefinition = source.Definition.CandidateAiMovement is { } ai
                    ? new
                    {
                        ai.AiClientId,
                        ai.WalkSpeed,
                        ai.RunSpeed,
                        ai.SourceTable,
                        ai.SourceVersion,
                        ai.SourceRow,
                        ai.ClientKey,
                        ai.SourceSha256,
                        ai.Interpretation,
                        runtimePrefix = ai.Runtime is { } runtime ? new
                        {
                            runtime.RoamChance,
                            runtime.RoamRange,
                            runtime.RoamRangeWasEmpty,
                            runtime.ScanChance,
                            runtime.SearchRadius,
                            runtime.SearchRadiusWasEmpty,
                            runtime.GuardRadius,
                            runtime.GuardWasEmpty,
                            runtime.Field9,
                            runtime.Field10,
                            runtime.Interpretation
                        } : null
                    } : null,
                currentSourceRouteSlots = LocalScenePatrol.ReadRoute(source.Patrol)?.Slots,
                currentSourceRouteMode = LocalScenePatrol.ReadRoute(source.Patrol)?.Mode,
                initialPatrolStates = firstSnapshot.PatrolStates?.Where(state => sourceActors.Any(actor => actor.ActorId == state.ActorId)).ToArray(),
                finalPatrolStates = finalSnapshot.PatrolStates?.Where(state => sourceActors.Any(actor => actor.ActorId == state.ActorId)).ToArray(),
                initialPatrolMotion = actor?.PatrolMotion,
                initialAiState = actor?.AiState,
                candidateAiProfile = actor?.AiState is not null ? SceneOrdinaryAiProfileFactory.CreateForPlacement(source) : null,
                runtimeAiEnabled = actor?.AiState is not null,
                runtimeAutomaticCombatQualified = spawned && actor?.AiState is not null && automaticCombat is not null,
                sourcePosition = new { source.X, source.Y },
                interactionType = interaction.Type,
                decision.SpawnEligible,
                decision.PatrolEligible,
                runtimePatrolEnabled = patrolEnabled,
                spawnDisposition = decision.SpawnDisposition.ToString(),
                patrolDisposition = decision.PatrolDisposition.ToString(),
                decision.Detail,
                compiled = spawned,
                changedPositionAfterFiveMinutes = moved,
                movedDuringFiveMinutes = spawned && everMoved.Contains(actor!.PlacementId),
                restObservedDuringFiveMinutes = spawned && restObserved.Contains(actor!.PlacementId)
            };
        }).ToArray();
        return new
        {
            gameSha256 = gameHash,
            packageIndexSha256 = indexHash,
            map.MapClientId,
            map.SceneKey,
            sourcePlacements = map.Biology.Count,
            compiledPlacements = scene.PlacementCount,
            compiledMultiAmountPlacements = rows.Count(row => row.compiled && row.spawnDefinition?.MaximumAmount > 1),
            compiledCandidateMaximumAmountSum = rows.Where(row => row.compiled)
                .Sum(row => (long)(row.spawnDefinition?.MaximumAmount ?? 0)),
            compiledActorCount = initial.Count,
            candidateGeneratorPlacements = scene.World.CandidateGeneratorPlacementCount,
            initialGeneratorStates = initialGenerators,
            finalGeneratorStates = scene.World.ReadGeneratorStates(),
            spawnQuantityPolicy = "Qualified current type5/mode3 fixed-range-zero definitions use V15 candidate capacity/point reservations, independent actor IDs and phase0 death refill. Other basic definitions retain one actor per placement; nonzero scatter, calendar and script side effects remain unavailable. Source MaximumAmount sum is candidate capacity, not the compiled actor count.",
            skippedPlacements = scene.SkippedPlacementCount,
            offensiveTargets = scene.OffensiveTargetPlacementCount,
            hpFallbackPlacements = scene.World.TemplateHpFallbackPlacementCount,
            levelFallbackPlacements = scene.World.TemplateLevelFallbackPlacementCount,
            patrolSpeedFallbackPlacements = scene.World.PatrolSpeedFallbackPlacementCount,
            candidateAiPlacements = scene.World.CandidateAiPlacementCount,
            candidateAutomaticCombatPlacements = scene.World.CandidateAutomaticCombatPlacementCount,
            monsterPlacementsWithMotionModel = rows.Count(row => row.compiled && row.interactionType == 5 && row.motionModel is not null),
            monsterPlacementsWithBaseMeleeTimeline = rows.Count(row => row.compiled && row.interactionType == 5
                && row.meleeTimelines?.Any(timeline => timeline.ActionId == 1020) == true),
            offensiveRuntimeProfiles = rows.Count(row => row.compiled && row.interactionType == 5
                && row.movementDefinition?.runtimePrefix is not null),
            offensiveProfilesWithScanChance = rows.Count(row => row.compiled && row.interactionType == 5
                && row.movementDefinition?.runtimePrefix?.ScanChance > 0),
            patrolPolicy = new
            {
                scene.Policy.PatrolSpeed,
                scene.Policy.PatrolRestSeconds,
                scene.Policy.SameGoalRestExtraSeconds,
                supportedModes = Enumerable.Range(0, 7).ToArray(),
                interpretation = "V15 modes0..6 Roam candidate; local activation and straight-line path; current parameter70 missing; events and linked completion retained as pending external consumers."
            },
            ordinaryAiPolicy = new
            {
                scene.Policy.PlayerAiRadius,
                interpretation = "Explicit V15 passive Hunt/Return candidate: local actual-damage hate, player radius1.5, guard0 ordinary45/boss75; current parameter59/60 missing; completed Return restores shared MaxHp unless candidate skip flag. Qualified ordinary melee uses a separate host clock; native player attack, skills, navigation and complex combat effects remain unavailable."
            },
            automaticCombatPolicy = new
            {
                scene.Policy.AutomaticCombatTickMilliseconds,
                interpretation = "Shared host timer only; positive current KFM1020/1120, current hit/end keys, explicit local low-level empty-effects/no-flight candidate, owned class4/level1 target cache and SQLite authority. Snapshots do not damage; this no-player five-minute audit exercises no attack."
            },
            biologyDeathCleanupPolicy = new
            {
                scene.World.CandidateDeathCleanupPlacementCount,
                scene.Policy.BiologyDeathDelayMilliseconds,
                scene.Policy.BossCorpseSeconds,
                interpretation = "V15 type5/current category candidate: first cleanup after death+500ms; qualified local generator tickets release at that phase; Boss second deadline starts at actual first execution. Reward execution remains unavailable; removed terminal journal is bounded at2048."
            },
            spawnDecisions = rows.GroupBy(row => row.spawnDisposition).OrderBy(group => group.Key)
                .Select(group => new { disposition = group.Key, count = group.Count() }).ToArray(),
            patrolDecisions = rows.GroupBy(row => row.patrolDisposition).OrderBy(group => group.Key)
                .Select(group => new { disposition = group.Key, count = group.Count() }).ToArray(),
            compiledByType = rows.Where(row => row.compiled).GroupBy(row => row.interactionType)
                .OrderBy(group => group.Key).Select(group => new
                {
                    type = group.Key,
                    count = group.Count(),
                    actorCount = group.Sum(row => row.initialActorCount),
                    patrolEnabled = group.Count(row => row.runtimePatrolEnabled),
                    candidateAiEnabled = group.Count(row => row.runtimeAiEnabled),
                    candidateAutomaticCombatEnabled = group.Count(row => row.runtimeAutomaticCombatQualified),
                    movedAfterFiveMinutes = group.Count(row => row.changedPositionAfterFiveMinutes),
                    movedDuringFiveMinutes = group.Count(row => row.movedDuringFiveMinutes),
                    restObservedDuringFiveMinutes = group.Count(row => row.restObservedDuringFiveMinutes)
                }).ToArray(),
            sourceIssues = map.Issues,
            placements = rows
        };
    }

    // This audit explicitly assumes empty combat effects. It does not qualify
    // a live actor, select an action family, or automatically schedule damage.
    private static CandidateBiologyAttributes? EmptyEffectAttributes(SceneBiologyDefinition definition, out string? issue)
    {
        issue = null;
        if (LocalSceneInteraction.FromDefinition(definition).Type != 5
            || definition.CandidateCombat is not { SupportsOrdinaryTemplate: true } combat
            || definition.TemplateLevel is not { } level) return null;
        try
        {
            return CandidateBiologyAttributeCalculator.Calculate(combat, level,
                CandidateBiologyAttributeBranch.OrdinaryLowLevelEmptyCombatEffects,
                CandidateBiologyAttributeParameters.V15Defaults);
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException)
        {
            issue = error.Message;
            return null;
        }
    }

    private static object? AttackTiming(SceneBiologyDefinition definition, CandidateBiologyAttributes? attributes)
    {
        if (LocalSceneInteraction.FromDefinition(definition).Type != 5
            || definition.CandidateCombat is not { SupportsOrdinaryTemplate: true } combat
            || definition.TemplateLevel is not { } level) return null;
        if (attributes is null) return new { detail = "No qualified candidate empty-effect final attributes." };
        var finalRecover = attributes.FinalRecover;
        CandidateOrdinaryAttackInterval interval;
        try
        {
            interval = CandidateOrdinaryAttackTiming.CalculateInterval(combat.AttackIntervalRaw,
                finalRecover, level, 0, CandidateOrdinaryAttackTimingParameters.V15OrdinaryDefaults);
        }
        catch (InvalidOperationException error)
        {
            return new { detail = error.Message };
        }
        var timeline = definition.ModelMeleeTimelines?.SingleOrDefault(value => value.ActionId == 1020);
        object? slices = null;
        string? issue = null;
        if (timeline is not null)
        {
            try
            {
                var candidate = CandidateOrdinaryAttackTiming.CreateSlices(interval, timeline, TimeSpan.Zero,
                    CandidateMotionTimeQuantization.TruncateCurrentSecondsToV15Tenths);
                slices = new
                {
                    candidate.QuantizedEndTenths,
                    candidate.BudgetTenths,
                    candidate.TimeScale,
                    cuts = candidate.Slices.Select(value => new
                    {
                        value.Index,
                        value.SourceKey.TimeSeconds,
                        value.SourceKey.Name,
                        value.SourceKey.SourceRow,
                        value.QuantizedSourceTenths,
                        value.DelayTenths,
                        value.Deadline
                    }),
                    candidate.Interpretation
                };
            }
            catch (ArgumentException error) { issue = error.Message; }
            catch (InvalidOperationException error) { issue = error.Message; }
        }
        else issue = "No current base-family 1020 timeline; no fallback hit was created.";
        return new
        {
            assumedEffects = "Explicit empty combat effects; final Recover uses the V15 candidate float32 multiply/divide/lround getter before clamping.",
            finalRecover,
            interval,
            baseFamilyAction = timeline?.ActionId,
            slices,
            issue,
            interpretation = "Audit-only candidate calculation. Live execution separately requires current KFM positive actions, ordinary AI phase, target lease/cache and owner-bound SQLite authority."
        };
    }

    private sealed class AuditClock : TimeProvider
    {
        private long ticks;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => ticks;
        public void Advance(TimeSpan value) => ticks += value.Ticks;
    }
}
