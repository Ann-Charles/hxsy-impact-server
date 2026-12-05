using System.Buffers.Binary;
using System.Text.Json;
#if HXSY_SQLITE_COMPATIBILITY
using Microsoft.Data.Sqlite;
#endif

namespace Impact.Server.Persistence.ClientData;

// Wire offsets are retained explicitly where their complete business meaning is
// not established. In particular, group98 has a chance to produce no item.
public sealed record ClientFortuneBagEntry(int Ordinal, uint ItemId, ushort Quantity,
    ushort SortKeyRaw, uint Field8Raw, byte Field12Raw, uint DrawGroup,
    uint ItemPropertyRaw, uint Weight);
public sealed record ClientFortuneBagDefinition(int Ordinal, uint ItemId, ushort OuterFieldRaw,
    IReadOnlyList<ClientFortuneBagEntry> Entries);
public sealed record ClientFortuneBagFragment(int PacketIndex, int DirectionIndex,
    long CompletionFrame, ushort Group, ushort Stage, int PayloadBytes, string Sha256);
public sealed record ClientFortuneBagCaptureProvenance(string CapturePath, string CaptureSha256,
    string CaptureManifestSha256, string DecryptionManifestSha256, string PacketIndexSha256,
    string S2cCipherSha256, string S2cPlaintextSha256, int TcpStream, string PackageBinding,
    IReadOnlyList<ClientFortuneBagFragment> Fragments);
public sealed record ClientFortuneBagSnapshotInput(string GameSha256, string PackageIndexSha256,
    ClientFortuneBagCaptureProvenance Provenance, byte[] Payload);
public sealed record ClientFortuneBagSnapshot(long Id, string GameSha256, string PackageIndexSha256,
    string PayloadSha256, ushort Version, ClientFortuneBagCaptureProvenance Provenance,
    IReadOnlyList<ClientFortuneBagDefinition> Bags);
public sealed record ClientFortuneBagImportReport(string Database, int Existing, int Added,
    int Snapshots, int Bags, int Entries, string PayloadSha256);

public static class ClientFortuneBagPayloadReader
{
    public static (ushort Version, IReadOnlyList<ClientFortuneBagDefinition> Bags) Read(ReadOnlySpan<byte> payload)
    {
        var offset = 0;
        if (U16(payload, ref offset) != 46230) throw new InvalidDataException("Fortune source requires current S46230.");
        var version = U16(payload, ref offset);
        var count = U16(payload, ref offset);
        var bags = new List<ClientFortuneBagDefinition>(count);
        for (var i = 0; i < count; i++)
        {
            var item = U32(payload, ref offset);
            var field = U16(payload, ref offset);
            var entries = new ClientFortuneBagEntry[U16(payload, ref offset)];
            for (var j = 0; j < entries.Length; j++)
            {
                var id = U32(payload, ref offset);
                var quantity = U16(payload, ref offset);
                var sort = U16(payload, ref offset);
                var raw8 = U32(payload, ref offset);
                Require(payload, offset, 1);
                var raw12 = payload[offset++];
                var group = U32(payload, ref offset);
                var property = U32(payload, ref offset);
                var weight = U32(payload, ref offset);
                if (id == 0 || quantity == 0) throw new InvalidDataException("Fortune item ID and quantity require positive native values.");
                entries[j] = new(j, id, quantity, sort, raw8, raw12, group, property, weight);
            }
            if (item == 0 || entries.Length == 0) throw new InvalidDataException("Fortune bag ID or contents is empty.");
            bags.Add(new(i, item, field, Array.AsReadOnly(entries)));
        }
        Require(payload, offset, 1);
        if (payload[offset++] != 1 || offset != payload.Length || count == 0
            || bags.Select(b => b.ItemId).Distinct().Count() != count)
            throw new InvalidDataException("Fortune source must be a complete, unambiguous S46230 snapshot with exact EOF.");
        return (version, bags.AsReadOnly());
    }

    private static ushort U16(ReadOnlySpan<byte> bytes, ref int offset)
    {
        Require(bytes, offset, 2);
        var value = BinaryPrimitives.ReadUInt16LittleEndian(bytes.Slice(offset, 2));
        offset += 2;
        return value;
    }
    private static uint U32(ReadOnlySpan<byte> bytes, ref int offset)
    {
        Require(bytes, offset, 4);
        var value = BinaryPrimitives.ReadUInt32LittleEndian(bytes.Slice(offset, 4));
        offset += 4;
        return value;
    }
    private static void Require(ReadOnlySpan<byte> bytes, int offset, int length)
    {
        if (offset < 0 || length < 0 || offset > bytes.Length - length)
            throw new InvalidDataException("Fortune source ends inside a native field.");
    }
}

