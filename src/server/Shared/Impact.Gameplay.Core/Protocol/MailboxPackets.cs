using Impact.Server.Domain;

namespace Impact.Server.Protocol;

public sealed record MailboxRequest(ushort Message, IReadOnlyList<uint> Ids, ushort Category = 0,
    ushort Offset = 0, bool DeleteAfterClaim = false);

// Impact .58 only. Current senders 1403A4820..1403A5130, 14039D2A0;
// MailInfo reader141092930, S808 reader141136370, S9248 reader141136570.
public static class MailboxPackets
{
    public const ushort OpenRequest = 205, ListRequest = 19738, ReadRequest = 24686,
        DeleteRequest = 18671, ItemClaimRequest = 56511, GoldClaimRequest = 32868,
        ReturnRequest = 49476, SendRequest = 38384, BatchClaimRequest = 26480, BatchDeleteRequest = 38864;
    public const ushort ListMessage = 808, ReadMessage = 64428, DeleteMessage = 35286,
        ItemClaimMessage = 63471, CountMessage = 9248, OpenMessage = 30347;
    public const int PageSize = 10;

    public static bool Handles(ushort message) => message is OpenRequest or ListRequest or ReadRequest
        or DeleteRequest or ItemClaimRequest or GoldClaimRequest or ReturnRequest or SendRequest or BatchClaimRequest or BatchDeleteRequest;

    public static MailboxRequest Parse(ushort message, PacketReader reader)
    {
        MailboxRequest value;
        if (message == OpenRequest)
            value = new(message, [], reader.U16()); // Native open token; no attachment/payment authority.
        else if (message == ListRequest)
        {
            var category = reader.U16(); var offset = reader.U16();
            _ = reader.U32(); _ = reader.U16(); // Client cache hints, never server ownership or capacity.
            value = new(message, [], category, offset);
        }
        else if (message is ReadRequest or DeleteRequest or ReturnRequest)
            value = new(message, [reader.U32()]);
        else if (message is ItemClaimRequest or GoldClaimRequest)
            value = new(message, [reader.U32()], DeleteAfterClaim: Boolean(reader));
        else if (message is BatchClaimRequest or BatchDeleteRequest)
        {
            var account = Boolean(reader);
            var gold = message == BatchClaimRequest && Boolean(reader);
            var count = reader.U16();
            if (count is < 1 or > 100) throw new InvalidDataException("mailbox-selection-invalid");
            var ids = new uint[count]; for (var i = 0; i < ids.Length; i++) ids[i] = reader.U32();
            value = new(message, Array.AsReadOnly(ids), account ? (ushort)1 : gold ? (ushort)2 : (ushort)0,
                DeleteAfterClaim: message == BatchClaimRequest && Boolean(reader));
        }
        else throw new InvalidDataException("mailbox-request-unmapped");
        reader.End(); return value;
    }
    private static bool Boolean(PacketReader reader) => reader.Byte() switch
    { 0 => false, 1 => true, _ => throw new InvalidDataException("mailbox-boolean-invalid") };

    public static byte[] Counts(CharacterMailbox state, long nowUtcMs)
    {
        var active = state.Messages.Where(mail => !CharacterMailbox.Expired(mail, nowUtcMs)).ToArray();
        var unread = checked((ushort)active.Count(mail => !mail.Read));
        // 140430AD0: first word drives radar notice; words2..4 drive tab
        // visibility; words5..7 drive category0/1/2 (normal/payment/account)
        // page counts in140D119E0. AccountMailBtn140D09640 selects2.
        // Word1's meaning is not established and remains an explicit local0.
        return new PacketWriter(CountMessage).U16(unread).U16(0).U16(checked((ushort)active.Length))
            .U16(0).U16(0).U16(checked((ushort)active.Length)).U16(0).U16(0).Build();
    }
    public static byte[] Opened(CharacterMailbox state, long nowUtcMs) => new PacketWriter(OpenMessage)
        .U32(checked((uint)state.Messages.Count(mail => !CharacterMailbox.Expired(mail, nowUtcMs)))).Byte(1).Build();

