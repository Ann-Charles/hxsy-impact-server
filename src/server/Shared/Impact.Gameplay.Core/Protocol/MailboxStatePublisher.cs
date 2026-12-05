using Impact.Server.Domain;

namespace Impact.Server.Protocol;

// Pure frame preparation; the common completion owner releases the frames.
// No per-mail output retry may reproduce a committed reward.
public static class MailboxStatePublisher
{
    public static IReadOnlyList<byte[]> Prepare(CharacterMailbox before, CharacterMailbox after, long nowUtcMs,
        Func<uint, ItemDefinition?> resolve)
    {
        if (ReferenceEquals(before, after) || before == after) return [];
        var prior = before.Messages.Select(mail => mail.Id).ToHashSet();
        var added = after.Messages.Where(mail => !prior.Contains(mail.Id) && !CharacterMailbox.Expired(mail, nowUtcMs)).ToArray();
        var frames = new List<byte[]>();
        foreach (var chunk in added.Chunk(MailboxPackets.PageSize)) frames.Add(MailboxPackets.Upsert(chunk, resolve, completeQuery: false));
        frames.Add(MailboxPackets.Counts(after, nowUtcMs)); return frames.AsReadOnly();
    }
}
