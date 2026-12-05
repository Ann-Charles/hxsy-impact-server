using Impact.Map.Runtime;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.Archive;
using Impact.Server.Protocol;

// Source contracts only; registered for concentrated testing, not executed here.
internal static class CharacterMailboxTests
{
    public static Task Run()
    {
        var definition = new ItemDefinition(990402, 10, 0, null, true, "mail-test")
            { ItemType = 57, LifetimeUnit = 6, LifetimeValue = 7 };
        ItemDefinition? Resolve(uint id) => id == definition.Id ? definition : null;
        var now = new DateTimeOffset(2026, 10, 16, 1, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
        var prototype = InventoryItemFactory.CreateBase(definition, 7) with { Quantity = 2 };
        var policy = new MailboxPolicy();
        var mailbox = SystemMailDelivery.Add(CharacterMailbox.Empty, 7, "award/one", "系统", "奖励", "领取附件", prototype, now, policy);
        Require(mailbox.Messages.Single().ExpiresUtcSeconds == 0 && mailbox.Messages.Single().Attachment!.ExpiresUtcSeconds == 0,
            "Permanent reward mail started the bag deadline.");
        Require(ReferenceEquals(mailbox, SystemMailDelivery.Add(mailbox, 7, "award/one", "系统", "奖励", "领取附件", prototype, now, policy)),
            "The same unclaimed source duplicated its letter.");
        var profile = CharacterInitialProfile.Create(4) with { Mailbox = mailbox };
        var snapshot = new CharacterAssetSnapshot(new([new(9, 1)], []), profile, 0, 0, 0);
        long sequence = 100;
        var context = new CharacterAssetMutationContext(snapshot, () => ++sequence, () => throw new InvalidOperationException(), _ => false, _ => false);
        Reject(() => CharacterMailboxStore.Delete(context, 7, [1], now), "Deleted an unclaimed attachment.");
        Reject(() => CharacterMailboxStore.Read(context, 8, 1, now), "Cross-character mail ownership was accepted.");
        Reject(() => CharacterMailboxStore.Claim(context, 7, [1, 1], false, now, Resolve), "Duplicate claim IDs were accepted.");
        var read = CharacterMailboxStore.Read(context, 7, 1, now);
        Require(read.Profile.Mailbox.Messages.Single().Read && mailbox.Messages.Single().Read == false, "Reading mutated the source letter.");
        var claimed = CharacterMailboxStore.Claim(context, 7, [1], false, now + 86400_000, Resolve);
        Require(claimed.Inventory.Items.Single().Quantity == 2
            && claimed.Inventory.Items.Single().ExpiresUtcSeconds == (now + 86400_000) / 1000 + 7 * 86400,
            "The complete fixed attachment did not use the public acquisition timer.");
        var afterContext = context with { State = snapshot with { Inventory = claimed.Inventory, Profile = claimed.Profile } };
        var repeat = CharacterMailboxStore.Claim(afterContext, 7, [1], false, now + 86400_000, Resolve);
        Require(!repeat.Changed && sequence == 101, "A repeated claim allocated or awarded another item.");
        var deleted = CharacterMailboxStore.Delete(afterContext, 7, [1], now);
        Require(deleted.Profile.Mailbox.Messages.Count == 0 && deleted.Profile.Mailbox.NextId == 2, "Deletion reused the monotonic mail identity.");
        var restored = ArchiveDomainJson.Decode<CharacterAssetSnapshot>(ArchiveDomainJson.Encode(snapshot with
            { Inventory = claimed.Inventory, Profile = claimed.Profile }));
        Require(restored.Profile.Mailbox.Messages.Single().Attachment is null && restored.Inventory.Items.Single().Quantity == 2,
            "Fixed Archive values split mail claim from its bag award.");
        Require(MapAssetProjection.CreateView(profile, snapshot.Inventory, 0).Profile.Mailbox == CharacterMailbox.Empty,
            "Map acquired a second mailbox authority.");
        var requestWire = new PacketWriter(MailboxPackets.BatchClaimRequest).Byte(0).Byte(0).U16(1).U32(1).Byte(1).Build();
        var requestReader = new PacketReader(requestWire); requestReader.U16();
        Require(MailboxPackets.Parse(MailboxPackets.BatchClaimRequest, requestReader).DeleteAfterClaim,
            "Native batch claim field order differs.");
        Reject(() => MailboxPackets.Parse(MailboxPackets.ItemClaimRequest, new(new PacketWriter(0).U32(1).Byte(2).Build().AsSpan(2).ToArray())),
            "Malformed native boolean was accepted.");
        var count = new PacketReader(MailboxPackets.Counts(mailbox, now));
        Require(count.U16() == MailboxPackets.CountMessage && count.U16() == 1 && count.U16() == 0 && count.U16() == 1,
            "Native unread/normal-tab count differs.");
        count.U16(); count.U16(); Require(count.U16() == 1, "Native normal category total differs."); count.U16(); count.U16(); count.End();
        var page = MailboxPackets.List(mailbox, 0, now, Resolve);
        Require(page.Count == 2, "First-page refresh omitted native cache reset.");
        var body = new PacketReader(MailboxPackets.Read(mailbox.Messages.Single(), Resolve));
        Require(body.U16() == MailboxPackets.ReadMessage && body.U32() == 1, "Native read header identity differs.");
        body.U32(); body.U32(); body.String(); body.U32();
        Require(body.U32() == int.MaxValue, "Permanent letter did not use the native signed-time ceiling.");
        return Task.CompletedTask;
    }
    private static void Reject(Action action, string message)
    {
        try { action(); } catch (InvalidDataException) { return; }
        throw new InvalidOperationException(message);
    }
    private static void Require(bool condition, string message)
    { if (!condition) throw new InvalidOperationException(message); }
}
