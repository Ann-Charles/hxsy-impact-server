namespace Impact.Server.Protocol;

/// <summary>Impact .58 biology actors; model IDs are resolved separately from C_Biology IDs.</summary>
public static class SceneEntityPackets
{
    public const ushort SpawnMessage = 36124;
    public const ushort RemoveMessage = 34024;
    public const ushort MoveMessage = 44113;
    public const ushort FaceDirectionMessage = 50128;
    public const bool SupportsMovement = true;

    /// <summary>
    /// S36124 reader 14046A770, bridge 140425CE0, biology constructor 14045A9C0.
    /// The caller supplies local instance IDs and current-version model IDs; no captured instances are replayed.
    /// </summary>
    public static byte[] Spawn(
        uint actorId,
        ushort biologyId,
        float x,
        float y,
        uint pictureId,
        // Compatibility name: object+152 is used by special templates 63499/63500.
        // Ordinary template level comes from C_Biology column9; scene wire policy stays1.
        ushort level = 1,
        uint currentHp = 1,
        uint maxHp = 1,
        float heading = 0,
        uint actorFlags = 0,
        float modelScale = 1,
        float movementSpeed = 2,
        float heightOffset = 0,
        uint interactionType = 0,
        uint interactionFlags = 0,
        uint templateReferenceId = 0,
        uint masterActorId = 0,
        uint partnerClientId = 0)
    {
        if (actorId == 0 || biologyId == 0 || pictureId == 0 || level == 0 || maxHp == 0 || currentHp > maxHp)
            throw new ArgumentOutOfRangeException(nameof(actorId), "Actor, definition, model, level and HP must be valid.");
        if (!float.IsFinite(x) || !float.IsFinite(y) || !float.IsFinite(heading) || !float.IsFinite(heightOffset)
            || !float.IsFinite(modelScale) || modelScale <= 0
            || !float.IsFinite(movementSpeed) || movementSpeed < 0)
            throw new ArgumentOutOfRangeException(nameof(x), "Actor coordinates and model parameters must be finite.");

        // Fixed fields: object +32/+36, +52, +40/+44/+48, +56/+60/+64, +112,
        // +120 string, +152/+156/+160/+164, packed +172, +176/+188/+192, +208 map.
        // Model scale 1 and byte factor 10 are explicit neutral local policies; +64 * .1 becomes 1.
        var writer = new PacketWriter(SpawnMessage)
            .U32(actorId).U16(biologyId).Byte(0)
            // +48 is the existing-actor vertical offset; +56 feeds the initial facing component.
            // The spawn constructor positions XY directly; it does not require a later movement packet.
            .U32(Bits(x)).U32(Bits(y)).U32(Bits(heightOffset))
            .U32(Bits(heading)).U32(Bits(movementSpeed)).Byte(10)
            .U32(actorFlags).String(string.Empty)
            // Special 63499/63500: native14045A9C0 resolves PartnerData
            // through message+164 before model/name/controller initialization.
            .U16(level).U32(pictureId).U32(Bits(modelScale)).U32(partnerClientId)
            // +192 supplies an RGB tint in the biology renderer; the current reference uses white.
            .Raw(new byte[8]).U32(0).U32(0).U32(0x00FFFFFF).U16(0);

        // Three-byte LSB-first optional mask, in reader order: HP bits 0/1, +100 bit 4,
        // +116 bit 7. Unspecified fields retain their native defaults, including +96 = 100.
        var mask = (byte)(3 | (interactionType == 0 ? 0 : 0x10) | (interactionFlags == 0 ? 0 : 0x80)
            | (masterActorId == 0 ? 0 : 0x20));
        // Current reader14046AC21 preserves the separate bit8 template
        // reference. Actor ownership belongs to bit5 below.
        writer.Raw(new byte[] { mask, (byte)(templateReferenceId == 0 ? 0 : 1), 0 }).U32(currentHp).U32(maxHp);
        if (interactionType != 0) writer.U32(interactionType);
        // Reader14046A770 bit5 -> object+104 is an actor-instance master.
        // Current14045A9C0 stores it at actor+952/+956 before assigning the
        // owned actor kind. It is not limited to special Eidolon templates.
        if (masterActorId != 0) writer.U32(masterActorId);
        if (interactionFlags != 0) writer.U32(interactionFlags);
        // Current1404266AA/140426724 resolve bit8/object+168 through the
        // C_Biology data lookup. Never put a player's actor ID in that namespace.
        if (templateReferenceId != 0) writer.U32(templateReferenceId);
        return writer.Build();
    }

    /// <summary>
    /// S34024 DWORD reader 14037FE04, handler 141174120 -> 1404070D0.
    /// The client schedules its native fade/removal via 1403F2230 -> 1405046B0 -> 1403E1590.
    /// This removes biology instances from interest; it does not kill them or mutate their definitions.
    /// </summary>
    public static byte[] Remove(uint actorId)
    {
        if (actorId == 0)
            throw new ArgumentOutOfRangeException(nameof(actorId));
        return new PacketWriter(RemoveMessage).U32(actorId).Build();
    }

