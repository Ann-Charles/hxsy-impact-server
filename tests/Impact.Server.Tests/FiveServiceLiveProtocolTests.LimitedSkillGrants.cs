using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;

internal static partial class FiveServiceLiveProtocolTests
{
    private static async Task ExistingQuestLimitedSkillsProposal(BusinessDatabaseTarget target, Character character)
    {
        CharacterInitialProfile profile;
        using (var db = BusinessDatabase.Open(target, readOnly: true))
        using (var tx = db.BeginTransaction(deferred: true, readOnly: true))
        { profile = new CharacterAssetReadContext(db, tx, character.AccountId, character.Id).Profile; tx.Commit(); }
        var resources = Resources();
        var items = new ClientItemCatalog(new(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256), resources);
        var partners = new ClientEidolonCatalog(resources);
        var actualOwned = new EidolonStore(target, new InventoryStore(target, items.GetItem), partners.GetEidolon,
            partners.GetKey, partners.GetWash).Get(character.AccountId, character.Id, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()).Owned;
        var audit = new ClientWeaponInfusionEffectCatalog(resources).AuditCurrentRows();
        var report = new { Runtime = LimitedTemporarySkillReplay(character, profile, resources),
            Dispatcher = LimitedSkillDispatcherReplay(character, profile, resources),
            SceneEventCycles = SceneEventCycleQualificationTests.VerifyCanonical(resources),
            Infusion = new { ActualOwned = actualOwned.Count, Rows = audit.Count,
                SupportedRows = audit.Count(row => row.Supported), RejectedRows = audit.Count(row => !row.Supported),
                Rejections = audit.Where(row => !row.Supported),
                ActualRosterReplay = actualOwned.Count == 0
                    ? (object)new { Boundary = "Not executed: retained account has no actual owned Eidolon; ownership was not fabricated." }
                    : WeaponInfusionTests.VerifyCanonicalEffects(resources, profile, actualOwned) } };
        var path = Path.GetFullPath(Environment.GetEnvironmentVariable("HXSY_EXISTING_QUEST_EVIDENCE")!);
        Directory.CreateDirectory(path);
        await File.WriteAllTextAsync(Path.Combine(path, "limited-skills-proposal.json"), JsonSerializer.Serialize(report,
            new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine("Current limited-skill instance/use/expiry component replay passed; no persistent write or native gameplay claim.");
    }

    private static object LimitedTemporarySkillReplay(Character character, CharacterInitialProfile profile, ClientResourceCatalog resources)
    {
        var effects = new CurrentSkillEffectCatalog(resources);
        var rows = resources.GetAll("C_Enchant.ini").Where(row => new[] { 9, 16, 23, 30 }.Any(index => row.Fields[index] == "2006")).ToArray();
        var programs = rows.Select(row => effects.Programs.Get(row.ClientId!.Value)).ToArray();
        var complete = programs.Where(lookup => lookup.Program is { Gaps.Count: 0 }).Select(lookup => lookup.Program!).ToArray();
        var grant = effects.Programs.Get(155513).Program!;
        Require(grant is { Gaps.Count: 0 } && grant.LimitedSkillGrants is [{ SkillId: 51237, Uses: 3 }],
            "Current infusion extra-skill source 155513/2006 input is not fully decoded.");
        var clock = new QuestPrefaceClock();
        var world = new SharedSceneInstance(new("S002"), [], clock); world.UseScheduledSnapshots();
        var lease = world.RegisterPlayer(checked((uint)character.Id), character.Id, new(10, 10),
            profile.CurrentHp, profile.MaxHp, profile.Level, initializingMapActor: true); world.MarkMapPlayerReady(lease);
        var owner = new CombatEffectEntity(lease.ActorId, lease.Token);
        var runtime = new CandidateCombatEffectRuntime(id => effects.Programs.Get(id), (_, _, _) => null, _ => 0);
        Require(world.TryPrepareSpellParticipants(lease, runtime, out _), "Limited skill participant registration failed.");
        Apply(600);
        Require(runtime.TemporarySkillUses(owner).GetValueOrDefault((ushort)51237) == 3
            && world.ReadMapTemporarySkills(lease).GetValueOrDefault((ushort)51237) == 1, "Current 2006 did not grant exactly 3 usable casts.");
        var preview = runtime.PrepareTemporarySkillUse(owner, 51237, Guid.NewGuid(), TimeSpan.Zero);
        Require(preview.CanCommit && runtime.TemporarySkillUses(owner)[51237] == 3,
            "An uncommitted/rejected cast preparation consumed a use.");
        for (var count = 2; count >= 0; count--)
        {
            var cast = Guid.NewGuid();
            Require(world.TryCommitCombatEffectState(runtime.PrepareTemporarySkillUse(owner, 51237, cast, TimeSpan.Zero)),
                "A qualified successful-cast source could not consume its remaining use.");
            Require(runtime.TemporarySkillUses(owner).GetValueOrDefault((ushort)51237) == count,
                "A successful source consumed more or less than one limited use.");
            Require(world.TryCommitCombatEffectState(runtime.PrepareTemporarySkillUse(owner, 51237, cast, TimeSpan.Zero))
                && runtime.TemporarySkillUses(owner).GetValueOrDefault((ushort)51237) == count,
                "Replayed successful cast/slice/recipient consumed a second use.");
        }
        Require(runtime.Snapshot(owner).Any(instance => instance.Definition.EffectId == 155513)
            && world.ReadMapTemporarySkills(lease).GetValueOrDefault((ushort)51237) == 0,
            "Zero budget removed another mixed effect lifetime or retained the granted skill.");
        Require(world.TryReadCombatEnchantState(owner, out var known) && known!.RuntimeTemporarySkillsComplete
            && !new ClientTemporarySkillCatalog(resources).Project(known).ContainsKey(51237),
            "Map→Game projection regenerated an exhausted skill from its still-present Buff.");
        Require(world.CaptureCommittedPlayerEnchants(lease).RuntimeTemporarySkillsComplete
            && !new ClientTemporarySkillCatalog(resources).Project(world.CaptureCommittedPlayerEnchants(lease)).ContainsKey(51237)
            && world.ReadMapCommittedEnchants(lease).RuntimeTemporarySkillsComplete,
            "The production Map business capture discarded exact exhausted-skill facts.");
        Require(world.TryCommitPlayerHealth(lease, actor =>
        {
            Require(world.CaptureCommittedPlayerEnchants(lease).RuntimeTemporarySkillsComplete,
                "A resource callback's retained source discarded temporary skill metadata.");
            return new ScenePersistedHealth<bool>(true, actor.CurrentHp, actor.MaxHp);
        }, out _, memoryOnly: true), "A player resource callback failed while the exhausted source Buff remained active.");
        var state = Impact.Persistence.Contracts.ArchiveJson.DeserializeValue<SceneKnownEnchantState>(
            Impact.Persistence.Contracts.ArchiveJson.ToElement(known));
        Require(state.RuntimeTemporarySkillsComplete && !new ClientTemporarySkillCatalog(resources).Project(state).ContainsKey(51237),
            "Cross-service value codec lost the exhausted runtime source fact.");
        Require(world.TryCommitCombatEffectState(runtime.PrepareRemoval(owner, [155513, 155514])), "Limited source cleanup failed.");
        Apply(10);
        Require(world.TryCommitCombatEffectState(runtime.PrepareTemporarySkillUse(owner, 51237, Guid.NewGuid(), TimeSpan.Zero))
            && runtime.TemporarySkillUses(owner)[51237] == 2, "A new independent source did not start its own use budget.");
        clock.Advance(TimeSpan.FromSeconds(2)); world.AdvanceScheduledFrame();
        Require(!runtime.TemporarySkillUses(owner).ContainsKey(51237) && !world.ReadMapTemporarySkills(lease).ContainsKey(51237),
            "Natural source expiry retained limited uses/skill availability.");
        var durable = runtime.PrepareBatch([new(155513, owner, owner, 1, 1, 600) { PersistSelfEffect = true }], TimeSpan.FromSeconds(2));
        Require(!durable.Result.Accepted && durable.Result.Reason == "limited-skill-grant-durable-budget-unavailable",
            "A source without a durable exact-use format could reset its uses through relog.");
        Require(world.TryCommitCombatEffectState(runtime.PrepareRemoval(owner, [155513, 155514])), "Expiry child cleanup failed.");
        Apply(600);
        Require(world.TryCommitCombatEffectState(runtime.PrepareTemporarySkillUse(owner, 51237, Guid.NewGuid(), world.ReadSceneElapsed()))
            && runtime.TemporarySkillUses(owner)[51237] == 2, "Retirement source did not retain its real partial budget.");
        Require(world.FreezeMapPlayerRetirement(lease)
            && world.TryCaptureRetiredMapPlayer(lease, out _, out _, out var persisted, out _, out _)
            && persisted.All(instance => instance.Definition.EffectId is not (155512 or 155513 or 155514))
            && !runtime.ContainsOwner(owner) && world.ReadMapTemporarySkills(lease).Count == 0,
            "Ordinary retirement failed, persisted a transient budget, or retained its old owner source.");
        var skillCatalog = new ClientSkillCatalog(resources); var targeted = new ClientTargetedSkillCatalog(resources);
        var skills = complete.SelectMany(program => program.LimitedSkillGrants).Select(source => source.SkillId).Distinct().ToArray();
        return new { Boundary = "Retained real role read-only; exact production graph/source budget component replay. Actual skill-wire casts remain separate.",
            CurrentSources = rows.Length, CompleteGraphs = complete.Length, SourceEffect = 155513, Skill = 51237, Uses = 3,
            NoCommitNoUse = true, Replay = true, ZeroRemovesSkillOnly = true, CrossServiceProjection = true,
            NaturalExpiry = true, SourceEndedOnRetirement = true, UnsupportedDurableSourceRejected = true,
            SkillFamilies = skills.Select(id =>
            {
                var learning = skillCatalog.GetByClientId(id); var definition = targeted.Get(id, 1, out var reason);
                return new { Id = id, learning?.Kind, learning?.ClassMask, learning?.MainRequiredLevel,
                    Target = definition?.TargetMode, Shape = definition?.AreaShapeMode, definition?.IsSelfMovementUtility,
                    TargetDiagnostic = reason };
            }),
            RemainingGraphs = programs.Where(p => p.Program is not { Gaps.Count: 0 }).Select(p => new { p.Program?.Definition.EffectId, p.Reason, p.Program?.Gaps }) };

        void Apply(int duration)
        {
            var proposal = runtime.PrepareBatch([new(155513, owner, owner, 1, 1, duration)], world.ReadSceneElapsed());
            Require(proposal.Result.Accepted && world.TryCommitCombatEffectState(proposal),
                "Current limited-source effect graph could not install: " + proposal.Result.Reason);
        }
    }

    private static object LimitedSkillDispatcherReplay(Character character, CharacterInitialProfile retained, ClientResourceCatalog resources)
    {
        Require(PlayerOffensiveCacheSnapshot.TryCreate(retained, out var cache), "Retained role lacks its actual offensive cache.");
        var clock = new QuestPrefaceClock();
        var world = new SharedSceneInstance(new("S002"),
            [new LocalScenePlacement(1, 47941, new(10, 10), IsOffensiveTarget: true, InitialMaxHp: 100000, InitialLevel: checked((byte)retained.Level))], clock);
        var lease = world.RegisterPlayer(checked((uint)character.Id), character.Id, new(10, 10), retained.MaxHp, retained.MaxHp,
            retained.Level, offensiveCache: cache);
        var entity = new CombatEffectEntity(lease.ActorId, lease.Token);
        var targetId = world.Snapshot().Actors.Single(actor => actor.Kind == SceneActorKind.Biology).ActorId;
        Require(world.TryGetBiologyCombatTarget(lease, targetId, out var target), "Dispatcher target incarnation is unavailable.");
        var effects = new CurrentSkillEffectCatalog(resources);
        var runtime = new CandidateCombatEffectRuntime(id => effects.Programs.Get(id), (_, _, _) => null, _ => 0);
        Require(world.TryPrepareSpellParticipants(lease, runtime, out _), "Dispatcher source registration failed.");
        var sourceRow = resources.GetByClientId("C_Spell.ini", 51237).Single();
        // Bounded damage/timeline inputs isolate real generic Start/prepare/
        // cancel dispatch. This does not claim the spell's native damage/timing.
        var definition = new CurrentTargetedSkillDefinition(51237, 0, 2030, 51237, 0, 0, 10, 0, 0, 1,
            new(100, 0, 0, 0, 0, 0, 0, 0, 0), resources.GetSourceInfo("C_Spell.ini")!.Sha256,
            "bounded-dispatcher-test", sourceRow.Fields) { Presentation = new(0, 0, 1) };
        var baseProfile = new ScenePlayerTargetSkillProfile(definition,
            new(checked((byte)retained.Level), 1, 100, 0, 100, 0, 0), cache!, [TimeSpan.FromMilliseconds(200)], 0, 0, 10,
            "Retained role; bounded damage/timing; production Start dispatcher");
        var targetAttributes = new CandidatePlayerMeleeTarget(checked((byte)retained.Level), 1, 0, 0);
        Apply(600);
        var qualified = Profile();
        var original = world.TryReserveMapAction(Guid.NewGuid(), lease, [new(target!.Actor.ActorId, target.Incarnation)])!;
        Require(world.PreflightMapTargetSkill(original, target, targetAttributes, qualified, 0) is null
            && Uses() == 3, "Actual common Map preflight consumed a use before its resource boundary.");
        original.AbortBeforeCommit();
        Require(Uses() == 3 && Begin(qualified, false) == ScenePlayerTargetSkillError.ResourceRejected && Uses() == 3,
            "Common Abort or actual resource rejection consumed the fixed source budget.");
        Require(Begin(qualified, true) is null && Uses() == 2,
            "A successful instant Start did not settle one prequalified source before native Started.");
        world.StopPlayerActions(lease); clock.Advance(TimeSpan.FromTicks(1));
        var preparation = Profile() with { Preparation = new(51237, 1), HitOffsets = [TimeSpan.FromMilliseconds(300)] };
        Require(Begin(preparation, true) is null && Uses() == 2, "Preparing consumed a use before Start.");
        world.StopPlayerActions(lease); clock.Advance(TimeSpan.FromMilliseconds(100) + TimeSpan.FromTicks(1));
        Require(Uses() == 2, "Preparation cancellation failed to retain the unconsumed budget.");
        preparation = Profile() with { Preparation = new(51237, 1), HitOffsets = [TimeSpan.FromMilliseconds(300)] };
        Require(Begin(preparation, true) is null, "The second prepared Start was refused.");
        clock.Advance(TimeSpan.FromMilliseconds(100)); world.DispatchPlayerTargetSkills();
        Require(Uses() == 1, "Real preparation completion did not consume one Start use.");
        world.StopPlayerActions(lease); clock.Advance(TimeSpan.FromTicks(1));
        var hp = Hp();
        Require(Begin(Profile(), true) is null && Uses() == 0
            && !world.TryQualifyMapTemporarySkillUse(lease, 51237, out _),
            "Last Start retained a fourth admission source or failed to consume its exact final use.");
        clock.Advance(TimeSpan.FromMilliseconds(250)); world.DispatchPlayerTargetSkills();
        Require(Hp() < hp && Uses() == 0, "The already paid final cast was canceled after its source reached zero.");
        world.StopPlayerActions(lease); clock.Advance(TimeSpan.FromTicks(1));
        Clear(); Apply(1);
        var expires = Profile() with { Preparation = new(51237, 10), HitOffsets = [TimeSpan.FromMilliseconds(1200)] };
        hp = Hp(); Require(Begin(expires, true) is null, "Expiry preparation was not accepted initially.");
        clock.Advance(TimeSpan.FromSeconds(2)); world.DispatchPlayerTargetSkills();
        Require(Hp() == hp && Uses() == 0 && world.ReadPlayerTargetSkillFaults().Any(f => f.Reason.Contains("limited-skill", StringComparison.Ordinal)),
            "A source that expired during preparation produced a free successful cast.");
        Clear(); Apply(600); clock.Advance(TimeSpan.FromTicks(1));
        Require(Begin(baseProfile, true) is null && Uses() == 3,
            "A permanent/unlimited approved source burned an overlapping limited budget.");
        world.StopPlayerActions(lease); clock.Advance(TimeSpan.FromTicks(1));
        Clear(); Apply(1);
        var delayed = world.TryReserveMapAction(Guid.NewGuid(), lease, [new(target!.Actor.ActorId, target.Incarnation)])!;
        var fixedStart = delayed.Inspect(Profile);
        Require(world.PreflightMapTargetSkill(delayed, target, targetAttributes, fixedStart, 0) is null && Uses() == 3,
            "The original common action did not prequalify its fixed budget before resource acceptance.");
        clock.Advance(TimeSpan.FromSeconds(2)); world.Snapshot();
        Require(delayed.Install(() => Begin(fixedStart, true) is null) && Uses() == 2,
            "Delayed common Finalize recomputed expiry instead of using the original reserved Start budget.");
        delayed.ConfirmCompletion();
        world.StopPlayerActions(lease); world.UnregisterPlayer(lease);
        return new { Boundary = "Actual generic dispatcher with bounded damage/timing; no native spell damage or live protocol claim.",
            CommonPreflightAbort = true, ResourceReject = true, PreparationCancel = true, SuccessfulStart = true,
            PaidFinalCast = true, PreparationExpiryRejectsBeforeDamage = true, PermanentPriority = true, DelayedCommonFixedSource = true };

        uint Uses() => runtime.TemporarySkillUses(entity).GetValueOrDefault((ushort)51237);
        uint Hp() => world.Snapshot().Actors.Single(actor => actor.ActorId == targetId).CurrentHp;
        ScenePlayerTargetSkillProfile Profile()
        {
            Require(world.TryQualifyMapTemporarySkillUse(lease, 51237, out var source) && source is not null,
                "No exact limited source could be captured for the next Start.");
            return baseProfile with { LimitedSkillSource = source, FormulaSourceState = world.ReadMapCommittedEnchants(lease) };
        }
        ScenePlayerTargetSkillError? Begin(ScenePlayerTargetSkillProfile profile, bool accept)
        {
            var result = world.TryBeginPlayerTargetSkill(lease, target!, targetAttributes, profile, () => new(accept), out var plan);
            if (result is null && profile.FormulaSourceState is { } original)
                Require(plan!.Profile.FormulaSourceState is { RuntimeTemporarySkillsComplete: true } frozen
                    && frozen.RuntimeTemporarySkills.Count == original.RuntimeTemporarySkills.Count
                    && frozen.RuntimeTemporarySkills.All(p => original.RuntimeTemporarySkills.GetValueOrDefault(p.Key) == p.Value),
                    "The real Start profile freeze dropped its exact temporary-skill source metadata.");
            return result;
        }
        void Clear() => Require(world.TryCommitCombatEffectState(runtime.PrepareRemoval(entity, [155513, 155514])), "Dispatcher source removal failed.");
        void Apply(int duration)
        {
            var proposal = runtime.PrepareBatch([new(155513, entity, entity, 1, 1, duration)], world.ReadSceneElapsed());
            Require(proposal.Result.Accepted && world.TryCommitCombatEffectState(proposal), "Dispatcher source grant failed.");
        }
    }
}
