using System.Buffers.Binary;
using Impact.Server.Domain;
using Impact.Server.Protocol;

namespace Impact.Server.Hosting;

// One detached native group plus the exact cache baseline it installs. Both
// observer updates and common results accept this baseline only after output
// admission; there is no second independent stats cache for the Map observer.
internal sealed record PlayerAttributePublication(IReadOnlyList<byte[]> Frames,
    IReadOnlyDictionary<ushort, uint> PanelValues,
    IReadOnlyDictionary<PlayerSkillModifierKey, int> SkillModifiers,
    IReadOnlyDictionary<ushort, ushort>? SkillLevels, float? MovementSpeed)
{
    internal static PlayerAttributePublication Prepare(CharacterInitialProfile? profile,
        PlayerBattleAttributeSnapshot snapshot, IReadOnlyDictionary<ushort, uint> previousPanel,
        IReadOnlyDictionary<PlayerSkillModifierKey, int> previousModifiers,
        IReadOnlyDictionary<ushort, ushort> previousLevels,
        IReadOnlyDictionary<ushort, ushort>? levels, IReadOnlyList<byte[]>? preceding = null)
    {
        var actor = snapshot.ActorId;
        var frames = new List<byte[]>();
        if (snapshot.Core?.PanelProfile is { } compiled)
            frames.AddRange(PlayerDerivedStatsPublisher.Prepare(actor, profile ?? compiled, snapshot));
        var panels = PlayerPanelAttributePackets.ConditionalAttributeValues(actor, snapshot)
            .ToDictionary(pair => pair.Key, pair => BitConverter.SingleToUInt32Bits(pair.Value));
        var modifiers = PlayerSkillModifierPackets.Values(snapshot);
        var overwrittenPanel = new HashSet<ushort>();
        var overwrittenModifiers = new HashSet<PlayerSkillModifierKey>();
        foreach (var packet in preceding ?? [])
        {
            if (packet.Length == 13 && BinaryPrimitives.ReadUInt16LittleEndian(packet) == ActorStatePackets.PropertyAbsoluteMessage
                && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)) == actor)
                overwrittenPanel.Add(BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(6)));
            else if (packet.Length == 14 && BinaryPrimitives.ReadUInt16LittleEndian(packet) == PlayerSkillModifierPackets.Message)
            {
                var key = new PlayerSkillModifierKey(BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(2)),
                    BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(4)));
                // Restore only the qualified property family owned by this
                // publication. Other native modifier kinds retain their owner.
                if (key.Kind is 1 or 8 or 9 or 10 or 11 or 12 or 17 && key.Group != 0)
                    overwrittenModifiers.Add(key);
            }
        }
        byte[]? panelFence = null;
        foreach (var key in panels.Keys.Concat(previousPanel.Keys).Distinct().Order())
        {
            var bits = panels.GetValueOrDefault(key);
            if (overwrittenPanel.Contains(key) || bits != previousPanel.GetValueOrDefault(key))
            {
                panelFence = PlayerPanelAttributePackets.ConditionalAttribute(actor, key, BitConverter.UInt32BitsToSingle(bits));
                frames.Add(panelFence);
            }
        }
        // The own-property bridge refreshes before storing its last value.
        // Repeat that absolute value once so the open panel sees the full set.
        if (panelFence is not null) frames.Add(panelFence);
        var changedModifier = false;
        foreach (var key in modifiers.Keys.Concat(previousModifiers.Keys).Concat(overwrittenModifiers)
            .Distinct().OrderBy(key => key.Kind).ThenBy(key => key.Group))
            if (overwrittenModifiers.Contains(key) || modifiers.GetValueOrDefault(key) != previousModifiers.GetValueOrDefault(key))
            {
                frames.Add(PlayerSkillModifierPackets.Value(key, modifiers.GetValueOrDefault(key)));
                changedModifier = true;
            }
        if (levels is not null)
            frames.AddRange(PlayerSkillLevelPackets.Changes(levels, previousLevels,
                changedModifier || snapshot.Skills.WeaponLevels.Any(pair => pair.Value != 0)
                    && preceding?.Any(PlayerSkillLevelPackets.RewritesValues) == true));
        // S8825 writes the base movement value, even when the final speed did
        // not change. Install the final absolute value last in the same group.
        var movement = snapshot.Core?.MovementSpeed;
        if (movement is { } speed) frames.Add(ActorStatePackets.MovementSpeed(actor, speed));
        return new(frames.ToArray(), panels, modifiers, levels, movement);
    }
}
