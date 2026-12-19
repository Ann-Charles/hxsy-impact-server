using Impact.Server.Domain;

namespace Impact.Server.Persistence;

public sealed record MailboxChange(CharacterMailbox Before, CharacterMailbox After,
    IReadOnlyList<CharacterMail> Updated, IReadOnlyList<uint> Deleted);

// Pure Game proposal, saved with the same immutable profile/inventory batch by
// Archive. It never opens a connection, flushes, or publishes before completion.
public static class CharacterMailboxStore
{
    public static CharacterAssetMutation<MailboxChange> Read(CharacterAssetMutationContext context,
        long character, uint id, long nowUtcMs)
    {
        var before = Require(context, character, nowUtcMs);
        var mail = Find(before, id, nowUtcMs);
        var next = mail with { Read = true };
        var after = mail.Read ? before : Replace(before, [next], []);
        return Result(context, before, after, context.State.Inventory, [next], []);
    }

    public static CharacterAssetMutation<MailboxChange> Claim(CharacterAssetMutationContext context,
        long character, IReadOnlyList<uint> ids, bool deleteAfterClaim, long nowUtcMs,
        Func<uint, ItemDefinition?> resolve)
    {
        var before = Require(context, character, nowUtcMs); RequireIds(ids);
        var inventory = context.State.Inventory;
        var updated = new List<CharacterMail>(); var deleted = new List<uint>();
        foreach (var id in ids)
        {
            var mail = Find(before, id, nowUtcMs);
            if(mail.Gold!=0 || mail.Payment || mail.SenderCharacterId!=0)
                throw new InvalidDataException("mailbox-player-assets-require-strict-claim");
            if (mail.Attachment is { } attachment)
            {
                var definition = resolve(attachment.TemplateId)
                    ?? throw new InvalidDataException($"mail={id}:attachment-template-missing:{attachment.TemplateId}");
                if (attachment.ExpiresUtcSeconds != 0 && attachment.ExpiresUtcSeconds <= nowUtcMs / 1000)
                    throw new InvalidDataException($"mail={id}:attachment-expired");
                inventory = InventoryDeliveryPlanner.Plan(inventory, definition, attachment.Quantity,
                    attachment, resolve, context.AllocateItem, nowUtcMs).After;
            }
            if (deleteAfterClaim) deleted.Add(id);
            else updated.Add(mail with { Read = true, Attachment = null });
        }
        var after = Replace(before, updated, deleted);
        return Result(context, before, after, inventory, updated.AsReadOnly(), deleted.AsReadOnly());
    }

    public static CharacterAssetMutation<MailboxChange> Delete(CharacterAssetMutationContext context,
        long character, IReadOnlyList<uint> ids, long nowUtcMs)
    {
        var before = Require(context, character, nowUtcMs); RequireIds(ids);
        foreach (var id in ids)
        {
            // Repeated deletion of an already allocated own ID is idempotent.
            if (id >= before.NextId) throw new InvalidDataException("mailbox-letter-not-found");
            var mail = before.Messages.SingleOrDefault(mail => mail.Id == id);
            if (mail?.HasUnclaimedAssets == true)
                throw new InvalidDataException("mailbox-unclaimed-attachment-delete-refused");
        }
        return Result(context, before, Replace(before, [], ids), context.State.Inventory, [], ids);
    }

    private static CharacterMailbox Require(CharacterAssetMutationContext context, long character, long nowUtcMs)
    {
        if (nowUtcMs < 0) throw new InvalidDataException("mailbox-clock-invalid");
        var mailbox = context.State.Profile.Mailbox;
        mailbox.RequireOwner(character); return mailbox;
    }
    private static CharacterMail Find(CharacterMailbox mailbox, uint id, long nowUtcMs)
    {
        var mail = mailbox.Messages.SingleOrDefault(mail => mail.Id == id)
            ?? throw new InvalidDataException("mailbox-letter-not-found");
        if (CharacterMailbox.Expired(mail, nowUtcMs)) throw new InvalidDataException("mailbox-letter-expired");
        return mail;
    }
    private static void RequireIds(IReadOnlyList<uint> ids)
    {
        if (ids.Count is < 1 or > 100 || ids.Any(id => id == 0) || ids.Distinct().Count() != ids.Count)
            throw new InvalidDataException("mailbox-selection-invalid");
    }
    private static CharacterMailbox Replace(CharacterMailbox before, IReadOnlyList<CharacterMail> updated, IReadOnlyList<uint> deleted)
    {
        var replacements = updated.ToDictionary(mail => mail.Id); var removed = deleted.ToHashSet();
        var messages = before.Messages.Where(mail => !removed.Contains(mail.Id))
            .Select(mail => replacements.GetValueOrDefault(mail.Id) ?? mail).ToArray();
        return before.Messages.SequenceEqual(messages) ? before
            : (before with { Messages = Array.AsReadOnly(messages) }).Freeze();
    }
    private static CharacterAssetMutation<MailboxChange> Result(CharacterAssetMutationContext context,
        CharacterMailbox before, CharacterMailbox after, InventorySnapshot inventory,
        IReadOnlyList<CharacterMail> updated, IReadOnlyList<uint> deleted)
        => new(inventory, context.State.Profile with { Mailbox = after }, new(before, after, updated, deleted))
        { Changed = !ReferenceEquals(before, after) || !ReferenceEquals(context.State.Inventory, inventory) };
}
