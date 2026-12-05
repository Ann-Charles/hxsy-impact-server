using System.Collections.Concurrent;
using System.Globalization;
using Impact.Server.Domain.Quests;
using Impact.Server.Persistence.ClientData;

namespace Impact.Server.Persistence;

// Production quest producer over the common currency transaction owner. Current
// keys/limits come from the canonical catalog; other ownership types stay gaps.
public sealed class QuestCurrencyRewards(ClientResourceCatalog resources)
{
    private readonly ClientCurrencyCatalog currencies = new(resources);
    private readonly ConcurrentDictionary<ushort, ClientCurrencyDefinition?> cache = new();
    public void Register(QuestTransactionalEffects effects)
    {
        effects.Register(QuestNativeEffects.Currency, Validate, (db, tx, character, effect) =>
        {
            if (Validate(effect) is { } reason) throw new InvalidDataException(reason);
            var key = ushort.Parse(effect.Arguments[0], CultureInfo.InvariantCulture);
            var definition = cache[key]!;
            CharacterCurrencyStore.Credit(db, tx, character, key,
                ulong.Parse(effect.Arguments[1], CultureInfo.InvariantCulture), definition.UiMaximum);
        });
        effects.RegisterMemory(QuestNativeEffects.Currency, (context, effect) =>
        {
            var key = ushort.Parse(effect.Arguments[0], CultureInfo.InvariantCulture);
            context.Credit(key, ulong.Parse(effect.Arguments[1], CultureInfo.InvariantCulture), cache[key]!.UiMaximum);
        });
    }
    private string? Validate(QuestEffect effect)
    {
        if (effect.Arguments.Count != 2 || !ushort.TryParse(effect.Arguments[0], NumberStyles.None, CultureInfo.InvariantCulture, out var key)
            || !uint.TryParse(effect.Arguments[1], NumberStyles.None, CultureInfo.InvariantCulture, out var amount) || amount == 0)
            return "Malformed quest currency award.";
        try
        {
            var definition = cache.GetOrAdd(key, currencies.GetByKey);
            if (definition is null || !definition.Mapping.SupportsQuestReward) return $"Quest currency key={key} ownership/producer is not mapped.";
            return amount <= definition.UiMaximum ? null : $"Quest currency key={key} award exceeds current candidate cap={definition.UiMaximum}.";
        }
        catch (InvalidDataException error) { return error.Message; }
    }
}