// This loader reads an already authorized capture. No keys, account packets or
// full plaintext are published; only the public S46230 content bytes are kept.
public static class ClientFortuneBagCaptureLoader
{
    public const string PackageBinding = "Canonical current resource snapshot; capture binds game SHA-256 but did not independently record package index SHA-256.";

#if HXSY_SQLITE_COMPATIBILITY
    public static ClientFortuneBagSnapshotInput Load(string captureDirectory, int tcpStream,
        string gameSha256, string packageIndexSha256)
    {
        ClientFortuneBagResourceStore.RequireHash(gameSha256);
        ClientFortuneBagResourceStore.RequireHash(packageIndexSha256);
        var root = Path.GetFullPath(captureDirectory);
        var capture = Path.Combine(root, "game.pcapng");
        var manifestPath = Path.Combine(root, "manifest.json");
        var decryptPath = Path.Combine(root, "decryption", $"stream-{tcpStream}-manifest.json");
        var packetsPath = Path.Combine(root, "decryption", $"stream-{tcpStream}-packets.jsonl");
        var cipherPath = Path.Combine(root, "decryption", $"stream-{tcpStream}-s2c.bin");
        var plainPath = Path.Combine(root, "decryption", $"stream-{tcpStream}-s2c-plaintext.bin");
        using var manifest = JsonDocument.Parse(File.ReadAllBytes(manifestPath));
        using var decrypt = JsonDocument.Parse(File.ReadAllBytes(decryptPath));
        var m = manifest.RootElement;
        var d = decrypt.RootElement;
        var captureHash = ClientResourceImporter.HashFile(capture);
        var cipherHash = ClientResourceImporter.HashFile(cipherPath);
        if (m.GetProperty("clientSha256").GetString() != gameSha256
            || m.GetProperty("packetFileSha256").GetString() != captureHash
            || d.GetProperty("schema_version").GetInt32() != 1
            || d.GetProperty("sample_sha256").GetString() != gameSha256
            || d.GetProperty("capture_sha256").GetString() != captureHash
            || d.GetProperty("tcp_stream").GetInt32() != tcpStream
            || d.GetProperty("directions").GetProperty("s2c").GetProperty("sha256").GetString() != cipherHash
            || d.GetProperty("plaintext_bin_format").GetString() != "message IDs and fields concatenated; frame lengths omitted")
            throw new InvalidDataException("Capture, client identity, TCP stream or decryption provenance differs.");
        var pending = new Dictionary<ushort, (MemoryStream Bytes, List<ClientFortuneBagFragment> Trace)>();
        var selected = new List<(byte[] Bytes, List<ClientFortuneBagFragment> Trace)>();
        using var plaintext = new MemoryStream();
        var directionIndex = 0;
        var previousPacketIndex = -1;
        long previousFrame = -1;
        try
        {
            foreach (var line in File.ReadLines(packetsPath))
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                using var rowDocument = JsonDocument.Parse(line);
                var row = rowDocument.RootElement;
                if (row.GetProperty("direction").GetString() != "s2c") continue;
                var bytes = Convert.FromHexString(row.GetProperty("plaintext_hex").GetString()!);
                var index = row.GetProperty("packet_index").GetInt32();
                var frame = row.GetProperty("captured_completion_frame").GetInt64();
                if (bytes.Length < 2 || row.GetProperty("direction_index").GetInt32() != ++directionIndex
                    || row.GetProperty("tcp_stream").GetInt32() != tcpStream
                    || row.GetProperty("length").GetInt32() != bytes.Length
                    || row.GetProperty("message_id").GetInt32() != BinaryPrimitives.ReadUInt16LittleEndian(bytes)
                    || index <= previousPacketIndex || frame < previousFrame)
                    throw new InvalidDataException("Captured packet ordering or native length differs.");
                previousPacketIndex = index;
                previousFrame = frame;
                plaintext.Write(bytes);
                if (BinaryPrimitives.ReadUInt16LittleEndian(bytes) != 54475) continue;
                if (bytes.Length < 10) throw new InvalidDataException("Fragment header is incomplete.");
                var group = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(2));
                var stage = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(4));
                var length = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(6));
                if (length != bytes.Length - 10 || stage > 2) throw new InvalidDataException("Fragment stage or length differs.");
                if (stage == 0 && !pending.TryAdd(group, (new(), []))) throw new InvalidDataException("Duplicate fragment start.");
                if (!pending.TryGetValue(group, out var state)) throw new InvalidDataException("Fragment continuation has no start.");
                state.Bytes.Write(bytes.AsSpan(10));
                state.Trace.Add(new(index, directionIndex, frame, group, stage, (int)length, ClientDatasetLoader.Hash(bytes)));
                if (stage != 2) continue;
                var payload = state.Bytes.ToArray();
                if (payload.Length >= 2 && BinaryPrimitives.ReadUInt16LittleEndian(payload) == 46230)
                    selected.Add((payload, state.Trace));
                state.Bytes.Dispose();
                pending.Remove(group);
            }
            var originalPlaintext = File.ReadAllBytes(plainPath);
            if (directionIndex != d.GetProperty("packet_counts").GetProperty("s2c").GetInt32()
                || !plaintext.ToArray().AsSpan().SequenceEqual(originalPlaintext)
                || pending.Count != 0 || selected.Count != 1)
                throw new InvalidDataException("Plaintext/index bytes differ, fragment groups are unfinished or S46230 is ambiguous.");
            var source = selected[0];
            _ = ClientFortuneBagPayloadReader.Read(source.Bytes);
            var provenance = new ClientFortuneBagCaptureProvenance(capture, captureHash,
                ClientResourceImporter.HashFile(manifestPath), ClientResourceImporter.HashFile(decryptPath),
                ClientResourceImporter.HashFile(packetsPath), cipherHash, ClientDatasetLoader.Hash(originalPlaintext),
                tcpStream, PackageBinding, source.Trace.AsReadOnly());
            return new(gameSha256, packageIndexSha256, provenance, source.Bytes);
        }
        finally
        {
            foreach (var state in pending.Values) state.Bytes.Dispose();
        }
    }
