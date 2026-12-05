using System.Buffers.Binary;
using System.Globalization;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

namespace Impact.Server.Hosting;

internal sealed record GameGmPresentationPlan(byte[][] Frames, LocalGmPresentationResult Result);

internal static class GameGmPresentationBusiness
{
    internal static bool Handles(string[] words) => words.Length > 1
        && words[1].ToLowerInvariant() is "effect" or "action" or "actions" or "sound" or "soundstop";

    internal static byte[][] PrepareChat(string[] words, Character character, uint actor, ClientModelActionCatalog? catalog)
    {
        var command = words[1].ToLowerInvariant();
        if (command == "actions")
        {
            if (words.Length > 3) throw new LocalGmException("用法：/gm actions [页码]。", 400);
            var page = words.Length == 3 ? Positive(words[2], "页码") : 1;
            var model = Model(character, catalog);
            var entries = model.Actions.OrderBy(item => item.ActionId).ToArray();
            const int size = 8;
            var pages = Math.Max(1, (entries.Length + size - 1) / size);
            if (page > pages) throw new LocalGmException($"动作列表共{pages}页。", 400);
            return [GmChatPackets.Reply($"[GM] {model.Source.VirtualPath}：{entries.Length}个动作，第{page}/{pages}页；/gm action 动作ID 光效ID"),
                .. entries.Skip((page - 1) * size).Take(size).Select(item =>
                    GmChatPackets.Reply($"[GM] {item.ActionId}：{item.KfPath}（序列{item.SequenceId}）"))];
        }
        var plan = Prepare(Parse(words, character.Id), character, actor, catalog);
        return [.. plan.Frames, GmChatPackets.Reply("[GM] " + plan.Result.Message)];
    }

    internal static LocalGmPresentation Parse(string[] words, long character)
    {
        var command = words[1].ToLowerInvariant();
        LocalGmPresentation result;
        if (command is "effect" or "action")
        {
            var action = command == "action"; var minimum = action ? 4 : 3;
            if (words.Length < minimum || words.Length > minimum + 1)
                throw new LocalGmException(action ? "用法：/gm action 动作ID 光效ID [秒数1-30]" : "用法：/gm effect 光效ID [秒数1-30]", 400);
            result = new(character, command, Positive(words[action ? 3 : 2], "光效ID"),
                action ? Positive(words[2], "动作ID") : null, Seconds: words.Length > minimum ? Positive(words[^1], "秒数") : 3);
        }
        else if (command == "sound")
        {
            if (words.Length != 3) throw new LocalGmException("用法：/gm sound 声音资源名。", 400);
            result = new(character, command, SoundStem: words[2].EndsWith(".ogg", StringComparison.OrdinalIgnoreCase) ? words[2][..^4] : words[2]);
        }
        else
        {
            if (words.Length != 2) throw new LocalGmException("此命令不接收参数。", 400);
            result = new(character, command);
        }
        LocalGmPresentationValidation.Validate(result); return result;
    }

    // Both the old thin composition and modern Game freeze exactly these frames.
    // Actual live/out-of-combat eligibility remains the owning Map's admission.
    internal static GameGmPresentationPlan Prepare(LocalGmPresentation request, Character character,
        uint actor, ClientModelActionCatalog? catalog)
    {
        LocalGmPresentationValidation.Validate(request);
        if (request.CharacterId != character.Id || actor == 0) throw new LocalGmException("GM表现目标归属不匹配。");
        string message;
        string? modelPath = null, kf = null; int? sequence = null;
        byte[][] frames;
        if (request.Kind is "effect" or "action")
        {
            if (request.Kind == "action")
            {
                var model = Model(character, catalog); modelPath = model.Source.VirtualPath;
                if (request.Model is not null && request.Model != modelPath)
                    throw new LocalGmException($"所选模型与在线角色不符；当前角色使用{modelPath}。", 400);
                var action = model.FindAction(request.ActionId!.Value)
                    ?? throw new LocalGmException($"当前模型{modelPath}没有可发送的动作{request.ActionId}；用 /gm actions 查看。", 400);
                kf = action.KfPath; sequence = action.SequenceId;
            }
            var seconds = request.Seconds ?? 3;
            frames = [GmPresentationPackets.ActorEffect(actor, request.EffectId!.Value, seconds, request.ActionId ?? 0)];
            message = kf is null ? $"光效{request.EffectId}已排入发送队列，持续{seconds}秒；缺失资源可能无表现。"
                : $"动作{request.ActionId}已排入发送队列：{kf}，序列{sequence}；伴随光效{request.EffectId}（{seconds}秒）。";
        }
        else
        {
            frames = request.Kind == "sound" ? [GmPresentationPackets.StopSound(), GmPresentationPackets.Sound(request.SoundStem!)]
                : [GmPresentationPackets.StopSound()];
            message = request.Kind == "sound" ? $"声音{request.SoundStem}.ogg已排入发送队列；缺失资源或客户端静音时可能无声音。"
                : "停止本次GM声音已排入发送队列。";
        }
        return new(frames, new("queued", character.Id, actor, message, modelPath, kf, sequence));
    }

    internal static string? ModelPath(Character character)
    {
        if (character.Appearance.Length != 32) return null;
        var body = (BinaryPrimitives.ReadUInt64LittleEndian(character.Appearance.AsSpan(24, 8)) >> 36) & 3;
        return body switch { 0 => "char/g.kfm", 1 => "char/b.kfm", 2 => "char/l.kfm", _ => "char/s.kfm" };
    }
    private static Impact.Server.Domain.ModelActionDefinition Model(Character character, ClientModelActionCatalog? catalog)
    {
        var path = ModelPath(character);
        if (catalog is null || path is null) throw new LocalGmException("当前运行服未配置角色动作资料。", 503);
        var lookup = catalog.Get(path);
        return lookup.Definition ?? throw new LocalGmException($"当前模型{path}缺少合格动作资料：{lookup.Detail}", 503);
    }
    private static int Positive(string text, string label) => int.TryParse(text, NumberStyles.None,
        CultureInfo.InvariantCulture, out var value) && value > 0 ? value : throw new LocalGmException(label + "必须是正整数。", 400);
}
