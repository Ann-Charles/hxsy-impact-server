using System.Collections.ObjectModel;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

// Decode only: never mutate actor state, recurse, persist or publish packets here.
// Existing candidate mappings are moved intact; registry membership is not evidence
// of complete current-version semantics. Unknown/conflicting IDs fail explicitly.
public sealed partial class ClientEffectCommandFactory
{
    private readonly ClientCombatEffectCatalog definitions;
    private readonly CurrentSkillEffectCatalog predicates;
    private readonly IReadOnlyDictionary<uint, Handler> handlers;

    public ClientEffectCommandFactory(ClientCombatEffectCatalog definitions, CurrentSkillEffectCatalog predicates)
    {
        this.definitions = definitions ?? throw new ArgumentNullException(nameof(definitions));
        this.predicates = predicates ?? throw new ArgumentNullException(nameof(predicates));
        var registry = new Dictionary<uint, Handler>();
        void Register(EffectCommandFamily family, Action<CurrentCombatEffectDefinition, CurrentCombatEffectMacro, Emission> decode,
            params uint[] kinds)
        {
            var handler = new Handler(family, decode);
            foreach (var kind in kinds)
                if (!registry.TryAdd(kind, handler)) throw new InvalidOperationException($"Duplicate macro mapping: {kind}");
        }
        Register(EffectCommandFamily.Summon, DecodeSummon, 1070, 2072, 2077, 1080, 2078, 2087, 1995);
        Register(EffectCommandFamily.Summon, DecodePetAttack, 1072);
        Register(EffectCommandFamily.ChildEffect, DecodeHurtCount, 7005);
        Register(EffectCommandFamily.ChildEffect, DecodeActivityChild, 7021);
        Register(EffectCommandFamily.ChildEffect, DecodeTriggeredEffectSpell, 1999);
        Register(EffectCommandFamily.SpellGroup, DecodeSpellPresentation, 2302);
        Register(EffectCommandFamily.SpellGroup, DecodeTemporarySkillGrant, 2301, 2304);
        Register(EffectCommandFamily.SpellGroup, DecodeSceneSkillBar, 2139);
        Register(EffectCommandFamily.SpellGroup, DecodeLimitedSkillGrant, 2006);
        Register(EffectCommandFamily.SceneEvent, DecodeSceneEvent, 1076);
        Register(EffectCommandFamily.StateMarker, DecodeStateMarker, 2003);
        Register(EffectCommandFamily.SceneEvent, DecodeScriptText, 1077, 1078);
        Register(EffectCommandFamily.Shield, DecodeHealthFloor, 7022);
        Register(EffectCommandFamily.Shield, DecodeDamageTransfer, 2075);
        Register(EffectCommandFamily.Shield, DecodeLinearBlock, 7014);
        Register(EffectCommandFamily.Condition, DecodeActorCondition, 6024);
        Register(EffectCommandFamily.Condition, DecodeCharmCondition, 6026);
        Register(EffectCommandFamily.Control, DecodeTaunt, 3201, 2124);
        Register(EffectCommandFamily.Control, DecodeAttentionTransfer, 1124);
        Register(EffectCommandFamily.Control, DecodeCharm, 2138);
        Register(EffectCommandFamily.Control, DecodeThreat, 1121, 1122, 1125);
        Register(EffectCommandFamily.Movement, DecodeMovement, 1802, 1804, 1807, 1809, 1810, 1813, 1996, 1997, 2000);
        Register(EffectCommandFamily.Attribute, DecodeAttribute, 2001, 2002, 2051, 2052, 2081, 2082, 2085, 2088, 2043, 2091, 2033, 2034, 2041, 2042, 2044, 2048, 2167, 2168, 2169, 2162, 2163, 2164, 2165, 2050, 2142);
        Register(EffectCommandFamily.Control, DecodeControl, 2055);
        Register(EffectCommandFamily.Control, DecodeSkillBlock, 7015);
        Register(EffectCommandFamily.Control, DecodeRide, 2134);
        Register(EffectCommandFamily.Shield, DecodeTimesShield, 2069);
        Register(EffectCommandFamily.Shield, DecodeDeathProtection, 2074);
        Register(EffectCommandFamily.MultiStroke, DecodeMultiStroke, 1031);
        Register(EffectCommandFamily.SpellGroup, DecodeCooldownShift, 1087);
        Register(EffectCommandFamily.Attribute, DecodeExtendedAttribute, 2111, 2112, 2113, 2203, 2214, 2060,
            2090, 2094, 2095, 2096, 2097, 2100, 2102, 2105, 2107, 2172, 3028, 3035, 2902, 2911, 2912, 2921, 2121, 2122, 2031, 2032, 2037, 2144, 2148, 2149, 2305, 2110);
        Register(EffectCommandFamily.ProfessionResource, DecodeStarballResource, 3036, 3037);
        Register(EffectCommandFamily.Condition, DecodeCondition, 3101, 3102, 3103, 3104, 3105, 3107, 3109);
        Register(EffectCommandFamily.ChildEffect, DecodeChildEffect, 1081, 1082, 1083, 1084, 7001, 7002, 7004, 7011, 7020);
        Register(EffectCommandFamily.ChildEffect, DecodeFiniteParentTargetChild, 7003);
        Register(EffectCommandFamily.Removal, DecodeRemoval, 1821, 1823);
        Register(EffectCommandFamily.Removal, DecodeRetireEmitter, 1092);
        Register(EffectCommandFamily.SpellGroup, DecodeSpellGroup, 2217);
        Register(EffectCommandFamily.Attribute, DecodeAttribute, 2202, 2204, 2205, 2206, 2208, 2209, 2216, 2180, 2185, 2186, 2038, 2039, 2086, 2059);
        Register(EffectCommandFamily.Attribute, DecodeAttribute, 2046, 2062, 2103, 2115);
        Register(EffectCommandFamily.Attribute, DecodeAttribute, 2089, 2123, 2054);
        Register(EffectCommandFamily.PeriodicHealth, DecodeImmediateHealth, 1004);
        Register(EffectCommandFamily.PeriodicHealth, DecodeFixedHealth, 3002);
        Register(EffectCommandFamily.PeriodicHealth, DecodeFlatHealthOnce, 1001);
        Register(EffectCommandFamily.PeriodicHealth, DecodeFormulaHealthOnce, 1002);
        Register(EffectCommandFamily.SpellGroup, DecodeSpellHit, 2215);
        Register(EffectCommandFamily.PeriodicHealth, DecodePeriodicHealth, 3001, 3023, 3024);
        Register(EffectCommandFamily.ProfessionResource, DecodeProfessionResource, 3025, 3027, 3029, 3032, 3033, 3034, 1085, 2136, 7016);
        Register(EffectCommandFamily.PeriodicHealth, DecodeDamageOnce, 1003);
        Register(EffectCommandFamily.PeriodicHealth, DecodeExpiryDamage, 1005);
        Register(EffectCommandFamily.PeriodicHealth, DecodeSiphon, 1021);
        handlers = new ReadOnlyDictionary<uint, Handler>(registry);
        RegisteredMappings = Array.AsReadOnly(registry.Keys.Order().Select(Describe).ToArray());
    }

