using System.Globalization;
using System.Numerics;
using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;

internal static partial class FiveServiceLiveProtocolTests
{
    internal const string RemainingProfessionJournalName = "remaining-professions-experts60";

    // The current catalog supplies every mask and label. The exclusions identify
    // the ten professions already covered by the earlier retained roster.
    internal static (uint Mask, string Key, string Name)[] GetRemainingProfessionSelections(ClientResourceCatalog resources)
    {
        var classes = new ClientSkillCatalog(resources).Classes;
        string[] covered = ["双手斧", "御神鞭", "镰刀", "双刀", "剑盾", "法书", "小竖琴", "魔枪", "圣剑", "双手杖"];
        Require(classes.Count == 21 && covered.All(name => classes.Count(current => current.Name == name) == 1),
            "Remaining-profession scope requires the current 21 unique canonical classes and all ten previous labels.");
        var excluded = covered.ToHashSet(StringComparer.Ordinal);
        var selected = classes.Where(current => !excluded.Contains(current.Name)).OrderBy(current => current.ClassMask)
            .Select(current => (Mask: current.ClassMask, Key: "rem" + AlphabeticBit(BitOperations.TrailingZeroCount(current.ClassMask)),
                Name: "组测" + current.Name)).ToArray();
        Require(selected.Length == 11 && selected.Select(value => value.Mask).Distinct().Count() == 11
            && selected.Select(value => value.Key).Distinct(StringComparer.Ordinal).Count() == 11,
            "Remaining-profession selection did not produce eleven distinct current classes.");
        return selected;

        static string AlphabeticBit(int bit)
        {
            var value = checked(bit + 1);
            var result = "";
            while (value > 0) { value--; result = (char)('a' + value % 26) + result; value /= 26; }
            return result;
        }
    }

