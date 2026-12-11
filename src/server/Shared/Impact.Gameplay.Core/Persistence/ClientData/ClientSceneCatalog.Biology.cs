using System.Globalization;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

public sealed partial class ClientSceneCatalog
{
    private readonly ClientDefinitionCache<uint, SceneBiologyDefinition> biologyDefinitions = new();
    private readonly ClientDeferredDefinition<ClientResourceCatalog> standaloneResources;
    private readonly ClientDeferredDefinition<BiologyDefinitionSources> sharedBiologySources;
    private readonly ClientDeferredDefinition<ClientSceneCollisionCatalog> sharedCollisions;

    // Called before the host starts accepting connections. Immutable dependency
    // indexes are built once, rather than on a player's first summon/new map.
    public void PrepareSharedDefinitions()
    {
        var sources = sharedBiologySources.Value;
        _ = sources.Motion.Value;
        _ = sources.Actions.Value;
    }

    // Same definition parser as map loading, addressed by the original C_Biology key.
    public SceneBiologyDefinition GetBiologyDefinition(uint biologyId) => biologyDefinitions.Get(biologyId, id =>
    {
        var resources = standaloneResources.Value;
        var info = resources.GetSourceInfo("C_Biology.ini");
        if (info is not { Version: "V.11", ColumnCount: 71 } || info.Sha256 != ClientBiologyFieldEvidence.SourceSha256
            || expectedGameSha256 != ClientPlayerAttributeCatalog.CurrentGameSha256
            || expectedPackageIndexSha256 != ClientPlayerAttributeCatalog.CurrentPackageIndexSha256)
            throw new InvalidDataException($"C_Biology.ini/{id}: current mapped source identity differs.");
        var rows = resources.GetByClientId("C_Biology.ini", id);
        if (rows.Count != 1 || rows[0].ClientId != id)
            throw new InvalidDataException($"C_Biology.ini/{id}: expected a unique original client ID, got {rows.Count} rows.");
        var names = resources.GetByClientId("T_Biology_cn.ini", id);
        var name = names.Count == 1 && names[0].Fields.Length > 1 ? names[0].Fields[1] : null;
        var row = rows[0];
        // Diagnostics belong to this definition, while immutable dependencies
        // and keyed lookup caches are shared without a global reader lock.
        var reader = new BiologyDefinitionReader(sharedBiologySources.Value);
        return reader.Read(new(row.ClientKey, row.ClientId, row.SourceRow, row.Fields, row.RawText), id, name);
    });

    private sealed class BiologyDefinitionSources
    {
        internal readonly ClientResourceSourceInfo? BiologySource;
        internal readonly ClientBiologyAttributeCatalog? Attributes;
        internal readonly ClientAiMovementCatalog Ai;
        internal readonly ClientModelBoundsCatalog Bounds;
        internal readonly ClientDefinitionCache<uint, ClientModelBoundsLookup> BoundsCache = new();
        internal readonly ClientDefinitionCache<uint, ClientAiMovementLookup> AiCache = new();
        internal readonly ClientDeferredDefinition<ClientMotionCatalog> Motion;
        internal readonly ClientDeferredDefinition<ClientModelActionCatalog> Actions;
        internal BiologyDefinitionSources(ClientResourceCatalog resources, string game, string index)
        {
            BiologySource = resources.GetSourceInfo("C_Biology.ini");
            Attributes = BiologySource is { Version: "V.11", ColumnCount: 71 }
                && BiologySource.Sha256 == ClientBiologyFieldEvidence.SourceSha256
                && game == ClientPlayerAttributeCatalog.CurrentGameSha256
                && index == ClientPlayerAttributeCatalog.CurrentPackageIndexSha256
                ? new ClientBiologyAttributeCatalog(resources) : null;
            Ai = new(resources); Bounds = new(resources);
            Motion = new(() => new(resources)); Actions = new(() => new(resources));
        }
    }

    private sealed class BiologyDefinitionReader(BiologyDefinitionSources sources)
    {
        private readonly Dictionary<uint, ClientAiMovementLookup> aiIssues = new();
        private readonly Dictionary<uint, ClientModelBoundsLookup> boundsIssues = new();
        private readonly Dictionary<uint, string> combatIssues = new();
        private readonly Dictionary<uint, string> motionIssues = new();
        public IReadOnlyDictionary<uint, ClientAiMovementLookup> AiIssues => aiIssues;
        public IReadOnlyDictionary<uint, ClientModelBoundsLookup> BoundsIssues => boundsIssues;
        public IReadOnlyDictionary<uint, string> CombatIssues => combatIssues;
        public IReadOnlyDictionary<uint, string> MotionIssues => motionIssues;

