using System.Collections.Concurrent;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

public sealed partial class ClientItemUseCatalog
{
    private readonly ConcurrentDictionary<uint, SelfEventItemLookup> selfEventItems = new();
    private ClientQuestSceneEventCatalog? selfEventScenes;
    private CurrentSkillEffectCatalog? selfItemEffects;
    public SelfEventItemLookup LookupSelfEventItem(uint id) => selfEventItems.GetOrAdd(id, LoadSelfEventItem);

    private SelfEventItemLookup LoadSelfEventItem(uint id)
    {
        SelfEventItemLookup Reject(string why) => new(null, $"item={id}:self-event:{why}");
        try
        {
            var item = Inspect(id);
            if (item.Diagnostic is not null) return Reject(item.Diagnostic);
            if (item.ItemType != 57 || !item.HasUseFlag || item.TargetMode is not (1 or 2)
                || item.CastTimeRaw > ushort.MaxValue || item.StackLimit is < 1 or > ushort.MaxValue
                || item.Effects.Count == 0)
                return Reject("requires-self-event-family");
            var parameters = item.ControlParametersRaw.Select(Unsigned).ToArray();
            if (parameters[0] != 0 || parameters[2] != 0 || parameters[3] != 0)
                return Reject("unmapped-control-parameter0-2-or3");
            ItemUseSpellPreparation? spell = null;
            if (parameters[1] != 0)
            {
                var skill = checked((ushort)parameters[1]);
                spell = ReadItemSpellPreparation(skill);
            }
            var events = new List<ItemSceneEventReference>();
            var f = resources.GetByClientId(item.Source, id).Single().Fields;
            var duration = CandidateItemEffectDuration.Resolve(f[23], f[24]);
            var programs = LazyInitializer.EnsureInitialized(ref selfItemEffects,
                () => new CurrentSkillEffectCatalog(resources)).Programs;
            var visiting = new HashSet<uint>();
            var qualifiedPrograms = new List<(CandidateCombatEffectProgram Program, int Duration)>();
            string? QualifyEffect(uint effectId, int lifetime)
            {
                if (visiting.Count >= 32 || !visiting.Add(effectId)) return $"effect={effectId}:recursive-effect-graph";
                var program = programs.Get(effectId).Program;
                if (program is null) return $"effect={effectId}:missing-effect-program";
                var definition = program.Definition;
                // The shared runtime owns the compiled effect source. Never
                // inspect a Mall override and then execute a different row.
                var sourceEffects = ResolveUseEffect(item.Source, effectId);
                if (sourceEffects.Count != 1 || !sourceEffects[0].Fields.SequenceEqual(definition.RawFields))
                    return $"effect={effectId}:item-effect-source-conflict";
                var gaps = lifetime == -1 ? program.DirectGaps ?? program.Gaps : program.Gaps;
                if (definition.Kind is not (1 or 2) || gaps.Count != 0)
                    return $"effect={effectId}:" + string.Join(';', gaps.Prepend("effect-program-unqualified"));
                if (lifetime != -1 && lifetime != -2 && lifetime <= 0)
                    return $"effect={effectId}:nonpositive-finite-item-duration";
                for (var slot = 0; slot < 4; slot++)
                    if (Unsigned(definition.RawFields[9 + slot * 7]) == 0
                        && Enumerable.Range(10 + slot * 7, 6).Any(i => Number(definition.RawFields[i]) != 0))
                        return $"effect={effectId}:parameters-in-empty-slot={slot + 1}";
                var closure = CandidateSceneEffectEventClosure.Inspect(program, programs.Get);
                foreach (var command in closure.Events)
                {
                    var map = command.MapId; var root = command.EventId;
                    if (map == 0) return "relative-item-event-map-unqualified";
                    var scenes = LazyInitializer.EnsureInitialized(ref selfEventScenes, () => new ClientQuestSceneEventCatalog(resources));
                    var graph = scenes.GetForMap(map, root);
                    if (graph.Graph is null) return graph.Diagnostic!;
                    // The whole closure has already qualified canonical
                    // transport destinations. Its fixed role outbox advances
                    // through the common event and retirement authorities.
                    events.Add(new(map, root));
                }
                foreach (var child in program.Once.Concat(program.End).Concat(program.PeriodicCommands).OfType<CandidateEffectChildCommand>())
                    foreach (var childId in child.ChildIds)
                        if (QualifyEffect(childId, child.DurationTenths) is { } reason) return reason;
                foreach (var child in program.Once.Concat(program.End).Concat(program.PeriodicCommands).OfType<CandidateEffectTargetChildCommand>())
                {
                    if (child.TargetMode is not (1 or 6 or 13)) return $"effect={effectId}:self-item-child-target-unqualified";
                    if (QualifyEffect(child.ChildId, child.DurationTenths) is { } reason) return reason;
                }
                qualifiedPrograms.Add((program, lifetime));
                visiting.Remove(effectId);
                return null;
            }
            foreach (var effect in item.Effects)
                if (QualifyEffect(effect.EffectId, duration) is { } error) return Reject(error);
            events = events.Distinct().ToList();
            if (events.Count > 16 || events.Select(e => e.MapId).Distinct().Count() > 1)
                return Reject("multi-map-or-excessive-roots");
            if (events.Count == 0)
            {
                if (qualifiedPrograms.Any(p => !IsStandaloneSelfBuff(p.Program, p.Duration))
                    || !qualifiedPrograms.Any(p => p.Program.Start.Any(command => command.Value != 0)
                        || p.Program.BasicAttributes.Any(m => m.Command!.Parameters.Any(value => value != 0))
                        || p.Program.AttributeOverrides.Count != 0 || p.Program.PeriodicHealth.Count != 0))
                    return Reject("requires-complete-persistent-self-buff");
                if (Unsigned(f[15]) != 0 || Unsigned(f[16]) != 0)
                    return Reject("unmapped-attribute-buff-score-requirement");
                if (Unsigned(f[25]) != 0 || Unsigned(f[26]) != 0)
                    return Reject("unmapped-attribute-buff-template-expiry");
            }
            else if (item.TargetMode != 2) return Reject("requires-self-event-target-mode");
            var unit = item.CooldownUnitRaw switch
            { 0 or 1 => 100L, 2 => 1000L, 3 => 60000L, 4 => 3600000L, 5 => 86400000L, _ => 0L };
            if (unit == 0 || id >= 0x80000000) return Reject("cooldown-domain");
            return new(new(id, (ushort)item.CastTimeRaw, checked((byte)Unsigned(f[13])), checked((byte)Unsigned(f[14])),
                checked((uint)Unsigned(f[68])), item.CooldownGroup == 0 ? 0x80000000u | id : item.CooldownGroup,
                checked((int)(item.CooldownValueRaw * unit)), item.Consumption, events.AsReadOnly())
            { Spell = spell, EffectIds = item.Effects.Select(e => e.EffectId).ToArray(), EffectDurationTenths = duration }, null);
        }
        catch (Exception error) when (error is FormatException or OverflowException or InvalidDataException)
        { return Reject("malformed-field:" + error.Message); }
    }

