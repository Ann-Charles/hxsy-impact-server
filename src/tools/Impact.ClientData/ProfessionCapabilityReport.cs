using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Hosting;

// Read-only source qualification for the six professions in the current batch.
// No account, character, runtime owner or scene is created by this report.
internal static class ProfessionCapabilityReport
{
    public static object Create(ClientResourceCatalog resources, IReadOnlyList<uint>? observedEffectRoots = null)
    {
        var skills = new ClientSkillCatalog(resources);
        var targeted = new ClientTargetedSkillCatalog(resources);
        var experts = new ClientWeaponExpertCatalog(resources);
        var expertEffects = new ClientWeaponExpertEffectCatalog(resources);
        var roads = new ClientAdventureRoadCatalog(resources, new(resources));
        var roadEffects = new ClientAdventureRoadEffectCatalog(resources);
        var programs = new ClientCombatEffectProgramCatalog(new(resources), new(resources));
        var variables = new ClientSpellVariableCatalog(resources);
        var hooks = new PlayerSkillProfessionHooks();
        var monsterProfiles = new ClientMonsterSkillCatalog(resources);
        var graphDiagnostics = new Dictionary<uint, IReadOnlyList<string>>();
        var selected = skills.Classes.Where(p => p.Name is "法书" or "小竖琴" or "双手杖" or "剑盾" or "魔枪" or "圣剑").ToArray();
        if (selected.Length != 6) throw new InvalidDataException("batch-profession-labels-unavailable");
        return new
        {
            resources.GameSha256, resources.PackageIndexSha256,
            GraphInspectionReferenceLevel = 88,
            BookVoidGeneration = variables.BookVoid.Definition,
            CasterEffectGraphs = CasterEffectGraphs(),
            OwnedBirthProfiles = OwnedBirthProfiles(),
            ObservedEffectGraphs = (observedEffectRoots ?? []).Distinct().Select(Effect).ToArray(),
            Sources = new[] { "C_Spell.ini", "C_Enchant.ini", "C_WeaponExpert.ini", "C_AdventureRoad.ini" }
                .Select(resources.GetSourceInfo).ToArray(),
            Boundary = "Read-only canonical source and public compiler qualification. No runtime, real protocol, HP, party or persistent-data acceptance is established.",
            Professions = selected.Select(profession =>
            {
                var profile = CharacterInitialProfile.Create(profession.ClassMask) with { Level = 99 };
                var ordinary = skills.GetLevelAbilities(profile).ToDictionary(a => a.SkillId, a => (ushort)a.RawValue);
                var definition = roads.Get(profession.ClassMask);
                return new
                {
                    profession.Name, profession.ClassMask,
                    OrdinaryRegistrations = ordinary.Keys.Order().ToArray(),
                    Skills = profession.Skills.Select(skill =>
                    {
                        var value = targeted.Get(skill.SkillId, 99, out var reason);
                        var raw = skill.Source!.RawFields;
                        var variable = variables.GetByClientId(skill.SkillId);
                        var hookAvailable = hooks.TryPrepare(profile, variable, profession.ClassMask == 4, out _, out var hookReason);
                        return new
                        {
                            skill.SkillId, skill.Name, skill.Kind, skill.Flags,
                            skill.MainRequiredLevel, skill.SubRequiredLevel,
                            OrdinaryRegistered = ordinary.ContainsKey(skill.SkillId),
                            DefinitionAvailable = value is not null, Reason = reason,
                            Linked = LinkedEvidence(value),
                            Selector = variables.GetByClientId(skill.SkillId)?.DefinitionSelectorRaw,
                            Variables = variables.GetByClientId(skill.SkillId)?.Variables,
                            ProfessionHookAvailable = hookAvailable, ProfessionHookReason = hookReason,
                            Roots = raw[62], AdditionalRoots = raw[65],
                            Programs = raw[62].Split(';', StringSplitOptions.RemoveEmptyEntries)
                                .Concat(raw[65].Split(';', StringSplitOptions.RemoveEmptyEntries))
                                .Select(uint.Parse).Distinct().Select(Effect).ToArray()
                        };
                    }).ToArray(),
                    Experts = new short[] { 0, 1 }.Select(branch =>
                    {
                        var state = WeaponExpertState.Empty.Replace(profession.ClassMask, 0, new(60, 0, new Dictionary<uint, ushort>()))
                            .Replace(profession.ClassMask, 1, new(60, 0, new Dictionary<uint, ushort>())) with { SelectedBranch = branch };
                        WeaponExpertEffectProjection? projection = null;
                        var error = Capture(() => projection = expertEffects.Project(profile with { WeaponExpert = state }, Factory()));
                        return new
                        {
                            Branch = branch, Level = 60, Available = error is null, Reason = error,
                            Definitions = experts.Route(profession.ClassMask, branch).Select(row => new { row.Id, Effects = row.EffectsAt(60) }),
                            GrantedSkills = projection?.GrantedSkills.Order().ToArray(), projection?.SwappedSkills,
                            Contributions = projection?.Sources.Sum(source => source.Contributions.Count),
                            EventRoots = projection?.Events.Select(e => e.EffectId).ToArray()
                        };
                    }).ToArray(),
                    Roads = definition.Nodes.Values.OrderBy(n => n.Position).Select(node =>
                    {
                        var path = Path(definition, node.Position);
                        AdventureRoadEffectProjection? projection = null;
                        var error = Capture(() => projection = roadEffects.Project(profile with { AdventureRoadNodes = path }, Factory()));
                        return new
                        {
                            node.Position, node.DefinitionIds, Path = path,
                            Available = error is null && projection?.PendingCenterEffects.Count == 0, Reason = error,
                            PendingCenter = projection?.PendingCenterEffects,
                            GrantedSkills = projection?.GrantedSkills.Order().ToArray(), projection?.SwappedSkills,
                            Programs = node.DefinitionIds.Select(Effect).ToArray()
                        };
                    }).ToArray()
                };
            }).ToArray()
        };

