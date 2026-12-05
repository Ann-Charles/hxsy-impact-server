using System.Text;

namespace Impact.Server.Protocol;

public sealed record PlayerChatRequest(byte Channel, string Target, string Text);

// Impact .58: writers140385EA0/140385F90; readers14043F820/14112BAF0/1411944F0.
public static class PlayerChatPackets
{
    public const ushort TextRequest = 52087;
    public const ushort PositionRequest = 49717;
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    public static PlayerChatRequest Parse(ushort message, PacketReader reader)
    {
        var channel = reader.Byte();
        var target = ReadText(reader, 256);
        var text = ReadText(reader, 4095);
        if (message == PositionRequest)
        {
            reader.Byte(); reader.U16(); reader.U16(); reader.U32(); reader.U32(); reader.End();
            throw new InvalidDataException("位置链接尚未开放，请发送纯文本。");
        }
        if (message != TextRequest) throw new InvalidDataException("未知聊天请求。");
        var field80 = reader.U16(); var field82 = reader.U16();
        var count = reader.U16();
        reader.Raw(checked(count * 6)); reader.End();
        if (count != 0 || field80 != ushort.MaxValue || field82 != ushort.MaxValue)
            throw new InvalidDataException("物品附件或收费道具尚未开放，请发送纯文本。");
        if (string.IsNullOrWhiteSpace(text) || text.Any(char.IsControl) || target.Any(char.IsControl))
            throw new InvalidDataException("聊天内容为空或包含控制字符。");
        return new(channel, target, text);
    }

    private static string ReadText(PacketReader reader, int maximumBytes)
    {
        var length = reader.U16();
        if (length > maximumBytes) throw new InvalidDataException("聊天文字过长。");
        try { return StrictUtf8.GetString(reader.Raw(length)); }
        catch (DecoderFallbackException) { throw new InvalidDataException("聊天编码无效。"); }
    }

    public static byte[] Public(byte channel, string sender, string text, bool zone)
    {
        var writer = new PacketWriter(52641).Byte(channel).String(sender).String(text);
        if (zone) writer.U32(0).Byte(0).U32(0);
        return writer.U32(0).U32(0).Build();
    }

    // Local plain presentation choice0; incoming/outgoing comes from names, not this byte.
    public static byte[] Whisper(string sender, string target, string text) =>
        new PacketWriter(6340).String(sender).String(target).String(text).U32(0).Byte(0).Build();
}
