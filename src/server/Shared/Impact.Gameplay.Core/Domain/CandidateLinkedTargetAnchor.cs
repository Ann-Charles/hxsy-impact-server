namespace Impact.Server.Domain;

// Original53 third1 remains unverified. This narrow current graph receives
// a local target-anchor relay policy, never a global7004 friendship rewrite.
public sealed class CandidateLinkedTargetAnchor
{
    internal IReadOnlyDictionary<uint, CandidateCombatEffectProgram> Roots { get; }
    internal IReadOnlyDictionary<uint, CandidateCombatEffectProgram> Leaves { get; }
    public int LifetimeTenths { get; }
    public float Radius { get; }
    private CandidateLinkedTargetAnchor(Dictionary<uint, CandidateCombatEffectProgram> roots,
        Dictionary<uint, CandidateCombatEffectProgram> leaves, int lifetime, float radius)
    { Roots = roots; Leaves = leaves; LifetimeTenths = lifetime; Radius = radius; }

    public static CandidateLinkedTargetAnchor Read(CurrentTargetedSkillDefinition parent,
        CurrentTargetedSkillDefinition child, Func<uint, CandidateCombatEffectProgramLookup> programs)
    {
        const ulong childFlags = (1UL << 37) | 32;
        if (parent.Kind is not (2 or 18) || parent.TargetMode != 4 || parent.AreaShapeMode != 0
            || parent.WeaponMask == 0 || child is not { Kind: 2, TargetMode: 4, AreaShapeMode: 0 }
            || parent.RawFields.Count != 87 || child.RawFields.Count != 87
            || parent.SpellSha256.Length != 64 || parent.SpellSha256 != child.SpellSha256
            || parent.FormulaSha256.Length != 64 || parent.FormulaSha256 != child.FormulaSha256
            || child.WeaponMask != parent.WeaponMask || (child.DefinitionFlags & ~childFlags) != 0
            || child.AnimationSelector != parent.AnimationSelector || child.RawFields[31] is not ("" or "0")
            || child.RawFields[52].Length != 0 || child.AdditionalRootEffects is not null
            || child.PairedChargeEffects is not null || child.GroundField is not null
            || child.Damage.Attribute is < 0 or > 6 || child.Damage.AttackOffset != 0 || child.Damage.Damage != 0
            || child.Damage.AttrPlus != 0 || child.Damage.AttrPlusRate != 0
            || child.RootEffects is not { CandidateProbabilityPercent: 100, CandidateDurationTenths: > 0 and <= short.MaxValue } lifetime
            || child.EffectIds.Count != 1 || child.EffectIds.Distinct().Count() != child.EffectIds.Count
            || !float.IsFinite(parent.MaximumRange) || parent.MaximumRange <= 0
            || !float.IsFinite(child.MaximumRange) || child.MaximumRange <= 0)
            throw new InvalidDataException("linked-target-anchor-current-player-carrier-unqualified");
        if (parent.RawFields[52] != $"{child.SkillId}$1$1")
            throw new InvalidDataException("linked-target-anchor-compound-identity-unqualified");
        int[] zeroColumns = [3, 35, 36, 37, 41, 42, 44, 45, 46, 47, 48, 49, 50, 51, 52, 80, 81, 82, 83];
        if (zeroColumns.Any(column => child.RawFields[column - 1] is not ("" or "0")))
            throw new InvalidDataException("linked-target-anchor-extra-child-controls-unqualified");
        var roots = new Dictionary<uint, CandidateCombatEffectProgram>();
        var leaves = new Dictionary<uint, CandidateCombatEffectProgram>();
        float radius = 0;
        string? hash = null;
        foreach (var id in child.EffectIds)
        {
            var program = programs(id).Program;
            if (program is null || !Pure(program) || program.Definition.Macros is not [{ Kind: 7004 }]
                || program.Once is not [CandidateEffectTargetChildCommand { TargetMode: 4, Friendship: 1,
                    InclusiveProbability: 100, OriginalCaster: false, InheritLevel: false,
                    InheritFiniteParentLifetime: false, Radius: > 0, DurationTenths: > 0 } relay]
                || relay.DurationTenths > lifetime.CandidateDurationTenths)
                throw new InvalidDataException($"linked-target-anchor-complete-relay-unqualified/effect{id}");
            hash ??= program.Definition.SourceSha256;
            if (program.Definition.SourceSha256 != hash)
                throw new InvalidDataException("linked-target-anchor-source-hash-mismatch");
            var leaf = programs(relay.ChildId).Program;
            if (leaf is null || !Pure(leaf) || leaf.Definition.SourceSha256 != hash
                || leaf.Definition.Macros is not [{ Kind: 1807 }]
                || leaf.Once is not [CandidateEffectDisplacementCommand { Distance: 0, Offset: 0,
                    MoveCaster: false, Action: 102, Speed: 100 }])
                throw new InvalidDataException($"linked-target-anchor-complete-pull-leaf-unqualified/effect{relay.ChildId}");
            radius = Math.Max(radius, relay.Radius);
            roots.Add(id, program); leaves.TryAdd(relay.ChildId, leaf);
        }
        return new(roots, leaves, lifetime.CandidateDurationTenths, radius);
    }

