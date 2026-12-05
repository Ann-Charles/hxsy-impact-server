using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using Impact.Server.Domain.Quests;
using Impact.Server.Persistence.ClientData;

if (args is ["server-data-check"] or ["server-data-check", _])
{
    try
    {
        var directory = args.Length == 2 ? args[1] : ClientResourceIdentity.DataDirectory(Directory.GetCurrentDirectory());
        var resources = ClientResourceCatalog.OpenDirectory(directory, ClientResourceIdentity.GameSha256, ClientResourceIdentity.PackageIndexSha256);
        var result = Impact.ClientData.ServerDataCheck.Read(resources);
        Console.WriteLine(JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true }));
        return 0;
    }
    catch (Exception error)
    {
        Console.Error.WriteLine($"Server Data check failed: {error.Message}");
        return 1;
    }
}

if (args.Length > 0 && args[0] == "legacy-data-audit")
{
    if (args.Length != 4)
    {
        Console.Error.WriteLine("Usage: Impact.ClientData legacy-data-audit <old-Data-directory> <client-directory> <work/exports/report.json>");
        return 2;
    }
    try
    {
        var output = Inside(args[3], "work/exports");
        var game = Hash(Path.Combine(args[2], "game.bin"));
        var index = Hash(Path.Combine(args[2], "packageindex"));
        if (game != ClientResourceIdentity.GameSha256 || index != ClientResourceIdentity.PackageIndexSha256)
            throw new InvalidDataException("The client is not the selected runtime resource generation.");

        var directory = ClientResourceIdentity.DataDirectory(Directory.GetCurrentDirectory());
        var catalog = ClientResourceCatalog.OpenDirectory(directory, game, index);
        var report = Impact.ClientData.LegacyDataAudit.Create(args[1], directory, catalog);
        Directory.CreateDirectory(Path.GetDirectoryName(output)!);
        using var stream = new FileStream(output, FileMode.CreateNew, FileAccess.Write);
        JsonSerializer.Serialize(stream, report, new JsonSerializerOptions { WriteIndented = true });
        Console.WriteLine($"Audited {report.Files.Count} legacy resources. Report: {output}");
        return 0;
    }
    catch (Exception error)
    {
        Console.Error.WriteLine($"Legacy data audit failed: {error.Message}");
        return 1;
    }
}

