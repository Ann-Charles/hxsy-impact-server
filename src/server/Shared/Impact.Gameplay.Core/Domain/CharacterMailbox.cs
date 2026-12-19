using System.Text;
using System.Text.Json.Serialization;

namespace Impact.Server.Domain;

// User2026-10-16: system reward letters have no expiry; claim precedes deletion.
// The optional finite setting is an explicit operating policy for future use.
public sealed record MailboxPolicy(int MaximumMessages = 1000, int SystemRetentionDays = 0)
{
    public void Validate()
    {
        if (MaximumMessages is < 5 or > 4096 || SystemRetentionDays is < 0 or > 3650)
            throw new InvalidDataException("mailbox-policy-invalid");
    }
}

// One character-owned system letter, with at most one fixed item attachment as
// supported by the current native MailInfo/DataItem pair. No account mailbox.
// The prototype is generated once at award time; bag IDs and acquisition
// deadlines are assigned by the public delivery planner at successful claim.
public sealed record CharacterMail(uint Id, long Recipient, string SourceKey, string Sender,
    string Subject, string Body, uint CreatedUtcSeconds, uint ExpiresUtcSeconds,
    bool Read, InventoryItem? Attachment)
{
    public uint SenderCharacterId { get; init; }
    public ulong Gold { get; init; }
    public bool Payment { get; init; }
    public bool Returnable { get; init; }
    [JsonIgnore] public bool HasUnclaimedAssets => Attachment is not null || Gold != 0;
}

public sealed record CharacterMailbox(uint NextId, IReadOnlyList<CharacterMail> Messages)
{
    public static CharacterMailbox Empty { get; } = new(1, Array.AsReadOnly(Array.Empty<CharacterMail>()));
    [JsonIgnore] public long EstimatedRetainedBytes => 64 + Messages.Sum(mail => 384L
        + 2L * (mail.SourceKey.Length + mail.Sender.Length + mail.Subject.Length + mail.Body.Length)
        + (mail.Attachment is null ? 0 : 512));
    public void Validate()
    {
        if (NextId is < 1 or > int.MaxValue || Messages is null || Messages.Count > 4096)
            throw new InvalidDataException("mailbox-state-invalid");
        var ids = new HashSet<uint>(); var sources = new HashSet<string>(StringComparer.Ordinal);
        foreach (var mail in Messages)
        {
            if (mail is null || mail.Id == 0 || mail.Id >= NextId || !ids.Add(mail.Id)
                || mail.Recipient <= 0 || !Text(mail.SourceKey, 128) || !sources.Add(mail.SourceKey)
                || !Text(mail.Sender, 96) || !Text(mail.Subject, 256) || !Text(mail.Body, 4096)
                || mail.CreatedUtcSeconds == 0 || mail.CreatedUtcSeconds > int.MaxValue
                || mail.Gold > int.MaxValue || mail.Payment && mail.Gold != 0 && mail.Attachment is null
                || mail.Returnable && mail.SenderCharacterId == 0
                || mail.ExpiresUtcSeconds != 0 && (mail.ExpiresUtcSeconds < mail.CreatedUtcSeconds || mail.ExpiresUtcSeconds > int.MaxValue)
                || mail.Attachment is { } item && (item.CharacterId != mail.Recipient || item.InstanceId != 0
                    || item.ContainerId != 0 || item.Slot != 0 || item.TemplateId == 0 || item.Quantity is < 1 or > ushort.MaxValue
                    || item.ExpiresUtcSeconds is > 0 and <= 10000))
                throw new InvalidDataException("mailbox-letter-invalid");
        }
    }
    private static bool Text(string? value, int maximum) => !string.IsNullOrWhiteSpace(value)
        && !value.Contains('\0') && Encoding.UTF8.GetByteCount(value) <= maximum;
    public CharacterMailbox Freeze()
    {
        Validate(); return this with { Messages = Array.AsReadOnly(Messages.ToArray()) };
    }
    public void RequireOwner(long character)
    {
        Validate();
        if (character <= 0 || Messages.Any(mail => mail.Recipient != character))
            throw new InvalidDataException("mailbox-recipient-owner-mismatch");
    }
    public static bool Expired(CharacterMail mail, long nowUtcMs) => mail.ExpiresUtcSeconds != 0
        && mail.ExpiresUtcSeconds <= nowUtcMs / 1000;
}

public static class SystemMailDelivery
{
    // A producer must carry its own durable source receipt (e.g. divine tier).
    // Active-letter source keys reject changed bodies; deleted letters do not
    // become an unbounded second global business-replay ledger.
    public static CharacterMailbox Add(CharacterMailbox before, long recipient, string sourceKey,
        string sender, string subject, string body, InventoryItem? attachment, long nowUtcMs, MailboxPolicy policy)
    {
        before.RequireOwner(recipient); policy.Validate();
        var created = checked((uint)(nowUtcMs / 1000));
        if (nowUtcMs < 0 || created is 0 or > int.MaxValue)
            throw new InvalidDataException("mailbox-clock-outside-native-domain");
        var expiry = policy.SystemRetentionDays == 0 ? 0u
            : checked(created + (uint)policy.SystemRetentionDays * 86400u);
        var letter = new CharacterMail(before.NextId, recipient, sourceKey, sender, subject, body,
            created, expiry, false, attachment);
        if (before.Messages.FirstOrDefault(mail => mail.SourceKey == sourceKey) is { } existing)
        {
            if (existing with { Id = letter.Id, CreatedUtcSeconds = created, ExpiresUtcSeconds = expiry, Read = false } != letter)
                throw new InvalidDataException("mailbox-award-source-body-changed");
            return before;
        }
        if (before.Messages.Count >= policy.MaximumMessages || before.NextId == int.MaxValue)
            throw new InvalidDataException("mailbox-capacity-or-identity-exhausted");
        return new CharacterMailbox(checked(before.NextId + 1),
            Array.AsReadOnly(before.Messages.Append(letter).ToArray())).Freeze();
    }
}