#endif
}

// Reads only normalized canonical content. A missing snapshot/box is a data
// gap and is not silently replaced with a hardcoded or JSON runtime loot table.
public sealed class ClientFortuneBagCatalog(string databasePath, string expectedGameSha256,
    string expectedPackageIndexSha256)
{
    private readonly ClientResourceDirectory? files;

    public ClientFortuneBagCatalog(ClientResourceCatalog resources)
        : this(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256) => files = resources.Files;

    public IReadOnlyList<ClientFortuneBagSnapshot> GetSnapshots()
    {
        if (files is not null) return files.GetFortuneSnapshots();
#if HXSY_SQLITE_COMPATIBILITY
        using var connection = ClientDataImporter.Connect(databasePath, SqliteOpenMode.ReadOnly, pooling: true);
        ClientFortuneBagResourceImporter.ValidateCore(connection, expectedGameSha256, expectedPackageIndexSha256);
        return ClientFortuneBagResourceStore.Read(connection).Select(r => r.Snapshot).ToArray();
#else
        return ClientResourceCatalog.OpenDirectory(databasePath, expectedGameSha256, expectedPackageIndexSha256).Files!.GetFortuneSnapshots();
#endif
    }
    public ClientFortuneBagSnapshot? GetCurrentSnapshot() => GetSnapshots().MaxBy(s => s.Id);
    public ClientFortuneBagDefinition? GetBagByClientId(uint itemId) =>
        GetCurrentSnapshot()?.Bags.SingleOrDefault(b => b.ItemId == itemId);
}

#if HXSY_SQLITE_COMPATIBILITY
public static class ClientFortuneBagResourceImporter
{
    // Additive publication only: existing core tables and source snapshots are
    // untouched, and readers see either the old or complete committed extension.
    // This avoids replacing a database file held by read-only consumers. Full
    // reference replacement still uses offline Publish below.
    public static ClientFortuneBagImportReport Append(string databasePath, string gameSha256,
        string packageIndexSha256, ClientFortuneBagSnapshotInput input)
    {
        if (input.GameSha256 != gameSha256 || input.PackageIndexSha256 != packageIndexSha256)
            throw new InvalidDataException("Fortune input must match the canonical client and package identities.");
        var selected = ClientFortuneBagResourceStore.Validate(0, input);
        var path = Path.GetFullPath(databasePath);
        using var connection = ClientDataImporter.Connect(path, SqliteOpenMode.ReadWrite);
        connection.DefaultTimeout = 5;
        using var transaction = connection.BeginTransaction(deferred: false);
        ValidateCore(connection, gameSha256, packageIndexSha256, transaction);
        var previous = ClientFortuneBagResourceStore.Read(connection, transaction);
        var same = previous.SingleOrDefault(r => r.Snapshot.PayloadSha256 == selected.Snapshot.PayloadSha256);
        if (same is not null && (JsonSerializer.Serialize(same.Snapshot.Provenance) != JsonSerializer.Serialize(selected.Snapshot.Provenance)
            || !same.Payload.AsSpan().SequenceEqual(selected.Payload)))
            throw new InvalidDataException("An existing fortune source must retain identical provenance and original bytes.");
        var added = same is null ? 1 : 0;
        if (added != 0)
        {
            ClientFortuneBagResourceStore.Create(connection, transaction);
            ClientFortuneBagResourceStore.Insert(connection, transaction, selected);
            if (ClientFortuneBagResourceStore.Read(connection, transaction).Count != previous.Count + 1)
                throw new InvalidDataException("Fortune snapshot count differs before commit.");
        }
        transaction.Commit();
        return new(path, previous.Count, added, previous.Count + added, selected.Snapshot.Bags.Count,
            selected.Snapshot.Bags.Sum(b => b.Entries.Count), selected.Snapshot.PayloadSha256);
    }