        object Effect(uint id)
        {
            var lookup = programs.Get(id);
            return new { Id = id, lookup.Reason, lookup.Program?.Gaps, WholeGraphGaps = InspectGraph(id),
                DirectCommandEvent = lookup.Program?.EventProgram is { } trigger ? new
                {
                    trigger.Trigger, trigger.DurationTenths, trigger.ReplacesSourceInstance, trigger.SourceReplacementEndEffectId,
                    Qualified = CandidateEffectEventCapabilities.IsQualifiedDirectCarrier(trigger.Program.Definition)
                } : null,
                Macros = lookup.Program?.Definition.Macros.Select(m => new { m.SourceSlot, m.Kind, m.RawParameters }).ToArray() };
        }

        object? LinkedEvidence(CurrentTargetedSkillDefinition? parent)
        {
            if (parent is null || parent.RawFields[52].Length == 0) return null;
            var raw = parent.RawFields[52]; var parts = raw.Split('$');
            if (parts.Length != 3 || !ushort.TryParse(parts[0], out var id) || id == parent.SkillId
                || !ushort.TryParse(parts[1], out var maximum) || maximum == 0 || parts[2] != "0")
                return new { Raw = raw, QualifiedShape = false, Reason = "linked-skill-compound-controls-unavailable" };
            var child = targeted.GetTriggered(id, parent.FormulaKey, out var reason);
            var qualified = child is not null && PlayerSkillExecutionAdapter.TryClassifyLinkedGenerator(child, out _, out _, out _);
            CandidateOrbitSkillPattern? orbit = null;
            if (child?.AreaShapeMode == 11)
                qualified = PlayerSkillExecutionAdapter.TryReadOrbitSkillPattern(parent, child, programs.Get, out orbit, out reason);
            if (child is not null && !qualified && reason is null)
                reason = $"linked-skill-generator-not-implemented/skill{id}/target{child.TargetMode}/shape{child.AreaShapeMode}";
            return new { Raw = raw, Skill = id, MaximumTriggers = maximum, DefinitionAvailable = child is not null,
                TargetMode = child?.TargetMode, Shape = child?.AreaShapeMode,
                QualifiedShape = qualified, OrbitCandidate = orbit,
                Reason = reason,
                Roots = child?.EffectIds.Select(Effect).ToArray() };
        }

