using System.Buffers.Binary;
using System.Net;
using System.Security.Cryptography;

namespace Impact.Service.Contracts;

// Reuses the existing local 22-byte endpoint ticket layout for World and the
// transitional Zone issuer. Opaque/random parts gain no guessed field meaning.
public static class LocalEndpointTicketCodec
{
    public static byte[] Create(IPAddress address, ushort port)
    {
        if (address.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork || address.Equals(IPAddress.Any) || port == 0)
            throw new InvalidDataException("An endpoint ticket requires an explicit IPv4 endpoint.");
        var token = new byte[22];
        BinaryPrimitives.WriteUInt32LittleEndian(token, 1);
        address.GetAddressBytes().CopyTo(token, 8);
        BinaryPrimitives.WriteUInt16LittleEndian(token.AsSpan(12), port);
        RandomNumberGenerator.Fill(token.AsSpan(14));
        return token;
    }
}
