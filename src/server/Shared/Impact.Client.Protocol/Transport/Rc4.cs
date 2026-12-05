namespace Impact.Server.Protocol;

// Client 18.0.1.57: VA 0x141381000 (KSA), 0x141380F50 (PRGA).
// This legacy algorithm exists only for client wire compatibility.
public sealed class Rc4
{
    private readonly byte[] state = new byte[256];
    private int i;
    private int j;

    public Rc4(ReadOnlySpan<byte> key)
    {
        if (key.Length < 5)
            throw new ArgumentException("The client uses a key of at least five bytes.", nameof(key));
        for (var n = 0; n < state.Length; n++)
            state[n] = (byte)n;
        var swap = 0;
        for (var n = 0; n < state.Length; n++)
        {
            swap = (swap + state[n] + key[n % key.Length]) & 255;
            (state[n], state[swap]) = (state[swap], state[n]);
        }
    }

    public void Transform(Span<byte> bytes)
    {
        for (var n = 0; n < bytes.Length; n++)
        {
            i = (i + 1) & 255;
            j = (j + state[i]) & 255;
            (state[i], state[j]) = (state[j], state[i]);
            bytes[n] ^= state[(state[i] + state[j]) & 255];
        }
    }
}
