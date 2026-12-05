using Impact.Server.Domain;
using Impact.Server.Domain.Quests;

namespace Impact.Server.Persistence;

public sealed record ItemTargetToolResult(InventorySnapshot Before, InventorySnapshot After,
    CharacterInitialProfile Profile, TargetToolDefinition Definition, QuestEventCommit QuestCredit,
    IReadOnlyList<SceneScreenMessage> Messages);

public sealed partial class ItemUseStore
{
    public TargetToolDefinition? TargetTool(uint id) => plans?.Invoke(id, ItemUseRequestKind.Normal).TargetTool;

    private ItemTargetToolResult UseTargetTool(long account, long character, InventorySlot source,
        uint id, long now, ToolTargetAuthority authority, NativeQuestStore quests)
    {
        var definition = TargetTool(id) ?? throw new ItemUseOperationException(ItemUseError.UnsupportedDefinition);
        if (authority.Incarnation == Guid.Empty || authority.Target.Kind != SceneActorKind.Biology
            || !authority.Target.IsAlive || !authority.Player.IsAlive || authority.Player.ActorId != character
            || definition.Checks.Any(c => authority.Target.BiologyId < c.Minimum || authority.Target.BiologyId > c.Maximum)
            || definition.Events.Any(e => e.SceneKey != authority.SceneKey)) Reject(ItemUseError.InvalidTarget);
        using var db = BusinessDatabase.OpenForCharacter(databasePath, character); using var tx = db.BeginTransaction(deferred: false);
        BusinessDatabase.RequireOwner(db, tx, account, character);
        var before = InventoryStore.ReadSnapshot(db, tx, character);
        var container = before.Containers.SingleOrDefault(c => c.Id == source.ContainerId)
            ?? throw new ItemUseOperationException(ItemUseError.UnknownContainer);
        if (container.Kind != InventoryContainerKind.Bag) Reject(ItemUseError.NotBag);
        if (source.Slot >= container.Capacity) Reject(ItemUseError.InvalidSlot);
        var item = before.Items.SingleOrDefault(i => i.ContainerId == source.ContainerId && i.Slot == source.Slot)
            ?? throw new ItemUseOperationException(ItemUseError.EmptySource);
        if (item.TemplateId != id) Reject(ItemUseError.TemplateMismatch);
        var itemDefinition = inventory.GetDefinition(id) ?? throw new ItemUseOperationException(ItemUseError.UnsupportedDefinition);
        if (itemDefinition.WireUsesDurability || item.Quantity < 1 || item.Quantity > itemDefinition.MaxStack)
            Reject(ItemUseError.MalformedDefinition);
        var profile = ReadProfile(db, tx, character) with { CurrentHp = authority.Player.CurrentHp };
        if (profile.Level < definition.RequiredLevel || profile.Level < itemDefinition.RequiredLevel
            || definition.MaximumLevel > 0 && profile.Level > definition.MaximumLevel
            || !ClassAllowed(profile.ClassMask, definition.ClassMask)
            || !ClassAllowed(profile.ClassMask, itemDefinition.ClassMask)) Reject(ItemUseError.RequirementNotMet);
        using (var cooldown = Command(db, tx, character,
            "SELECT ready_utc_ms FROM character_item_cooldowns WHERE character_id=@character AND cooldown_group=@group;"))
        {
            cooldown.Parameters.AddWithValue("@group", (long)definition.CooldownKey);
            if (cooldown.ExecuteScalar() is long ready && now < ready) Reject(ItemUseError.Cooldown);
        }
        var readyAt = checked(now + definition.CooldownMilliseconds);
        // False event conditions skip that event, not the later removal/credit.
        var messages = new List<SceneScreenMessage>();
        var context = new SceneEventExecutionContext(authority.SceneKey, SceneEventCapabilities.PlayerCondition | SceneEventCapabilities.ScreenMessage,
            c => Condition(db, tx, character, profile, (ScenePlayerEventCondition)c),
            a => { messages.Add((SceneScreenMessage)a); return true; });
        foreach (var itemEvent in definition.Events) SceneEventExecutor.Execute(itemEvent, context);
        if (definition.Consumption == ItemUseConsumption.ConsumeOne)
            InventoryConsumptionStore.ConsumeInstance(db, tx, character, item, 1);
        var credit = quests.RecordEvent(db, tx, account, character,
            new(QuestObjectiveEventKind.MonsterKilled, authority.Incarnation, authority.Target.BiologyId));
        if (credit.Duplicate) Reject(ItemUseError.DuplicateTarget);
        if (definition.CooldownMilliseconds > 0)
        {
            using var save = Command(db, tx, character, """
                INSERT INTO character_item_cooldowns(character_id,cooldown_group,ready_utc_ms)
                VALUES(@character,@group,@ready)
                ON CONFLICT(character_id,cooldown_group) DO UPDATE SET ready_utc_ms=excluded.ready_utc_ms;
                """);
            save.Parameters.AddWithValue("@group", (long)definition.CooldownKey);
            save.Parameters.AddWithValue("@ready", readyAt); save.ExecuteNonQuery();
        }
        var after = InventoryStore.ReadSnapshot(db, tx, character);
        if (credit.Progress.Count != 0)
            credit = credit with { ClientSnapshot = quests.ReadClientSnapshot(db, tx, character, profile, after) };
        var result = new ItemTargetToolResult(before, after, profile, definition, credit, messages.AsReadOnly());
        tx.Commit(); return result;
    }

    private static bool Condition(BusinessConnection db, BusinessTransaction tx, long character,
        CharacterInitialProfile profile, ScenePlayerEventCondition condition)
    {
        if (condition.Macro == "Event_If_Level")
            return SceneEventExecutor.Compare(profile.Level, condition.Second, condition.First);
        if (condition.Macro == "Event_If_Gender")
        {
            using var appearance = Command(db, tx, character, "SELECT appearance FROM characters WHERE id=@character;");
            return CharacterBodyType.TryEventSelector(condition.First, out var body)
                && appearance.ExecuteScalar() is byte[] appearanceBytes && CharacterBodyType.Read(appearanceBytes) == body;
        }
        using var read = Command(db, tx, character,
            "SELECT status FROM character_quests WHERE character_id=@character AND mission_id=@mission;");
        read.Parameters.AddWithValue("@mission", (long)condition.Second);
        var state = read.ExecuteScalar() is long value ? (QuestStatus?)value : null;
        return condition.First switch
        {
            26 => state is QuestStatus.Active or QuestStatus.Ready,
            27 => state == QuestStatus.Completed,
            28 => state != QuestStatus.Completed,
            _ => throw new InvalidDataException("Unqualified scene condition.")
        };
    }
}
