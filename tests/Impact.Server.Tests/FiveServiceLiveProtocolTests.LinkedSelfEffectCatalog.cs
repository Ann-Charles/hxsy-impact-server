using System.Collections;
using System.Numerics;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence.ClientData;

internal static partial class FiveServiceLiveProtocolTests
{
    // Pure current-Catalog export. This entry neither admits a character nor
    // supplies entitlement. A separate frozen reviewer binds the actual run.
    internal static async Task ExportLinkedSelfEffectAcceptanceCatalog(string requestPath)
    {
        var root = Path.GetFullPath(Directory.GetCurrentDirectory());
        string Inside(string value)
        {
            var path = Path.GetFullPath(Path.IsPathRooted(value) ? value : Path.Combine(root, value));
            if (!path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("linked-self-effect-path-outside-workspace");
            return path;
        }
        string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();
        object Bound(string path) => new { Path = Path.GetRelativePath(root, path).Replace('\\', '/'), Sha256 = Hash(path) };
        using var request = JsonDocument.Parse(await File.ReadAllTextAsync(Inside(requestPath)));
        var r = request.RootElement;
        var output = Inside(r.GetProperty("Output").GetString()!);
        if (!output.StartsWith(Path.Combine(root, "work", "tmp") + Path.DirectorySeparatorChar,
                StringComparison.OrdinalIgnoreCase) || File.Exists(output))
            throw new InvalidDataException("linked-self-effect-fresh-work-tmp-output-required");
        var core = typeof(ClientResourceCatalog).Assembly.Location;
        var coreHash = Hash(core);
        if (coreHash != r.GetProperty("CoreSha256").GetString()!.ToLowerInvariant())
            throw new InvalidDataException("linked-self-effect-loaded-Core-mismatch");
        var resources = new ClientResourceCatalog(Inside(r.GetProperty("Database").GetString()!),
            r.GetProperty("GameSha256").GetString()!, r.GetProperty("PackageIndexSha256").GetString()!);
        var profile = r.GetProperty("Profile").Deserialize<CharacterInitialProfile>()
            ?? throw new InvalidDataException("linked-self-effect-full-profile-required");
        var parentId = r.GetProperty("ParentSkill").GetUInt16();
        var childId = r.GetProperty("ChildSkill").GetUInt16();
        var rank = r.GetProperty("Rank").GetUInt16();
        if (rank == 0) throw new InvalidDataException("linked-self-effect-inherited-positive-formula-required");
        var definitions = new ClientTargetedSkillCatalog(resources);
        var parent = definitions.Get(parentId, rank, out var reason)
            ?? throw new InvalidDataException("linked-self-effect-parent/" + reason);
        var child = definitions.GetTriggered(childId, rank, out reason)
            ?? throw new InvalidDataException("linked-self-effect-child/" + reason);
        if (!PlayerSkillExecutionAdapter.TryClassifyLinkedGenerator(child, out _, out _, out _))
            throw new InvalidDataException("linked-self-effect-public-shape-unqualified");
        if (child.Kind is not (2 or 18) || child.TargetMode != 1 || child.AreaShapeMode != 0
            || child.RawFields.Count != 87 || child.RawFields[31] is not ("" or "0")
            || child.RawFields[52].Length != 0 || child.AdditionalRootEffects is not null
            || child.Damage.Attribute is < 0 or > 7 || child.Damage.AttackOffset != 0
            || child.Damage.Damage != 0 || child.Damage.AttrPlus != 0 || child.Damage.AttrPlusRate != 0
            || child.EffectIds.Count == 0)
            throw new InvalidDataException("linked-self-effect-closed-self-shape-required");
        var link = parent.RawFields[52].Split('$');
        if (link.Length != 3 || link[0] != childId.ToString() || link[1] != "1" || link[2] != "0")
            throw new InvalidDataException("linked-self-effect-explicit-one-trigger-control0-link-required");

        var effects = new ClientCombatEffectProgramCatalog(new(resources), new(resources));
        var qualify = typeof(ClientEffectCommandFactory).GetMethod("QualifyAttackTriggerGraph",
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            ?? throw new InvalidDataException("linked-self-effect-complete-graph-qualifier-unavailable");
        var queue = new Queue<uint>(child.EffectIds.Concat(parent.EffectIds));
        var seen = new HashSet<uint>(); var graph = new List<object>();
        while (queue.TryDequeue(out var id))
        {
            if (!seen.Add(id)) continue;
            if (seen.Count > 256) throw new InvalidDataException("linked-self-effect-graph-bound");
            var program = effects.Get(id).Program ?? throw new InvalidDataException("linked-self-effect-effect-missing/" + id);
            try { qualify.Invoke(effects.CommandFactory, [program.Definition]); }
            catch (TargetInvocationException error) { throw new InvalidDataException("linked-self-effect-graph/" + id, error.InnerException); }
            if (program.Gaps.Count != 0) throw new InvalidDataException("linked-self-effect-effect-gaps/" + id);
            foreach (var command in program.Once.Concat(program.End).Concat(program.PeriodicCommands))
            {
                // This narrow export follows only explicit deterministic child
                // edges. Unsupported commands remain visible in Program below.
                if (command is CandidateEffectChildCommand children)
                    foreach (var childEffectId in children.ChildIds) queue.Enqueue(childEffectId);
                else if (command is CandidateEffectConditionalChildrenCommand conditional)
                    foreach (var childEffectId in conditional.ChildIds) queue.Enqueue(childEffectId);
                else if (command is CandidateEffectTargetChildCommand targetedChild) queue.Enqueue(targetedChild.ChildId);
            }
            var properties = new SortedDictionary<string, object?>();
            foreach (var property in typeof(CandidateCombatEffectProgram).GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (property.Name == nameof(CandidateCombatEffectProgram.Definition)) continue;
                var value = property.GetValue(program);
                if (value is Delegate) { properties[property.Name] = new { UnsupportedDelegate = value.GetType().FullName }; continue; }
                if (value is IEnumerable sequence and not string)
                    properties[property.Name] = sequence.Cast<object?>().Select(item => item is null ? null
                        : new { RuntimeType = item.GetType().Name, Value = JsonSerializer.SerializeToElement(item, item.GetType()) }).ToArray();
                else properties[property.Name] = value is null ? null : JsonSerializer.SerializeToElement(value, value.GetType());
            }
            graph.Add(new { Effect = id, GraphQualified = true, Definition = program.Definition, Program = properties });
        }

        var road = new ClientAdventureRoadEffectCatalog(resources).Project(profile,
            new(1, PlayerAttributeMacroFactory.QualifiedDefinitions));
        var expert = new ClientWeaponExpertEffectCatalog(resources).Project(profile,
            new(1, PlayerAttributeMacroFactory.QualifiedDefinitions));
        var first = checked((uint)BitOperations.TrailingZeroCount(profile.ClassMask) * 9 + 1);
        object Row(string source, ClientResourceRow row) => new { SourceTable = source, row.ClientId,
            row.ClientKey, row.SourceRow, RawFields = row.Fields };
        var roadRows = profile.AdventureRoadNodes.Select(position => first + position / 9).Distinct()
            .Order().SelectMany(key => resources.GetByClientId("C_AdventureRoad.ini", key))
            .Select(row => Row("C_AdventureRoad.ini", row)).ToArray();
        var expertRows = resources.GetAll("C_WeaponExpert.ini")
            .Where(row => row.Fields.Length == 18 && (row.Fields[1] == profile.ClassMask.ToString() || row.Fields[1] is "" or "0"))
            .Select(row => Row("C_WeaponExpert.ini", row)).ToArray();
        var markers = road.ActiveSources.Concat(expert.Sources)
            .Where(source => source.Source.Kind == AttributeSourceKind.Passive)
            .SelectMany(source => source.Contributions.Where(c => c.EffectId != 0)
                .Select(contribution => new { Source = source.Source, contribution.EffectId, Stack = 1, Contribution = contribution }))
            .ToArray();
        var models = new ClientModelActionCatalog(resources); var motions = new ClientMotionCatalog(resources);
        var modelKey = r.GetProperty("Model").GetString()!;
        if (!ClientPlayerSkillTimingCatalog.TryReadCastGateTenths(parent, out var gate, out reason)
            || parent.RawFields[36] is not ("" or "0"))
            throw new InvalidDataException("linked-self-effect-parent-preparation/" + reason);
        object timing;
        if (parent.IsActionlessSelfEffect)
            timing = new { Derived = new { Skill = parentId, Registered = rank, Actionless = true,
                PreparationMilliseconds = 0, LastHitMilliseconds = 0, EndMilliseconds = 0,
                CastGateMilliseconds = gate * 100, Model = modelKey, Action = 0,
                MotionSha256 = (string?)null, KfmSha256 = (string?)null }, Motion = (object?)null, KfmAction = (object?)null };
        else
        {
            var model = models.Get("char/" + modelKey + ".kfm").Definition;
            var motion = motions.Get(modelKey, checked((int)parent.AnimationSelector)).Definition;
            if (model?.FindAction(checked((int)parent.AnimationSelector)) is null || motion is null
                || motion.DeclaredKeyCount != motion.Keys.Count)
                throw new InvalidDataException("linked-self-effect-parent-motion-source");
            var ends = motion.Keys.Where(key => key.Name == "end").ToArray();
            var hits = motion.Keys.Where(key => key.Name.Contains("hit", StringComparison.Ordinal)).OrderBy(key => key.TimeSeconds).ToArray();
            if (parent.IsSelfEffectCast && parent.Damage.Attribute == 7 && hits.Length == 0 && ends.Length == 1) hits = ends;
            if (ends.Length != 1 || ends[0].TimeSeconds <= 0 || hits.Length == 0
                || motion.Keys.Any(key => !float.IsFinite(key.TimeSeconds) || key.TimeSeconds < 0)
                || hits.Any(key => key.TimeSeconds > ends[0].TimeSeconds)
                || !CandidatePlayerSkillHitExpansion.TryCreate(parent, hits, out var expanded, out reason))
                throw new InvalidDataException("linked-self-effect-parent-full-hit-end/" + reason);
            timing = new { Derived = new { Skill = parentId, Registered = rank, Actionless = false,
                PreparationMilliseconds = 0,
                LastHitMilliseconds = Math.Max(expanded!.Max(hit => hit.Tenths) * 100,
                    checked((int)Math.Ceiling(expanded.Max(hit => (double)hit.Source.TimeSeconds) * 1000))),
                EndMilliseconds = checked((int)Math.Ceiling((double)ends[0].TimeSeconds * 1000)),
                CastGateMilliseconds = gate * 100, Model = modelKey, Action = parent.AnimationSelector,
                MotionSha256 = motion.SourceSha256, KfmSha256 = model.Source.Sha256 }, Motion = (object)motion,
                KfmAction = (object)model.FindAction(checked((int)parent.AnimationSelector))! };
        }
        object Spell(CurrentTargetedSkillDefinition d) => new { Skill = d.SkillId, d.Kind, d.WeaponMask,
            d.TargetMode, d.AreaShapeMode, d.AnimationSelector, d.SpellSha256, d.FormulaSha256, d.FormulaKey,
            d.RawFields, d.EffectIds, d.RootEffects, d.AdditionalRootEffects, d.IsSelfEffectCast,
            d.IsActionlessSelfEffect, d.IsEffectOnlySelf, d.Damage };
        if (Hash(core) != coreHash) throw new InvalidDataException("linked-self-effect-Core-drift");
        var payload = new { SchemaVersion = 1, Kind = "current-explicit-linked-self-effect", ReadOnly = true,
            StaticOnly = false, resources.GameSha256, resources.PackageIndexSha256, CoreSha256 = coreHash,
            Request = Bound(Inside(requestPath)), Bindings = r.GetProperty("Bindings").Clone(),
            Execution = r.GetProperty("Execution").Clone(), Profile = r.GetProperty("Profile").Clone(),
            Parent = new { Definition = Spell(parent), PlayerDefinition = new ClientSkillCatalog(resources).GetByClientId(parentId), Timing = timing },
            Child = Spell(child), Effects = graph,
            ConditionSources = new { Complete = true, Road = road, Expert = expert, RoadRows = roadRows,
                ExpertRows = expertRows, PassiveMarkers = markers,
                Boundary = "Actual saved profile projected through current public Road/Expert sources; no ClassMask-only or equipment-to-marker inference." },
            SourceInfo = new[] { "C_Spell.ini", "C_SpellFormula.ini", "C_Enchant.ini", "C_ItemMallEnchant.ini",
                "C_AdventureRoad.ini", "C_WeaponExpert.ini", "C_WeaponSkill.ini", "Motion.ini" }
                .Select(resources.GetSourceInfo).Where(value => value is not null).ToArray(),
            Boundary = "Current complete public linked-self shape and graph. Local candidate effect/condition/lifecycle mappings, never official formula proof, player entitlement, native acceptance, or attribute-delta acceptance." };
        Directory.CreateDirectory(Path.GetDirectoryName(output)!);
        await using var stream = new FileStream(output, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
        await JsonSerializer.SerializeAsync(stream, payload, new JsonSerializerOptions { WriteIndented = true });
        await stream.WriteAsync(new byte[] { 10 });
        Console.WriteLine("Linked-self-effect current Catalog exported: " + Path.GetRelativePath(root, output));
    }
}
