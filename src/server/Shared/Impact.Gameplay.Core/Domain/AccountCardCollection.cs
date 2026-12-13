using System.Collections.ObjectModel;

namespace Impact.Server.Domain;

public sealed record OwnedCard(uint InstanceId, uint TemplateId, ushort Level, long Experience = 0,
    uint Upgrade = 0, uint AttackUpgrade = 0, uint HealthUpgrade = 0);
public sealed record CardDeckEdit(bool Swap, uint TemplateId, int Position, uint OtherTemplateId = 0, int OtherPosition = 0);

// Detached account asset proposal. This is deliberately not a character-profile
// property: all roles of an account must observe the same version and collection.
public sealed record AccountCardCollection(long AccountId, long Version, uint NextInstanceId,
    IReadOnlyList<OwnedCard> Cards, IReadOnlyList<uint> Decks)
{
    public const int DeckCount = 5;
    public const int CardsPerDeck = 5;
    public static AccountCardCollection Empty(long accountId)
    {
        if (accountId <= 0) throw new InvalidDataException("card-account-owner-invalid");
        return new(accountId, 0, 1, [], Array.AsReadOnly(new uint[DeckCount * CardsPerDeck]));
    }

    public AccountCardCollection Freeze()
    {
        Validate();
        return this with { Cards = Array.AsReadOnly(Cards.ToArray()), Decks = Array.AsReadOnly(Decks.ToArray()) };
    }

    public void Validate()
    {
        if (AccountId <= 0 || Version < 0 || NextInstanceId is 0 or > int.MaxValue
            || Decks.Count != DeckCount * CardsPerDeck || Cards.Count > 10000
            || Cards.Any(card => card.InstanceId is 0 or >= int.MaxValue || card.TemplateId == 0
                || card.Level == 0 || card.Experience < 0 || card.InstanceId >= NextInstanceId)
            || Cards.Select(card => card.InstanceId).Distinct().Count() != Cards.Count
            || Cards.Select(card => card.TemplateId).Distinct().Count() != Cards.Count)
            throw new InvalidDataException("card-account-state-invalid");
        var owned = Cards.Select(card => card.TemplateId).ToHashSet();
        foreach (var deck in Decks.Chunk(CardsPerDeck))
            if (deck.Any(id => id != 0 && !owned.Contains(id))
                || deck.Where(id => id != 0).Distinct().Count() != deck.Count(id => id != 0))
                throw new InvalidDataException("card-deck-owner-or-duplicate-invalid");
    }

    // Inventory consumption and this proposal must be committed together by
    // the existing strict asset entrance; calling this pure method emits nothing.
    public AccountCardCollection Acquire(long accountId, uint template, ushort initialLevel)
    {
        RequireOwner(accountId);
        if (template == 0 || initialLevel == 0 || Cards.Any(card => card.TemplateId == template))
            throw new InvalidDataException("card-template-already-owned-or-invalid");
        if (NextInstanceId >= int.MaxValue) throw new InvalidDataException("card-instance-range-exhausted");
        return (this with { Version = checked(Version + 1), NextInstanceId = checked(NextInstanceId + 1),
            Cards = Cards.Append(new OwnedCard(NextInstanceId, template, initialLevel)).ToArray() }).Freeze();
    }

    public AccountCardCollection Edit(long accountId, CardDeckEdit edit, Func<uint, bool> canFight)
    {
        RequireOwner(accountId);
        if (!Cards.Any(card => card.TemplateId == edit.TemplateId) || edit.Position < 0
            || edit.Position >= Decks.Count || edit.Swap && (edit.Position < 0 || edit.OtherPosition < 0
                || edit.OtherPosition >= Decks.Count || edit.Position == edit.OtherPosition
                || edit.Position / CardsPerDeck != edit.OtherPosition / CardsPerDeck
                || !Cards.Any(card => card.TemplateId == edit.OtherTemplateId)))
            throw new InvalidDataException("card-deck-selection-invalid");
        var slots = Decks.ToArray();
        if (edit.Swap)
        {
            if (slots[edit.Position] != edit.TemplateId || slots[edit.OtherPosition] != edit.OtherTemplateId
                || !canFight(edit.TemplateId) || !canFight(edit.OtherTemplateId))
                throw new InvalidDataException("card-deck-swap-source-changed");
            (slots[edit.Position], slots[edit.OtherPosition]) = (slots[edit.OtherPosition], slots[edit.Position]);
        }
        else if (slots[edit.Position] == edit.TemplateId) slots[edit.Position] = 0;
        else
        {
            if (!canFight(edit.TemplateId) || slots[edit.Position] != 0 && slots[edit.Position] != edit.TemplateId)
                throw new InvalidDataException("card-deck-target-unavailable");
            var start = edit.Position / CardsPerDeck * CardsPerDeck;
            if (slots.Skip(start).Take(CardsPerDeck).Contains(edit.TemplateId))
                throw new InvalidDataException("card-already-in-this-deck");
            slots[edit.Position] = edit.TemplateId;
        }
        if (slots.SequenceEqual(Decks)) return this;
        return (this with { Version = checked(Version + 1), Decks = slots }).Freeze();
    }

    public IReadOnlyDictionary<uint, int> Locations()
    {
        Validate();
        var values = Cards.ToDictionary(card => card.TemplateId, _ => 0);
        for (var i = 0; i < Decks.Count; i++) if (Decks[i] != 0) values[Decks[i]] |= 1 << i;
        return new ReadOnlyDictionary<uint, int>(values);
    }

    private void RequireOwner(long accountId)
    {
        Validate();
        if (accountId != AccountId) throw new InvalidDataException("card-account-owner-mismatch");
    }
}
