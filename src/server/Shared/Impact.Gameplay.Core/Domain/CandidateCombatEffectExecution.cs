namespace Impact.Server.Domain;

// One detached event execution: damage RNG, effect commands, then the next
// victim see the same evolving graph. Only Seal's proposal can publish it.
public sealed class CandidateCombatEffectExecution : ICandidateOrdinaryMeleeRandom
{
    private readonly Func<IEnumerable<CandidateCombatEffectApplication>, CandidateEffectBatchResult> apply;
    private readonly Func<CombatEffectEntity, SceneKnownEnchantState> known;
    private readonly Func<CombatEffectEntity, CandidateEffectElementSnapshot> elements;
    private readonly Func<CombatEffectEntity, CandidateEffectControlSnapshot> controls;
    private readonly Func<CombatEffectEntity, CandidateEffectAttributeSnapshot> attributes;
    private readonly Func<int, int> random;
    private readonly Func<CandidateEffectBatchProposal> seal;
    private readonly Func<CombatEffectEntity, PlayerBattleAttributeSnapshot?> battleAttributes;
    private readonly Func<CombatEffectEntity, ushort, int> spellGroups;
    private readonly Func<CombatEffectEntity, ushort, IReadOnlyList<CandidateEffectSpellHitCommand>> spellHits;
    private readonly Func<CombatEffectEntity, uint, uint> absorbDamage;
    private readonly Func<CombatEffectEntity, CandidateProfessionResourceSnapshot?> profession;
    private readonly Func<CombatEffectEntity, uint, uint, long, CandidateIncomingDamageContext?, CandidateEffectHealthResolution> health;
    private readonly Action<IEnumerable<uint>, CombatEffectEntity, CombatEffectEntity> movement;

    internal CandidateCombatEffectExecution(
        Func<IEnumerable<CandidateCombatEffectApplication>, CandidateEffectBatchResult> apply,
        Func<CombatEffectEntity, SceneKnownEnchantState> known,
        Func<CombatEffectEntity, CandidateEffectElementSnapshot> elements,
        Func<int, int> random, Func<CandidateEffectBatchProposal> seal,
        Func<CombatEffectEntity, CandidateEffectControlSnapshot> controls,
        Func<CombatEffectEntity, CandidateEffectAttributeSnapshot> attributes,
        Func<CombatEffectEntity, PlayerBattleAttributeSnapshot?> battleAttributes,
        Func<CombatEffectEntity, ushort, int> spellGroups,
        Func<CombatEffectEntity, ushort, IReadOnlyList<CandidateEffectSpellHitCommand>> spellHits,
        Func<CombatEffectEntity, uint, uint> absorbDamage,
        Func<CombatEffectEntity, CandidateProfessionResourceSnapshot?> profession,
        Func<CombatEffectEntity, uint, uint, long, CandidateIncomingDamageContext?, CandidateEffectHealthResolution> health,
        Action<IEnumerable<uint>, CombatEffectEntity, CombatEffectEntity> movement)
    {
        this.apply = apply;
        this.known = known;
        this.elements = elements;
        this.random = random;
        this.seal = seal;
        this.controls = controls;
        this.attributes = attributes;
        this.battleAttributes = battleAttributes;
        this.spellGroups = spellGroups;
        this.spellHits = spellHits;
        this.absorbDamage = absorbDamage;
        this.profession = profession;
        this.health = health;
        this.movement = movement;
    }

    public CandidateEffectBatchResult ApplyBatch(IEnumerable<CandidateCombatEffectApplication> applications) => apply(applications);
    public void ApplyMovement(IEnumerable<uint> effects, CombatEffectEntity caster, CombatEffectEntity target)
        => movement(effects, caster, target);
    public SceneKnownEnchantState KnownState(CombatEffectEntity owner) => known(owner);
    public CandidateEffectElementSnapshot ElementState(CombatEffectEntity owner) => elements(owner);
    public CandidateEffectControlSnapshot ControlState(CombatEffectEntity owner) => controls(owner);
    public CandidateEffectAttributeSnapshot AttributeState(CombatEffectEntity owner) => attributes(owner);
    public PlayerBattleAttributeSnapshot? ReadPlayerAttributes(CombatEffectEntity owner) => battleAttributes(owner);
    public int ReceivedSpellGroupRate(CombatEffectEntity owner, ushort group) => spellGroups(owner, group);
    public IReadOnlyList<CandidateEffectSpellHitCommand> SpellHitCommands(CombatEffectEntity owner, ushort group) => spellHits(owner, group);
    public int Next(int upperBound) => random(upperBound);
    public uint AbsorbDamage(CombatEffectEntity owner, uint damage) => absorbDamage(owner, damage);
    public CandidateEffectHealthResolution ResolveHealthChange(CombatEffectEntity owner, uint current, uint maximum, long delta,
        CandidateIncomingDamageContext? incoming = null)
        => health(owner, current, maximum, delta, incoming);
    public CandidateProfessionResourceSnapshot? ProfessionResource(CombatEffectEntity owner) => profession(owner);
    public CandidateEffectBatchProposal Seal() => seal();
}
