namespace Impact.Server.Protocol;

// Impact .58 Zone15 C22457: sender14038F700, UI1409127B0 and
// TriggerAreaWnd140910CD0. This describes input, never entry permission.
public sealed record SceneGatewayActivation(ushort RootEvent, ushort SelectedNode, uint ActivationKind);
public static class SceneGatewayActivationPackets
{
    public const ushort RequestMessage = 22457;
    public static bool IsRequest(byte[] plaintext) => plaintext.Length >= 2
        && new PacketReader(plaintext).U16() == RequestMessage;
    public static SceneGatewayActivation Read(PacketReader reader)
    {
        var result = new SceneGatewayActivation(reader.U16(), reader.U16(), reader.U32()); reader.End();
        // Complete wire structure does not grant a gateway capability. Preserve
        // zero/unknown values for the ordinary Map qualifier and its expected
        // refusal; a validly shaped unsupported request must not close a route.
        return result;
    }
    public static SceneGatewayActivation ReadFrame(byte[] plaintext)
    {
        var reader = new PacketReader(plaintext);
        if (reader.U16() != RequestMessage) throw new InvalidDataException("Not a native gateway activation.");
        return Read(reader);
    }
}