    internal static async Task PrepareRemainingProfessionRoster()
    {
        var workspace = Directory.GetCurrentDirectory();
        var evidence = Path.GetFullPath(Environment.GetEnvironmentVariable("HXSY_REMAINING_PREPARATION_EVIDENCE")
            ?? "work/logs/20261019/remaining-profession-preparation-" + DateTimeOffset.UtcNow.ToString("HHmmss"));
        Directory.CreateDirectory(evidence);
        var resources = Resources();
        var skills = new ClientSkillCatalog(resources);
        var selected = GetRemainingProfessionSelections(resources);
        var preflight = await WriteRemainingProfessionSourcePreflight(resources, evidence);
        var items = new ClientItemCatalog(new(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256), resources);
        var weapons = new ClientMainWeaponCatalog(resources);
        var strengthening = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new(resources));
        await using var roster = new PersistentCombatRoster(workspace, 1, selected, RemainingProfessionJournalName);
        try
        {
            var members = await roster.PrepareAsync(resources, items, skills, weapons, strengthening,
                character => WaitReleased(roster.Target, character), prepareBothBranches: true);
            Require(members.Count == selected.Length && members.Select(member => member.Character.AccountId).Distinct().Count() == selected.Length
                && members.Select(member => member.Character.Id).Distinct().Count() == selected.Length
                && members.Select(member => member.Character.ClassId).Distinct().Count() == selected.Length,
                "Remaining-profession preparation requires eleven distinct persistent accounts, characters and classes.");
            var owners = members.Select(member => new { member.Character.Id, Owner = roster.ReadOwner(member.Character) }).ToArray();
            Require(owners.All(value => !value.Owner.OwnerPresent), "Preparation must retain released owners; it cannot acquire or replace one.");
            await Write("prepared.json", new { Prepared = true, Persistent = true, Retained = true, CombatTested = false,
                JournalPath = roster.Path,
                Members = members.Select(member => new { member.Account, member.Character.AccountId, member.Character.Id,
                    member.Character.Name, member.Character.ClassId }),
                Owners = owners, Preparation = roster.Preparation, SourcePreflight = preflight,
                resources.GameSha256, resources.PackageIndexSha256,
                Boundary = "Actual persistent development-account preparation only. The journal reuses its exact identities, "
                    + "unknown existing accounts/names are not adopted, higher progress and existing inventory are preserved, "
                    + "and preparation uses public owner/Confirmed/grant/equipment/progression gates. No fixture or deletion. "
                    + "Left/right experience preparation is separate from native selection; source gaps remain failures to qualify, not successful effects. "
                    + "No native combat, party, Eidolon contribution, Boss victory or graphical acceptance is asserted." });
            Console.WriteLine("REMAINING PROFESSIONS prepared and retained: " + string.Join(',', members.Select(member =>
                member.Account + "/" + member.Character.Id + "/" + member.Character.ClassId)));
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            await Write("failure.json", new { Error = error.ToString(), JournalPath = roster.Path,
                Preparation = roster.Preparation, Retained = true, CombatTested = false });
            throw;
        }
        Task Write(string name, object value) => File.WriteAllTextAsync(Path.Combine(evidence, name),
            JsonSerializer.Serialize(value, new JsonSerializerOptions { WriteIndented = true }));
    }

    internal static async Task InspectRemainingProfessionSources()
    {
        var evidence = Path.GetFullPath(Environment.GetEnvironmentVariable("HXSY_REMAINING_PREPARATION_EVIDENCE")
            ?? "work/logs/20261019/remaining-profession-sources-" + DateTimeOffset.UtcNow.ToString("HHmmss"));
        Directory.CreateDirectory(evidence);
        await WriteRemainingProfessionSourcePreflight(Resources(), evidence);
        Console.WriteLine("REMAINING PROFESSIONS current-source qualification recorded; no account or business mutation: " + evidence);
    }

    private static async Task<object[]> WriteRemainingProfessionSourcePreflight(ClientResourceCatalog resources, string evidence)
    {
        var skills = new ClientSkillCatalog(resources);
        var preflight = GetRemainingProfessionSelections(resources)
            .Select(selection => InspectRemainingProfessionSources(resources, skills, selection.Mask)).ToArray();
        await File.WriteAllTextAsync(Path.Combine(evidence, "source-preflight.json"), JsonSerializer.Serialize(new
        {
            resources.GameSha256, resources.PackageIndexSha256, Professions = preflight, ReadOnly = true, CombatTested = false,
            Sources = new[] { "C_WeaponSkill.ini", "C_Spell.ini", "C_Enchant.ini", "C_WeaponExpert.ini", "C_AdventureRoad.ini" }
                .Select(resources.GetSourceInfo),
            Boundary = "Pure current-source qualification at a declared local level85/left60/right60 projection. "
                + "Every available single-profession spell row retains its original kind and root inputs. Direct root compilation and passive Project do not prove complete runtime graphs, native registrations, resource inputs, combat, or official formulas."
        }, new JsonSerializerOptions { WriteIndented = true }));
        return preflight;
    }

    private static object InspectRemainingProfessionSources(ClientResourceCatalog resources, ClientSkillCatalog skills, uint mask)
    {
        var profession = skills.Classes.Single(current => current.ClassMask == mask);
        var experts = new ClientWeaponExpertCatalog(resources);
        var expertEffects = new ClientWeaponExpertEffectCatalog(resources);
        var programs = new ClientCombatEffectProgramCatalog(new(resources), new(resources));
        var roads = new ClientAdventureRoadCatalog(resources, new(resources));
        var roadEffects = new ClientAdventureRoadEffectCatalog(resources);
        var roots = new Dictionary<uint, object>();
        var setup = CharacterInitialProfile.Create(mask) with { Level = 85 };
        var expertState = experts.Initialize(setup.Level, mask, setup.WeaponExpert);
        for (short side = 0; side <= 1; side++)
            expertState = expertState.Replace(mask, side, expertState.Weapons[mask][side] with { Level = 60 });
        setup = setup with { WeaponExpert = expertState };
        var expertRows = new List<object>();
        for (short side = 0; side <= 1; side++)
        {
            var branch = side;
            expertRows.Add(Attempt("route/" + branch, () =>
            {
                var route = experts.Route(mask, branch);
                foreach (var id in route.SelectMany(node => node.Effects).SelectMany(lane => lane).SelectMany(tier => tier.EffectIds).Distinct()) Root(id);
                var proposed = setup with { WeaponExpert = expertState with { SelectedBranch = branch } };
                expertEffects.RequireLearnable(proposed);
                var projection = expertEffects.Project(proposed, new(1, PlayerAttributeMacroFactory.QualifiedDefinitions));
                return new { Branch = branch, Level = 60, Definitions = route, projection.GrantedSkills,
                    projection.SwappedSkills, Sources = projection.Sources.Count, Events = projection.Events.Select(value => value.EffectId) };
            }));
        }
        expertRows.Add(Attempt("common-definitions", () =>
        {
            var common = experts.Common(mask);
            foreach (var node in common) Root(node.CommonEffectId);
            return common.Select(node => Attempt("common/" + node.Id, () =>
            {
                var branch = expertState.Weapons[mask][0] with { Allocation = new Dictionary<uint, ushort> { [node.Id] = 1 } };
                var proposed = setup with { WeaponExpert = expertState.Replace(mask, 0, branch) with { SelectedBranch = 0 } };
                expertEffects.RequireLearnable(proposed);
                return new { node.Id, Rank = 1, Cost = node.Cost(1), node.CommonEffectId };
            })).ToArray();
        }));

        var spellRows = resources.GetAll("C_Spell.ini").Where(row => row.Fields.Length == 87
            && uint.TryParse(row.Fields[33], NumberStyles.None, CultureInfo.InvariantCulture, out var sourceMask) && sourceMask == mask)
            .Select(row => Attempt("spell/" + row.ClientKey, () =>
            {
                var ordinary = ReadRoots(row.Fields[ClientSpellRootFieldEvidence.RootEffectIdsIndex]);
                // Original66 is a separate root vector. Reading its definition
                // is deliberately independent of runtime recipient/phase gates.
                var additional = ReadRoots(row.Fields[65]);
                foreach (var rootId in ordinary.Concat(additional).Distinct()) Root(rootId);
                return new { row.ClientId, row.ClientKey, row.SourceRow, KindRaw = row.Fields[28],
                    SelectorRaw = row.Fields[ClientSpellFieldEvidence.SpecialExecutionSelectorIndex],
                    RegisteredPanelDefinition = row.ClientId is <= ushort.MaxValue && row.ClientId is { } spellId && skills.GetByClientId((ushort)spellId) is not null,
                    OrdinaryRootIds = ordinary, AdditionalRootIds = additional,
                    AdditionalProbabilityRaw = row.Fields[66], AdditionalDurationRaw = row.Fields[67],
                    TargetModeRaw = row.Fields[ClientSpellFieldEvidence.TargetModeIndex],
                    RequiredFormRaw = row.Fields[ClientSpellFieldEvidence.RequiredFormMaskIndex],
                    RequiredItemRaw = row.Fields[ClientSpellFieldEvidence.RequiredCastItemIndex] };
            })).ToArray();

        // Force the same public lazy Catalog getters used at native cast
        // admission. Raw source/program inspection alone cannot prove their
        // cross-row family, marker, policy or pairing qualification succeeded.
        var variables = new ClientSpellVariableCatalog(resources);
        var resourceRows = resources.GetAll("C_Spell.ini").Where(row => row.Fields.Length == 87
            && row.Fields[33] == mask.ToString(CultureInfo.InvariantCulture)
            && row.ClientId is > 0 and <= ushort.MaxValue).ToArray();
        var typedResources = new List<object>();
        if (mask == 16)
            typedResources.Add(Attempt("typed-resource/dual-pistol", () =>
            {
                var definition = variables.DualPistol.Definition;
                foreach (var id in definition.Bullets.SelectMany(bullet => new[]
                    { bullet.LoadedEffectId, bullet.HitEffectId, bullet.ConsumptionChildId }).Distinct()) Root(id);
                return new { Definition = definition, Selectors = ResourceSelectors(5) };
            }));
        if (mask == 32768)
            typedResources.Add(Attempt("typed-resource/resonance", () =>
            {
                _ = variables.Resonance;
                return new { Selectors = ResourceSelectors(10, 27, 28),
                    InitialState = CandidateResonanceState.Empty,
                    Boundary = "Public Catalog definitions and controller choice graph; FIFO/OnCast remains the declared local runtime policy." };
            }));
        if (mask == 65536)
            typedResources.Add(Attempt("typed-resource/dragon-puppet", () =>
            {
                var catalog = variables.DragonPuppet;
                var markers = catalog.Markers; var policy = catalog.Policy;
                foreach (var id in markers.All.Append(markers.EnhancedCarrier).Append(markers.ChargeBlockedEffect).Distinct()) Root(id);
                return new { markers, policy, catalog.FullEnergyMarkers, Selectors = ResourceSelectors(Enumerable.Range(0, 28).Select(value => (uint)value).ToArray()) };
            }));
        if (mask == 262144)
            typedResources.Add(Attempt("typed-resource/dragon-staff", () =>
            {
                var catalog = variables.DragonStaff;
                return new { catalog.ClassMask, catalog.Capacity, Selectors = ResourceSelectors(30, 31, 32) };
            }));

        var road = Attempt("road-definition", () =>
        {
            var definition = roads.Get(mask);
            return new { definition.ClassMask, definition.PointLevelCap, definition.Provenance,
                Nodes = definition.Nodes.Values.OrderBy(node => node.Position).Select(node => Attempt("road/" + node.Position, () =>
                {
                    foreach (var id in node.DefinitionIds) Root(id);
                    var path = ShortestRoadPath(definition, node.Position);
                    var proposed = setup with { AdventureRoadNodes = definition.ValidateSelection(setup.Level, path) };
                    roadEffects.RequireLearnable(proposed);
                    var projection = roadEffects.Project(proposed, new(1, PlayerAttributeMacroFactory.QualifiedDefinitions));
                    return new { node.Position, node.DefinitionIds, Path = path, projection.PendingCenterEffects,
                        projection.GrantedSkills, projection.SwappedSkills, ActiveSources = projection.ActiveSources.Count,
                        Boundary = "One connected source-qualified path, not a simultaneous all-node allocation or actual native purchase." };
                })).ToArray() };
        });
        return new { profession.ClassMask, profession.Name, PanelDefinitionCount = profession.Skills.Count,
            SpellRows = spellRows, Specializations = expertRows, Road = road,
            TypedResources = typedResources,
            DirectRootPrograms = roots.OrderBy(pair => pair.Key).Select(pair => pair.Value).ToArray(),
            Boundary = "Every available selected-class source is inspected without changing a profile or granting a skill. "
                + "Qualified means this declared static call succeeded; pending center diagnostics and direct/event/passive root gaps stay explicit. "
                + "No nested graph execution, probability, resource or client behavior is established." };

        object[] ResourceSelectors(params uint[] selectors) => resourceRows
            .Where(row => uint.TryParse(row.Fields[31], NumberStyles.None, CultureInfo.InvariantCulture, out var selector)
                && selectors.Contains(selector))
            .Select(row => new
            {
                row.ClientId, KindRaw = row.Fields[28], SelectorRaw = row.Fields[31],
                RegisteredPanelDefinition = skills.GetByClientId(checked((ushort)row.ClientId!.Value)) is not null,
                Qualification = Attempt("typed-selector/" + row.ClientKey, () =>
                {
                    var skill = checked((ushort)row.ClientId!.Value);
                    var data = variables.GetByClientId(skill) ?? throw new InvalidDataException("typed-resource-current-variable-row-unavailable");
                    if (mask == 32768)
                        return data.DefinitionSelectorRaw == 28 ? new { Choices = variables.Resonance.ReleaseChoices(skill) }
                            : (object)new { Definition = variables.Resonance.Get(skill), Controllers = data.DefinitionSelectorRaw == 27
                                ? variables.Resonance.ReleaseControllers(skill) : [] };
                    if (mask == 65536) return new { Definition = variables.DragonPuppet.Find(skill) };
                    if (mask == 262144) return variables.DragonStaff.Get(skill);
                    if (mask == 16 && data.DefinitionSelectorRaw == 5 && data.Variables.Count == 0) return data;
                    throw new InvalidDataException("typed-resource-selector-family-unavailable");
                })
            }).Cast<object>().ToArray();

        void Root(uint id)
        {
            if (id == 0 || roots.ContainsKey(id)) return;
            roots.Add(id, Attempt("effect/" + id, () =>
            {
                var lookup = programs.Get(id);
                if (lookup.Program is not { } program)
                    throw new InvalidDataException(lookup.Reason ?? "current-effect-program-unavailable");
                return new { Effect = id, program.Definition.SourceSha256, program.Definition.SourceRow,
                    program.Definition.Kind, program.Definition.Flags, program.Gaps,
                    DirectGaps = program.DirectGaps, EventGaps = program.EventProgram?.Program.Gaps,
                    PassiveLifecycleGaps = program.PassiveSourceLifecycle?.Gaps,
                    HasUnexpandedNestedCommands = program.Once.Concat(program.End).Concat(program.PeriodicCommands).Any(),
                    Boundary = "Complete direct-root compiler result only. Its owner-specific projection and nested runtime graph still need their own qualification and real evidence." };
            }));
        }

        static uint[] ReadRoots(string raw) => raw.Split(';', StringSplitOptions.RemoveEmptyEntries)
            .Select(value => uint.Parse(value, NumberStyles.None, CultureInfo.InvariantCulture)).Where(id => id != 0).Distinct().ToArray();
    }

    private static object Attempt(string source, Func<object> read)
    {
        try { return new { Source = source, Qualified = true, Value = read() }; }
        catch (Exception error) when (error is InvalidDataException or FormatException or OverflowException or InvalidOperationException or ArgumentException)
        { return new { Source = source, Qualified = false, Diagnostic = error.Message }; }
    }

    private static uint[] ShortestRoadPath(AdventureRoadDefinition definition, uint destination)
    {
        var queue = new Queue<uint[]>();
        queue.Enqueue([AdventureRoadDefinition.CenterPosition]);
        var visited = new HashSet<uint> { AdventureRoadDefinition.CenterPosition };
        while (queue.TryDequeue(out var path))
        {
            var current = path[^1];
            if (current == destination) return path;
            foreach (var candidate in definition.Nodes.Keys.Order())
                if (!visited.Contains(candidate) && Math.Abs((int)(current / 9) - (int)(candidate / 9))
                    + Math.Abs((int)(current % 9) - (int)(candidate % 9)) == 1)
                { visited.Add(candidate); queue.Enqueue(path.Append(candidate).ToArray()); }
        }
        throw new InvalidDataException("Current Road node has no connected path from its actual center: " + destination);
    }
}