        IReadOnlyList<string> InspectGraph(uint root)
        {
            if (graphDiagnostics.TryGetValue(root, out var cached)) return cached;
            const ushort referenceLevel = 88;
            var gaps = new List<string>(); var path = new HashSet<string>();
            void EffectNode(uint id, string chain, int depth)
            {
                if (depth > 32 || !path.Add("effect:" + id))
                { gaps.Add(chain + ": recursive-reference-or-depth-not-qualified"); return; }
                try
                {
                    var lookup = programs.Get(id);
                    if (lookup.Program is not { } program) { gaps.Add(chain + ": " + lookup.Reason); return; }
                    foreach (var gap in program.Gaps) gaps.Add(chain + ": " + gap);
                    ProgramNode(program, chain, depth);
                }
                finally { path.Remove("effect:" + id); }
            }
            void SpellNode(CandidateEffectTriggeredSpellCommand command, string chain, int depth)
            {
                if (depth > 32 || !path.Add("spell:" + command.Skill))
                { gaps.Add(chain + ": recursive-reference-or-depth-not-qualified"); return; }
                try
                {
                    var spell = command.Resolve(referenceLevel);
                    foreach (var effect in spell.EffectIds) EffectNode(effect, chain + "/root:" + effect, depth + 1);
                    if (command.LinkedEffectSpell is { } linked)
                        SpellNode(linked, chain + "/linked-spell:" + linked.Skill, depth + 1);
                }
                catch (Exception error) when (error is InvalidDataException or FormatException or OverflowException)
                { gaps.Add(chain + ": " + error.Message); }
                finally { path.Remove("spell:" + command.Skill); }
            }
            void ProgramNode(CandidateCombatEffectProgram program, string chain, int depth)
            {
                foreach (var command in program.Once.Concat(program.End).Concat(program.PeriodicCommands))
                {
                    var at = chain + "/slot:" + command.SourceSlot;
                    var children = command switch
                    {
                        CandidateEffectChildCommand child => child.ChildIds,
                        CandidateEffectConditionalChildrenCommand child => child.ChildIds,
                        CandidateEffectTargetChildCommand child => new[] { child.ChildId },
                        CandidateEffectChildByTypeCommand child => new[] { child.ChildId },
                        _ => Array.Empty<uint>()
                    };
                    foreach (var child in children) EffectNode(child, at + "/effect:" + child, depth + 1);
                    if (command is CandidateEffectTriggeredSpellCommand spell)
                        SpellNode(spell, at + "/spell:" + spell.Skill, depth + 1);
                    if (command is CandidateEffectSummonCommand summon && (summon.UseTemplateBirthEffects || summon.FixedEmitterProfile is not null))
                    {
                        try
                        {
                            var biology = summon.ResolveOwnedDefinition is { } resolve
                                ? resolve(checked((ushort)(referenceLevel + summon.LevelOffset)), 0) : summon.Definition;
                            var profile = summon.FixedEmitterProfile ?? monsterProfiles.GetOwned(biology);
                            foreach (var gap in profile?.Gaps ?? []) gaps.Add(at + "/birth:" + biology.ClientId + ": " + gap);
                            foreach (var child in profile?.CandidateBirthEffects ?? [])
                                EffectNode(child, at + "/biology:" + biology.ClientId + "/birth:" + child, depth + 1);
                        }
                        catch (Exception error) when (error is InvalidDataException or FormatException or OverflowException)
                        { gaps.Add(at + "/birth: " + error.Message); }
                    }
                }
                foreach (var hit in program.SpellHits) EffectNode(hit.EffectId, chain + "/spell-hit:" + hit.EffectId, depth + 1);
                if (program.EventProgram is { } trigger) ProgramNode(trigger.Program, chain + "/event:" + trigger.Trigger, depth + 1);
            }
            EffectNode(root, "effect:" + root, 0);
            return graphDiagnostics[root] = gaps.Distinct().ToArray();
        }

        object OwnedBirthProfiles()
        {
            const ushort effectLevel = 88; // The actual native002 summon cut, not a template fallback.
            var monsters = new ClientMonsterSkillCatalog(resources);
            return selected.Where(p => p.ClassMask is 8 or 64 or 128).SelectMany(p => p.Skills)
                .SelectMany(skill => skill.Source!.RawFields[62].Split(';', StringSplitOptions.RemoveEmptyEntries)
                    .Select(uint.Parse).SelectMany(id => programs.Get(id).Program?.Once
                        .OfType<CandidateEffectSummonCommand>() ?? [])
                    .Where(command => command.UseTemplateBirthEffects || command.FixedEmitterProfile is not null)
                    .Select(command =>
                    {
                        var definition = command.ResolveOwnedDefinition is { } resolve
                            ? resolve(checked((ushort)(effectLevel + command.LevelOffset)), 0) : command.Definition;
                        var profile = command.FixedEmitterProfile ?? monsters.GetOwned(definition);
                        return new { Skill = skill.SkillId, DiagnosticEffectLevel = effectLevel, command.TemplateGroup,
                            command.LevelOffset, Biology = definition.ClientId, definition.TemplateLevel,
                            definition.TemplateAiClientId, definition.TemplateCategory, profile?.AiId,
                            AttackerQualified = profile?.Attacker is not null, profile?.Gaps,
                            Actions = profile?.Actions.Keys.ToArray(),
                            BirthEffects = profile?.CandidateBirthEffects.Select(Effect).ToArray() };
                    })).ToArray();
        }

