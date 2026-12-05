using System.Collections.ObjectModel;

namespace Impact.Server.Domain;

// Current Impact .58 uses the primary profession mask, eight weapon-skill
// rows and three infusion columns. Partner zero is an empty native cell.
public sealed record WeaponInfusionRequest(ushort Slot, ushort Tier, ushort PartnerId);

public sealed record WeaponInfusionState(
    IReadOnlyDictionary<uint, IReadOnlyDictionary<ushort, IReadOnlyList<ushort>>> Weapons)
{
    // An admission/selection projection of the account-owned star, never an
    // independent partner-growth authority. Missing older values require the
    // real account baseline before effects may be rebuilt.
    public IReadOnlyDictionary<uint, byte> PartnerStars { get; init; } =
        new ReadOnlyDictionary<uint, byte>(new Dictionary<uint, byte>());
    public static WeaponInfusionState Empty { get; } = new(
        new ReadOnlyDictionary<uint, IReadOnlyDictionary<ushort, IReadOnlyList<ushort>>>(
            new Dictionary<uint, IReadOnlyDictionary<ushort, IReadOnlyList<ushort>>>()));

    public ushort Partner(uint classMask, ushort slot, ushort tier)
        => Weapons.TryGetValue(classMask, out var slots) && slots.TryGetValue(slot, out var partners)
            ? partners[tier] : (ushort)0;

    public WeaponInfusionState Replace(uint classMask, WeaponInfusionRequest request)
    {
        if (!CharacterClassRules.IsClassMask(classMask) || request.Slot >= 8 || request.Tier >= 3)
            throw new InvalidDataException("weapon-infusion-address-invalid");
        Validate();
        if (Partner(classMask, request.Slot, request.Tier) == request.PartnerId) return this;
        var weapons = Weapons.ToDictionary();
        var slots = weapons.GetValueOrDefault(classMask)?.ToDictionary()
            ?? new Dictionary<ushort, IReadOnlyList<ushort>>();
        var partners = slots.GetValueOrDefault(request.Slot)?.ToArray() ?? new ushort[3];
        partners[request.Tier] = request.PartnerId;
        if (partners.All(p => p == 0)) slots.Remove(request.Slot);
        else slots[request.Slot] = Array.AsReadOnly(partners);
        if (slots.Count == 0) weapons.Remove(classMask);
        else weapons[classMask] = new ReadOnlyDictionary<ushort, IReadOnlyList<ushort>>(slots);
        var selected = weapons.Values.SelectMany(s => s.Values).SelectMany(p => p).Where(p => p != 0).ToHashSet();
        return new WeaponInfusionState(weapons)
        { PartnerStars = PartnerStars.Where(p => selected.Contains((ushort)p.Key)).ToDictionary() }.Freeze();
    }

    public WeaponInfusionState WithOwnedStars(IReadOnlyList<EidolonState> owned)
    {
        var selected = Weapons.Values.SelectMany(s => s.Values).SelectMany(p => p).Where(p => p != 0).Distinct().ToArray();
        var stars = new Dictionary<uint, byte>();
        foreach (var partner in selected)
        {
            var source = owned.SingleOrDefault(p => p.PartnerClientId == partner)
                ?? throw new InvalidDataException($"weapon-infusion-selected-partner-no-longer-owned/{partner}");
            if (source.Star is < 1 or > 4) throw new InvalidDataException($"weapon-infusion-owned-star-invalid/{partner}");
            stars.Add(partner, source.Star);
        }
        if (PartnerStars.Count == stars.Count && stars.All(p => PartnerStars.GetValueOrDefault(p.Key) == p.Value)) return this;
        return (this with { PartnerStars = stars }).Freeze();
    }

    public WeaponInfusionState Freeze()
    {
        Validate();
        return new WeaponInfusionState(new ReadOnlyDictionary<uint, IReadOnlyDictionary<ushort, IReadOnlyList<ushort>>>(
            Weapons.ToDictionary(p => p.Key, p => (IReadOnlyDictionary<ushort, IReadOnlyList<ushort>>)
                new ReadOnlyDictionary<ushort, IReadOnlyList<ushort>>(p.Value.ToDictionary(
                    s => s.Key, s => (IReadOnlyList<ushort>)Array.AsReadOnly(s.Value.ToArray()))))))
        { PartnerStars = new ReadOnlyDictionary<uint, byte>(PartnerStars.ToDictionary()) };
    }

    public void Validate()
    {
        if (Weapons is null || Weapons.Count > 21 || PartnerStars is null || PartnerStars.Count > 504
            || PartnerStars.Any(p => p.Key is 0 or > ushort.MaxValue || p.Value is < 1 or > 4))
            throw new InvalidDataException("weapon-infusion-state-invalid");
        foreach (var (mask, slots) in Weapons)
        {
            if (!CharacterClassRules.IsClassMask(mask) || slots is null || slots.Count is 0 or > 8)
                throw new InvalidDataException($"weapon-infusion-profession-state/{mask}");
            foreach (var (slot, partners) in slots)
                if (slot >= 8 || partners is null || partners.Count != 3 || partners.All(p => p == 0))
                    throw new InvalidDataException($"weapon-infusion-slot-state/{mask}/{slot}");
        }
    }

    public bool Equals(WeaponInfusionState? other) => other is not null && Weapons.Count == other.Weapons.Count
        && PartnerStars.Count == other.PartnerStars.Count && PartnerStars.All(p => other.PartnerStars.GetValueOrDefault(p.Key) == p.Value)
        && Weapons.All(p => other.Weapons.TryGetValue(p.Key, out var slots) && slots.Count == p.Value.Count
            && p.Value.All(s => slots.TryGetValue(s.Key, out var partners) && partners.SequenceEqual(s.Value)));

    public override int GetHashCode()
    {
        var result = new HashCode();
        foreach (var (partner, star) in PartnerStars.OrderBy(p => p.Key)) { result.Add(partner); result.Add(star); }
        foreach (var (mask, slots) in Weapons.OrderBy(p => p.Key))
        {
            result.Add(mask);
            foreach (var (slot, partners) in slots.OrderBy(p => p.Key))
            { result.Add(slot); foreach (var partner in partners) result.Add(partner); }
        }
        return result.ToHashCode();
    }
}
