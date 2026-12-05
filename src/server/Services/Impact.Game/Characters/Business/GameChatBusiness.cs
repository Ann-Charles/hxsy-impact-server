using Impact.Server.Protocol;

namespace Impact.Server.Hosting;

internal static class GameChatBusiness
{
    internal static bool Handles(ushort message) => message is PlayerChatPackets.TextRequest
        or PlayerChatPackets.PositionRequest or GmChatPackets.RequestMessage;
    internal static PlayerChatRequest ParseChat(ushort message, PacketReader reader) => PlayerChatPackets.Parse(message, reader);

    internal static string[] ReadGmWords(PacketReader reader)
    {
        var text = reader.String(); reader.End();
        if (text.Length > 512 || text.Any(char.IsControl)) throw new LocalGmException("命令过长或包含控制字符。", 400);
        var words = text.Trim().TrimStart('/').Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0 || !words[0].Equals("gm", StringComparison.OrdinalIgnoreCase))
            throw new LocalGmException("测试命令请输入 /gm help", 400);
        return words;
    }

    internal static bool IsHelp(string[] words) => words.Length == 1
        || words.Length == 2 && words[1].Equals("help", StringComparison.OrdinalIgnoreCase);
    internal static byte[][] HelpFrames() =>
    [
        GmChatPackets.Reply("[GM] /gm hp 数量；/gm hppct 0..100；/gm damage 数量；/gm heal；/gm kill；/gm revive；/gm status。"),
        GmChatPackets.Reply("[GM] /gm god [on/off]：切换/开启/关闭无敌；/gm exp 数量；/gm level 1..100；/gm subclass 职业位图（0清除）。"),
        GmChatPackets.Reply("[GM] /gm expert-exp 正整数：仅增加当前主职业所选分支的专精经验；需存活且不在战斗中。"),
        GmChatPackets.Reply("[GM] /gm spawn 怪物资料ID [数量1..20]；/gm killtarget [场景目标ID]；/gm team 队伍ID（0离队）。")
    ];
}
