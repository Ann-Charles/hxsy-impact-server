using System.Buffers.Binary;

namespace Impact.Server.Protocol;

// Current Impact C56951 is a shared envelope, not a single business operation.
// Inspecting its operation grants no capability to execute the enclosed command.
public static class SharedWindowCommandPackets
{
    public const ushort RequestMessage = 56951;
    public const int MaximumPayloadBytes = 4096;

    public static uint ReadOperation(ReadOnlySpan<byte> plaintext)
    {
        if (!TryGetOperation(plaintext, out var operation))
            throw new InvalidDataException("shared-window-command-envelope-invalid");
        return operation;
    }

    // Diagnostic reads never turn a malformed envelope into an admitted request.
    public static bool TryGetOperation(ReadOnlySpan<byte> plaintext, out uint operation)
    {
        operation = 0;
        if (plaintext.Length < 10 || BinaryPrimitives.ReadUInt16LittleEndian(plaintext) != RequestMessage)
            return false;
        var length = BinaryPrimitives.ReadUInt32LittleEndian(plaintext[2..]);
        if (length < sizeof(uint) || length > MaximumPayloadBytes || length != plaintext.Length - 6)
            return false;
        operation = BinaryPrimitives.ReadUInt32LittleEndian(plaintext[6..]);
        return true;
    }
}
