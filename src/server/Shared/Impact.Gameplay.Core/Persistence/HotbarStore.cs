using System.Buffers.Binary;
using Impact.Persistence.Contracts;
using Impact.Server.Protocol;

namespace Impact.Server.Persistence;

public sealed class HotbarStore(BusinessDatabaseTarget databasePath)
{
    public static CharacterAssetMutation<bool> PlanMemorySave(CharacterAssetMutationContext context,
        HotbarSlotRequest request)
    {
        HotbarPackets.ValidateSlot(request.Bar, request.Slot);
        var before = context.State.Quests;
        var after = before.WithHotbar(request);
        return new(context.State.Inventory, context.State.Profile, true)
            { Quests = after, Changed = !ReferenceEquals(before, after) };
    }

    internal const string Schema = """
        CREATE TABLE character_hotbar_slots (
            character_id INTEGER NOT NULL REFERENCES characters(id),
            bar INTEGER NOT NULL CHECK(bar BETWEEN 0 AND 3),
            slot INTEGER NOT NULL CHECK(slot BETWEEN 0 AND 7),
            value BLOB NOT NULL CHECK(length(value)=8),
            PRIMARY KEY(character_id,bar,slot)
        );
        PRAGMA user_version=11;
        """;

    public IReadOnlyList<IReadOnlyList<ulong>> Get(long accountId, long characterId)
    {
        if (databasePath.Assets?.TryRead(accountId, characterId, out var memory) == true)
            return memory!.Quests.HasHotbars ? memory.Quests.Hotbars : [];
        if (databasePath.Archive is { } archive)
            return archive.Invoke<ulong[][]>(ArchiveBusinessOperation.HotbarRead, new { }, accountId, characterId);
        using var connection = BusinessDatabase.Open(databasePath);
        using var transaction = connection.BeginTransaction(deferred: true, readOnly: true);
        BusinessDatabase.RequireOwner(connection, transaction, accountId, characterId);
        var result = Read(connection, transaction, characterId);
        transaction.Commit();
        return result;
    }

    // A caller-owned transaction has already checked ownership. Missing rows ordinarily
    // mean an empty collection; starter seeding explicitly requests all empty slots.
    internal static IReadOnlyList<IReadOnlyList<ulong>> Read(BusinessConnection connection,
        BusinessTransaction transaction, long characterId, bool fillEmpty = false)
    {
        if (transaction.Connection != connection) throw new ArgumentException("Hotbar transaction connection differs.");
        var bars = Enumerable.Range(0, HotbarPackets.BarCount)
            .Select(_ => Enumerable.Repeat(HotbarPackets.EmptySlot, HotbarPackets.SlotsPerBar).ToArray()).ToArray();
        var any = false;
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT bar,slot,value FROM character_hotbar_slots WHERE character_id=@id;";
        command.Parameters.AddWithValue("@id", characterId);
        using (var reader = command.ExecuteReader())
            while (reader.Read())
            {
                var bar = checked((ushort)reader.GetInt32(0));
                var slot = checked((ushort)reader.GetInt32(1));
                HotbarPackets.ValidateSlot(bar, slot);
                var bytes = (byte[])reader.GetValue(2);
                if (bytes.Length != 8) throw new InvalidDataException("Invalid saved hotbar value.");
                bars[bar][slot] = BinaryPrimitives.ReadUInt64LittleEndian(bytes);
                any = true;
            }
        return any || fillEmpty ? bars : [];
    }

    public void Save(long accountId, long characterId, HotbarSlotRequest request)
    {
        HotbarPackets.ValidateSlot(request.Bar, request.Slot);
        if (databasePath.Assets is { } assets)
        {
            assets.Mutate(accountId, characterId, context => PlanMemorySave(context, request));
            return;
        }
        if (databasePath.Archive is { } archive)
        { archive.Invoke(ArchiveBusinessOperation.HotbarSave, new { request }, accountId, characterId); return; }
        using var connection = BusinessDatabase.OpenForCharacter(databasePath, characterId);
        using var transaction = connection.BeginTransaction();
        BusinessDatabase.RequireOwner(connection, transaction, accountId, characterId);
        Save(connection, transaction, characterId, request);
        transaction.Commit();
    }

    // Cold initialization seeding runs inside the caller's fixed initialization
    // transaction, which already proved ownership. Existing slots are never
    // rewritten, and the shared planner decides which free main-bar slots the
    // values take, so re-running it after a completed seed writes nothing.
    internal static void EnsureInitial(BusinessConnection connection, BusinessTransaction transaction,
        long characterId, IReadOnlyList<ulong> values)
    {
        if (values.Count == 0) return;
        foreach (var request in SkillHotbarPlanner.Plan(Read(connection, transaction, characterId, fillEmpty: true), values))
            Save(connection, transaction, characterId, request);
    }

    internal static void Save(BusinessConnection connection, BusinessTransaction transaction,
        long characterId, HotbarSlotRequest request)
    {
        if (transaction.Connection != connection) throw new ArgumentException("Hotbar transaction connection differs.");
        HotbarPackets.ValidateSlot(request.Bar, request.Slot);
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT INTO character_hotbar_slots(character_id,bar,slot,value) VALUES(@id,@bar,@slot,@value)
            ON CONFLICT(character_id,bar,slot) DO UPDATE SET value=excluded.value;
            """;
        var bytes = new byte[8];
        BinaryPrimitives.WriteUInt64LittleEndian(bytes, request.Value);
        command.Parameters.AddWithValue("@id", characterId);
        command.Parameters.AddWithValue("@bar", request.Bar);
        command.Parameters.AddWithValue("@slot", request.Slot);
        command.Parameters.AddWithValue("@value", bytes);
        command.ExecuteNonQuery();
    }
}