#if !HXSY_SQLITE_COMPATIBILITY
Console.Error.WriteLine("Usage: Impact.ClientData <server-data-check|legacy-data-audit>. Legacy analysis commands require the explicit compatibility build.");
return 2;
#else
if ((args.Length is not (3 or 4) && !(args.Length == 5 && args[0] is "fortune-append" or "caster-capabilities")) || args[0] is not ("import" or "bootstrap-import" or "verify" or "quest-audit" or "quest-capabilities" or "skills-audit" or "skills-evidence" or "level-evidence" or "level-experience-evidence" or "spell-root-evidence" or "semantic-names" or "scene-audit" or "model-import" or "model-append" or "model-actions-import" or "attributes-audit" or "fortune-append" or "item-container-audit" or "self-item-audit" or "item-icons-append" or "mall-listing-audit" or "collision-append" or "collision-archive" or "collision-fields" or "scene-ai-fields" or "caster-capabilities" or "cutscene-append" or "cutscene-read"))
{
    Console.Error.WriteLine("Usage: Impact.ClientData <import|verify> <export-directory> <sample-directory> [database-path]");
    Console.Error.WriteLine("       Impact.ClientData bootstrap-import <export-directory> <sample-directory> <new-staged-database-path>");
    Console.Error.WriteLine("       Impact.ClientData server-data-check [Data-directory]");
    Console.Error.WriteLine("       Impact.ClientData legacy-data-audit <old-Data-directory> <client-directory> <work/exports/report.json>");
    Console.Error.WriteLine("       Impact.ClientData quest-audit <database-path> <sample-directory>");
    Console.Error.WriteLine("       Impact.ClientData self-item-audit <database-path> <sample-directory> (read-only family qualification and event dependencies)");
    Console.Error.WriteLine("       Impact.ClientData quest-capabilities <database-path> <sample-directory> <work/exports/report.json>");
    Console.Error.WriteLine("       Impact.ClientData skills-audit <database-path> <sample-directory> <docs/findings/report.md>");
    Console.Error.WriteLine("       Impact.ClientData caster-capabilities <database-path> <sample-directory> <work/exports/report.json> [observed-effect-ids-comma-separated] (read-only six-profession source qualification)");
    Console.Error.WriteLine("       Impact.ClientData skills-evidence <database-path> <sample-directory> (stop consumers first)");
    Console.Error.WriteLine("       Impact.ClientData level-evidence <database-path> <sample-directory> (coordinate metadata write window first)");
    Console.Error.WriteLine("       Impact.ClientData level-experience-evidence <database-path> <sample-directory> (coordinate metadata write window first)");
    Console.Error.WriteLine("       Impact.ClientData semantic-names <database-path> <sample-directory> [source-names-comma-separated] (atomic confirmed-field rename)");
    Console.Error.WriteLine("       Impact.ClientData scene-ai-fields <database-path> <sample-directory> (atomic scoped scene/AI field registration)");
    Console.Error.WriteLine("       Impact.ClientData item-icons-append <database-path> <sample-directory> (hash-verified referenced icon index facts)");
    Console.Error.WriteLine("       Impact.ClientData mall-listing-audit <database-path> <sample-directory> (read-only listing qualification)");
    Console.Error.WriteLine("       Impact.ClientData spell-root-evidence <database-path> <sample-directory> (coordinate metadata write window first)");
    Console.Error.WriteLine("       Impact.ClientData scene-audit <database-path> <sample-directory> [work/exports/report.json]");
    Console.Error.WriteLine("       Impact.ClientData attributes-audit <database-path> <sample-directory> <docs/findings/report.md>");
    Console.Error.WriteLine("       Impact.ClientData collision-fields <database-path> <sample-directory> (scoped confirmed-field refresh)");
    Console.Error.WriteLine("       Impact.ClientData collision-append <database-path> <sample-directory> <work/exports/manifest.json> (stop consumers first)");
    Console.Error.WriteLine("       Impact.ClientData collision-archive <database-path> <sample-directory> <work/exports/manifest.json> (archive verified bytes without promoting field evidence)");
    Console.Error.WriteLine("       Impact.ClientData model-import <database-path> <sample-directory> <work/exports/manifest.json> (stop consumers first)");
    Console.Error.WriteLine("       Impact.ClientData model-append <database-path> <sample-directory> <work/exports/manifest.json> (bounded additive transaction)");
    Console.Error.WriteLine("       Impact.ClientData cutscene-append <database-path> <sample-directory> <work/exports/manifest.json> (hash-verified additive original bytes/timing import)");
    Console.Error.WriteLine("       Impact.ClientData cutscene-read <database-path> <sample-directory> <observed-stems-comma-separated> (read-only canonical timing)");
    Console.Error.WriteLine("       Impact.ClientData model-actions-import <database-path> <sample-directory> (coordinate additive write window first)");
    Console.Error.WriteLine("       Impact.ClientData fortune-append <database-path> <sample-directory> <work/captures/...> <tcp-stream> (hash-verified additive S46230 import)");
    Console.Error.WriteLine("       Impact.ClientData item-container-audit <database-path> <sample-directory> [--equipment] (read-only qualification)");
    return 2;
}
try
{
    var workspace = Directory.GetCurrentDirectory();
    if (!File.Exists(Path.Combine(workspace, "AGENTS.md")))
        throw new DirectoryNotFoundException("Run from the workspace root.");
    if (args[0] is "cutscene-append" or "cutscene-read")
    {
        if (args.Length != 4) throw new ArgumentException("Cutscene operation requires database, sample and manifest or observed stems.");
        var database = Inside(args[1], "work/runtime/sqlite"); var sample = Inside(args[2], "work/samples");
        var game = Hash(Path.Combine(sample, "game.bin")); var index = Hash(Path.Combine(sample, "packageindex"));
        if (args[0] == "cutscene-append")
            Console.WriteLine(JsonSerializer.Serialize(new { Added = ClientCutsceneTimingCatalog.AppendManifest(database, game, index, Inside(args[3], "work/exports")) }));
        else
        {
            var timings = new ClientCutsceneTimingCatalog(new ClientResourceCatalog(database, game, index));
            Console.WriteLine(JsonSerializer.Serialize(args[3].Split(',').Select(timings.Get).ToArray()));
        }
        return 0;
    }
    if (args[0] == "caster-capabilities")
    {
        if (args.Length is not (4 or 5)) throw new ArgumentException("caster-capabilities requires database, sample and work/exports report paths, optionally observed root ids.");
        var database = Inside(args[1], "work/runtime/sqlite");
        var sample = Inside(args[2], "work/samples");
        var output = Inside(args[3], "work/exports");
        Directory.CreateDirectory(Path.GetDirectoryName(output)!);
        var casterReport = ProfessionCapabilityReport.Create(new(database,
            Hash(Path.Combine(sample, "game.bin")), Hash(Path.Combine(sample, "packageindex"))),
            args.Length == 5 ? args[4].Split(',').Select(uint.Parse).ToArray() : null);
        File.WriteAllText(output, JsonSerializer.Serialize(casterReport, new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine("Read-only caster source qualification report: " + output);
        return 0;
    }
    if (args[0] is "collision-append" or "collision-archive" or "collision-fields")
    {
        if (args.Length != (args[0] == "collision-fields" ? 3 : 4)) throw new ArgumentException("Collision operation requires database/sample and, for append, manifest paths.");
        var database = Inside(args[1], "work/runtime/sqlite"); var sample = Inside(args[2], "work/samples");
        var game = Hash(Path.Combine(sample, "game.bin")); var index = Hash(Path.Combine(sample, "packageindex"));
        if (args[0] == "collision-fields")
        {
            ClientSceneCollisionFieldEvidence.Refresh(database, game, index);
            Console.WriteLine("Collision field semantics refreshed; original source values preserved."); return 0;
        }
        var manifest = Inside(args[3], "work/exports");
        var inputs = Impact.ClientData.CollisionResourceManifest.Read(manifest, sample, game, index);
        Console.WriteLine($"Collision resources added: {ClientSceneCollisionResourceStore.Append(database, game, index, inputs,
            registerFieldEvidence: args[0] != "collision-archive")}.");
        if (args[0] == "collision-archive") Console.WriteLine("Original SMP bytes/provenance archived; field confirmation was not promoted.");
        return 0;
    }
    if (args[0] == "self-item-audit")
    {
        if (args.Length != 3) throw new ArgumentException("Self item audit requires database and sample paths.");
        var database = Inside(args[1], "work/runtime/sqlite");
        var sample = Inside(args[2], "work/samples");
        var game = Hash(Path.Combine(sample, "game.bin")); var index = Hash(Path.Combine(sample, "packageindex"));
        Console.WriteLine(JsonSerializer.Serialize(Impact.ClientData.SelfItemCapabilityReport.Create(
            new ClientResourceCatalog(database, game, index), new ClientSceneCatalog(database, game, index))));
        return 0;
    }
    if (args[0] is "item-icons-append" or "mall-listing-audit")
    {
        if (args.Length != 3) throw new ArgumentException("Item icon/listing operation requires database and sample paths.");
        var database = Inside(args[1], "work/runtime/sqlite");
        var sample = Inside(args[2], "work/samples");
        var game = Hash(Path.Combine(sample, "game.bin"));
        var index = Hash(Path.Combine(sample, "packageindex"));
        if (args[0] == "item-icons-append")
            Console.WriteLine($"Package resource facts: {ClientPackageResourceIndex.AppendItemIcons(database, Path.Combine(sample, "packageindex"), game, index)}.");
        else
        {
            var items = new ClientItemCatalog(new ClientDataCatalog(database, game, index), new ClientResourceCatalog(database, game, index));
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                Definitions = items.MallItems.Count,
                Available = items.ListableMallItems.Count,
                ParseIssues = items.MallIssues,
                ListingIssues = items.MallListingIssues
            }));
        }
        return 0;
    }
    if (args[0] == "item-container-audit")
    {
        if (args.Length is not (3 or 4) || args.Length == 4 && args[3] != "--equipment")
            throw new ArgumentException("item-container-audit requires database and sample paths, optionally --equipment.");
        var database = Inside(args[1], "work/runtime/sqlite");
        var sample = Inside(args[2], "work/samples");
        Console.WriteLine(JsonSerializer.Serialize(ClientItemContainerAudit.Read(new ClientResourceCatalog(database,
            Hash(Path.Combine(sample, "game.bin")), Hash(Path.Combine(sample, "packageindex"))), args.Length == 4)));
        return 0;
    }
    if (args[0] == "fortune-append")
    {
        if (args.Length != 5 || !int.TryParse(args[4], out var stream) || stream < 0)
            throw new ArgumentException("fortune-append requires database, sample, capture directory and exact TCP stream.");
        var database = Inside(args[1], "work/runtime/sqlite");
        var sample = Inside(args[2], "work/samples");
        var capture = Inside(args[3], "work/captures");
        var game = Hash(Path.Combine(sample, "game.bin"));
        var index = Hash(Path.Combine(sample, "packageindex"));
        var input = ClientFortuneBagCaptureLoader.Load(capture, stream, game, index);
        Console.WriteLine(JsonSerializer.Serialize(ClientFortuneBagResourceImporter.Append(database, game, index, input)));
        return 0;
    }
    if (args[0] == "attributes-audit")
    {
        if (args.Length != 4) throw new ArgumentException("attributes-audit requires database, sample and report paths.");
        var database = Inside(args[1], "work/runtime/sqlite");
        var sample = Inside(args[2], "work/samples");
        var reportPath = Inside(args[3], "docs/findings");
        var attributes = new ClientPlayerAttributeCatalog(new ClientResourceCatalog(database,
            Hash(Path.Combine(sample, "game.bin")), Hash(Path.Combine(sample, "packageindex"))));
        var effectInventory = attributes.ReadEffectInventory();
        File.WriteAllText(reportPath, AttributeAuditReport.Render(attributes, effectInventory));
        Console.WriteLine($"Attributes: definitions={attributes.Definitions.Count}, panelRows=266, nativeFloatSlots={attributes.NativeSlots.Count}, "
            + $"effectRows={effectInventory.DefinitionCount}, invalidEffectRows={effectInventory.InvalidDefinitionCount}, "
            + $"macroKinds={effectInventory.Macros.Count}, bindingIssues={attributes.Issues.Count}; report={reportPath}");
        return 0;
    }
    if (args[0] is "semantic-names" or "scene-ai-fields")
    {
        if (args.Length is not (3 or 4)) throw new ArgumentException("semantic-names requires database and sample paths, optionally source names.");
        var database = Inside(args[1], "work/runtime/sqlite");
        var sample = Inside(args[2], "work/samples");
        var game = Hash(Path.Combine(sample, "game.bin"));
        var index = Hash(Path.Combine(sample, "packageindex"));
        if (args[0] == "scene-ai-fields" && args.Length != 3) throw new ArgumentException("scene-ai-fields requires database and sample paths.");
        var changed = args[0] == "scene-ai-fields" ? ClientSemanticFieldNames.RefreshSceneAndAi(database, game, index)
            : args.Length == 3 ? ClientSemanticFieldNames.Refresh(database, game, index)
            : ClientSemanticFieldNames.RefreshSources(database, game, index, args[3].Split(','));
        Console.WriteLine($"Confirmed semantic columns renamed: {changed}; source bytes and row identities unchanged.");
        return 0;
    }
    if (args[0] == "model-actions-import")
    {
        if (args.Length != 3) throw new ArgumentException("model-actions-import requires database and sample paths.");
        var database = Inside(args[1], "work/runtime/sqlite");
        var sample = Inside(args[2], "work/samples");
        var actionsReport = ClientModelActionImporter.Materialize(database,
            Hash(Path.Combine(sample, "game.bin")), Hash(Path.Combine(sample, "packageindex")));
        Console.WriteLine(JsonSerializer.Serialize(actionsReport, new JsonSerializerOptions { WriteIndented = true }));
        return 0;
    }
    if (args[0] == "spell-root-evidence")
    {
        if (args.Length != 3) throw new ArgumentException("spell-root-evidence requires database and sample paths.");
        var database = Inside(args[1], "work/runtime/sqlite");
        var sample = Inside(args[2], "work/samples");
        var changed = ClientResourceImporter.RefreshSpellRootFieldEvidence(database,
            Hash(Path.Combine(sample, "game.bin")), Hash(Path.Combine(sample, "packageindex")));
        Console.WriteLine($"Spell root metadata refreshed: fields={changed}; source bytes, records and IDs unchanged.");
        return 0;
    }
    if (args[0] == "level-evidence")
    {
        if (args.Length != 3) throw new ArgumentException("level-evidence requires database and sample paths.");
        var database = Inside(args[1], "work/runtime/sqlite");
        var sample = Inside(args[2], "work/samples");
        var changed = ClientResourceImporter.RefreshLevelFieldEvidence(database,
            Hash(Path.Combine(sample, "game.bin")), Hash(Path.Combine(sample, "packageindex")));
        Console.WriteLine($"Level metadata refreshed: fields={changed}; source bytes, records and IDs unchanged.");
        return 0;
    }
    if (args[0] == "level-experience-evidence")
    {
        if (args.Length != 3) throw new ArgumentException("level-experience-evidence requires database and sample paths.");
        var database = Inside(args[1], "work/runtime/sqlite");
        var sample = Inside(args[2], "work/samples");
        var changed = ClientResourceImporter.RefreshLevelExperienceFieldEvidence(database,
            Hash(Path.Combine(sample, "game.bin")), Hash(Path.Combine(sample, "packageindex")));
        Console.WriteLine($"Level experience metadata refreshed: fields={changed}; source bytes, records and IDs unchanged.");
        return 0;
    }
    if (args[0] is "model-import" or "model-append")
    {
        if (args.Length != 4) throw new ArgumentException("model-import requires database, sample and manifest paths.");
        var database = Inside(args[1], "work/runtime/sqlite");
        var sample = Inside(args[2], "work/samples");
        var manifest = Inside(args[3], "work/exports");
        var modelVersion = FileVersionInfo.GetVersionInfo(Path.Combine(sample, "game.bin"));
        var canonical = Path.GetFullPath(Path.Combine("work/runtime/sqlite", ClientResourceNaming.DatabaseFile(
            $"{modelVersion.FileMajorPart}.{modelVersion.FileMinorPart}.{modelVersion.FileBuildPart}.{modelVersion.FilePrivatePart}")));
        var revisionPath = Path.GetFullPath(Path.Combine("work/runtime/sqlite", ClientResourceNaming.DatabaseFile(
            $"{modelVersion.FileMajorPart}.{modelVersion.FileMinorPart}.{modelVersion.FileBuildPart}.{modelVersion.FilePrivatePart}",
            Hash(Path.Combine(sample, "packageindex")))));
        if (!database.Equals(canonical, StringComparison.OrdinalIgnoreCase)
            && !database.Equals(revisionPath, StringComparison.OrdinalIgnoreCase)
            && !(args[0] == "model-append" && IsBootstrapDatabase(database, revisionPath)))
            throw new ArgumentException("Use the client-version database, its resource revision or the bootstrap staging path.");
        var game = Hash(Path.Combine(sample, "game.bin"));
        var index = Hash(Path.Combine(sample, "packageindex"));
        var models = KfmResourceManifest.Load(manifest, sample, game, index);
        var imported = args[0] == "model-append" ? ClientKfmResourceImporter.Append(database, game, index, models)
            : ClientKfmResourceImporter.Publish(database, game, index, models);
        Console.WriteLine(JsonSerializer.Serialize(imported, new JsonSerializerOptions { WriteIndented = true }));
        return 0;
    }
    if (args[0] == "scene-audit")
    {
        var database = Inside(args[1], "work/runtime/sqlite");
        var sample = Inside(args[2], "work/samples");
        var gameHash = Hash(Path.Combine(sample, "game.bin"));
        var indexHash = Hash(Path.Combine(sample, "packageindex"));
        var map = new ClientSceneCatalog(database, gameHash, indexHash).GetMap(2)
            ?? throw new InvalidDataException("The current S002 map is missing.");
        var sceneReport = JsonSerializer.Serialize(SceneAuditReport.Build(map, gameHash, indexHash),
            new JsonSerializerOptions { WriteIndented = true });
        if (args.Length == 4)
        {
            var output = Inside(args[3], "work/exports");
            Directory.CreateDirectory(Path.GetDirectoryName(output)!);
            using var stream = new FileStream(output, FileMode.CreateNew, FileAccess.Write);
            using var writer = new StreamWriter(stream);
            writer.WriteLine(sceneReport);
            Console.WriteLine($"Scene audit saved: {output}");
        }
        else Console.WriteLine(sceneReport);
        return 0;
    }
    if (args[0] is "skills-audit" or "skills-evidence")
    {
        var database = Inside(args[1], "work/runtime/sqlite");
        var sample = Inside(args[2], "work/samples");
        var gameHash = Hash(Path.Combine(sample, "game.bin"));
        var indexHash = Hash(Path.Combine(sample, "packageindex"));
        if (args[0] == "skills-evidence")
        {
            if (args.Length != 3) throw new ArgumentException("skills-evidence requires database and sample paths.");
            var changed = ClientResourceImporter.RefreshSkillFieldEvidence(database, gameHash, indexHash);
            Console.WriteLine($"Skill metadata refreshed: fields={changed}; source bytes and normalized records unchanged.");
            return 0;
        }
        if (args.Length != 4) throw new ArgumentException("skills-audit requires a report path.");
        var skillReportPath = Inside(args[3], "docs/findings");
        if (!skillReportPath.EndsWith(".md", StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("Use a Markdown findings report.");
        var catalog = new ClientSkillCatalog(new ClientResourceCatalog(database, gameHash, indexHash));
        File.WriteAllText(skillReportPath, SkillAuditReport.Build(catalog, gameHash, indexHash), new System.Text.UTF8Encoding(false));
        Console.WriteLine($"Skill audit saved: professions={catalog.Classes.Count}, profession definitions={catalog.Classes.Sum(c => c.Skills.Count)}, path={skillReportPath}");
        Console.WriteLine("Observed level-one axe registration: " + string.Join(',',
            catalog.GetInitialAbilities(Impact.Server.Domain.CharacterInitialProfile.Create(4))
                .Select(a => $"{a.SkillId}/{a.RawValue}")));
        return 0;
    }
    if (args[0] == "quest-capabilities")
    {
        if (args.Length != 4) throw new ArgumentException("quest-capabilities requires database, sample and work/exports report paths.");
        var database = Inside(args[1], "work/runtime/sqlite");
        var sample = Inside(args[2], "work/samples");
        var output = Inside(args[3], "work/exports");
        var resources = new ClientResourceCatalog(database, Hash(Path.Combine(sample, "game.bin")), Hash(Path.Combine(sample, "packageindex")));
        var capabilityReport = Impact.ClientData.QuestCapabilityReport.Create(resources, database);
        Directory.CreateDirectory(Path.GetDirectoryName(output)!);
        File.WriteAllText(output, JsonSerializer.Serialize(capabilityReport, new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine($"Quest capability report saved: {output}; production static qualification, not lifecycle verification.");
        return 0;
    }
    if (args[0] == "quest-audit")
    {
        if (args.Length != 3) throw new ArgumentException("quest-audit requires database and sample paths.");
        var database = Inside(args[1], "work/runtime/sqlite");
        var sample = Inside(args[2], "work/samples");
        var gameHash = Hash(Path.Combine(sample, "game.bin"));
        var indexHash = Hash(Path.Combine(sample, "packageindex"));
        var definitions = new ClientQuestCatalog(new ClientResourceCatalog(database, gameHash, indexHash)).GetAll();
        var instructions = definitions.SelectMany(definition => definition.Scripts.SelectMany(script =>
            script.Value.Instructions.Select(instruction => new { definition.Id, Phase = script.Key.ToString(), instruction.Name }))).ToArray();
        var questReport = new
        {
            gameSha256 = gameHash,
            packageIndexSha256 = indexHash,
            missions = definitions.Count,
            registeredRuntimeHandlers = 0,
            executableCoverageVerified = false,
            policy = "Structural audit only; unknown macro semantics are not treated as success.",
            structuralErrors = definitions.SelectMany(definition => definition.Scripts
                .Where(script => script.Value.Error is not null)
                .Select(script => new { definition.Id, phase = script.Key.ToString(), script.Value.Error })).ToArray(),
            macros = instructions.GroupBy(instruction => (instruction.Phase, instruction.Name))
                .OrderBy(group => group.Key.Phase).ThenByDescending(group => group.Count())
                .Select(group => new { group.Key.Phase, group.Key.Name, occurrences = group.Count(), missions = group.Select(i => i.Id).Distinct().Count() }).ToArray()
        };
        Console.WriteLine(JsonSerializer.Serialize(questReport, new JsonSerializerOptions { WriteIndented = true }));
        return 0;
    }
    var exportDirectory = Inside(args[1], "work/exports");
    var sampleDirectory = Inside(args[2], "work/samples");
    var version = FileVersionInfo.GetVersionInfo(Path.Combine(sampleDirectory, "game.bin"));
    var versionLabel = $"{version.FileMajorPart}.{version.FileMinorPart}.{version.FileBuildPart}.{version.FilePrivatePart}";
    var canonicalPath = Path.GetFullPath(Path.Combine("work/runtime/sqlite", ClientResourceNaming.DatabaseFile(versionLabel)));
    var revisionDatabasePath = Path.GetFullPath(Path.Combine("work/runtime/sqlite",
        ClientResourceNaming.DatabaseFile(versionLabel, Hash(Path.Combine(sampleDirectory, "packageindex")))));
    var databasePath = args.Length == 4 ? Inside(args[3], "work/runtime/sqlite") : canonicalPath;
    var import = args[0] is "import" or "bootstrap-import";
    if (args[0] == "import" && !string.Equals(databasePath, canonicalPath, StringComparison.OrdinalIgnoreCase)
        && !string.Equals(databasePath, revisionDatabasePath, StringComparison.OrdinalIgnoreCase))
        throw new ArgumentException($"Use the client-version database or its hash-qualified resource revision: {revisionDatabasePath}");
    if (args[0] == "bootstrap-import" && (!IsBootstrapDatabase(databasePath, revisionDatabasePath) || File.Exists(databasePath)))
        throw new ArgumentException("Bootstrap import requires a new database in its own staging directory.");
    using var summary = JsonDocument.Parse(File.ReadAllText(Path.Combine(exportDirectory, "summary.json")));
    if (import && summary.RootElement.TryGetProperty("candidate_only", out var candidate) && candidate.ValueKind == JsonValueKind.True)
        throw new ArgumentException("Client revision candidates need a reviewed compatibility mapping before database import.");
    var full = summary.RootElement.TryGetProperty("format_version", out var format) && format.GetInt32() == 3;
    if (import && !full)
        throw new InvalidDataException("Use client:reference:export format 3 for the normalized autoincrement database; historical exports are verify-only.");
    object report;
    if (full)
    {
        var dataset = ClientResourceDatasetLoader.Load(exportDirectory, sampleDirectory);
        report = import ? ClientResourceImporter.Publish(databasePath, dataset)
            : ClientResourceImporter.Verify(databasePath, dataset);
    }
    else
    {
        var dataset = ClientDatasetLoader.Load(exportDirectory, sampleDirectory);
        report = import ? ClientDataImporter.Publish(databasePath, dataset)
            : ClientDataImporter.Verify(databasePath, dataset);
    }
    var reportJson = JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true });
    Console.WriteLine(reportJson);
    if (import)
    {
        var reportPath = Path.Combine(exportDirectory, "database-import-" + DateTime.UtcNow.ToString("yyyyMMddHHmmssfff") + ".json");
        using var stream = new FileStream(reportPath, FileMode.CreateNew, FileAccess.Write);
        using var writer = new StreamWriter(stream);
        writer.WriteLine(reportJson);
    }
    return 0;
}
catch (Exception error)
{
    Console.Error.WriteLine($"Client data operation failed: {error.Message}");
    return 1;
}

#endif

static string Inside(string path, string directory)
{
    var root = Path.GetFullPath(directory) + Path.DirectorySeparatorChar;
    var absolute = Path.GetFullPath(path);
    if (!absolute.StartsWith(root, StringComparison.OrdinalIgnoreCase))
        throw new ArgumentException($"Path must be inside {directory}.");
    return absolute;
}

static string Hash(string path)
{
    using var stream = File.OpenRead(path);
    return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
}

#if HXSY_SQLITE_COMPATIBILITY
static bool IsBootstrapDatabase(string path, string revisionDatabasePath)
{
    var directory = Path.GetDirectoryName(path)!;
    var stage = Path.GetFileName(directory);
    const string prefix = ".bootstrap-";
    return Path.GetDirectoryName(directory)!.Equals(Path.GetDirectoryName(revisionDatabasePath), StringComparison.OrdinalIgnoreCase)
        && stage.StartsWith(prefix, StringComparison.Ordinal)
        && Guid.TryParseExact(stage[prefix.Length..], "N", out _)
        && Path.GetFileName(path).Equals(Path.GetFileName(revisionDatabasePath), StringComparison.OrdinalIgnoreCase);
}

#endif
