using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

namespace Impact.Server.Hosting;

internal sealed record GameGmBusinessResult(byte[][] Frames, bool RestoreLivingHealth)
{
    public CharacterInitialProfile? LiveProfile { get; init; }
    public IReadOnlyDictionary<ushort, ushort> RegisteredSkills { get; init; } = new Dictionary<ushort, ushort>();
}

internal sealed class GameGmBusiness(GmGameplayServices services, ClientSkillCatalog skills,
    InventoryStore inventory, PlayerWeaponResourceStore weapons, ClientWeaponExpertCatalog? expertCatalog = null)
{
    internal static bool IsAssetCommand(LocalGmCommand command) => command.Command is "exp" or "level" or "subclass" or "expert-exp";

    internal CharacterAssetMutation<GameGmBusinessResult> Plan(CharacterAssetMutationContext source,
        Character character, LocalGmCommand command, uint actorId, uint currentHp, float fury,
        IReadOnlyDictionary<ushort, ushort> registeredSkills, bool characterProgressAllowed = false, bool inCombat = false)
    {
        LocalGmCommandParser.Validate(command);
        if (command.CharacterId != character.Id || actorId == 0 || currentHp == 0)
            throw new LocalGmException("当前角色必须在线且存活，目标归属必须匹配。");
        var before = source.State.Profile with { CurrentHp = currentHp };
        var active = new WeaponAttributePercentages(fury, 0, 0, 0, 0, 0);
        if (command.Command == "expert-exp")
            return PlanExpertExperience(source, character, command, before, active, registeredSkills,
                characterProgressAllowed, inCombat);
        CharacterInitialProfile durable, live;
        CharacterExperienceReceipt? receipt = null;
        if (command.Command == "exp")
        {
            var planned = services.Experience.PreviewReward(before, source.State.Inventory,
                checked((ulong)command.Value!.Value), active, runtimeDetached: true);
            durable = planned.Durable; receipt = planned.Receipt; live = receipt.Profile;
        }
        else if (command.Command == "level")
        {
            var planned = services.Experience.PreviewSetLevel(before, source.State.Inventory,
                checked((ushort)command.Value!.Value), active);
            durable = planned.Durable; live = planned.Live;
        }
        else if (command.Command == "subclass")
        {
            var secondary = checked((uint)command.Value!.Value);
            var changed = CharacterProgressStore.PlanSecondaryClassProfile(source.State.Profile, character, secondary);
            inventory.ValidateEquipmentSnapshot(source.State with { Profile = changed });
            var rebuilt = weapons.RecalculateSnapshot(changed, source.State.Inventory, source.State.Inventory,
                active, profile => Math.Min(currentHp, profile.MaxHp));
            durable = rebuilt.PersistentProfile; live = rebuilt.Receipt.Profile;
        }
        else throw new LocalGmException("该GM命令不是角色资产命令。", 400);
        // Online HP remains Map state. A growth proposal updates the durable
        // equipment/level baseline without copying its captured live HP into it.
        durable = durable with { CurrentHp = Math.Min(source.State.Profile.CurrentHp, durable.MaxHp) };
        var abilities = skills.GetLevelAbilities(live, registeredSkills);
        var fresh = abilities.Where(a => !registeredSkills.TryGetValue(a.SkillId, out var value) || value == 0).ToArray();
        var changedAbilities = abilities.Where(a => registeredSkills.TryGetValue(a.SkillId, out var value)
            && value != 0 && value != a.RawValue).ToArray();
        var nextSkills = registeredSkills.ToDictionary();
        foreach (var ability in fresh.Concat(changedAbilities)) nextSkills[ability.SkillId] = ability.RawValue;
        var sink = new GameBusinessFrameCollector();
        if (receipt is not null)
            PlayerProgressPublisher.PublishRewardAsync(sink, actorId, actorId, receipt, live, CancellationToken.None,
                fresh, changedAbilities).GetAwaiter().GetResult();
        else
        {
            if (command.Command == "subclass")
                sink.SendAsync(WeaponClassPackets.SecondaryChanged(checked((uint)character.Id), live.ClassMask,
                    live.SecondaryClassMask), CancellationToken.None).GetAwaiter().GetResult();
            PlayerProgressPublisher.PublishAsync(sink, actorId, actorId, before, live, CancellationToken.None,
                allowLevelDecrease: true, abilities: fresh, updatedAbilities: changedAbilities).GetAwaiter().GetResult();
            if (before.Level == live.Level)
                PlayerDerivedStatsPublisher.PublishAsync(sink, actorId, live, CancellationToken.None).GetAwaiter().GetResult();
        }
        return new(source.State.Inventory, durable, new(sink.Frames, command.Command == "level")
        { LiveProfile = live, RegisteredSkills = nextSkills }) { Changed = durable != source.State.Profile };
    }

    private CharacterAssetMutation<GameGmBusinessResult> PlanExpertExperience(CharacterAssetMutationContext source,
        Character character, LocalGmCommand command, CharacterInitialProfile before, WeaponAttributePercentages active,
        IReadOnlyDictionary<ushort, ushort> registeredSkills, bool characterProgressAllowed, bool inCombat)
    {
        if (!characterProgressAllowed || inCombat)
            throw new LocalGmException("专精经验要求当前角色可进行成长操作且不在战斗中。");
        if (before.ClassMask != character.ClassId)
            throw new InvalidDataException("weapon-expert-xp-main-profession-mismatch");
        var catalog = expertCatalog ?? throw new InvalidDataException("Canonical weapon expert catalog is unavailable.");
        var planned = services.Experience.PreviewWeaponExpertExperience(before, source.State.Inventory,
            checked((ulong)command.Value!.Value), catalog, active);
        // Captured live HP never becomes a durable online-health write.
        var durable = planned.Durable with
        { CurrentHp = Math.Min(source.State.Profile.CurrentHp, planned.Durable.MaxHp) };
        var receipt = planned.Receipt;
        var previous = receipt.Before.WeaponExpert.Weapons[receipt.ClassMask][receipt.Branch];
        var current = receipt.Profile.WeaponExpert.Weapons[receipt.ClassMask][receipt.Branch];
        var sink = new GameBusinessFrameCollector();
        // The shared business refresh prepares the actual expert skill swaps,
        // learned set and complete expert State. No ordinary XP packet/grant.
        PlayerNotificationPublisher.ExperienceAsync(sink, [receipt.Reward], CancellationToken.None).GetAwaiter().GetResult();
        var terminal = receipt.AtCap ? "（已达当前资料终端）" : string.Empty;
        sink.SendAsync(GmChatPackets.Reply(FormattableString.Invariant(
            $"[GM] 专精经验已接受：职业 {receipt.ClassMask}，分支 {receipt.Branch}，等级 {previous.Level}->{current.Level}，余量 {previous.Experience}->{current.Experience}；请求 {receipt.Reward.ExpectedExperience}，实际 {receipt.Reward.CreditedExperience}，舍弃 {receipt.Reward.DiscardedExperience}{terminal}。")),
            CancellationToken.None).GetAwaiter().GetResult();
        return new(source.State.Inventory, durable, new(sink.Frames, false)
        { LiveProfile = receipt.Profile, RegisteredSkills = registeredSkills.ToDictionary() })
        { Changed = durable != source.State.Profile };
    }
}
