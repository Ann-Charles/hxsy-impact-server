using System.Globalization;
using Impact.Server.Domain;

namespace Impact.Server.Hosting;

// Fixed GM values are shared with Map; this vocabulary carries no session,
// connection, callback, SQL transaction or capability supplied by the client.
public sealed record LocalGmCommand(string Command, long? Value = null, long? CharacterId = null, int Count = 1);
public sealed record LocalGmState(long CharacterId, string Name, bool Ready, uint Hp, uint MaxHp,
    ushort Level, string Scene, float X, float Y, string? Model = null, ulong Experience = 0, bool GodMode = false);
public sealed record LocalGmResult(string Status, LocalGmState Character, uint? BeforeHp = null, IReadOnlyList<uint>? ActorIds = null);
public sealed class LocalGmException(string message, int statusCode = 409) : Exception(message)
{ public int StatusCode { get; } = statusCode; }

public static class LocalGmCommandParser
{
    public static LocalGmCommand Parse(string[] words, long characterId)
    {
        if (words.Length is < 2 or > 4) throw new LocalGmException("用 /gm help 查看用法。", 400);
        var command = words[1].ToLowerInvariant();
        if (words.Length == 4 && command != "spawn") throw new LocalGmException("参数过多。", 400);
        long? value = null;
        if (words.Length >= 3)
        {
            if (command == "god" && words[2].Equals("on", StringComparison.OrdinalIgnoreCase)) value = 1;
            else if (command == "god" && words[2].Equals("off", StringComparison.OrdinalIgnoreCase)) value = 0;
            else if (command == "killtarget" && words[2].StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            {
                if (!uint.TryParse(words[2][2..], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var actor))
                    throw new LocalGmException("目标ID必须是uint32整数。", 400);
                value = actor;
            }
            else if (long.TryParse(words[2], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number)) value = number;
            else throw new LocalGmException("数值必须是整数。", 400);
        }
        var count = 1;
        if (words.Length == 4 && !int.TryParse(words[3], NumberStyles.None, CultureInfo.InvariantCulture, out count))
            throw new LocalGmException("召唤数量必须是1..20。", 400);
        var result = new LocalGmCommand(command, value, characterId, count); Validate(result); return result;
    }

    public static void Validate(LocalGmCommand request)
    {
        if (request.CharacterId is <= 0) throw new LocalGmException("characterId must be positive.", 400);
        if (request.Count is < 1 or > 20 || request.Command != "spawn" && request.Count != 1)
            throw new LocalGmException("Only spawn accepts count 1..20.", 400);
        var valid = request.Command switch
        {
            "exp" or "expert-exp" => request.Value is > 0,
            "level" => request.Value is >= 1 and <= 100,
            "subclass" => request.Value is 0 || request.Value is > 0 and <= 0x100000 && CharacterClassRules.IsClassMask((uint)request.Value.Value),
            "spawn" => request.Value is > 0 and <= ushort.MaxValue,
            "map" => request.Value is > 0 and <= ushort.MaxValue,
            "team" => request.Value is >= 0,
            "killtarget" => request.Value is null or > 0 and <= uint.MaxValue,
            "hp" => request.Value is >= 0 and <= uint.MaxValue,
            "hppct" => request.Value is >= 0 and <= 100,
            "damage" => request.Value is > 0,
            "god" => request.Value is null or 0 or 1,
            "status" or "heal" or "kill" or "revive" => request.Value is null,
            _ => false
        };
        if (!valid) throw new LocalGmException("Invalid command or value. Use /gm help.", 400);
    }
}
