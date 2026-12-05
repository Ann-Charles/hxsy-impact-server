using Impact.Server.Persistence;
using Impact.Server.Protocol;
using Impact.Server.Domain;
using Impact.Server.Runtime;

namespace Impact.Server.Hosting;

public sealed partial class ZoneSession
{
    public long CharacterId => character.Id;

    // Administrative status observes already published memory. It never drains
    // assets/rewards, advances scene simulation or enters a session write gate.
    internal bool TryReadGmState(out LocalGmState? state)
    {
        state = null;
        if (disposed || closing) return false;
        var identity = Volatile.Read(ref character);
        var publishedProfile = Volatile.Read(ref combatProfile);
        if (!sharedScene.TryReadGmPlayer(sceneLease, out var actor) || disposed || closing) return false;
        state = new(identity.Id, identity.Name, migrationSent, actor!.CurrentHp,
            actor.MaxHp, actor.Level, sharedScene.Key.MapId, actor.Position.X, actor.Position.Y,
            GmPlayerModelPath(identity), publishedProfile.Experience, actor.GmGodMode);
        return true;
    }

    private LocalGmResult ReadGmStatus(LocalGmCommand request)
    {
        if (request.CharacterId is { } id && id != character.Id || !TryReadGmState(out var state))
            throw new LocalGmException("The selected Zone is closing or no longer owns the scene.");
        return new("ok", state!);
    }

    private static bool IsMemoryGmCommand(string command) => command is
        "status" or "help" or "hp" or "hppct" or "damage" or "heal" or "kill" or "god" or "revive";

