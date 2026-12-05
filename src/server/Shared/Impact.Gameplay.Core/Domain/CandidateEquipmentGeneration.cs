using System.Security.Cryptography;

namespace Impact.Server.Domain;

// V15 ZoneServer 485AA0/485270/4C8A50 candidate business logic.
// Impact owns the types, parameter values, combo IDs and wire representation.
public static class CandidateEquipmentGeneration
{
    public static InventoryItem Create(InventoryItem prototype, EquipmentGenerationPolicy policy,
        Func<int, int>? randomBelow = null)
    {
        randomBelow ??= RandomNumberGenerator.GetInt32;
        if (policy.QualityCode is not (0 or 2 or 4 or 5 or 6) ||
            policy.ComboRatioMin >= policy.ComboRatioMaxExclusive ||
            policy.Category0DrawCount + policy.Category1DrawCount > 4)
            throw new InvalidDataException("Unsupported ordinary equipment generation policy; orange requires crafting.");
        var ranges = new[] { policy.Attack, policy.Critical, policy.Speed, policy.MaxHp, policy.Defence, policy.Dodge };
        if (policy.GenerateAttributeQuality ? ranges.Any(range => range.Minimum == 0 || range.Minimum > range.MaximumInclusive)
            : ranges.Any(range => range != default))
            throw new InvalidDataException("Invalid equipment attribute quality bounds.");
        byte Attribute(EquipmentQualityRange range) => checked((byte)(range.Minimum + Next(range.MaximumInclusive - range.Minimum + 1)));
        var qualities = policy.GenerateAttributeQuality
            ? new ItemAttributeQuality(Attribute(policy.Attack), Attribute(policy.Critical), Attribute(policy.Speed),
                Attribute(policy.MaxHp), Attribute(policy.Defence), Attribute(policy.Dodge)) : default;
        var chosen = new SortedDictionary<ushort, (ItemQualityComboCandidate Candidate, bool RandomizedRatio)>();
        Draw(policy.Category0, policy.Category0DrawCount, false);
        Draw(policy.Category1, policy.Category1DrawCount, true);
        // Ratios roll after selection, in descending unique-key output order.
        var values = chosen.Reverse().Select(value => new ItemQualityCombo(value.Value.Candidate.ReferenceId,
            value.Value.RandomizedRatio ? checked((byte)(policy.ComboRatioMin +
                Next(policy.ComboRatioMaxExclusive - policy.ComboRatioMin))) : (byte)0)).ToArray();
        ItemQualityCombo Slot(int index) => index < values.Length ? values[index] : default;
        return prototype with
        {
            QualityCode = policy.QualityCode, AttributeQuality = qualities,
            QualityCombos = new(Slot(0), Slot(1), Slot(2), Slot(3))
        };

        int Next(int upper)
        {
            var value = randomBelow(upper);
            if (value < 0 || value >= upper) throw new InvalidDataException("Equipment random source returned an out-of-range value.");
            return value;
        }

        void Draw(IReadOnlyList<ItemQualityComboCandidate> candidates, int count, bool randomizedRatio)
        {
            var pool = new List<(int Cumulative, ItemQualityComboCandidate Candidate)>();
            var total = 0;
            foreach (var candidate in candidates)
            {
                if (candidate.ReferenceId == 0 || candidate.Weight <= 0)
                    throw new InvalidDataException("Equipment combo pool contains an invalid weighted candidate.");
                total = checked(total + candidate.Weight);
                pool.Add((total, candidate));
            }
            // Preserve original cumulative keys and original total after removal.
            // Duplicate keys remove the candidate without decrementing success count;
            // rolls beyond the remaining tail retry, just as in V15.
            while (count > 0 && pool.Count != 0)
            {
                var roll = Next(total);
                var index = pool.FindIndex(value => value.Cumulative > roll);
                if (index < 0) continue;
                var candidate = pool[index].Candidate;
                if (chosen.TryAdd(candidate.UniqueKey, (candidate, randomizedRatio))) count--;
                pool.RemoveAt(index);
            }
        }
    }
}
