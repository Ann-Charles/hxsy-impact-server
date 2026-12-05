namespace Impact.Server.Domain;

public sealed record CandidateProfessionResourceSnapshot(uint ClassMask, int Grudge, ushort Forms)
{
    public int BloodEnergy { get; init; }
    public int DragonPower { get; init; }
    public CandidateBookVoidState BookVoid { get; init; } = CandidateBookVoidState.Empty;
    public CandidateResonanceState Resonance { get; init; } = CandidateResonanceState.Empty;
    public CandidateDualPistolMagazineState DualPistol { get; init; } = CandidateDualPistolMagazineState.Empty;
    public CandidateDragonPuppetState DragonPuppet { get; init; } = CandidateDragonPuppetState.Empty;
    public int BloodSouls => BloodEnergy / 2;
    public long BloodSoulConsumptionSequence { get; init; }
    public int DestinyPoints { get; init; }
    public TimeSpan DestinyBlockedUntil { get; init; }
}

public sealed partial class CandidateCombatEffectRuntime
{
    internal void UpdatePassiveMarkers(CombatEffectEntity entity, PlayerBattleAttributeSnapshot? attributes)
    {
        RequireNoBatchCommit();
        var markers = attributes is { CanCalculateCombat: true }
            ? attributes.Totals.SelectMany(t => t.Sources).Where(c => c.Source.Kind == AttributeSourceKind.Passive
                && c.EffectId != 0).Select(c => c.EffectId).ToHashSet() : [];
        var owner = owners[entity];
        var sceneEvents = (attributes?.Core?.PanelProfile?.AttributeBuildPlan?.EquipmentEvents ?? [])
            .Select(item => item.SourceEffectId ?? item.EffectId).Where(markers.Contains).ToHashSet();
        var level = attributes?.Core?.Level ?? 0;
        var destiny = DestinyPassive(attributes);
        if (owner.PassiveMarkers.SetEquals(markers) && owner.ScenePassiveEvents.SetEquals(sceneEvents) && owner.ActorLevel == level
            && owner.DestinyGain == destiny.Gain && owner.DestinyPeriodTenths == destiny.Period) return;
        var next = owner.Fork(); next.PassiveMarkers.Clear(); next.PassiveMarkers.UnionWith(markers);
        next.ScenePassiveEvents.Clear(); next.ScenePassiveEvents.UnionWith(sceneEvents);
        next.ActorLevel = checked((ushort)level);
        if (next.DestinyGain != destiny.Gain || next.DestinyPeriodTenths != destiny.Period)
        { next.DestinyGain = destiny.Gain; next.DestinyPeriodTenths = destiny.Period;
            next.NextDestinyAt = lastObservedTime + TimeSpan.FromMilliseconds(destiny.Period * 100L); }
        PublishOwner(entity, next); revision++;
    }

    private SceneKnownEnchantState PredicateState(Owner owner, SceneKnownEnchantState active)
    {
        var state = Combine(owner, active);
        var stacks = state.Stacks.ToDictionary(); var types = state.TypeStacks.ToDictionary();
        foreach (var instance in owner.ResetConditionInstances.Values)
        {
            var key = SceneEnchantIdentity.Key(instance.Definition);
            if (stacks.TryGetValue(key, out var other) && other != instance.Stack)
                state = state with { IsComplete = false };
            else stacks[key] = instance.Stack;
        }
        foreach (var id in owner.PassiveMarkers)
        {
            stacks.TryAdd(id, 1);
            if (programs(id).Program?.Definition.ConflictGroup is > 0 and var group)
                types[group] = checked((ushort)(types.GetValueOrDefault(group) + 1));
        }
        return state with { Stacks = stacks, TypeStacks = types };
    }
    // Same incarnation-bound transactional owner as forms, children and clocks.
    // No second mutable resource ledger and no database work in combat callbacks.
    public void RegisterProfession(CombatEffectEntity entity, uint classMask)
    {
        RequireNoBatchCommit();
        var owner = owners[entity];
        if (owner.ProfessionMask == classMask) return;
        if ((owner.ProfessionMask & classMask) != owner.ProfessionMask)
            throw new InvalidDataException("effect-profession-removal-requires-prepared-class-change");
        var next = owner.Fork(); next.ProfessionMask = classMask; PublishOwner(entity, next); revision++;
    }

    private static bool HasForm(Owner owner, ushort form) => owner.Forms.Values.Contains(form);
    public CandidateProfessionResourceSnapshot? ProfessionResource(CombatEffectEntity entity)
    {
        if (!owners.TryGetValue(entity, out var owner) || owner.ProfessionMask == 0) return null;
        return ProfessionResourceOf(owner);
    }
    private static CandidateProfessionResourceSnapshot ProfessionResourceOf(Owner owner)
    {
        ushort flags = 0;
        foreach (var form in owner.Forms.Values) flags |= checked((ushort)(1 << (form - 1)));
        return new(owner.ProfessionMask, owner.Grudge, flags)
        { BloodEnergy = owner.BloodEnergy, DragonPower = owner.DragonPower, BloodSoulConsumptionSequence = owner.BloodSoulConsumptionSequence, BookVoid = owner.BookVoid, Resonance = owner.Resonance, DragonPuppet = owner.DragonPuppet,
            DestinyPoints = owner.DestinyPoints, DestinyBlockedUntil = owner.DestinyBlockedUntil, DualPistol = owner.DualPistol };
    }

    // V15 A9DD20 OnCast candidate; current selector and delta are Catalog data.
    // Scene calls this only after admission and its asset commit, under its gate.
    internal bool CanAddCastGrudge(CombatEffectEntity entity) => owners.TryGetValue(entity, out var owner)
        && (owner.ProfessionMask & 1024) != 0 && !IsOwnerReserved(entity);
    internal void AddCastGrudge(CombatEffectEntity entity, int delta)
    {
        if (!CanAddCastGrudge(entity)) throw new InvalidDataException("cast-grudge-owner-unavailable");
        var owner = owners[entity];
        if (HasForm(owner, 3)) return;
        var next = owner.Fork(); next.Grudge = (int)Math.Clamp((long)owner.Grudge + delta, 0, 100);
        PublishOwner(entity, next); revision++;
    }
}
