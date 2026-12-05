using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Microsoft.Data.Sqlite;

internal static partial class FiveServiceLiveProtocolTests
{
    // Reproduces the actual retained character's113298 refusal without a
    // login, asset write, new identity or forced quest/combat progression.
    internal static async Task SceneEventFormulaRepro()
    {
        var evidence = Path.GetFullPath(Environment.GetEnvironmentVariable("HXSY_EXISTING_QUEST_EVIDENCE")
            ?? throw new InvalidDataException("Select a scene-event formula evidence directory."));
        Directory.CreateDirectory(evidence);
        var resources = Resources();
        var effects = new CurrentSkillEffectCatalog(resources);
        var definitions = new ClientCombatEffectCatalog(resources);
        var counts = new Dictionary<uint, int> { [1076] = 0, [1077] = 0, [1078] = 0 };
        var examples = counts.Keys.ToDictionary(kind => kind, _ => new List<uint>());
        var familyIds = new HashSet<uint>();
        // Coverage reads only identity and the four real macro columns from
        // the existing dictionary. No payload duplication or parallel source.
        using (var db = new SqliteConnection(new SqliteConnectionStringBuilder
            { DataSource = resources.DatabasePath, Mode = SqliteOpenMode.ReadOnly }.ToString()))
        {
            db.Open();
            using var fields = db.CreateCommand();
            fields.CommandText = "SELECT sql_column FROM field_dictionary WHERE source_table='C_Enchant.ini' AND source_column IN (10,17,24,31) ORDER BY source_column";
            using var reader = fields.ExecuteReader();
            var names = new List<string>();
            while (reader.Read()) names.Add(reader.GetString(0));
            Require(names.Count == 4 && names.All(name => name.All(c => char.IsLetterOrDigit(c) || c == '_')),
                "Current effect macro dictionary differs from the original four slots.");
            reader.Close();
            using var rows = db.CreateCommand();
            rows.CommandText = "SELECT client_id," + string.Join(',', names) + " FROM data_enchant ORDER BY client_id";
            using var values = rows.ExecuteReader();
            while (values.Read())
            {
                var id = checked((uint)values.GetInt64(0));
                for (var slot = 1; slot <= 4; slot++)
                    if (!values.IsDBNull(slot) && uint.TryParse(values.GetString(slot), out var kind) && counts.ContainsKey(kind))
                    { counts[kind]++; examples[kind].Add(id); familyIds.Add(id); }
            }
        }
        var representatives = new List<object>();
        foreach (var (kind, ids) in examples)
        {
            CandidateCombatEffectProgram? selected = null;
            foreach (var id in ids.Distinct())
            {
                var source = definitions.Get(id).Definition;
                if (source is null) continue;
                var macro = source.Macros.First(value => value.Kind == kind);
                var compiled = effects.Programs.CommandFactory.Compile(source with { Macros = [macro], EventMacroSlots = [] });
                if (compiled.Gaps.Count != 0) continue;
                selected = compiled; break;
            }
            Require(selected is not null, $"No current typed scene command representative for macro{kind}.");
            var program = selected!;
            SceneKnownEnchantState State(CandidateCombatEffectProgram value) => new(true,
                new Dictionary<uint, ushort> { [value.Definition.EffectId] = 1 })
                { EquipmentEventPrograms = new Dictionary<uint, CandidateCombatEffectProgram> { [value.Definition.EffectId] = value } };
            Require(effects.TryQualifyUnmodifiedSpellSource(State(program), out var qualified, out var reason)
                && qualified is { Formula.GlobalLevel: 0, Formula.SpellGroupLevel: 0, Formula.SkillKindLevel: 0,
                    Duration.SpellAdditionTenths: 0, Duration.GroupAdditionTenths: 0 }
                && effects.TryQualifyOrdinarySpellTarget(State(program), out _), $"Typed scene macro{kind}: {reason}");
            foreach (var invalid in new[]
            {
                program with { Gaps = ["unconsumed-scene-command"] },
                program with { Once = [] },
                program with { Once = program.Once.Select(command => command with { SourceSlot = command.SourceSlot + 10 }).ToArray() },
                program with { Once = [kind == 1076 ? new CandidateEffectSayCommand(program.Once.Single().SourceSlot, "wrong typed consumer")
                    : new CandidateEffectSceneEventCommand(program.Once.Single().SourceSlot, 11074, 410)] },
                program with { Definition = program.Definition with
                    { Macros = program.Definition.Macros.Select(macro => macro with { Kind = uint.MaxValue }).ToArray() } }
            })
                Require(!effects.TryQualifyUnmodifiedSpellSource(State(invalid), out _, out _),
                    $"A gap, missing/wrong slot/type or unknown macro borrowed scene family{kind} qualification.");
            representatives.Add(new { Kind = kind, program.Definition.EffectId, program.Definition.SourceSha256,
                Macro = program.Definition.Macros.Single(), Compiled = program.Once.Single().GetType().Name });
        }

        Character owner;
        CharacterInitialProfile saved;
        InventorySnapshot inventory;
        await using (var settings = BusinessRuntimeSettings.Load(Directory.GetCurrentDirectory()))
        {
            owner = new CharacterStore(settings.Business).List(5537).Single(value => value.Id == 2969);
            Require(HasConfirmedArchiveRelease(settings.Business, owner), "Scene control reproduction requires the real Confirmed offline checkpoint.");
            using var db = BusinessDatabase.Open(settings.Business, readOnly: true);
            using var tx = db.BeginTransaction(deferred: true, readOnly: true);
            var context = new CharacterAssetReadContext(db, tx, owner.AccountId, owner.Id);
            saved = context.Profile; inventory = context.Inventory; tx.Commit();
        }
        var items = new ClientItemCatalog(new ClientDataCatalog(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256), resources);
        var weapons = new ClientMainWeaponCatalog(resources);
        var rebuilt = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, weapons).Rebuild(saved, inventory);
        var plan = rebuilt.Profile.AttributeBuildPlan ?? throw new InvalidDataException("Retained permanent source plan is unavailable.");
        var identity = PlayerCombatEquipmentProjection.QualifyTransferredIdentity(weapons, new(resources), rebuilt.Profile,
            inventory, owner.Id, plan);
        var projected = PlayerCombatEquipmentProjection.ComposeQualified(rebuilt.Profile, inventory, plan, identity,
            null, checked((uint)owner.Id), weapons.GetDefaultOrdinaryRange(), rebuilt);
        var weapon = projected.Capability ?? throw new InvalidDataException("Retained qualified main weapon is unavailable.");
        var skill = new ClientTargetedSkillCatalog(resources).Get(51805, 1)
            ?? throw new InvalidDataException("Current51805 canonical gate definition missing.");
        var control = CandidatePlayerSkillControlClassification.Resolve(skill);
        Require(control is { Kind: CandidateSpellControlKind.Magic }, "Actual51805 lost its existing Magic control classification.");
        var clock = new SceneEventFormulaClock();
        var biology = new ClientSceneCatalog(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256).GetBiologyDefinition(55720);
        Require(SceneBiologyPlayerCombatProfile.TryCreate(biology, out var targetProfile, out var targetReason), targetReason ?? "Current55720 target unavailable.");
        var targetAttributes = targetProfile!.Attributes;
        var world = new SharedSceneInstance(new("S11074"),
            [new(1, biology.ClientId, new(0, 0), IsOffensiveTarget: true, InitialMaxHp: biology.TemplateMaxHp,
                InitialLevel: checked((byte)targetAttributes.Level)) { TargetCombatProfile = targetProfile }], clock);
        var player = world.RegisterPlayer(checked((uint)owner.Id), owner.Id, new(0, 0), projected.Profile.CurrentHp,
            projected.Profile.MaxHp, projected.Profile.Level, offensiveCache: weapon.SourceCache);
        var targetId = world.Snapshot().Actors.Single(value => value.Kind == SceneActorKind.Biology).ActorId;
        Require(world.TryGetBiologyCombatTarget(player, targetId, out var target), "Canonical55720 capability missing.");
        var self = new CombatEffectEntity(player.ActorId, player.Token);
        var runtime = new CandidateCombatEffectRuntime(effects.Programs.Get, (_, _, _) => null, _ => 0,
            qualifyControl: (_, _, caster, recipient) => new(caster == self && recipient == self, true, "actual retained player self control"),
            qualifyGenerated: (_, caster, recipient) => caster == self && recipient == self ? new(true, "actual same player generated control owner") : null);
        runtime.RegisterOwner(self, SceneKnownEnchantState.KnownEmpty, CandidateEffectControlSnapshot.KnownEmpty);
        Require(world.TryEnsureCombatEffectOwners(runtime, [self]), "Actual player runtime could not bind to its common scene owner.");
        var graph = new ClientQuestSceneEventCatalog(resources).GetForMap(11074, 410).Graph!;
        Require(world.PreparePlayerSceneEvents(player, graph.InitialEventStates, graph.Events.Values, graph.MapId), "Actual1076 scene root410 was not prepared.");
        var parent = effects.Programs.Get(113297).Program!;
        var child = effects.Programs.Get(113298).Program!;
        Require(parent.HealthFloors.Single() is { ChildId: 113298, DurationTenths: 30 }
            && child.Controls.Select(command => command.Control).ToHashSet().SetEquals(new[]
                { CandidateEffectControl.NoMove, CandidateEffectControl.NoAttack, CandidateEffectControl.NoMagic, CandidateEffectControl.NoDebuff, CandidateEffectControl.NoItem }),
            "Canonical health-floor child or its control switches changed.");
        var installed = runtime.PrepareBatch([new(113298, self, self, projected.Profile.Level, 1, 30)], TimeSpan.Zero);
        Require(installed.CanCommit, "Canonical113298 control/scene preparation: " + installed.Result.Reason);
        Require(world.TryCommitCombatEffectState(installed), "Canonical113298 control/scene proposal did not commit.");
        Require(effects.TryQualifyUnmodifiedSpellSource(runtime.KnownState(self), out _, out var sourceReason),
            "Installed113298 still obscures its actual control gate: " + sourceReason);
        var events = new List<ItemSceneEventReference>();
        Require(world.PersistProducedPlayerEvents(player, values => events.AddRange(values)) && events is [{ MapId: 11074, EventId: 410 }],
            "Actual1076 did not produce precisely one prepared scene root.");
        Require(effects.TryQualifyUnmodifiedSpellSource(runtime.KnownState(self), out _, out _)
            && !world.PersistProducedPlayerEvents(player, _ => throw new InvalidDataException("Formula qualification replayed a scene Once.")),
            "Formula qualification mutated scene production.");
        var attack = new ScenePlayerTargetSkillProfile(skill, ClientMainWeaponCatalog.ComposeSkillAttacker(weapon), weapon.SourceCache,
            [TimeSpan.FromMilliseconds(100)], skill.CooldownTenths, 0, skill.MaximumRange, "canonical51805 control admission only")
        {
            ControlQualification = control,
            // This repro stops at admission. A mistakenly dispatched impact
            // must reject its unavailable damage inputs rather than inventing
            // element/base modifiers or changing the canonical spell fields.
            Elements = new(_ => null, "control admission only; impact intentionally unavailable"),
            BaseDamage = new(_ => null, "control admission only; impact intentionally unavailable")
        };
        var callbacks = 0;
        ScenePlayerTargetSkillError? Begin() => world.TryBeginPlayerTargetSkill(player, target!, targetAttributes,
            attack, () => { callbacks++; return new(true); }, out _);
        Require(Begin() == ScenePlayerTargetSkillError.SourceControlled && callbacks == 0, "Formula neutrality bypassed actual NoMagic or consumed resources.");
        clock.Advance(TimeSpan.FromMilliseconds(2999)); world.Snapshot();
        Require(Begin() == ScenePlayerTargetSkillError.SourceControlled && callbacks == 0, "The actual3s control expired early.");
        clock.Advance(TimeSpan.FromMilliseconds(1)); world.Snapshot();
        Require(runtime.ControlState(self).Counts.GetValueOrDefault(CandidateEffectControl.NoMagic) == 0
            && Begin() is null && callbacks == 1, "Natural3s expiry failed to restore common cast admission.");
        await File.WriteAllTextAsync(Path.Combine(evidence, "scene-event-formula.json"), JsonSerializer.Serialize(new
        {
            resources.GameSha256, resources.PackageIndexSha256, Source = resources.GetSourceInfo("C_Enchant.ini"),
            FamilyEffects = familyIds.Count, FamilyMacroCounts = counts, Representatives = representatives,
            RetainedCharacter = owner.Id, NoMagicBlockedBefore3Seconds = true, ResourceCallbacksBeforeExpiry = 0,
            ResourceCallbacksAfterExpiry = callbacks, ProducedSceneEvents = events,
            Boundary = "Read-only canonical category coverage and retained profile; detached common control/scene admission reproduction only. No login/PG writes/damage or real-client claim. Full journey resumes through normal protocol after deployment."
        }, new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine($"Scene-event formula PASS: canonical family={familyIds.Count}; typed1076/1077/1078;15 negative cases;113298 Once not replayed;NoMagic callback0 until3s;natural expiry callback1. No login or PG writes.");
    }

    private sealed class SceneEventFormulaClock : TimeProvider
    {
        private long ticks;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => ticks;
        public override DateTimeOffset GetUtcNow() => DateTimeOffset.UnixEpoch + TimeSpan.FromTicks(ticks);
        internal void Advance(TimeSpan value) => ticks += value.Ticks;
    }
}
