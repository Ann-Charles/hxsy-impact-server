using Impact.Server.Domain;

namespace Impact.Server.Protocol;

// Impact .58 / 21b311448cd9... only: Zone437 factory1410DCC80,
// reader141133330 -> callback14116E140 -> consumer140435950.
public static class PlayerSkillRegistrationPackets
{
    public const ushort LearnedSetMessage = 26144;

    // Zone514 reader14113AAC0: field32, then interleaved learned key and
    // u16 definition vectors, followed by the complete native hotbar vector.
    //140436840 rebuilds +3768 and retains values only for included keys.
    public static byte[] LearnedSet(IReadOnlyDictionary<ushort, ushort> registered,
        IReadOnlyList<IReadOnlyList<ulong>> hotbars)
    {
        ArgumentNullException.ThrowIfNull(registered);
        ArgumentNullException.ThrowIfNull(hotbars);
        if (registered.Keys.Any(id => id == 0) || hotbars.Count != HotbarPackets.BarCount)
            throw new InvalidDataException("A learned-set replacement requires qualified keys and complete hotbars.");
        var ids = registered.Where(pair => pair.Value != 0).Select(pair => pair.Key).Order().ToArray();
        if (ids.Length > short.MaxValue) throw new InvalidDataException("Native learned-set count exceeds signed16.");
        // Field32 is decoded but unused by the qualified callback/consumer;
        // its server meaning remains unknown. This producer emits zero.
        var packet = new PacketWriter(LearnedSetMessage).U32(0).U16(checked((ushort)ids.Length));
        foreach (var id in ids) packet.U16(id).U16(1).U16(id);
        return packet.Raw(HotbarPackets.Initial(hotbars)[2..]).Build();
    }

    public const ushort ReplacementMessage = 49406;

    // Zone811 reader14113E420; bridge140439090 removes the old learned key,
    // installs the new one and emits FunctionWnd1126 to replace hotbar bindings.
    // S41655 only creates a learned entry when its key is absent.
    public static byte[] Replace(ushort previousSkill, ushort nextSkill, ushort rawValue)
    {
        if (previousSkill == 0 || nextSkill == 0 || previousSkill == nextSkill)
            throw new InvalidDataException("Invalid native skill replacement.");
        return new PacketWriter(ReplacementMessage).U16(previousSkill).U16(nextSkill)
            .U16(previousSkill).U16(nextSkill).U16(rawValue).Build();
    }
    public const ushort Message = 41655;
    public const ushort ValuesMessage = 61419;

    // Current140439570 writes the raw WORD without a nonzero guard. Zero
    // disables the value but retains the learned key; deleting a registration
    // requires LearnedSet. Ordinary positive-update APIs keep their contract.
    public static byte[] UpdateRegisteredStates(IReadOnlyList<KeyValuePair<ushort, ushort>> values)
    {
        if (values.Count is < 1 or > short.MaxValue || values.Any(p => p.Key == 0)
            || values.Select(p => p.Key).Distinct().Count() != values.Count)
            throw new InvalidDataException("Invalid registered skill state vector.");
        var packet = new PacketWriter(ValuesMessage).U16(checked((ushort)values.Count));
        foreach (var value in values) packet.U16(value.Key).U16(value.Value);
        return packet.Build();
    }

    // Same native u16 value vector, used for the compiled client view. Server
    // registrations retain their base values; formula modifiers remain distinct.
    public static byte[] UpdateEffectiveValues(IReadOnlyList<KeyValuePair<ushort, ushort>> values)
    {
        if (values.Count is < 1 or > short.MaxValue || values.Any(p => p.Key == 0 || p.Value == 0)
            || values.Select(p => p.Key).Distinct().Count() != values.Count)
            throw new InvalidDataException("Invalid effective skill value vector.");
        var packet = new PacketWriter(ValuesMessage).U16(checked((ushort)values.Count));
        foreach (var value in values) packet.U16(value.Key).U16(value.Value);
        return packet.Build();
    }

    // Zone738 factory1410F6590, reader141143230, callback14116ECD0
    // -> own SelfData consumer140439570. Existing entries only; one paired
    // vector count followed by interleaved original key / raw WORD values.
    public static byte[] UpdateValues(IReadOnlyList<InitialPlayerAbility> abilities)
    {
        ArgumentNullException.ThrowIfNull(abilities);
        if (abilities.Count is < 1 or > short.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(abilities));
        var keys = new HashSet<ushort>();
        var packet = new PacketWriter(ValuesMessage).U16(checked((ushort)abilities.Count));
        foreach (var ability in abilities)
        {
            if (ability.SkillId == 0 || ability.RawValue == 0 || !keys.Add(ability.SkillId))
                throw new InvalidDataException("Skill value updates require nonzero unique keys and base levels.");
            packet.U16(ability.SkillId).U16(ability.RawValue);
        }
        return packet.Build();
    }

    public static byte[] Register(ushort skillId, ushort rawValue)
    {
        if (skillId == 0) throw new ArgumentOutOfRangeException(nameof(skillId));
        if (rawValue == 0) throw new ArgumentOutOfRangeException(nameof(rawValue));
        // Object+32 is the learned-table key, +34 the definition lookup, +36
        // the u16 value. Ordinary registration uses the original skill ID for
        // both keys. Object+40 is read but unused here; its meaning is unknown.
        return new PacketWriter(Message).U16(skillId).U16(skillId).U16(rawValue).U32(0).Build();
    }
}
