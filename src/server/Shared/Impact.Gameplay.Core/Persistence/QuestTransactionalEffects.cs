using System.Globalization;
using Impact.Server.Domain;
using Impact.Server.Domain.Quests;
using Impact.Server.Persistence.ClientData;

namespace Impact.Server.Persistence;

public sealed record QuestItemRewardFactory(Func<uint, string?> Validate, Func<uint, InventoryItem> Create);

// Configure before constructing NativeQuestStore. Every handler uses the supplied transaction;
// it must not send packets, call another Store that opens a transaction, or perform external effects.
public sealed partial class QuestTransactionalEffects
{
    private Func<uint, long, InventoryItem>? itemPrototype;
    private Action<BusinessConnection, BusinessTransaction, long, InventoryItem>? deliverItem;
    internal Func<uint, ItemDefinition?>? MemoryItemDefinition { get; private set; }

    internal void DeliverItem(BusinessConnection db, BusinessTransaction tx, long character, InventoryItem item)
        => (deliverItem ?? throw new InvalidDataException("Quest item delivery backend is not configured."))(db, tx, character, item);

    internal InventoryItem CreateItemPrototype(uint id, long character)
    {
        if (character <= 0) throw new ArgumentOutOfRangeException(nameof(character));
        var effect = new QuestEffect(QuestNativeEffects.GrantItem, [id.ToString(CultureInfo.InvariantCulture), "1"]);
        if (Validate(effect) is { } error) throw new InvalidDataException(error);
        var prototype = itemPrototype?.Invoke(id, character)
            ?? throw new InvalidDataException("Quest item prototype backend is not configured.");
        if (prototype.TemplateId != id || prototype.Quantity != 1) throw new InvalidDataException("Reward factory identity differs.");
        // Catalog factories create unowned templates. Bind them before either
        // memory or SQL delivery so the installed instance and pickup UI share
        // the actual recipient. Never reassign an already-owned foreign item.
        if (prototype.CharacterId != 0 && prototype.CharacterId != character)
            throw new InvalidDataException($"Reward factory owner differs: character_id={character}, prototype_owner={prototype.CharacterId}, client_id={id}.");
        return prototype with { CharacterId = character };
    }
    private readonly Dictionary<string, (Func<QuestEffect, string?> Validate,
        Func<BusinessConnection, BusinessTransaction, long, QuestEffect, ExperienceRewardBreakdown?> Apply)> handlers = new(StringComparer.Ordinal);