    private static bool Pure(CandidateCombatEffectProgram p)
        => p.Gaps.Count == 0 && p.Definition is { Kind: 2, Flags: 0 or 0x1000, PeriodTenths: 0,
            EventKind: 0, EventProbability: 0, RawFields.Count: 63, EventMacroSlots.Count: 0 }
        && p.Definition.SourceSha256.Length == 64 && !p.Definition.IsEventProjection
        && p.OwnedSummonControlPhases is null && p.PassiveSourceLifecycle is null && p.EventProgram is null
        && p.Conditions.Count == 0 && p.ActorConditions.Count == 0 && p.Start.Count == 0 && p.End.Count == 0
        && p.BasicAttributes.Count == 0 && p.Controls.Count == 0 && p.AttributeOverrides.Count == 0 && p.GeneratedStart.Count == 0
        && p.Forms.Count == 0 && p.Rides.Count == 0 && p.Shields.Count == 0 && p.DeathProtections.Count == 0
        && p.HealthFloors.Count == 0 && p.DamageTransfers.Count == 0 && p.LinearBlocks.Count == 0
        && p.PetModifiers.Count == 0 && p.GrantedSkills.Count == 0 && p.SwappedSkills.Count == 0
        && p.LimitedSkillGrants.Count == 0 && p.Movement.Count == 0 && p.SpellGroups.Count == 0
        && p.SkillBlocks.Count == 0 && p.SpellHits.Count == 0 && p.PeriodicHealth.Count == 0 && p.PeriodicCommands.Count == 0;
}

internal sealed record CandidateLinkedTargetAnchorScope(CandidateLinkedTargetAnchor Capability,
    CombatEffectEntity Caster, CombatEffectEntity Origin, ScenePoint Position, TimeSpan Deadline,
    IReadOnlySet<CombatEffectEntity> Recipients, Func<IReadOnlySet<CombatEffectEntity>> PublishedActors)
{
    internal CandidateCombatEffectProgram ProjectRoot(uint id)
    {
        if (!Capability.Roots.TryGetValue(id, out var original))
            throw new InvalidDataException("linked-target-anchor-root-identity-unavailable");
        return Freeze(original with { Once = Array.AsReadOnly(original.Once.Select(command =>
            command is CandidateEffectTargetChildCommand relay ? relay with { TargetAnchor = this }
                : throw new InvalidDataException("linked-target-anchor-root-projection-unqualified")).Cast<CandidateEffectOnceCommand>().ToArray()) });
    }
    internal CandidateCombatEffectProgram ProjectLeaf(uint root, CandidateEffectTargetChildCommand command)
    {
        if (!Capability.Roots.TryGetValue(root, out var program)
            || program.Once.Single() != (command with { TargetAnchor = null })
            || !Capability.Leaves.TryGetValue(command.ChildId, out var leaf))
            throw new InvalidDataException("linked-target-anchor-original-relay-identity-unavailable");
        return Freeze(leaf with { Once = Array.AsReadOnly(leaf.Once.Cast<CandidateEffectDisplacementCommand>()
            .Select(move => move with { TargetAnchor = this }).Cast<CandidateEffectOnceCommand>().ToArray()) });
    }
    private static CandidateCombatEffectProgram Freeze(CandidateCombatEffectProgram program)
        => program with { Definition = program.Definition with { RuntimeProgram = program } };
}
