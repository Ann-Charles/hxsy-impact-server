using System.Globalization;
using Impact.Server.Domain;
using Impact.Server.Domain.Quests;

namespace Impact.Server.Persistence;

// Private proposal builder. It never owns a connection, a scene lock, a receipt
// publication or an independently accepted mutation.
public sealed class QuestMemoryEffectsContext
{
    public long CharacterId { get; }
    public InventorySnapshot Inventory { get; set; }
    public CharacterInitialProfile Profile { get; set; }
    public CharacterQuestAssetState Quests { get; set; }
    public CharacterLocation? Location { get; set; }
    public ulong CreditedExperience { get; set; }
    public List<ExperienceRewardBreakdown> ExperienceRewards { get; } = [];
    public double ExperienceBonus { get; init; }
    public Guid? SourceIdentity { get; init; }
    public long? CapturedUtcMs { get; init; }
    public Func<long> AllocateItem { get; }
    internal QuestMemoryEffectsContext(long character, CharacterAssetMutationContext source,
        InventorySnapshot? inventory = null, CharacterInitialProfile? profile = null)
    {
        CharacterId = character; Inventory = inventory ?? source.State.Inventory;
        Profile = profile ?? source.State.Profile; Quests = source.State.Quests; AllocateItem = source.AllocateItem;
    }
    internal void Credit(ushort key, ulong amount, ulong maximum)
    {
        var properties = Profile.ExtendedProperties.ToDictionary();
        properties[key] = CharacterCurrencyStore.PreviewCredit(properties.GetValueOrDefault(key), amount, maximum);
        Profile = Profile with { ExtendedProperties = properties };
    }
}

public sealed partial class QuestTransactionalEffects
{
    private readonly Dictionary<string, Action<QuestMemoryEffectsContext, QuestEffect>> memoryHandlers = new(StringComparer.Ordinal);
    internal void RegisterMemory(string kind, Action<QuestMemoryEffectsContext, QuestEffect> apply)
        => memoryHandlers.Add(kind, apply);
    internal void ApplyMemory(QuestMemoryEffectsContext context, IReadOnlyList<QuestEffect> planned)
    {
        foreach (var effect in planned)
        {
            if (Validate(effect) is { } reason) throw new InvalidDataException(reason);
            if (!memoryHandlers.ContainsKey(effect.Kind)) throw new InvalidDataException($"Task memory handler is not configured: {effect.Kind}.");
        }
        foreach (var effect in planned) memoryHandlers[effect.Kind](context, effect);
    }
    private void RegisterInventoryMemory(InventoryStore inventory)
    {
        RegisterMemory(QuestNativeEffects.UnlockFeature, (c, e) => c.Profile = CharacterFeatures.Grant(c.Profile, e.Arguments[0]));
        RegisterMemory(QuestNativeEffects.CharacterStateFlag, (c, e) =>
        {
            var flags = c.Profile.EffectiveCharacterStateFlags;
            var bit = 1u << checked((int)U(e.Arguments[0]));
            flags = e.Arguments[1] == "1" ? flags | bit : flags & ~bit;
            c.Profile = c.Profile with { CharacterStateFlags = flags, SecondaryClassUnlocked = (flags & 1) != 0 };
        });
        RegisterMemory(QuestNativeEffects.InitializeObjective, (c, e) =>
        {
            var counts = c.Quests.Objectives.ToDictionary();
            if (!counts.TryAdd(new(U(e.Arguments[0]), int.Parse(e.Arguments[1], CultureInfo.InvariantCulture)), U(e.Arguments[2])))
                throw new InvalidDataException("An acceptance objective was already initialized.");
            c.Quests = c.Quests with { Objectives = counts };
        });
        RegisterMemory(QuestNativeEffects.GrantItem, (c, e) =>
        {
            var id = U(e.Arguments[0]);
            c.Inventory = InventoryDeliveryPlanner.Plan(c.Inventory, inventory.GetDefinition(id)!,
                checked((int)U(e.Arguments[1])), CreateItemPrototype(id, c.CharacterId), inventory.GetDefinition, c.AllocateItem).After;
        });
        RegisterMemory(QuestNativeEffects.ConsumeItem, (c, e) => ConsumeMemory(c, e, upTo: false));
        RegisterMemory(QuestNativeEffects.RecycleItem, (c, e) => ConsumeMemory(c, e, upTo: true));
        RegisterMemory(QuestNativeEffects.Gold, (c, e) => c.Credit(1, U(e.Arguments[0]), int.MaxValue));
    }

    private static void ConsumeMemory(QuestMemoryEffectsContext context, QuestEffect effect, bool upTo)
    {
        var bags = context.Inventory.Containers.Where(bag => bag.Kind == InventoryContainerKind.Bag)
            .Select(bag => bag.Id).ToHashSet();
        var itemId = U(effect.Arguments[0]);
        var quantity = checked((int)U(effect.Arguments[1]));
        if (upTo) quantity = (int)Math.Min(quantity, context.Inventory.Items.Where(item => item.CharacterId == context.CharacterId
            && item.TemplateId == itemId && bags.Contains(item.ContainerId)).Sum(item => (long)item.Quantity));
        if (quantity == 0) return;
        var consume = InventoryConsumptionStore.PlanByTemplate(context.Inventory.Items, context.CharacterId, itemId, quantity, bags);
        var changed = consume.ToDictionary(item => item.Before.InstanceId);
        context.Inventory = new(context.Inventory.Containers, context.Inventory.Items.Where(item => !changed.ContainsKey(item.InstanceId))
            .Concat(consume.Where(item => item.Remaining != 0).Select(item => item.Before with { Quantity = item.Remaining })).ToArray());
    }
}