    public void Register(string kind, Func<QuestEffect, string?> validate,
        Action<BusinessConnection, BusinessTransaction, long, QuestEffect> apply)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(kind);
        ArgumentNullException.ThrowIfNull(validate);
        ArgumentNullException.ThrowIfNull(apply);
        handlers.Add(kind, (validate, (db, tx, character, effect) =>
        {
            apply(db, tx, character, effect);
            return null;
        }));
    }

    // The growth owner reports the actual credited amount from the SAME transaction.
    // Invocation-local return values avoid cross-character/shared-handler mutable state.
    internal void RegisterExperienceReward(Func<QuestEffect, string?> validate,
        Func<BusinessConnection, BusinessTransaction, long, QuestEffect, ExperienceRewardBreakdown?> apply)
        => handlers.Add(QuestNativeEffects.Experience, (validate, apply));

    public string? Validate(QuestEffect effect) => handlers.TryGetValue(effect.Kind, out var handler)
        ? handler.Validate(effect) : $"Transactional effect is not configured: {effect.Kind}.";

    public void RegisterRevivePoint(ClientResourceCatalog resources)
    {
        Register(QuestNativeEffects.SetRevive, effect =>
        {
            if (effect.Arguments.Count != 2 || !Positive(effect.Arguments[0], ushort.MaxValue)
                || !Positive(effect.Arguments[1], uint.MaxValue)) return "Expected map and revive node IDs.";
            var scene = resources.GetSceneForMap(U(effect.Arguments[0]));
            var node = effect.Arguments[1];
            return scene is not null && resources.GetSceneSection(scene, "position").Any(r => r.ClientKey == node)
                && resources.GetSceneSection(scene, "revive_area").Any(r => r.Fields.Length >= 2 && r.Fields[1] == node)
                ? null : "Revive node is not in the current map's revive-area/position definitions.";
        }, (db, tx, character, effect) =>
        {
            CharacterProfilePersistence.Patch(db, tx, character, new Dictionary<string, object?>
            {
                [nameof(CharacterInitialProfile.QuestRevivePoint)] = new QuestRevivePoint(U(effect.Arguments[0]), U(effect.Arguments[1]))
            });
        });
        RegisterMemory(QuestNativeEffects.SetRevive, (context, effect) => context.Profile = context.Profile with
        { QuestRevivePoint = new QuestRevivePoint(U(effect.Arguments[0]), U(effect.Arguments[1])) });
    }

    public ulong Apply(BusinessConnection connection, BusinessTransaction transaction, long characterId,
        IReadOnlyList<QuestEffect> effects, ICollection<ExperienceRewardBreakdown>? experienceRewards = null)
    {
        foreach (var effect in effects)
            if (Validate(effect) is { } reason) throw new InvalidDataException(reason);
        ulong creditedExperience = 0;
        foreach (var effect in effects)
        {
            var reward = handlers[effect.Kind].Apply(connection, transaction, characterId, effect);
            if (reward is null) continue;
            creditedExperience = checked(creditedExperience + reward.CreditedExperience);
            experienceRewards?.Add(reward);
        }
        return creditedExperience;
    }

    public static QuestTransactionalEffects ForInventoryRewards(InventoryStore inventory, QuestItemRewardFactory? itemFactory = null)
    {
        ArgumentNullException.ThrowIfNull(inventory);
        var result = new QuestTransactionalEffects();
        result.MemoryItemDefinition = inventory.GetDefinition;
        result.Register(QuestNativeEffects.UnlockFeature,
            effect => effect.Arguments.Count == 1 && CharacterFeatures.Known(effect.Arguments[0]) ? null : "Unknown feature reward.",
            (db, tx, character, effect) =>
            {
                var profile = CharacterProfilePersistence.Read(db, tx, character)
                    ?? throw new InvalidDataException("Feature reward requires the owned character profile.");
                var after = CharacterFeatures.Grant(profile, effect.Arguments[0]);
                CharacterProfilePersistence.Patch(db, tx, character, new Dictionary<string, object?>
                { [nameof(CharacterInitialProfile.UnlockedFeatures)] = after.UnlockedFeatures });
            });
        result.Register(QuestNativeEffects.CharacterStateFlag,
            effect => effect.Arguments.Count == 2
                && uint.TryParse(effect.Arguments[0], NumberStyles.None, CultureInfo.InvariantCulture, out var bit) && bit <= 5
                && effect.Arguments[1] is "0" or "1" ? null : "Expected a current character-state bit0..5 and boolean.",
            (db, tx, character, effect) => CharacterProgressStore.SetCharacterStateFlag(db, tx, character,
                checked((int)U(effect.Arguments[0])), effect.Arguments[1] == "1"));
        result.itemPrototype = (id, character) => itemFactory?.Create(id)
            ?? InventoryItemFactory.CreateBase(inventory.GetDefinition(id) ?? throw new InvalidDataException("Reward item disappeared."), character);
        result.deliverItem = (db, tx, character, item) => inventory.AddItems(db, tx, character, item.Quantity, item);
        result.Register(QuestNativeEffects.InitializeObjective, effect => effect.Arguments.Count == 3
            && Positive(effect.Arguments[0], uint.MaxValue)
            && int.TryParse(effect.Arguments[1], NumberStyles.None, CultureInfo.InvariantCulture, out var slot) && slot >= 0
            && Positive(effect.Arguments[2], ushort.MaxValue) ? null : "Malformed derived acceptance objective.",
            (db, tx, character, effect) =>
            {
                using var save = Command(db, tx, character, """
                    INSERT INTO character_quest_objectives(character_id,mission_id,source_slot,count)
                    VALUES(@character,@mission,@slot,@count);
                    """);
                save.Parameters.AddWithValue("@mission", (long)U(effect.Arguments[0]));
                save.Parameters.AddWithValue("@slot", int.Parse(effect.Arguments[1], CultureInfo.InvariantCulture));
                save.Parameters.AddWithValue("@count", (long)U(effect.Arguments[2])); save.ExecuteNonQuery();
            });
        result.Register(QuestNativeEffects.GrantItem, effect =>
        {
            if (!Pair(effect)) return "Expected item and positive quantity <=65535.";
            var id = U(effect.Arguments[0]);
            if (inventory.GetDefinition(id) is not { } definition || definition.Id != id) return "Unknown current item definition.";
            if (itemFactory is not null) return itemFactory.Validate(id);
            // Equipment/quality creation belongs to the existing item module. Do not create a
            // plain weapon with guessed quality fields. A qualified factory can be supplied.
            return definition.MaxStack > 1 && !definition.WireUsesDurability ? null : "A qualified nonstackable item factory is required.";
        }, (db, tx, character, effect) =>
        {
            var id = U(effect.Arguments[0]);
            var prototype = result.CreateItemPrototype(id, character);
            inventory.AddItems(db, tx, character, checked((int)U(effect.Arguments[1])), prototype);
        });
        result.Register(QuestNativeEffects.ConsumeItem, effect => Pair(effect) && inventory.GetDefinition(U(effect.Arguments[0])) is not null
            ? null : "Unknown collection item or malformed quantity.", Consume);
        result.Register(QuestNativeEffects.RecycleItem, effect => Pair(effect) && inventory.GetDefinition(U(effect.Arguments[0])) is not null
            ? null : "Unknown item or invalid recycle limit.", (db, tx, character, effect) => Consume(db, tx, character, effect, upTo: true));
        result.Register(QuestNativeEffects.Gold, effect => effect.Arguments.Count == 1 && Positive(effect.Arguments[0], int.MaxValue)
            ? null : "Expected positive coin1 amount <=int.MaxValue.", GrantGold);
        result.RegisterInventoryMemory(inventory);
        // Experience is intentionally supplied by the growth owner. Missing handlers cause a
        // whole-mission preflight diagnostic BEFORE acceptance or any grant, rather than losing XP.
        return result;
    }

    private static void GrantGold(BusinessConnection db, BusinessTransaction tx, long character, QuestEffect effect)
    {
        using var read = Command(db, tx, character, "SELECT character_id FROM character_progress WHERE character_id=@character;");
        if (read.ExecuteScalar() is null) throw new InvalidDataException("Quest reward requires a character profile.");
        CharacterCurrencyStore.Credit(db, tx, character, 1, U(effect.Arguments[0]), int.MaxValue);
    }

    private static void Consume(BusinessConnection db, BusinessTransaction tx, long character, QuestEffect effect)
        => Consume(db, tx, character, effect, upTo: false);

    private static void Consume(BusinessConnection db, BusinessTransaction tx, long character, QuestEffect effect, bool upTo)
    {
        var itemId = U(effect.Arguments[0]);
        var remaining = checked((int)U(effect.Arguments[1]));
        var snapshot = InventoryStore.ReadSnapshot(db, tx, character);
        var bags = snapshot.Containers.Where(c => c.Kind == InventoryContainerKind.Bag).Select(c => c.Id).ToHashSet();
        if (upTo)
            remaining = (int)Math.Min(remaining, snapshot.Items.Where(item => item.CharacterId == character
                && item.TemplateId == itemId && bags.Contains(item.ContainerId)).Sum(item => (long)item.Quantity));
        if (remaining == 0) return;
        InventoryConsumptionStore.ConsumeByTemplate(db, tx, character, itemId, remaining, bags);
    }

    private static BusinessCommand Command(BusinessConnection db, BusinessTransaction tx, long character, string sql)
    {
        var command = db.CreateCommand(); command.Transaction = tx; command.CommandText = sql;
        command.Parameters.AddWithValue("@character", character); return command;
    }
    private static bool Pair(QuestEffect effect) => effect.Arguments.Count == 2 && Positive(effect.Arguments[0], uint.MaxValue)
        && Positive(effect.Arguments[1], ushort.MaxValue);
    private static bool Positive(string value, uint maximum) => uint.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n > 0 && n <= maximum;
    private static uint U(string value) => QuestNativeRules.U(value);
}