    // Admit capabilities rather than potion names/IDs. Percentage recovery
    // uses the retained Map Buff clock and common HP owner, not a second
    // recovery schedule. Item lifetime and effect tick period stay separate.
    // Conditional recovery and attack/formula payloads retain their gaps.
    private static bool IsStandaloneSelfBuff(CandidateCombatEffectProgram program, int duration)
        => program.Definition.Kind == 1 && (duration > 0 || duration == -2)
            && program.Once.All(command => command is CandidateEffectChildCommand)
            && program.End.Count == 0 && program.PeriodicCommands.Count == 0
            && (program.PeriodicHealth.Count == 0 || duration > 0 && program.Conditions.Count == 0
                && program.PeriodicHealth.All(command => command.UsesTargetMaxHp
                    && command.MinimumRate > 0 && command.MaximumRate >= command.MinimumRate
                    && command.MaximumRate <= 100 && command.MinimumAttackRate == 0
                    && command.MaximumAttackRate == 0 && command.CasterRecoveryRate is null))
            && program.SpellHits.Count == 0
            && program.DamageTransfers.Count == 0 && program.LinearBlocks.Count == 0 && program.SkillBlocks.Count == 0
            && program.Forms.Count == 0 && program.PetModifiers.Count == 0
            && program.Movement.Count == 0 && program.Controls.Count == 0
            && program.GeneratedStart.Count == 0 && program.SpellGroups.Count == 0;
}