    // Classification uses a fork, preserving the original wire reader for the
    // chat handler. These commands cannot be delayed by an asset/reward flush.
    private static string? ReadMemoryGmCommand(ushort message, PacketReader reader)
    {
        if (message != GmChatPackets.RequestMessage) return null;
        var probe = reader.Fork();
        var text = probe.String(); probe.End();
        var words = text.Trim().TrimStart('/').Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0 || !words[0].Equals("gm", StringComparison.OrdinalIgnoreCase)) return null;
        var command = words.Length == 1 ? "help" : words[1].ToLowerInvariant();
        return IsMemoryGmCommand(command) || command is "exp" or "level" ? command : null;
    }

    private bool IsMemoryHealthRequest(ushort message, PacketReader reader) =>
        message == PlayerRevivePackets.RequestMessage && progress.DatabasePath.Assets is not null
        || ReadMemoryGmCommand(message, reader) is { } command && command is not ("exp" or "level");

    private bool IsMemoryReviveRequest(ushort message, PacketReader reader) =>
        progress.DatabasePath.Assets is not null
        && (message == PlayerRevivePackets.RequestMessage || ReadMemoryGmCommand(message, reader) == "revive");

    public Task<LocalGmResult> ExecuteGmAsync(LocalGmCommand request, IGameConnection connection,
        CancellationToken cancellationToken)
    {
        LocalGmCommands.Validate(request);
        if (request.Command == "status") return Task.FromResult(ReadGmStatus(request));
        var sceneOnly = IsMemoryGmCommand(request.Command) && request.Command != "revive";
        var memoryGrowth = progress.DatabasePath.Assets is not null && request.Command is "exp" or "level";
        return RunRoleOperationAsync("gm-command", () => sceneOnly
                ? ExecuteGmCoreAsync(request, connection, cancellationToken)
                : ExecuteGmScheduledAsync(request, connection, cancellationToken),
            cancellationToken, storageLane: !IsMemoryGmCommand(request.Command) && !memoryGrowth,
            access: sceneOnly ? CharacterCommandAccess.Combat(false)
                : memoryGrowth ? CharacterCommandAccess.AssetAndProfile : CharacterCommandAccess.Legacy,
            requestValue: request);
    }

    private async Task<LocalGmResult> ExecuteGmScheduledAsync(LocalGmCommand request, IGameConnection connection,
        CancellationToken cancellationToken)
    {
        LocalGmCommands.Validate(request);
        cancellationToken.ThrowIfCancellationRequested();
        if (request.Command == "status") return ReadGmStatus(request);
        var memoryOnly = IsMemoryGmCommand(request.Command)
            || progress.DatabasePath.Assets is not null && request.Command is "exp" or "level";
        if (request.Command == "revive" && progress.DatabasePath.Assets is { } assets && !closing && !disposed)
            await assets.ReadAsync(character.AccountId, character.Id, cancellationToken);
        if (memoryOnly) await operationGate.WaitAsync(cancellationToken);
        else await EnterAssetOperationAsync(cancellationToken);
        try
        {
            if (!memoryOnly) await CreditMonsterDeathsAsync(connection, cancellationToken, admitNew: false);
            return await ExecuteGmCoreAsync(request, connection, cancellationToken);
        }
        finally { operationGate.Release(); }
    }

    // Chat dispatch already owns operationGate; do not acquire it a second time.
    private async Task<LocalGmResult> ExecuteGmCoreAsync(LocalGmCommand request, IGameConnection connection,
        CancellationToken cancellationToken)
    {
        if (request.Command == "status") return ReadGmStatus(request);
        if (disposed || closing || request.CharacterId is { } id && id != character.Id
            || !sharedScene.TrySnapshot(sceneLease, out var current))
            throw new LocalGmException("The selected Zone is closing or no longer owns the scene.");
        LocalGmState State() => new(character.Id, character.Name, migrationSent, current.Player.CurrentHp,
            current.Player.MaxHp, current.Player.Level, sharedScene.Key.MapId,
            current.Player.Position.X, current.Player.Position.Y, GmPlayerModelPath(), profile.Experience, current.Player.GmGodMode);
        if (!migrationSent) throw new LocalGmException("Character scene initialization is incomplete.");
        if (request.Command == "god")
        {
            if (!sharedScene.TrySetPlayerGodMode(sceneLease, request.Value is { } enabled ? enabled == 1 : null, out var godMode)
                || !sharedScene.TrySnapshot(sceneLease, out current))
                throw new LocalGmException("Scene ownership changed before the command.");
            Log($"GM committed: command=god, enabled={godMode}");
            return new("ok", State());
        }
        var before = current.Player.CurrentHp;
        if (request.Command == "subclass")
        {
            try
            {
                profile = progress.SetSecondaryClass(character, checked((uint)request.Value!.Value), inventory);
            }
            catch (Exception error) when (error is InventoryOperationException or InvalidDataException)
            {
                throw new LocalGmException("副职业修改被拒绝，请先卸下依赖旧副职业的装备。" + error.Message, 400);
            }
            Log($"GM committed: command=subclass, primary={profile.ClassMask}, secondary={profile.SecondaryClassMask}");
            await connection.SendAsync(WeaponClassPackets.Qualification(sceneLease.ActorId, profile.EffectiveCharacterStateFlags), cancellationToken);
            await connection.SendAsync(WeaponClassPackets.SecondaryChanged(checked((uint)character.Id),
                profile.ClassMask, profile.SecondaryClassMask), cancellationToken);
            await RefreshWeaponAttributesAsync(connection, cancellationToken);
            await SynchronizeWeaponClassSkillsAsync(connection, cancellationToken);
            if (!sharedScene.TrySnapshot(sceneLease, out current)) throw new LocalGmException("Zone closed after the secondary class commit.");
            return new("ok", State(), before);
        }
        if (request.Command == "revive")
        {
            if (before != 0 || reviveServices is null)
                throw new LocalGmException("Nearby revive requires a dead character and configured revive services.");
            await RevivePlayerAsync(PlayerRevivePackets.NearbyMode, connection, cancellationToken);
            if (!sharedScene.TrySnapshot(sceneLease, out current) || !current.Player.IsAlive)
                throw new LocalGmException("Nearby revive was refused; see the server log.");
            Log($"GM committed: command=revive, hp={before}->{current.Player.CurrentHp}/{current.Player.MaxHp}");
            return new("ok", State(), before);
        }
        if (before == 0) throw new LocalGmException("The character is dead; use revive before changing HP.");
        if (request.Command is "exp" or "level" or "spawn" or "killtarget")
        {
            var actorIds = await ExecuteGmGameplayAsync(request, connection, cancellationToken);
            if (!sharedScene.TrySnapshot(sceneLease, out current)) throw new LocalGmException("Zone closed after the GM commit.");
            return new("ok", State(), before, actorIds);
        }
        if (!sharedScene.TryChangePlayerHealth(sceneLease, actor =>
        {
            return LocalGmHealthMath.Calculate(request.Command, request.Value, actor.CurrentHp, actor.MaxHp, actor.GmGodMode);
        }, out var change)) throw new LocalGmException("Scene ownership changed before the command.");
        UpdatePublishedProfile(current => current with { CurrentHp = change!.AfterHp, MaxHp = change.MaxHp });
        Log($"GM committed: command={request.Command}, value={request.Value}, hp={change.BeforeHp}->{profile.CurrentHp}/{profile.MaxHp}");
        if (scene is not null) await scene.RefreshAsync(connection, cancellationToken);
        if (!sharedScene.TrySnapshot(sceneLease, out current)) throw new LocalGmException("Zone closed after the GM commit.");
        return new("ok", State(), change.BeforeHp);
    }

    private async Task HandleGmTextAsync(PacketReader reader, IGameConnection connection, CancellationToken token)
    {
        try
        {
            var text = reader.String();
            reader.End();
            if (text.Length > 512 || text.Any(char.IsControl))
                throw new LocalGmException("命令过长或包含控制字符。", 400);
            // .58 ChatWnd strips the leading slash before C62137 serialization.
            var words = text.Trim().TrimStart('/').Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (words.Length == 0 || !words[0].Equals("gm", StringComparison.OrdinalIgnoreCase))
            {
                await connection.SendAsync(GmChatPackets.Reply("[GM] 测试命令请输入 /gm help"), token);
                return;
            }
            if (words.Length == 1 || words.Length == 2 && words[1].Equals("help", StringComparison.OrdinalIgnoreCase))
            {
                await connection.SendAsync(GmChatPackets.Reply("[GM] /gm hp 100 设置生命；/gm hppct 20 设置20%；/gm heal 满血；/gm damage 50 扣血"), token);
                await connection.SendAsync(GmChatPackets.Reply("[GM] /gm kill 死亡；/gm revive 附近复活(1HP)；/gm status 当前状态。生命命令作用于自己。"), token);
                await connection.SendAsync(GmChatPackets.Reply("[GM] /gm god 切换无敌；/gm god on 开启；/gm god off 关闭。重登后关闭；kill仍可主动死亡。"), token);
                await connection.SendAsync(GmChatPackets.Reply("[GM] /gm map 地图ID：切换本地测试地图，返回选人后重新进入同一角色。"), token);
                await connection.SendAsync(GmChatPackets.Reply("[GM] /gm effect 光效ID [秒数]；/gm sound 声音资源名；/gm soundstop 停止GM声音。"), token);
                await connection.SendAsync(GmChatPackets.Reply("[GM] /gm actions [页码]；/gm action 动作ID 光效ID [秒数]（原生消息同时播放光效）。"), token);
                await connection.SendAsync(GmChatPackets.Reply("[GM] /gm exp 数量 获得经验；/gm level 1..100 调等级、清经验并满血。"), token);
                await connection.SendAsync(GmChatPackets.Reply("[GM] /gm subclass 职业位图 设置副职业（1、2、4…1048576），0清除；先卸下依赖旧副职业的装备。"), token);
                await connection.SendAsync(GmChatPackets.Reply("[GM] /gm spawn 怪物资料ID [数量1..20]；/gm killtarget [场景目标ID] 杀选中的怪物。"), token);
                return;
            }
            if (await HandleGmPresentationAsync(words, connection, token)) return;
            if (words.Length >= 2 && words[1].Equals("map", StringComparison.OrdinalIgnoreCase))
            {
                if (words.Length != 3 || !ushort.TryParse(words[2], System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture, out var mapId) || mapId == 0)
                    throw new LocalGmException("用法：/gm map 地图ID（原始C_Node编号）。", 400);
                await RequestMapTravelAsync(mapId, connection, token);
                return;
            }
            var request = ParseGmCommand(words, character.Id);
            var result = await ExecuteGmCoreAsync(request, connection, token);
            var state = result.Character;
            if (result.ActorIds is { Count: > 0 } ids)
                await connection.SendAsync(GmChatPackets.Reply("[GM] 场景目标ID：" + string.Join(", ", ids.Select(id => $"0x{id:X8}"))), token);
            await connection.SendAsync(GmChatPackets.Reply(FormattableString.Invariant(
                $"[GM] {request.Command} 成功：生命 {state.Hp}/{state.MaxHp}，等级 {state.Level}，经验 {state.Experience}，无敌 {(state.GodMode ? "开启" : "关闭")}，位置 {state.Scene} ({state.X:F1},{state.Y:F1})")), token);
        }
        catch (LocalGmException error)
        {
            await connection.SendAsync(GmChatPackets.Reply("[GM] 操作失败：" + error.Message), token);
        }
        catch (Exception error) when (Impact.Server.Persistence.StorageFailure.IsDatabase(error) || error is InvalidDataException or System.Text.Json.JsonException)
        {
            Log($"GM chat refused: {error.GetType().Name}; {error.Message}");
            await connection.SendAsync(GmChatPackets.Reply("[GM] 命令格式或角色状态不一致，未完成操作；请查看服务日志。"), token);
        }
    }

    private async Task RequestMapTravelAsync(ushort mapId, IGameConnection connection, CancellationToken token)
    {
        if (locationStore is null || sceneRegistry is null)
            throw new LocalGmException("当前运行服未配置通用地图入口。", 503);
        if (disposed || closing || !migrationSent || !sharedScene.TryGetPlayerMenuExitState(sceneLease, out var state)
            || !state.IsAlive || state.InCombat)
            throw new LocalGmException("角色必须完成入场、存活并脱离战斗后才能切换地图。");
        var destination = sceneRegistry.Get(mapId);
        if (destination.LandingPoint is not { } point)
            throw new LocalGmException($"地图{mapId}/{destination.Definition.World.Key.MapId}缺少合格资料入口坐标，未切换。");
        // A first load can take time while the shared combat timer continues.
        if (!sharedScene.TryGetPlayerMenuExitState(sceneLease, out state) || !state.IsAlive || state.InCombat)
            throw new LocalGmException("加载地图期间角色进入战斗或死亡，未切换。");
        var saved = new CharacterLocation(mapId, destination.Definition.World.Key.MapId,
            destination.Definition.World.Key.InstanceId, point, ServerNow());
        if (!locationStore.Save(character.AccountId, character.Id, saved))
            throw new LocalGmException("地图位置提交被较新记录拒绝，未切换。");
        // Commit before publication; disposal and late movement must never put
        // the old map back. The issuing World gate owns detach/reselection.
        preserveUnavailableLocation = true;
        pendingMapClientId = mapId;
        pendingMenuExitAt = null;
        sessionExitRequested = true;
        closing = true;
        Log($"local map travel committed: map={mapId}, scene={saved.SceneKey}, x={point.X}, y={point.Y}");
        await connection.SendAsync(GmChatPackets.Reply($"[GM] 地图{mapId}已准备，返回选人后重新进入同一角色。"), token);
    }
}