    public IReadOnlyList<EffectCommandMapping> RegisteredMappings { get; }
    public EffectCommandMapping Describe(uint kind) => kind is 1074
        ? new(kind, null, EffectCommandMappingStatus.AwaitingCurrentEvidence)
        : handlers.TryGetValue(kind, out var handler)
            ? new(kind, handler.Family, EffectCommandMappingStatus.ExistingCandidate)
            : new(kind, null, EffectCommandMappingStatus.Unmapped);

    public CandidateCombatEffectProgram Compile(CurrentCombatEffectDefinition definition)
        => Compile(definition, qualifyOwnedSummonControl: true);

    private CandidateCombatEffectProgram Compile(CurrentCombatEffectDefinition definition, bool qualifyOwnedSummonControl)
    {
        ArgumentNullException.ThrowIfNull(definition);
        var plan = new Emission();
        var diagnostics = new List<EffectMacroDiagnostic>();
        CandidateEffectEventProgram? eventProgram = null;
        string? eventFailure = null;
        if (definition.EventMacroSlots.Count != 0)
        {
            try { eventProgram = DecodeEventProgram(definition); }
            catch (Exception error) when (error is FormatException or OverflowException or InvalidDataException)
            { eventFailure = error.Message; }
        }
        var ordinaryGaps = new List<string>();
        foreach (var macro in definition.Macros)
        {
            var mapping = Describe(macro.Kind);
            bool isEvent = definition.EventMacroSlots.Contains(macro.SourceSlot)
                || eventProgram?.Program.Definition.Macros.Contains(macro) == true;
            if (isEvent && eventProgram is not null) continue;
            string? reason = isEvent ? eventFailure ?? "event-command-consumer-unavailable"
                : mapping.Status == EffectCommandMappingStatus.AwaitingCurrentEvidence ? "macro-mapping-awaits-current-impact-evidence"
                : mapping.Status == EffectCommandMappingStatus.Unmapped ? $"command-{macro.Kind}-consumer-unavailable"
                : macro.Kind != 2302 && (macro.Command is not { Parameters.Count: 6 } || macro.Command.Kind != macro.Kind)
                    ? "nonnumeric-or-invalid-macro-input" : null;
            if (reason is null)
            {
                // A decoder can expand one macro into many commands. Merge only
                // after every input/resource has been validated, so a late failure
                // cannot leave half of that expansion in a cached program.
                var emitted = new Emission();
                try { handlers[macro.Kind].Decode(definition, macro, emitted); plan.Append(emitted); }
                catch (Exception error) when (error is FormatException or OverflowException or InvalidDataException)
                { reason = error.Message; }
            }
            if (reason is null)
            {
                if (macro.Kind == 2202)
                {
                    var missing = macro.Command!.Parameters.Take(5).Where(value => value != 0)
                        .Select(value => checked((ushort)value)).Where(value => !definitions.HasCurrentSpellGroup(value)).Distinct().ToArray();
                    if (missing.Length != 0)
                        diagnostics.Add(new(definition.EffectId, macro.SourceSlot, macro.Kind, mapping.Family,
                            mapping.Status, isEvent, "candidate-raw-spell-group-keys-without-current-consumer/" + string.Join(',', missing),
                            Array.AsReadOnly(macro.RawParameters.ToArray())));
                }
                continue;
            }
            diagnostics.Add(new(definition.EffectId, macro.SourceSlot, macro.Kind, mapping.Family,
                mapping.Status, isEvent, reason, Array.AsReadOnly(macro.RawParameters.ToArray())));
            if (!isEvent) ordinaryGaps.Add($"slot{macro.SourceSlot}: {reason}");
        }
        var gaps = new List<string>(ordinaryGaps);
        if (definition.EventMacroSlots.Count != 0 && eventProgram is null) gaps.Add(eventFailure ?? "event-command-consumer-unavailable");
        var program = new CandidateCombatEffectProgram(definition, plan.Conditions.AsReadOnly(), plan.Start.AsReadOnly(), plan.Once.AsReadOnly(), gaps.AsReadOnly())
        {
            PassiveSourceLifecycle = CompilePassiveSourceLifecycle(definition),
            EventProgram = eventProgram,
            Forms = plan.Forms.AsReadOnly(),
            Rides = plan.Rides.AsReadOnly(),
            Shields = plan.Shields.AsReadOnly(),
            DeathProtections = plan.DeathProtections.AsReadOnly(),
            HealthFloors = plan.HealthFloors.AsReadOnly(),
            DamageTransfers = plan.DamageTransfers.AsReadOnly(),
            LinearBlocks = plan.LinearBlocks.AsReadOnly(),
            ActorConditions = plan.ActorConditions.AsReadOnly(),
            PetModifiers = plan.PetModifiers.AsReadOnly(),
            End = plan.End.AsReadOnly(),
            SpellHits = plan.SpellHits.AsReadOnly(),
            DirectGaps = ordinaryGaps.AsReadOnly(), MacroDiagnostics = diagnostics.AsReadOnly(),
            Controls = plan.Controls.AsReadOnly(), AttributeOverrides = plan.Attributes.AsReadOnly(),
            GeneratedStart = plan.Generated.AsReadOnly(), PreventRepeat = plan.Generated.Count != 0,
            BasicAttributes = plan.BasicAttributes.AsReadOnly(), AttributeDamageRateLimit = plan.DamageRateLimit,
            GrantedSkills = plan.GrantedSkills.Distinct().Order().ToArray(),
            SceneSkillBar = Array.AsReadOnly(plan.SceneSkillBar.ToArray()),
            SwappedSkills = new ReadOnlyDictionary<ushort, ushort>(plan.SwappedSkills),
            LimitedSkillGrants = plan.LimitedSkillGrants.ToArray(),
            AttributeAgainstTargetRateLimit = plan.AgainstTargetRateLimit,
            LevelAttributeBasis = plan.BasicAttributes.Any(m => m.Kind == 2082) ? definitions.ReadCandidateLevelAttributeBasis : null,
            Movement = plan.Movement.AsReadOnly(), SpellGroups = plan.SpellGroups.AsReadOnly(), SkillBlocks = plan.SkillBlocks.AsReadOnly(),
            PeriodicHealth = plan.PeriodicHealth.AsReadOnly(),
            PeriodicCommands = plan.Periodic.AsReadOnly(),
            PeriodicHealthBasis = plan.PeriodicHealth.Count != 0 ? definitions.ReadCandidatePeriodicHealthBasis : null
        };
        return qualifyOwnedSummonControl ? QualifyOwnedSummonControlPhases(program) : program;
    }

