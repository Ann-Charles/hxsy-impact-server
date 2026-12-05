using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

public sealed partial class ClientEffectCommandFactory
{
    private void DecodeLimitedSkillGrant(CurrentCombatEffectDefinition definition, CurrentCombatEffectMacro macro, Emission plan)
    {
        var p = macro.Command?.Parameters;
        if (p is not { Count: 6 } || p.Any(v => v != decimal.Truncate(v))
            || p[0] is <= 0 or > ushort.MaxValue || p[1] is <= 0 or > ushort.MaxValue
            || p.Skip(2).Any(v => v != 0) || !definitions.HasCurrentSpell((ushort)p[0]))
            throw new InvalidDataException("limited-skill-grant-input-unqualified");
        plan.LimitedSkillGrants.Add(new(macro.SourceSlot, (ushort)p[0], (ushort)p[1]));
    }
    private void DecodeTemporarySkillGrant(CurrentCombatEffectDefinition definition, CurrentCombatEffectMacro macro, Emission plan)
    {
        var grants = new HashSet<ushort>();
        var replacements = new Dictionary<ushort, ushort>();
        ClientPassiveSkillGrants.Accumulate(macro, definitions.HasCurrentSpell, grants, replacements);
        if (macro.Kind == 2301) plan.GrantedSkills.AddRange(grants);
        else foreach (var (from, to) in replacements)
        {
            if (plan.SwappedSkills.TryGetValue(from, out var prior) && prior != to)
                throw new InvalidDataException("temporary-skill-replacement-source-conflict/" + from);
            plan.SwappedSkills[from] = to;
        }
    }
    internal bool IsValidatedPassiveSkillGrant(CurrentCombatEffectMacro macro)
    {
        if (macro.Kind is not (2301 or 2304)) return false;
        try
        {
            ClientPassiveSkillGrants.Accumulate(macro, definitions.HasCurrentSpell,
                new HashSet<ushort>(), new Dictionary<ushort, ushort>());
            return true;
        }
        catch (InvalidDataException) { return false; }
    }
    private CandidateCombatEffectProgram? CompilePassiveSourceLifecycle(CurrentCombatEffectDefinition definition)
    {
        // An event view already owns its complete Once/End phases and exact
        // finite instance. It must not acquire a second permanent-source view
        // merely because one of those owned phases contains7002/1823/2302.
        if (definition.IsEventProjection) return null;
        // A permanent source can carry presentation, withdrawal children and
        // admission cleanup alongside attributes and grants. Only those slots belong to
        // this runtime view; projecting the entire source would duplicate the
        // permanent attributes and lose the asset-owned2304 registration.
        if (definition.Kind == 1 && definition.PeriodTenths == 0
            && definition.OrdinaryMacros.Any(macro => macro.Kind is 2302 or 1823 or 7002))
        {
            var presentationDefinition = definition with { Macros = definition.OrdinaryMacros
                .Where(macro => macro.Kind is 2302 or 1823 or 7002).ToArray(), EventMacroSlots = [], EventKind = 0, EventProbability = 0 };
            var emitted = new Emission();
            try
            {
                foreach (var macro in presentationDefinition.Macros)
                    if (macro.Kind == 2302) DecodeSpellPresentation(presentationDefinition, macro, emitted);
                    else if (macro.Kind == 1823) DecodeRemoval(presentationDefinition, macro, emitted);
                    else DecodeChildEffect(presentationDefinition, macro, emitted);
            }
            catch (Exception error) when (error is InvalidDataException or FormatException or OverflowException) { return null; }
            var presentationProgram = new CandidateCombatEffectProgram(presentationDefinition, [], [], emitted.Once.AsReadOnly(), [])
            { End = emitted.End.AsReadOnly(), DirectGaps = [] };
            return presentationProgram with { Definition = presentationDefinition with { RuntimeProgram = presentationProgram } };
        }
        // Current mixed passive/event roots also own ordinary self children
        // and their withdrawal. The event remains with its scene dispatcher;
        // only ordinary command slots enter the permanent source lifecycle.
        if (definition.Kind == 1 && definition.EventMacroSlots.Count != 0 && definition.PeriodTenths == 0
            && definition.OrdinaryMacros.Any() && definition.OrdinaryMacros.All(m => m.Kind is 7020 or 7002 or 1823))
        {
            var ordinary = definition with { Macros = definition.OrdinaryMacros.ToArray(), EventMacroSlots = [],
                EventKind = 0, EventProbability = 0 };
            var owned = Compile(ordinary);
            if (owned.Gaps.Count == 0 && owned.Once.Concat(owned.End).All(command => command is
                CandidateEffectConditionalChildrenCommand or CandidateEffectRemoveCommand
                or CandidateEffectTargetChildCommand { TargetMode: 1 or 6 or 13 }))
                return owned with { Definition = ordinary with { RuntimeProgram = owned } };
        }
        // Current permanent grant sources can also clear old effect/summon
        // sources at admission. This explicit local source-lifecycle projection
        // separates the already qualified grant from the common1823 commands.
        // Other mixed capabilities remain a gap; they cannot be discarded here.
        if (definition.Kind != 1 || definition.EventMacroSlots.Count != 0 || definition.PeriodTenths != 0
            || !definition.Macros.Any(m => m.Kind is 2301 or 2304)
            || !definition.Macros.Any(m => m.Kind == 1823)
            || definition.Macros.Any(m => m.Kind is not (2301 or 2304 or 1823))) return null;
        var lifecycle = definition with { Macros = definition.Macros.Where(m => m.Kind == 1823).ToArray() };
        var program = Compile(lifecycle);
        if (program.Gaps.Count != 0 || program.Once.Any(command => command is not CandidateEffectRemoveCommand)
            || program.Once.OfType<CandidateEffectRemoveCommand>().SelectMany(command => command.EffectIds)
                .Any(id => definitions.Get(id).Definition is null)) return null;
        return program with { Definition = lifecycle with { RuntimeProgram = program } };
    }
}
