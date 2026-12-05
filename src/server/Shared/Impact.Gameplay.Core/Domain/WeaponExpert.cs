using System.Collections.ObjectModel;

namespace Impact.Server.Domain;

public sealed record WeaponExpertEffectTier(ushort UpperLevel, IReadOnlyList<uint> EffectIds);
public sealed record WeaponExpertPointCost(ushort FirstRank, ushort LastRank, int Points);
public sealed record WeaponExpertDefinition(uint Id, uint ClassMask, short Branch, string Icon, uint NameTextKey,
    IReadOnlyList<IReadOnlyList<WeaponExpertEffectTier>> Effects, uint CommonEffectId,
    IReadOnlyList<WeaponExpertPointCost> PointCosts)
{
    // Current14126D350 confirms three upper-bound maps. The previous strict-end
    // interpretation also carried a historical V15 reference; its terminal rule
    // was not confirmed for current Impact. Local candidate: preserve enclosing
    // tiers, then continue a lane's final tier only within this complete route's
    // source-derived maximum. Raw bounds and the XP terminal policy stay intact.
    public IReadOnlyList<uint> EffectsAt(ushort level)
    {
        var maximum = GetEffectMaximumLevel();
        if (level == 0 || level > maximum)
            throw new InvalidDataException($"weapon-expert-effect-level-out-of-range/{Id}/level{level}/maximum{maximum}");
        return Array.AsReadOnly(Effects.SelectMany(lane =>
            (lane.FirstOrDefault(tier => level <= tier.UpperLevel) ?? lane[lane.Count - 1]).EffectIds)
            .Distinct().ToArray());
    }

    // A route definition owns all three lanes; another definition cannot extend
    // its range. Common point allocations have no route-tier terminal policy.
    public ushort GetEffectMaximumLevel()
    {
        if (Branch is < 0 or > 1 || Effects is null || Effects.Count != 3)
            throw new InvalidDataException($"weapon-expert-effect-route-layout/{Id}");
        ushort maximum = 0;
        for (var laneIndex = 0; laneIndex < Effects.Count; laneIndex++)
        {
            var lane = Effects[laneIndex];
            if (lane is null || lane.Count == 0)
                throw new InvalidDataException($"weapon-expert-effect-lane-missing/{Id}/lane{laneIndex + 1}");
            ushort previous = 0;
            foreach (var tier in lane)
            {
                if (tier is null || tier.UpperLevel <= previous || tier.EffectIds is null || tier.EffectIds.Count == 0
                    || tier.EffectIds.Any(id => id == 0) || tier.EffectIds.Distinct().Count() != tier.EffectIds.Count)
                    throw new InvalidDataException($"weapon-expert-effect-tier-invalid/{Id}/lane{laneIndex + 1}");
                previous = tier.UpperLevel;
            }
            maximum = Math.Max(maximum, previous);
        }
        return maximum;
    }

    public int Cost(ushort rank)
    {
        if (Branch != -1) throw new InvalidDataException($"weapon-expert-not-common/{Id}");
        var result = 0;
        for (var current = 1; current <= rank; current++)
        {
            var intervals = PointCosts.Where(cost => cost.FirstRank <= current && current <= cost.LastRank).ToArray();
            if (intervals.Length != 1) throw new InvalidDataException($"weapon-expert-cost-gap/{Id}/rank{current}");
            result = checked(result + intervals[0].Points);
        }
        return result;
    }
}

// State is per main profession and branch, never shared with character XP or
// source-infusion. Empty allocation is a complete replacement/removal.
public sealed record WeaponExpertBranch(ushort Level, ulong Experience, IReadOnlyDictionary<uint, ushort> Allocation)
{
    public static WeaponExpertBranch Initial { get; } = new(1, 0, new ReadOnlyDictionary<uint, ushort>(new Dictionary<uint, ushort>()));
    public WeaponExpertBranch Freeze() => this with
    {
        Allocation = new ReadOnlyDictionary<uint, ushort>(new Dictionary<uint, ushort>(Allocation))
    };
}

