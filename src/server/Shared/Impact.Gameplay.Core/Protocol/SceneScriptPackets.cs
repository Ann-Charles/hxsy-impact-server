namespace Impact.Server.Protocol;

// Impact .58 readers: S25526 14113BC10, S25361 14112A4B0, S41006 14113B9A0.
// Plain strings use zero text index and no optional vectors/buffers.
public static class SceneScriptPackets
{
    // .58 readers 14112AC00 (u32,u32,u16,vector<pair<u32,u32>>)
    // and 141137EB0 (string,u16,byte); V15 supplies candidate field meanings.
    public static byte[] BlackOut(IReadOnlyList<(uint TextId, uint Seconds)> texts)
    {
        var duration = checked(2u + texts.Aggregate(0u, (sum, t) => checked(sum + t.Seconds + 2)));
        var writer = new PacketWriter(21882).U32(0).U32(duration).U16(0).U32(checked((uint)texts.Count));
        foreach (var text in texts) writer.U32(text.TextId).U32(text.Seconds);
        return writer.Build();
    }
    public static byte[] CutScene(string fileName, ushort type = 1) => new PacketWriter(8155).String(Text(fileName)).U16(type).Byte(0).Build();
    public static byte[] Presentation(Impact.Server.Domain.SceneEventAction action) => action switch
    {
        Impact.Server.Domain.ScenePlayCutScene value => CutScene(value.FileName, value.Type),
        Impact.Server.Domain.SceneBlackOut value => BlackOut(value.Texts),
        Impact.Server.Domain.SceneScreenMessage value => ScreenMessage(value.Text),
        Impact.Server.Domain.SceneShowMessage { Mode: 17 } value => ScreenMessage(value.Text),
        Impact.Server.Domain.SceneShowMessage { Mode: 19 } value => ChannelTextPackets.Literal(value.Text),
        Impact.Server.Domain.ScenePlaySound value => Sound(value.Stem, value.Token, value.Loop),
        // Current factory1410EAAB0 -> secondary thunk1408DA3C8/reader1408DA3E0;
        // handler141173E90 -> interface176 ->1404256C0 consumes 3 DWORDs,
        // the last in seconds. No V15 numeric message ID is copied.
        Impact.Server.Domain.SceneScreenEffect value => new PacketWriter(17802)
            .U32(value.Kind).U32(value.Parameter).U32(value.Seconds).Build(),
        _ => throw new InvalidDataException("Unqualified canonical script presentation.")
    };
    public static byte[] Sound(string stem, uint token, bool loop)
    {
        if (!GmPresentationPackets.IsSoundStem(stem)) throw new ArgumentException("Invalid script sound stem.", nameof(stem));
        return new PacketWriter(39132).String(stem).U32(0).U32(0).U32(0)
            .Byte(loop ? (byte)1 : (byte)0).Byte(0).U32(token).Build();
    }
    public static byte[] ScreenMessage(string text) => new PacketWriter(25526)
        .U16(8).String(Text(text)).U16(0).U32(0).Build();

    // Same current S25526 reader; V15 ScreenMessage@B29D90 supplies candidate
    // type12 and integer duration. Resolve current text IDs before encoding:
    // the current reader's final DWORD is vector count, not a native text ID.
    public static byte[] EffectScreenMessage(string text, ushort duration) => new PacketWriter(25526)
        .U16(12).String(Text(text)).U16(duration).U32(0).Build();

    public static byte[] MonsterAction(uint actorId, ushort actionId) => new PacketWriter(25361)
        .U32(actorId).U16(actionId).Build();

    // V15 MonsterSay type9 is a presentation candidate, using the current codec.
    public static byte[] MonsterSay(uint actorId, string text) => new PacketWriter(41006)
        .U32(actorId).Byte(9).String(Text(text)).U32(0).U32(0).U32(0).Build();

    private static string Text(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (text.Length > 1024 || text.Contains('\0')) throw new ArgumentException("Invalid scene text.", nameof(text));
        return text;
    }
}