    // Call only after consumers are stopped. The parent coordinates publication;
    // preparing/validating inputs never writes the canonical reference database.
    public static ClientFortuneBagImportReport Publish(string databasePath, string gameSha256,
        string packageIndexSha256, ClientFortuneBagSnapshotInput input)
    {
        var path = Path.GetFullPath(databasePath);
        ClientResourceImporter.EnsureOffline(path);
        var fingerprint = ClientResourceImporter.HashFile(path);
        List<ClientFortuneBagResourceStore.Archive> previous;
        using (var original = ClientDataImporter.Connect(path, SqliteOpenMode.ReadOnly))
        {
            ValidateCore(original, gameSha256, packageIndexSha256);
            previous = ClientFortuneBagResourceStore.Read(original);
        }
        if (input.GameSha256 != gameSha256 || input.PackageIndexSha256 != packageIndexSha256)
            throw new InvalidDataException("Fortune input must match the canonical client and package identities.");
        var selected = ClientFortuneBagResourceStore.Validate(0, input);
        var same = previous.SingleOrDefault(r => r.Snapshot.PayloadSha256 == selected.Snapshot.PayloadSha256);
        if (same is not null && (JsonSerializer.Serialize(same.Snapshot.Provenance) != JsonSerializer.Serialize(selected.Snapshot.Provenance)
            || !same.Payload.AsSpan().SequenceEqual(selected.Payload)))
            throw new InvalidDataException("An existing fortune source must retain identical provenance and original bytes.");
        var added = same is null ? 1 : 0;
        var report = new ClientFortuneBagImportReport(path, previous.Count, added, previous.Count + added,
            selected.Snapshot.Bags.Count, selected.Snapshot.Bags.Sum(b => b.Entries.Count), selected.Snapshot.PayloadSha256);
        if (added == 0)
        {
            ClientResourceImporter.EnsureOffline(path);
            if (fingerprint != ClientResourceImporter.HashFile(path)) throw new IOException("Reference changed during fortune verification.");
            return report;
        }
        var candidate = path + "." + Guid.NewGuid().ToString("N") + ".building";
        try
        {
            File.Copy(path, candidate, overwrite: false);
            using (var connection = ClientDataImporter.Connect(candidate, SqliteOpenMode.ReadWrite))
            {
                ClientResourceSchema.Execute(connection, null, "PRAGMA journal_mode=DELETE; PRAGMA synchronous=FULL;");
                using var transaction = connection.BeginTransaction();
                ClientFortuneBagResourceStore.Create(connection, transaction);
                ClientFortuneBagResourceStore.Insert(connection, transaction, selected);
                transaction.Commit();
            }
            using (var verify = ClientDataImporter.Connect(candidate, SqliteOpenMode.ReadOnly))
            {
                ValidateCore(verify, gameSha256, packageIndexSha256);
                if (ClientFortuneBagResourceStore.Read(verify).Count != report.Snapshots) throw new InvalidDataException("Fortune snapshot count differs.");
                using var command = verify.CreateCommand();
                command.CommandText = "PRAGMA integrity_check;";
                if ((string?)command.ExecuteScalar() != "ok") throw new InvalidDataException("Fortune reference integrity check failed.");
                command.CommandText = "PRAGMA foreign_key_check;";
                using var keys = command.ExecuteReader();
                if (keys.Read()) throw new InvalidDataException("Fortune reference foreign keys differ.");
            }
            ClientResourceImporter.EnsureOffline(path);
            if (fingerprint != ClientResourceImporter.HashFile(path)) throw new IOException("Reference changed during fortune publication.");
            File.Replace(candidate, path, destinationBackupFileName: null);
            return report;
        }
        finally
        {
            if (File.Exists(candidate)) File.Delete(candidate);
            if (File.Exists(candidate + "-journal")) File.Delete(candidate + "-journal");
        }
    }