public sealed record WeaponExpertState(short SelectedBranch, IReadOnlyDictionary<uint, IReadOnlyList<WeaponExpertBranch>> Weapons,
    long ChangeReadyUtcMs)
{
    public static WeaponExpertState Empty { get; } = new(-1,
        new ReadOnlyDictionary<uint, IReadOnlyList<WeaponExpertBranch>>(new Dictionary<uint, IReadOnlyList<WeaponExpertBranch>>()), 0);

    public WeaponExpertState Freeze() => this with
    {
        Weapons = new ReadOnlyDictionary<uint, IReadOnlyList<WeaponExpertBranch>>(Weapons.ToDictionary(pair => pair.Key,
            pair => (IReadOnlyList<WeaponExpertBranch>)Array.AsReadOnly(pair.Value.Select(branch => branch.Freeze()).ToArray())))
    };

    public bool Equals(WeaponExpertState? other) => other is not null && SelectedBranch == other.SelectedBranch
        && ChangeReadyUtcMs == other.ChangeReadyUtcMs && Weapons.Count == other.Weapons.Count
        && Weapons.All(pair => other.Weapons.TryGetValue(pair.Key, out var branches) && pair.Value.Count == branches.Count
            && pair.Value.Select((branch, i) => branch.Level == branches[i].Level && branch.Experience == branches[i].Experience
                && branch.Allocation.Count == branches[i].Allocation.Count
                && branch.Allocation.All(p => branches[i].Allocation.GetValueOrDefault(p.Key) == p.Value)).All(value => value));
    public override int GetHashCode()
    {
        var hash = new HashCode(); hash.Add(SelectedBranch); hash.Add(ChangeReadyUtcMs);
        foreach (var pair in Weapons.OrderBy(p => p.Key))
        {
            hash.Add(pair.Key);
            foreach (var branch in pair.Value)
            {
                hash.Add(branch.Level); hash.Add(branch.Experience);
                foreach (var item in branch.Allocation.OrderBy(p => p.Key)) { hash.Add(item.Key); hash.Add(item.Value); }
            }
        }
        return hash.ToHashCode();
    }

    public void Validate()
    {
        if (SelectedBranch is < -1 or > 1 || Weapons is null || ChangeReadyUtcMs < 0)
            throw new InvalidDataException("weapon-expert-state-invalid");
        foreach (var (mask, branches) in Weapons)
        {
            if (mask == 0 || mask > 0x100000 || (mask & (mask - 1)) != 0 || branches is null || branches.Count != 2)
                throw new InvalidDataException($"weapon-expert-profession-state/{mask}");
            foreach (var branch in branches)
                if (branch is null || branch.Level is 0 or > 255 || branch.Experience > long.MaxValue
                    || branch.Allocation is null || branch.Allocation.Any(pair => pair.Key == 0 || pair.Value is 0 or > (ushort)short.MaxValue))
                    throw new InvalidDataException($"weapon-expert-branch-state/{mask}");
        }
    }

    public int Budget(uint classMask) => Weapons.TryGetValue(classMask, out var branches)
        ? checked(branches[0].Level + branches[1].Level) : 0;

    public WeaponExpertState Replace(uint classMask, short branch, WeaponExpertBranch value)
    {
        if (branch is < 0 or > 1) throw new InvalidDataException("weapon-expert-branch-invalid");
        var weapons = Weapons.ToDictionary(pair => pair.Key, pair => pair.Value);
        var pair = weapons.GetValueOrDefault(classMask)?.ToArray() ?? [WeaponExpertBranch.Initial, WeaponExpertBranch.Initial];
        pair[branch] = value.Freeze();
        weapons[classMask] = Array.AsReadOnly(pair);
        var proposed = this with { Weapons = new ReadOnlyDictionary<uint, IReadOnlyList<WeaponExpertBranch>>(weapons) };
        proposed.Validate();
        return proposed;
    }
}