    private sealed record Handler(EffectCommandFamily Family,
        Action<CurrentCombatEffectDefinition, CurrentCombatEffectMacro, Emission> Decode);

    private sealed class Emission
    {
        public List<CandidateEffectFormCommand> Forms { get; } = [];
        public List<CandidateRideCommand> Rides { get; } = [];
        public List<CandidateEffectTimesShieldCommand> Shields { get; } = [];
        public List<CandidateEffectDeathProtectionCommand> DeathProtections { get; } = [];
        public List<CandidateEffectHealthFloorCommand> HealthFloors { get; } = [];
        public List<CandidateEffectDamageTransferCommand> DamageTransfers { get; } = [];
        public List<CandidateEffectLinearBlockCommand> LinearBlocks { get; } = [];
        public List<CandidateEffectActorCondition> ActorConditions { get; } = [];
        public List<CandidateEffectPetModifierCommand> PetModifiers { get; } = [];
        public List<CandidateEffectOnceCommand> End { get; } = [];
        public List<CandidateEffectSpellHitCommand> SpellHits { get; } = [];
        public List<CandidateEnchantStackCondition> Conditions { get; } = [];
        public List<CandidateEffectElementCommand> Start { get; } = [];
        public List<CandidateEffectOnceCommand> Once { get; } = [];
        public List<CandidateEffectOnceCommand> Periodic { get; } = [];
        public List<CandidateEffectDisplacementCommand> Movement { get; } = [];
        public List<CandidateEffectControlCommand> Controls { get; } = [];
        public List<CandidateEffectAttributeCommand> Attributes { get; } = [];
        public List<CandidateGeneratedSystemEffectCommand> Generated { get; } = [];
        public List<CurrentCombatEffectMacro> BasicAttributes { get; } = [];
        public List<ushort> GrantedSkills { get; } = [];
        public List<ushort> SceneSkillBar { get; } = [];
        public Dictionary<ushort, ushort> SwappedSkills { get; } = new();
        public List<CandidateLimitedSkillGrant> LimitedSkillGrants { get; } = [];
        public List<CandidateEffectSpellGroupCommand> SpellGroups { get; } = [];
        public List<CandidateEffectSkillBlockCommand> SkillBlocks { get; } = [];
        public List<CandidateEffectPeriodicHealthCommand> PeriodicHealth { get; } = [];
        public int? DamageRateLimit { get; set; }
        public int? AgainstTargetRateLimit { get; set; }
        public void Append(Emission other)
        {
            if (other.SceneSkillBar.Count != 0)
            {
                if (SceneSkillBar.Count != 0 && !SceneSkillBar.SequenceEqual(other.SceneSkillBar))
                    throw new InvalidDataException("scene-skill-bar-source-conflict");
                if (SceneSkillBar.Count == 0) SceneSkillBar.AddRange(other.SceneSkillBar);
            }
            Forms.AddRange(other.Forms);
            Rides.AddRange(other.Rides);
            Shields.AddRange(other.Shields);
            DeathProtections.AddRange(other.DeathProtections);
            HealthFloors.AddRange(other.HealthFloors);
            DamageTransfers.AddRange(other.DamageTransfers);
            LinearBlocks.AddRange(other.LinearBlocks);
            ActorConditions.AddRange(other.ActorConditions);
            PetModifiers.AddRange(other.PetModifiers);
            End.AddRange(other.End);
            SpellHits.AddRange(other.SpellHits);
            Conditions.AddRange(other.Conditions); Start.AddRange(other.Start); Once.AddRange(other.Once);
            Periodic.AddRange(other.Periodic);
            Movement.AddRange(other.Movement); Controls.AddRange(other.Controls); Attributes.AddRange(other.Attributes);
            Generated.AddRange(other.Generated); BasicAttributes.AddRange(other.BasicAttributes);
            GrantedSkills.AddRange(other.GrantedSkills);
            foreach (var (from, to) in other.SwappedSkills)
            {
                if (SwappedSkills.TryGetValue(from, out var prior) && prior != to)
                    throw new InvalidDataException("temporary-skill-replacement-source-conflict/" + from);
                SwappedSkills[from] = to;
            }
            LimitedSkillGrants.AddRange(other.LimitedSkillGrants);
            SpellGroups.AddRange(other.SpellGroups); SkillBlocks.AddRange(other.SkillBlocks); PeriodicHealth.AddRange(other.PeriodicHealth);
            DamageRateLimit ??= other.DamageRateLimit;
            AgainstTargetRateLimit ??= other.AgainstTargetRateLimit;
        }
    }
}