    internal static void ValidateCore(SqliteConnection connection, string game, string package, SqliteTransaction? transaction = null)
    {
        ClientDataImporter.ValidateIdentity(connection, game, package, transaction);
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "PRAGMA user_version;";
        if (Convert.ToInt32(command.ExecuteScalar()) != ClientResourceSchema.Version)
            throw new InvalidDataException("Fortune content requires normalized reference schema5.");
    }
}

#endif
internal static class ClientFortuneBagResourceStore
{
    internal const string Evidence = "docs/history/implementation/items/item-batch-fortune-source-20261009.md; Impact 21b311448cd9: S46230 -> 0x14051C960 -> 0x14051C910 -> 0x140930720/0x140931E60/0x14092B010";
    internal sealed record Archive(ClientFortuneBagSnapshot Snapshot, byte[] Payload);
    private static readonly (string Column, string Status, string Meaning)[] Fields =
    [
        ("client_id", "confirmed", "Original outer bag item ID, not SQLite row ID"),
        ("outer_field_raw", "unknown", "Outer record native uint16 at wire offset4; preserve without assigning a counter meaning"),
        ("item_id", "confirmed", "Reward item ID at entry wire/memory offset0"),
        ("quantity", "confirmed", "Native uint16 at entry wire/memory offset4; current store checks current item stack bound"),
        ("sort_key_raw", "partial", "Native uint16 at offset6; current comparator sorts group then signed sort key, item ID and quantity"),
        ("field8_raw", "unknown", "Native uint32 at entry wire/memory offset8"),
        ("field12_raw", "partial", "Native uint8 at offset12; probability preview filters zero under one display option"),
        ("draw_group", "confirmed", "Entry wire offset13 / memory16; ordinary groups use relative weights, group98 fixed1e8 denominator"),
        ("item_property_raw", "partial", "Entry wire offset17 / memory20; tooltip clone passes value through 0x1404B9170"),
        ("weight", "confirmed", "Entry wire offset21 / memory24; displayed relative weight or group98 fixed1e8 probability"),
        ("payload", "confirmed", "Original complete current S46230 bytes only; excludes auth packets and decryption keys"),
        ("provenance_json", "confirmed", "Capture/manifest/index/cipher/plaintext hashes and exact public-content fragment trace; package binding states capture limitation")
    ];
    internal static readonly string[] TableNames = ["fortune_content_metadata", "fortune_content_fields", "fortune_content_snapshots", "fortune_content_bags", "fortune_content_entries"];