    /// <summary>
    /// Zone576/S50128 factory1410F1B30, reader141129850 (two DWORDs),
    /// dispatch14116FA70 -> biology bridge140427C30 -> model virtual+48.
    /// This independent NPC rotation has no movement epoch or XY side effect.
    /// </summary>
    public static byte[] FaceDirection(uint actorId, float radians)
    {
        if (actorId <= int.MaxValue || !float.IsFinite(radians) || radians < 0 || radians >= MathF.Tau)
            throw new ArgumentOutOfRangeException(nameof(actorId), "Independent rotation requires a biology instance and finite normalized radians.");
        return new PacketWriter(FaceDirectionMessage).U32(actorId).U32(Bits(radians)).Build();
    }

    /// <summary>
    /// S44113 reader 1411371B0 -> handler 14116D9C0 -> bridge 140424090 -> 1404727D0.
    /// Ordinary mode 7 uses the actor's movement speed. Coordinates have 1/16-unit precision.
    /// </summary>
    public static byte[] Move(uint actorId, float sourceX, float sourceY, float targetX, float targetY)
    {
        if (actorId == 0)
            throw new ArgumentOutOfRangeException(nameof(actorId));
        var sourceWireX = Coordinate(sourceX);
        var sourceWireY = Coordinate(sourceY);
        var targetWireX = Coordinate(targetX);
        var targetWireY = Coordinate(targetY);
        var dx = targetX - sourceX;
        var dy = targetY - sourceY;
        var heading = dx == 0 && dy == 0 ? 0 : 4.712389f - MathF.Atan2(dy, dx);
        if (heading >= MathF.Tau)
            heading -= MathF.Tau;
        // The reader reconstructs a normal half float after clearing its low bit.
        // That bit selects the additional target coordinate pair.
        var packedHeading = (ushort)((BitConverter.HalfToUInt16Bits((Half)heading) & 0xFFFE) | 1);
        return new PacketWriter(MoveMessage)
            .U32(actorId).U16(sourceWireX).U16(sourceWireY).U16(7).U16(packedHeading)
            .U16(targetWireX).U16(targetWireY)
            // Opaque ordinary-motion fields: common same-version reference tuple, not gameplay labels.
            // Normal biology bridge does not consume these; no official instance data is copied.
            .U32(0).U32(100).U32(uint.MaxValue).U32(uint.MaxValue).U32(0).Build();
    }

    /// <summary>Equal source/target encoding; the current consumer may reject it, so it is not a confirmed stop command.</summary>
    public static byte[] Move(uint actorId, float x, float y) => Move(actorId, x, y, x, y);

    /// <summary>
    /// S44113 mode101: 14116D9C0 -> 14116C130 -> 140421F40. The current client
    /// cancels model motion and queued movement before applying this authoritative XY.
    /// This does not change the actor's configured movement speed.
    /// </summary>
    public static byte[] Stop(uint actorId, float x, float y, uint movementEpoch = 0)
        => Relocate(actorId, x, y, movementEpoch, 101);

    // Current 140421F40 mode110 additionally clears the model's retained
    // transform (+48), runs the ground relocation branch and resets the camera
    // through 14033C720. Keep the own movement epoch, never encode Z in tail1.
    public static byte[] GroundedRelocation(uint actorId, float x, float y, uint movementEpoch)
        => Relocate(actorId, x, y, movementEpoch, 110);

    private static byte[] Relocate(uint actorId, float x, float y, uint movementEpoch, ushort mode)
    {
        if (actorId == 0)
            throw new ArgumentOutOfRangeException(nameof(actorId));
        return new PacketWriter(MoveMessage)
            .U32(actorId).U16(Coordinate(x)).U16(Coordinate(y)).U16(mode).U16(0)
            // Clear target bit: the reader uses source XY for both positions.
            // Own-player bridge140421F40 writes tail1 to player+2568 before
            // the mode switch. It must retain the same epoch as S64633.
            // Biology does not consume this own-player marker.
            // The final DWORD is zero to suppress its optional native effect branch.
            .U32(movementEpoch).U32(0).U32(0).U32(0).U32(0).Build();
    }

    private static ushort Coordinate(float value)
    {
        if (!float.IsFinite(value) || value < 0 || value > ushort.MaxValue / 16f)
            throw new ArgumentOutOfRangeException(nameof(value), "Scene movement coordinates must fit the unsigned 1/16-unit wire field.");
        return checked((ushort)MathF.Round(value * 16f));
    }

    public static byte[] ForcedMove(uint actorId, float x, float y, ushort action, ushort speed,
        uint movementStartAction = 0, uint movementEndAction = 0, uint movementActionVisual = 0, uint movementEpoch = 0)
    {
        if (actorId == 0 || action is < 101 or > 111 || speed is < 1 or > 999 || movementActionVisual > 0xFFFFFF)
            throw new ArgumentOutOfRangeException(nameof(action));
        // Modes >=100 copy source XY into the forced-action command. Target
        // XY is ignored; DWORD2 supplies speed, DWORD3/4 model actions. Tail5's
        // low24 E resource starts the actor's skill action synchronously. The
        // signed high-byte speed modifier is deliberately absent in this subset.
        return new PacketWriter(MoveMessage).U32(actorId).U16(Coordinate(x)).U16(Coordinate(y))
            .U16(action).U16(0).U32(movementEpoch).U32(speed).U32(movementStartAction).U32(movementEndAction).U32(movementActionVisual).Build();
    }

    private static uint Bits(float value) => BitConverter.SingleToUInt32Bits(value);
}
