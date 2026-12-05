using Impact.Map.Runtime;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Protocol;

namespace Impact.Server.Hosting;

internal static class GameGmLiveBusiness
{
    internal static CharacterAssetMutation<MapAssetView> Plan(CharacterAssetMutationContext context,
        Character character, LocalGmCommand command, MapGameBusinessRequest source, PlayerRevivePoint? canonicalRevive = null)
    {
        LocalGmCommandParser.Validate(command);
        var owner = source.Binding.Owner.Key;
        var facts = source.Facts;
        if (command.CharacterId != character.Id || character.Id != owner.CharacterId || character.AccountId != owner.AccountId
            || source.Binding.Actor.ActorId == 0 || facts.CurrentHp > facts.MaxHp || facts.MaxHp == 0)
            throw new LocalGmException("The GM source does not own the exact current Map character.");
        MapGameSceneChange? change = null;
        uint hp = facts.CurrentHp; bool god = facts.GodMode;
        CharacterAssetMutation<MapAssetView>? revived = null;
        if (command.Command is "hp" or "hppct" or "damage" or "heal" or "kill")
        {
            hp = LocalGmHealthMath.Calculate(command.Command, command.Value, facts.CurrentHp, facts.MaxHp, facts.GodMode);
            change = new() { CurrentHp = hp };
        }
        else if (command.Command == "god")
        { god = command.Value is { } value ? value == 1 : !facts.GodMode; change = new() { GodMode = god }; }
        else if (command.Command == "team")
            change = new() { Capabilities = new() { Gm = command } };
        else if (command.Command == "revive")
        {
            var death = facts.PlayerDeath;
            var point = canonicalRevive;
            if (facts.CurrentHp != 0 || death is null || death.ActorId != source.Binding.Actor.ActorId
                || death.Sequence <= 0 || point is null || facts.CapturedUtcMs <= 0)
                throw new LocalGmException("Nearby revive requires the original reserved dead actor and canonical safe point.");
            var proposal = CharacterAssetCoordinator.PlanFixedReviveMemory(context, facts.Level,
                facts.CommittedMaxHp, point, source.Binding.Actor.Scene.InstanceId, facts.CapturedUtcMs);
            hp = 1;
            change = new()
            {
                Recovery = proposal.Recovery, ItemBuffs = [],
                Capabilities = new() { Gm = command, GmRevive = new(point, death, 1) }
            };
            revived = GameEquipmentItemBusiness.MapMutation(context, proposal, [], change);
        }
        else if (command.Command is "spawn" or "killtarget")
        {
            if (facts.CurrentHp == 0) throw new LocalGmException("The character is dead; use revive first.");
            if (command.Command == "killtarget" && (facts.GmTargetActorId == 0 || facts.GmTargetIncarnation == Guid.Empty
                || command.Value is { } value && value != facts.GmTargetActorId))
                throw new LocalGmException("The original selected visible monster incarnation is missing.");
            change = new() { Capabilities = new() { Gm = command,
                GmTargetActorId = facts.GmTargetActorId, GmTargetIncarnation = facts.GmTargetIncarnation } };
        }
        else if (command.Command != "status") throw new LocalGmException("This GM request requires a different qualified business planner.", 400);
        var position = command.Command == "revive" ? canonicalRevive!.Position : facts.Position;
        byte[][] frames = command.Command == "team"
            ? [GmChatPackets.Reply($"[GM] team 成功：队伍 {command.Value}（0为离队）。")]
            : [GmChatPackets.Reply(FormattableString.Invariant(
            $"[GM] {command.Command} 成功：生命 {hp}/{facts.MaxHp}，等级 {facts.Level}，经验 {context.State.Profile.Experience}，无敌 {(god ? "开启" : "关闭")}，位置 {source.Binding.Actor.Scene.MapKey} ({position.X:F1},{position.Y:F1})"))];
        if (revived is not null) return revived with { Result = revived.Result with { BusinessFrames = frames } };
        var view = MapAssetProjection.CreateView(context.State.Profile, context.State.Inventory,
            context.State.LocalSequence) with { BusinessFrames = frames, SceneChange = change };
        return new(context.State.Inventory, context.State.Profile, view) { Changed = false };
    }
}
