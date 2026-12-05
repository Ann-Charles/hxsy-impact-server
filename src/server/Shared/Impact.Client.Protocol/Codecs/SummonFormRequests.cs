namespace Impact.Server.Protocol;

public readonly record struct SummonFormRequest(ushort ClassMask, uint EffectId, uint Extra);

public static class SummonFormRequests
{
    // Current .58 Zone248;140A30640 ->1403A57D0 ->14174C4E8.
    // Shuriken sends class8192/new effect/0. Current scythe callback
    // 1409AF4D0 sends class2048/new effect/previous effect (0 for empty slot).
    public const ushort Message = 40595;
    public static SummonFormRequest Parse(PacketReader reader)
    {
        var result = new SummonFormRequest(reader.U16(), reader.U32(), reader.U32()); reader.End(); return result;
    }
}
