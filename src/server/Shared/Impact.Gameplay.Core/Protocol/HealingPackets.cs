namespace Impact.Server.Protocol;

// Impact 18.0.1.58 / SHA-256 798360b01a81bb1dd5b38d5b05488cbb6282e9ff70926ea626ad2cab46c247b4.
public static class HealingPackets
{
    public const ushort RecoveryPresentationMessage = 219;
    public const ushort RecoveryFlag = 0x200;
    // Bridge 0x140423660 sign-extends the wire i16. Bit15 becomes result bit31,
    // which 0x1404D3C40 checks at 0x1404D3FA4 before default hit FX selection.
    public const ushort SuppressDefaultHitEffectFlag = 0x8000;
    public const ushort RecoveryPresentationFlags = RecoveryFlag | SuppressDefaultHitEffectFlag;
    public const ushort DirectResultAnimation = ushort.MaxValue;

    // Reader 0x141136600: source actor, target actor, signed amount, flags, animation, opaque u16.
    // Animation FFFF selects 0x1404235E0 -> 0x1404DD950, without a skill lookup or action command.
    // Flag 0x200 selects the native green recovery number. This message does not change HP;
    // the committed increase must also be sent through ActorStatePackets.CurrentHpDelta.
    public static byte[] HpRecovery(uint actorId, uint actualRestoredHp)
    {
        if (actorId == 0) throw new ArgumentOutOfRangeException(nameof(actorId));
        if (actualRestoredHp == 0 || actualRestoredHp > int.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(actualRestoredHp));

        return new PacketWriter(RecoveryPresentationMessage)
            // .58 direct result resolves a nonzero source into an attacker even
            // with 0x200: it emits damage chat and selects a default hit effect.
            // No attack source for recovery; target still owns the green number.
            .U32(0).U32(actorId).U32(actualRestoredHp)
            .U16(RecoveryPresentationFlags).U16(DirectResultAnimation).U16(0).Build();
    }
}
