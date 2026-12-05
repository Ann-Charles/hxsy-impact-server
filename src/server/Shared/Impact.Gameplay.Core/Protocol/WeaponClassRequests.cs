using Impact.Server.Domain;

namespace Impact.Server.Protocol;

public sealed record WeaponClassRequest(ushort Mode, ushort Index, uint ClassMask);

public static class WeaponClassRequests
{
    public const ushort Message = 10781;
    // .58 sender14039BAC0/1403AE7B0 -> writer140384FE0: exactly8 bytes.
    public static WeaponClassRequest Parse(PacketReader reader)
    {
        var value = new WeaponClassRequest(reader.U16(), reader.U16(), reader.U32());
        reader.End();
        if (value.Mode > 1 || value.Mode == 0 && (value.Index > 1 || !CharacterClassRules.IsClassMask(value.ClassMask)))
            throw new InvalidDataException("Invalid native weapon class request.");
        // Mode1 leaves the remaining two fields uninitialized in the native sender.
        return value.Mode == 1 ? value with { Index = 0, ClassMask = 0 } : value;
    }
}
