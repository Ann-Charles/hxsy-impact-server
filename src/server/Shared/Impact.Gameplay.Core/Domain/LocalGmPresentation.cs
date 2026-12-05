using Impact.Server.Protocol;

namespace Impact.Server.Hosting;

public sealed record LocalGmPresentation(long CharacterId, string Kind, int? EffectId = null,
    int? ActionId = null, string? SoundStem = null, int? Seconds = null, string? Model = null);
public sealed record LocalGmPresentationResult(string Status, long CharacterId, uint ActorId,
    string Message, string? Model = null, string? Kf = null, int? SequenceId = null);

public static class LocalGmPresentationValidation
{
    public static void Validate(LocalGmPresentation request)
    {
        if (request.CharacterId <= 0) throw new LocalGmException("请选择在线角色。", 400);
        if (request.Model is not null && (request.Kind != "action" || request.Model is not
            ("char/g.kfm" or "char/b.kfm" or "char/l.kfm" or "char/s.kfm")))
            throw new LocalGmException("角色模型参数无效。", 400);
        var valid = request.Kind switch
        {
            "effect" => request.EffectId is > 0 && request.ActionId is null && request.SoundStem is null
                && (request.Seconds is null or >= 1 and <= 30),
            "action" => request.EffectId is > 0 && request.ActionId is > 0 and <= 0x7FFFFF
                && request.SoundStem is null && (request.Seconds is null or >= 1 and <= 30),
            "sound" => request.EffectId is null && request.ActionId is null && request.Seconds is null
                && request.SoundStem is not null && GmPresentationPackets.IsSoundStem(request.SoundStem),
            "soundstop" => request.EffectId is null && request.ActionId is null && request.Seconds is null
                && request.SoundStem is null,
            _ => false
        };
        if (!valid) throw new LocalGmException("表现参数无效：光效需正数ID和1-30秒；动作还需当前模型动作ID；声音需不含路径的资源名。", 400);
    }
}
