namespace Impact.Server.Protocol;

public sealed record CurrentBuffPresentation(ushort StackCount, uint Group, ushort Field58,
    ushort Field60, uint Flags);

// Impact 18.0.1.58 / game.bin SHA-256 21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2.
public static class BuffPackets
{
    public const ushort AddMessage = 17501;
    public const ushort RemoveMessage = 28356;
    public const ushort RemovalRefreshMessage = 28336;
    // The wire field is a DWORD, but BuffWnd reads it as signed and uses nonpositive sentinels.
    // This codec represents finite positive durations, not the observed permanent sentinel -2.
    public const long MaximumRemainingMilliseconds = (long)int.MaxValue * 100;

    // Current BuffWnd1407481B0 and storage1404CC4F0 interpret IDs <= -1000
    // as the event half of the same C_Enchant row (absolute ID lookup).
    // Keep canonical resource IDs positive; encode this only at presentation.
    public static uint EventEffectId(uint effectId)
    {
        if (effectId is < 1000 or > int.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(effectId));
        return unchecked((uint)-(int)effectId);
    }

    // Reader141130260 -> handler14116D3B0 -> bridge140409760 -> 1403EB810/1404CC4F0.
    // Group0 updates ordinary BuffWnd. A repeated non-multisource effect replaces its old entry.
    // StackCount1 is the icon's count; Field58=1/Field60=FFFF are local baseline parameters,
    // Ordinary hover uses the Formula input and a template-period fallback;
    // these fixed values remain the potion baseline, not universal skill defaults.
    // SourceKey must match on removal.
    public static byte[] AddOrRefresh(uint actorId, uint effectId, long remainingMs,
        uint sourceKey, byte revision = 0)
        => AddFinite(actorId, effectId, remainingMs, sourceKey, new(1, 0, 1, ushort.MaxValue, 0), revision);

    // The effect owner supplies qualified presentation fields. A finite buff
    // must not borrow potion or Fury metadata merely because the codec fits.
    public static byte[] AddFinite(uint actorId, uint effectId, long remainingMs,
        uint sourceKey, CurrentBuffPresentation presentation, byte revision = 0)
    {
        ValidateIdentity(actorId, effectId);
        ArgumentNullException.ThrowIfNull(presentation);
        if (presentation.StackCount == 0) throw new ArgumentOutOfRangeException(nameof(presentation));
        var ticks = DurationTicks(remainingMs);
        return new PacketWriter(AddMessage)
            .U32(actorId).U32(effectId).U32(ticks).Byte(revision)
            .U16(presentation.StackCount).U32(presentation.Group)
            .U16(presentation.Field58).U16(presentation.Field60)
            .U32(sourceKey) // Object+64: native multisource identity/discriminator.
            .U32(presentation.Flags)
            .Byte(0) // Object+68: optional DWORD+72 is absent.
            .Build();
    }

    // Same-version official Fury tier51241..44 uses the signed -2 permanent
    // duration sentinel. Its explicit metadata is stack1/group0/field58=1/
    // field60=10/flags0; finite potion defaults (especially field60=FFFF) do
    // not stand in for this mapping. The caller owns effect lifetime and source.
    public static byte[] AddPermanent(uint actorId, uint effectId, uint sourceKey,
        CurrentBuffPresentation presentation, byte revision = 0)
    {
        ValidateIdentity(actorId, effectId);
        ArgumentNullException.ThrowIfNull(presentation);
        if (presentation.StackCount == 0) throw new ArgumentOutOfRangeException(nameof(presentation));
        return new PacketWriter(AddMessage)
            .U32(actorId).U32(effectId).U32(unchecked((uint)-2)).Byte(revision)
            .U16(presentation.StackCount).U32(presentation.Group)
            .U16(presentation.Field58).U16(presentation.Field60).U32(sourceKey)
            .U32(presentation.Flags).Byte(0).Build();
    }

    // Reader141130390 -> handler14116D410 -> bridge140409E70 -> 1403EC0C0/1404CCAC0.
    // Zero group and flags select ordinary deletion and its native UI/animation cleanup.
    public static byte[] Remove(uint actorId, uint effectId, uint sourceKey, byte revision = 0)
    {
        ValidateIdentity(actorId, effectId);
        return new PacketWriter(RemoveMessage)
            .U32(actorId).U32(effectId).Byte(revision)
            .U32(0) // Object+44: group.
            .U32(sourceKey) // Object+52: same discriminator as Add object's +64.
            .U32(0) // Object+48: cleanup flags, including no bit2 suppression.
            .Build();
    }

    public static uint DurationTicks(long remainingMs)
    {
        if (remainingMs is <= 0 or > MaximumRemainingMilliseconds)
            throw new ArgumentOutOfRangeException(nameof(remainingMs), "Use Remove for expired buffs; finite duration must fit the native positive signed DWORD.");
        // .58 BuffWnd1407481B0 @140748B13 converts this remaining count by multiplying 0.1.
        // Round up a partial decisecond so a still-active server effect is not encoded as zero.
        return checked((uint)(remainingMs / 100 + (remainingMs % 100 == 0 ? 0 : 1)));
    }

    // .58 S28356 deletes the native effect but BuffWnd event17 leaves its old
    // count when group0 becomes empty. S28336 removes the same effect from the
    // secondary channel index (already removed by S28356) and raises event230,
    // which hides an empty window. It does not clear other active effects.
    // This codec exposes an ordered pair, not a standalone dispel. Runtime
    // hosts use BuffStatePublisher's deferred lifecycle instead: event17's
    // dirty UI turn can otherwise undo an immediately adjacent event230.
    public static IReadOnlyList<byte[]> RemoveWithPresentationRefresh(uint actorId, uint effectId,
        uint sourceKey, byte revision = 0)
        => [Remove(actorId, effectId, sourceKey, revision),
            RemovalPresentationRefresh(actorId, effectId, revision)];

    public static byte[] RemovalPresentationRefresh(uint actorId, uint effectId, byte revision = 0)
    {
        ValidateIdentity(actorId, effectId);
        return new PacketWriter(RemovalRefreshMessage).U32(actorId).U32(effectId)
            .Byte(revision).U32(0).Build();
    }

    private static void ValidateIdentity(uint actorId, uint effectId)
    {
        if (actorId == 0) throw new ArgumentOutOfRangeException(nameof(actorId));
        var signedId = unchecked((int)effectId);
        if (signedId == 0 || signedId is < 0 and > -1000 || signedId == int.MinValue)
            throw new ArgumentOutOfRangeException(nameof(effectId));
    }
}