    public static IReadOnlyList<byte[]> List(CharacterMailbox state, ushort offset, long nowUtcMs,
        Func<uint, ItemDefinition?> resolve)
    {
        var messages = state.Messages.Where(mail => !CharacterMailbox.Expired(mail, nowUtcMs))
            .OrderByDescending(mail => mail.CreatedUtcSeconds).ThenByDescending(mail => mail.Id)
            .Skip(offset).Take(PageSize).ToArray();
        var result = new List<byte[]>();
        if (offset == 0) result.Add(new PacketWriter(ListMessage).U16(0).U16(1).U16(0).U16(0).Build());
        result.Add(Upsert(messages, resolve)); return result.AsReadOnly();
    }
    public static byte[] Upsert(IReadOnlyList<CharacterMail> messages, Func<uint, ItemDefinition?> resolve, bool completeQuery = true)
    {
        if (messages.Count > PageSize) throw new InvalidDataException("mailbox-native-chunk-too-large");
        var packet = new PacketWriter(ListMessage).U16(checked((ushort)messages.Count));
        foreach (var mail in messages)
        {
            Header(packet, mail);
            if (mail.Attachment is not null) InventoryPackets.WriteItem(packet, mail.Attachment, resolve);
        }
        return packet.U16(0).U16(completeQuery ? (ushort)1 : (ushort)0).U16(0).Build();
    }

    public static byte[] Read(CharacterMail mail, Func<uint, ItemDefinition?> resolve)
    {
        var packet = Header(new PacketWriter(ReadMessage), mail);
        if (mail.Attachment is not null) InventoryPackets.WriteItem(packet, mail.Attachment, resolve);
        return packet.Build();
    }
    public static byte[] Claimed(CharacterMail mail) => Header(new PacketWriter(ItemClaimMessage), mail)
        .Byte(0).Build(); // Header after successful claim carries no item; no nested DataItem in this message.
    public static byte[] Deleted(IReadOnlyList<uint> ids, ushort error = 0)
    {
        var packet = new PacketWriter(DeleteMessage).U16(checked((ushort)ids.Count));
        foreach (var id in ids) packet.U32(id);
        return packet.U16(error).Build();
    }
    private static PacketWriter Header(PacketWriter packet, CharacterMail mail)
    {
        // MailInfo +4 is kept opaque0. +8 is the sender actor ID (system0,
        // inferred from reply/return qualification140EA3C70). +48/+52 are
        // creation/deadline. Native signed time filtering140D0E3B0 requires a
        // positive deadline, so permanent local letters use its2038 wire ceiling.
        packet.U32(mail.Id).U32(0).U32(0).String(mail.Sender)
            .U32(mail.CreatedUtcSeconds).U32(mail.ExpiresUtcSeconds == 0 ? int.MaxValue : mail.ExpiresUtcSeconds)
            .String(mail.Subject).String(mail.Body).U32(mail.Attachment?.TemplateId ?? 0)
            .U32(0).U32(0) // Native u64 gold; this producer does not issue money attachments.
            .Byte(0).Byte(mail.Read ? (byte)1 : (byte)0).Byte(1).Byte(0) // Payment-category=false; native non-returnable controls1/0.
            .U32(0).U32(0).U32(0); // No localized TextIndex vectors; literal system text.
        return packet;
    }
    public static byte[][] Rejected(ushort message, Exception? error = null)
    {
        var text = error switch
        {
            InventoryOperationException { Error: InventoryError.StackFull } => "背包空间不足，附件仍保留在邮件中。",
            InvalidDataException { Message: "mailbox-unclaimed-attachment-delete-refused" } => "请先领取附件，再删除邮件。",
            InvalidDataException { Message: "mailbox-letter-not-found" } => "邮件已不存在，请刷新列表。",
            InvalidDataException value when value.Message.Contains("unavailable", StringComparison.Ordinal)
                || value.Message.Contains("not-implemented", StringComparison.Ordinal) => "当前仅支持角色系统邮件，该操作暂未开放。",
            _ => "邮件操作未完成，请刷新邮件列表后重试。"
        };
        return [RequestFailurePackets.Failure(message), ChannelTextPackets.Literal(text)];
    }
}