        object CasterEffectGraphs()
        {
            var frontier = new Queue<uint>(selected.Where(p => p.ClassMask is 8 or 128).SelectMany(p => p.Skills)
                .SelectMany(skill => skill.Source!.RawFields[62].Split(';', StringSplitOptions.RemoveEmptyEntries)
                    .Concat(skill.Source.RawFields[65].Split(';', StringSplitOptions.RemoveEmptyEntries))).Select(uint.Parse)
                .Concat(selected.Where(p => p.ClassMask is 8 or 128).SelectMany(p => p.Skills)
                    .Select(skill => variables.GetByClientId(skill.SkillId)).Where(v => v is not null)
                    .SelectMany(v => v!.DefinitionSelectorRaw switch
                    {
                        4 when v.First(0) != 0 => new[] { checked((uint)v.First(2)!.Value) },
                        6 => new[] { checked((uint)v.First(0)!.Value), checked((uint)(v.First(2) ?? 0)) },
                        _ => Array.Empty<uint>()
                    })).Where(id => id != 0).Distinct());
            var visited = new HashSet<uint>(); var rows = new List<object>();
            while (frontier.TryDequeue(out var id))
            {
                if (!visited.Add(id)) continue;
                var lookup = programs.Get(id); var program = lookup.Program;
                if (program is null) { rows.Add(new { Id = id, lookup.Reason }); continue; }
                var phases = program.Once.Concat(program.End).Concat(program.PeriodicCommands)
                    .Concat(program.EventProgram is { } trigger
                        ? trigger.Program.Once.Concat(trigger.Program.End).Concat(trigger.Program.PeriodicCommands) : []);
                var children = phases.SelectMany(command => command switch
                {
                    CandidateEffectChildCommand child => child.ChildIds,
                    CandidateEffectConditionalChildrenCommand child => child.ChildIds,
                    CandidateEffectTargetChildCommand child => new[] { child.ChildId },
                    CandidateEffectChildByTypeCommand child => new[] { child.ChildId },
                    _ => Array.Empty<uint>()
                }).Concat(program.SpellHits.Select(hit => hit.EffectId)).Where(child => child != 0).Distinct().ToArray();
                foreach (var child in children) frontier.Enqueue(child);
                rows.Add(new { Id = id, lookup.Reason, program.Gaps, program.Definition.Kind, program.Definition.ConflictGroup,
                    program.Definition.PeriodTenths, Children = children,
                    PureModifierEventCarrier = CandidateEffectEventCapabilities.IsPureModifierEventCarrier(program),
                    EventTrigger = program.EventProgram?.Trigger, EventDurationTenths = program.EventProgram?.DurationTenths,
                    EventGaps = program.EventProgram?.Program.Gaps,
                    Once = program.Once.Select(command => command.GetType().Name).ToArray() });
            }
            return rows;
        }
    }

    private static PlayerAttributeFactory Factory() => new(1, PlayerAttributeMacroFactory.QualifiedDefinitions);
    private static string? Capture(Action action)
    {
        try { action(); return null; }
        catch (Exception error) when (error is InvalidDataException or FormatException or OverflowException)
        { return error.Message; }
    }

    private static IReadOnlyList<uint> Path(AdventureRoadDefinition definition, uint destination)
    {
        var predecessor = new Dictionary<uint, uint> { [AdventureRoadDefinition.CenterPosition] = uint.MaxValue };
        var frontier = new Queue<uint>(); frontier.Enqueue(AdventureRoadDefinition.CenterPosition);
        while (frontier.TryDequeue(out var current))
        {
            if (current == destination) break;
            foreach (var candidate in definition.Nodes.Keys)
                if (!predecessor.ContainsKey(candidate)
                    && Math.Abs((int)(current / 9) - (int)(candidate / 9))
                        + Math.Abs((int)(current % 9) - (int)(candidate % 9)) == 1)
                { predecessor.Add(candidate, current); frontier.Enqueue(candidate); }
        }
        if (!predecessor.ContainsKey(destination)) throw new InvalidDataException("adventure-road-source-node-disconnected/" + destination);
        var result = new List<uint>();
        for (var current = destination; current != uint.MaxValue; current = predecessor[current]) result.Add(current);
        result.Reverse(); return result;
    }
}