        public SceneBiologyDefinition Read(RawSceneRow source, uint biologyId, string? nameCn)
        {
            if (source.Fields.Length != 71)
                throw new InvalidDataException("The confirmed Impact C_Biology layout requires 71 fields.");
            // .58 reader 0x14120F780 consumes column 21 at 0x14120FF0B into DWORD+0xF4.
            // Strict positive uint32 parsing is a local policy; preserve unusual source text.
            var templateMaxHp = UInt32(source.Fields[20], out var parsedHp) && parsedHp > 0
                ? (uint?)parsedHp : null;
            // .58 column 9 -> template byte+0xD4 -> ordinary actorData+12 at 0x14045E0FF.
            // Strict positive byte parsing is a local policy; special initialization remains unsupported.
            var templateLevel = SceneBiologyDefinition.SupportsTemplateLevel(biologyId)
                && byte.TryParse(source.Fields[ClientBiologyFieldEvidence.TemplateLevelIndex], NumberStyles.None, CultureInfo.InvariantCulture, out var parsedLevel)
                && parsedLevel > 0 ? (byte?)parsedLevel : null;
            // .58 column 15 -> float+252 at 0x14120FE17, not movement speed.
            // Native empty float -> 0; AttackRange is a V15 business candidate.
            var templateAttackRange = NonnegativeFloat(source.Fields[14], out var attackRange)
                ? (float?)attackRange : null;
            // .58 column 7 -> int32+172 at 0x14120FD38; category predicates
            // consume this field. Boss interpretation remains a V15 candidate.
            var templateCategory = Int32(source.Fields[6], out var category) ? (int?)category : null;
            // .58 column 12 -> unsigned64+160 at 0x14120FDC4. Preserve
            // all 64 bits; this is a static template field, not runtime flags.
            var templateFlags = UInt64(source.Fields[ClientBiologyFieldEvidence.TemplateFlagsIndex], out var flags) ? (ulong?)flags : null;
            // .58 column 28 -> definition DWORD+296 at 0x14120FF74.
            // AI key/Walk/Run business meanings remain explicit V15 candidates.
            var templateAiClientId = UInt32(source.Fields[ClientBiologyFieldEvidence.AiTemplateIndex], out var aiClientId) && aiClientId > 0
                ? (uint?)aiClientId : null;
            ClientAiMovementLookup aiMovement;
            if (templateAiClientId is null)
                aiMovement = new(null, SceneLoadIssueKind.InvalidTemplateAiClientId,
                    $"C_Biology column 28 is not a positive uint32 ('{source.Fields[27]}'); candidate movement parameters use the local policy fallback.");
            else aiMovement = sources.AiCache.Get(aiClientId, sources.Ai.Get);
            if (aiMovement.IssueKind is not null) aiIssues.Add(biologyId, aiMovement);
            var combat = ReadCandidateCombatInputs(source, biologyId, sources.BiologySource, out var combatSourceIssue);
            if (combatSourceIssue is not null) combatIssues.Add(biologyId, combatSourceIssue);
            var definition = new SceneBiologyDefinition(biologyId, source.Fields[5], nameCn,
                source.Fields[6], Array.AsReadOnly(source.Fields), templateMaxHp, templateLevel,
                templateAiClientId, aiMovement.Definition, templateAttackRange, source.Fields[14].Length == 0,
                templateCategory, source.Fields[6].Length == 0, templateFlags, source.Fields[11].Length == 0,
                CandidateCombat: combat)
            {
                TemplateAttribute = sources.Attributes?.Get(biologyId).Definition,
                MapIconKeys = source.Fields[ClientBiologyFieldEvidence.MapIconKeysIndex]
                    .Split(';', StringSplitOptions.RemoveEmptyEntries).Where(key => !string.IsNullOrWhiteSpace(key)).ToArray()
            };
            if (LocalSceneAppearance.PictureId(definition) is { } pictureId)
            {
                var bounds = sources.BoundsCache.Get(pictureId, sources.Bounds.Get);
                definition = definition with { CandidateModelBounds = bounds.Definition };
                if (bounds.IssueKind is not null) boundsIssues.Add(biologyId, bounds);
                if (LocalSceneInteraction.FromDefinition(definition).Type is 4 or 5)
                {
                    var motionCatalog = sources.Motion.Value;
                    var model = motionCatalog.GetBiology(pictureId);
                    if (model.Definition is { } motionModel)
                    {
                        // Current .58 default arrays at 0x14172CF00/10:
                        // 1020,1020,1120,1020 / 1220,1220,1320,1220.
                        // Keep both families. The manager's alternate-family
                        // flag and runtime action selection remain unmapped.
                        int[] actions = [1020, 1120, 1220, 1320];
                        var timelines = actions.Select(action => motionCatalog.Get(motionModel.ModelKey, action))
                            .Where(value => value.Definition is not null).Select(value => value.Definition!).ToArray();
                        ModelActionDefinition? modelActions = null;
                        if (motionModel.ModelResource is { } resource)
                        {
                            var modelActionCatalog = sources.Actions.Value;
                            var lookup = modelActionCatalog.Get(resource.VirtualPath);
                            modelActions = lookup.Definition;
                            if (modelActions is null) motionIssues[biologyId] =
                                $"Current KFM action registry unavailable: {lookup.Detail}";
                        }
                        definition = definition with
                        {
                            MotionModel = motionModel,
                            ModelMeleeTimelines = Array.AsReadOnly(timelines),
                            ModelActions = modelActions
                        };
                        if (timelines.Length == 0)
                            motionIssues[biologyId] = (motionIssues.TryGetValue(biologyId, out var previousIssue)
                                ? previousIssue + " " : "")
                                + $"Selected model '{motionModel.ModelKey}' has no valid current default melee-family text-key timelines; no default hit time was invented.";
                    }
                    else motionIssues.Add(biologyId, model.Detail!);
                }
            }
            return definition;
        }
    }
}