    internal static Archive Validate(long id, ClientFortuneBagSnapshotInput input)
    {
        RequireHash(input.GameSha256);
        RequireHash(input.PackageIndexSha256);
        var p = input.Provenance;
        foreach (var value in new[] { p.CaptureSha256, p.CaptureManifestSha256, p.DecryptionManifestSha256,
            p.PacketIndexSha256, p.S2cCipherSha256, p.S2cPlaintextSha256 }) RequireHash(value);
        if (string.IsNullOrWhiteSpace(p.CapturePath) || p.TcpStream < 0 || p.PackageBinding != ClientFortuneBagCaptureLoader.PackageBinding
            || p.Fragments.Count < 2 || p.Fragments[0].Stage != 0 || p.Fragments[^1].Stage != 2
            || p.Fragments.Sum(f => (long)f.PayloadBytes) != input.Payload.Length)
            throw new InvalidDataException("Fortune capture provenance is incomplete.");
        for (var i = 0; i < p.Fragments.Count; i++)
        {
            var f = p.Fragments[i];
            RequireHash(f.Sha256);
            if (f.PacketIndex < 0 || f.DirectionIndex < 1 || f.CompletionFrame < 0 || f.PayloadBytes < 0
                || f.Group != p.Fragments[0].Group || f.Stage != (i == 0 ? 0 : i == p.Fragments.Count - 1 ? 2 : 1)
                || i > 0 && (f.PacketIndex <= p.Fragments[i - 1].PacketIndex
                    || f.DirectionIndex <= p.Fragments[i - 1].DirectionIndex || f.CompletionFrame < p.Fragments[i - 1].CompletionFrame))
                throw new InvalidDataException("Fortune content fragment trace differs.");
        }
        var (version, bags) = ClientFortuneBagPayloadReader.Read(input.Payload);
        return new(new(id, input.GameSha256, input.PackageIndexSha256, ClientDatasetLoader.Hash(input.Payload), version,
            p with { Fragments = Array.AsReadOnly(p.Fragments.ToArray()) }, bags), input.Payload.ToArray());
    }

#if HXSY_SQLITE_COMPATIBILITY
    internal static List<Archive> Read(SqliteConnection connection, SqliteTransaction? transaction = null)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT count(*) FROM sqlite_master WHERE type='table' AND name LIKE 'fortune_content_%';";
        var count = Convert.ToInt32(command.ExecuteScalar());
        if (count == 0) return [];
        if (count != TableNames.Length) throw new InvalidDataException("Incomplete fortune content extension.");
        command.CommandText = "SELECT singleton,extension_version,evidence FROM fortune_content_metadata;";
        using (var metadata = command.ExecuteReader())
            if (!metadata.Read() || metadata.GetInt32(0) != 1 || metadata.GetInt32(1) != 1 || metadata.GetString(2) != Evidence || metadata.Read())
                throw new InvalidDataException("Unsupported fortune content extension or evidence.");
        command.CommandText = "SELECT sql_column,meaning_status,meaning,evidence FROM fortune_content_fields ORDER BY id;";
        using (var fields = command.ExecuteReader())
        {
            foreach (var field in Fields)
                if (!fields.Read() || fields.GetString(0) != field.Column || fields.GetString(1) != field.Status
                    || fields.GetString(2) != field.Meaning || fields.GetString(3) != Evidence)
                    throw new InvalidDataException("Fortune field dictionary differs.");
            if (fields.Read()) throw new InvalidDataException("Unexpected fortune field dictionary row.");
        }
        var result = new List<Archive>();
        command.CommandText = "SELECT id,game_sha256,packageindex_sha256,payload_sha256,version,provenance_json,payload FROM fortune_content_snapshots ORDER BY id;";
        using (var reader = command.ExecuteReader())
            while (reader.Read())
            {
                var p = JsonSerializer.Deserialize<ClientFortuneBagCaptureProvenance>(reader.GetString(5))
                    ?? throw new InvalidDataException("Fortune capture provenance is absent.");
                var item = Validate(reader.GetInt64(0), new(reader.GetString(1), reader.GetString(2), p, (byte[])reader[6]));
                if (item.Snapshot.Id <= 0 || item.Snapshot.PayloadSha256 != reader.GetString(3) || item.Snapshot.Version != reader.GetInt32(4))
                    throw new InvalidDataException("Stored fortune payload identity differs.");
                result.Add(item);
            }
        foreach (var item in result)
        {
            ClientDataImporter.ValidateIdentity(connection, item.Snapshot.GameSha256, item.Snapshot.PackageIndexSha256, transaction);
            ValidateRows(connection, item.Snapshot, transaction);
        }
        command.CommandText = "SELECT count(*) FROM fortune_content_bags WHERE snapshot_id NOT IN (SELECT id FROM fortune_content_snapshots);";
        if (Convert.ToInt32(command.ExecuteScalar()) != 0) throw new InvalidDataException("Orphaned fortune bag source.");
        command.CommandText = "SELECT count(*) FROM fortune_content_entries WHERE bag_id NOT IN (SELECT id FROM fortune_content_bags);";
        if (Convert.ToInt32(command.ExecuteScalar()) != 0) throw new InvalidDataException("Orphaned fortune entry source.");
        if (result.Count == 0) throw new InvalidDataException("Empty fortune source extension.");
        return result;
    }

    private static void ValidateRows(SqliteConnection connection, ClientFortuneBagSnapshot snapshot, SqliteTransaction? transaction)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT id,source_ordinal,client_id,outer_field_raw FROM fortune_content_bags WHERE snapshot_id=$snapshot ORDER BY source_ordinal;";
        command.Parameters.AddWithValue("$snapshot", snapshot.Id);
        var bagIds = new List<long>();
        using (var reader = command.ExecuteReader())
        {
            foreach (var b in snapshot.Bags)
            {
                if (!reader.Read() || reader.GetInt64(0) <= 0 || reader.GetInt32(1) != b.Ordinal
                    || reader.GetInt64(2) != b.ItemId || reader.GetInt32(3) != b.OuterFieldRaw)
                    throw new InvalidDataException("Fortune normalized bag differs from original payload.");
                bagIds.Add(reader.GetInt64(0));
            }
            if (reader.Read()) throw new InvalidDataException("Unexpected normalized fortune bag.");
        }
        command.Parameters.Clear();
        command.CommandText = "SELECT source_ordinal,item_id,quantity,sort_key_raw,field8_raw,field12_raw,draw_group,item_property_raw,weight FROM fortune_content_entries WHERE bag_id=$bag ORDER BY source_ordinal;";
        command.Parameters.AddWithValue("$bag", 0L);
        for (var i = 0; i < snapshot.Bags.Count; i++)
        {
            command.Parameters["$bag"].Value = bagIds[i];
            using var reader = command.ExecuteReader();
            foreach (var e in snapshot.Bags[i].Entries)
                if (!reader.Read() || reader.GetInt32(0) != e.Ordinal || reader.GetInt64(1) != e.ItemId || reader.GetInt32(2) != e.Quantity
                    || reader.GetInt32(3) != e.SortKeyRaw || reader.GetInt64(4) != e.Field8Raw || reader.GetInt32(5) != e.Field12Raw
                    || reader.GetInt64(6) != e.DrawGroup || reader.GetInt64(7) != e.ItemPropertyRaw || reader.GetInt64(8) != e.Weight)
                    throw new InvalidDataException("Fortune normalized entry differs from original payload.");
            if (reader.Read()) throw new InvalidDataException("Unexpected normalized fortune entry.");
        }
    }

    internal static void Create(SqliteConnection connection, SqliteTransaction transaction)
    {
        ClientResourceSchema.Execute(connection, transaction, """
            CREATE TABLE IF NOT EXISTS fortune_content_metadata(id INTEGER PRIMARY KEY AUTOINCREMENT,
                singleton INTEGER NOT NULL UNIQUE CHECK(singleton=1),extension_version INTEGER NOT NULL,evidence TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS fortune_content_fields(id INTEGER PRIMARY KEY AUTOINCREMENT,
                sql_column TEXT NOT NULL UNIQUE,meaning_status TEXT NOT NULL,meaning TEXT NOT NULL,evidence TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS fortune_content_snapshots(id INTEGER PRIMARY KEY AUTOINCREMENT,
                game_sha256 TEXT NOT NULL,packageindex_sha256 TEXT NOT NULL,payload_sha256 TEXT NOT NULL UNIQUE,
                version INTEGER NOT NULL,provenance_json TEXT NOT NULL,payload BLOB NOT NULL);
            CREATE TABLE IF NOT EXISTS fortune_content_bags(id INTEGER PRIMARY KEY AUTOINCREMENT,
                snapshot_id INTEGER NOT NULL REFERENCES fortune_content_snapshots(id),source_ordinal INTEGER NOT NULL,
                client_id INTEGER NOT NULL,outer_field_raw INTEGER NOT NULL,UNIQUE(snapshot_id,source_ordinal),UNIQUE(snapshot_id,client_id));
            CREATE TABLE IF NOT EXISTS fortune_content_entries(id INTEGER PRIMARY KEY AUTOINCREMENT,
                bag_id INTEGER NOT NULL REFERENCES fortune_content_bags(id),source_ordinal INTEGER NOT NULL,
                item_id INTEGER NOT NULL,quantity INTEGER NOT NULL,sort_key_raw INTEGER NOT NULL,field8_raw INTEGER NOT NULL,
                field12_raw INTEGER NOT NULL,draw_group INTEGER NOT NULL,item_property_raw INTEGER NOT NULL,weight INTEGER NOT NULL,
                UNIQUE(bag_id,source_ordinal));
            """);
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "INSERT INTO fortune_content_metadata(singleton,extension_version,evidence) SELECT 1,1,$evidence WHERE NOT EXISTS(SELECT 1 FROM fortune_content_metadata);";
        command.Parameters.AddWithValue("$evidence", Evidence);
        command.ExecuteNonQuery();
        command.CommandText = "INSERT INTO fortune_content_fields(sql_column,meaning_status,meaning,evidence) SELECT $column,$status,$meaning,$evidence WHERE NOT EXISTS(SELECT 1 FROM fortune_content_fields WHERE sql_column=$column);";
        command.Parameters.AddWithValue("$column", "");
        command.Parameters.AddWithValue("$status", "");
        command.Parameters.AddWithValue("$meaning", "");
        foreach (var field in Fields)
        {
            command.Parameters["$column"].Value = field.Column;
            command.Parameters["$status"].Value = field.Status;
            command.Parameters["$meaning"].Value = field.Meaning;
            command.ExecuteNonQuery();
        }
    }

    internal static void Insert(SqliteConnection connection, SqliteTransaction transaction, Archive item)
    {
        var snapshot = item.Snapshot;
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "INSERT INTO fortune_content_snapshots(id,game_sha256,packageindex_sha256,payload_sha256,version,provenance_json,payload) VALUES($id,$game,$index,$sha,$version,$provenance,$payload) RETURNING id;";
        command.Parameters.AddWithValue("$id", snapshot.Id == 0 ? DBNull.Value : snapshot.Id);
        command.Parameters.AddWithValue("$game", snapshot.GameSha256);
        command.Parameters.AddWithValue("$index", snapshot.PackageIndexSha256);
        command.Parameters.AddWithValue("$sha", snapshot.PayloadSha256);
        command.Parameters.AddWithValue("$version", snapshot.Version);
        command.Parameters.AddWithValue("$provenance", JsonSerializer.Serialize(snapshot.Provenance));
        command.Parameters.Add("$payload", SqliteType.Blob).Value = item.Payload;
        var snapshotId = Convert.ToInt64(command.ExecuteScalar());
        foreach (var bag in snapshot.Bags)
        {
            command.Parameters.Clear();
            command.CommandText = "INSERT INTO fortune_content_bags(snapshot_id,source_ordinal,client_id,outer_field_raw) VALUES($snapshot,$ordinal,$item,$raw) RETURNING id;";
            command.Parameters.AddWithValue("$snapshot", snapshotId);
            command.Parameters.AddWithValue("$ordinal", bag.Ordinal);
            command.Parameters.AddWithValue("$item", bag.ItemId);
            command.Parameters.AddWithValue("$raw", bag.OuterFieldRaw);
            var bagId = Convert.ToInt64(command.ExecuteScalar());
            command.Parameters.Clear();
            command.CommandText = "INSERT INTO fortune_content_entries(bag_id,source_ordinal,item_id,quantity,sort_key_raw,field8_raw,field12_raw,draw_group,item_property_raw,weight) VALUES($bag,$ordinal,$item,$quantity,$sort,$raw8,$raw12,$group,$property,$weight);";
            foreach (var name in new[] { "$bag", "$ordinal", "$item", "$quantity", "$sort", "$raw8", "$raw12", "$group", "$property", "$weight" })
                command.Parameters.AddWithValue(name, 0L);
            command.Parameters["$bag"].Value = bagId;
            foreach (var entry in bag.Entries)
            {
                command.Parameters["$ordinal"].Value = entry.Ordinal;
                command.Parameters["$item"].Value = entry.ItemId;
                command.Parameters["$quantity"].Value = entry.Quantity;
                command.Parameters["$sort"].Value = entry.SortKeyRaw;
                command.Parameters["$raw8"].Value = entry.Field8Raw;
                command.Parameters["$raw12"].Value = entry.Field12Raw;
                command.Parameters["$group"].Value = entry.DrawGroup;
                command.Parameters["$property"].Value = entry.ItemPropertyRaw;
                command.Parameters["$weight"].Value = entry.Weight;
                command.ExecuteNonQuery();
            }
        }
    }

    internal static void Copy(SqliteConnection connection, SqliteTransaction transaction, SqliteConnection original)
    {
        var records = Read(original);
        if (records.Count == 0) return;
        Create(connection, transaction);
        // Preserve all source row IDs and sequences, including normalized children.
        foreach (var table in TableNames.Skip(2))
        {
            using var read = original.CreateCommand();
            read.CommandText = $"SELECT * FROM {table} ORDER BY id;";
            using var rows = read.ExecuteReader();
            using var write = connection.CreateCommand();
            write.Transaction = transaction;
            write.CommandText = $"INSERT INTO {table} VALUES({string.Join(',', Enumerable.Range(0, rows.FieldCount).Select(i => "$p" + i))});";
            for (var i = 0; i < rows.FieldCount; i++) write.Parameters.AddWithValue("$p" + i, DBNull.Value);
            while (rows.Read())
            {
                for (var i = 0; i < rows.FieldCount; i++) write.Parameters[i].Value = rows.GetValue(i);
                write.ExecuteNonQuery();
            }
            using var sequence = original.CreateCommand();
            sequence.CommandText = "SELECT seq FROM sqlite_sequence WHERE name=$name;";
            sequence.Parameters.AddWithValue("$name", table);
            var value = sequence.ExecuteScalar();
            if (value is null) continue;
            using var reserve = connection.CreateCommand();
            reserve.Transaction = transaction;
            reserve.CommandText = "UPDATE sqlite_sequence SET seq=max(seq,$seq) WHERE name=$name;";
            reserve.Parameters.AddWithValue("$name", table);
            reserve.Parameters.AddWithValue("$seq", value);
            reserve.ExecuteNonQuery();
        }
    }

#endif
    internal static void RequireHash(string value)
    {
        if (value.Length != 64 || value.Any(c => !(c is >= '0' and <= '9' or >= 'a' and <= 'f')))
            throw new InvalidDataException("Fortune source requires a complete lowercase SHA-256.");
    }
}
