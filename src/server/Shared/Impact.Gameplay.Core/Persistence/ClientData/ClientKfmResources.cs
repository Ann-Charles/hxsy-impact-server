using System.Buffers.Binary;
using System.Text;
#if HXSY_SQLITE_COMPATIBILITY
using Microsoft.Data.Sqlite;
#endif

namespace Impact.Server.Persistence.ClientData;

public sealed record ClientKfmPrefix(string Version, string NifPath, string ModelKey, int NifByteOffset, int NifByteLength);

// Only the current, evidenced prefix is parsed. This does not establish that
// an actor has loaded a particular animation or select its live action family.
public static class ClientKfmPrefixReader
{
    private static readonly byte[] Header = Encoding.ASCII.GetBytes(";Gamebryo KFM File Version 2.2.0.0b\n");

    public static ClientKfmPrefix Read(ReadOnlySpan<byte> payload)
    {
        var start = Header.Length + 5;
        if (payload.Length < start || !payload[..Header.Length].SequenceEqual(Header) || payload[Header.Length] != 1)
            throw new InvalidDataException("Only the confirmed current KFM 2.2.0.0b little-endian prefix is supported.");
        var count = BinaryPrimitives.ReadInt32LittleEndian(payload.Slice(Header.Length + 1, 4));
        if (count <= 0 || count > payload.Length - start)
            throw new InvalidDataException("KFM NIF filename length is empty, negative or outside the resource.");
        var bytes = payload.Slice(start, count);
        foreach (var value in bytes)
            if (value is < 32 or > 126) throw new InvalidDataException("KFM NIF filename requires the evidenced printable ASCII subset.");
        var path = Encoding.ASCII.GetString(bytes);
        var basename = path.Replace('\\', '/').Split('/')[^1];
        var dot = basename.LastIndexOf('.');
        if (dot <= 0 || !basename[dot..].Equals(".nif", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("KFM resolved filename requires a nonempty NIF basename.");
        return new("2.2.0.0b", path, AsciiLower(basename[..dot]), start, count);
    }

    public static string NormalizeVirtualPath(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        var parts = path.Replace('\\', '/').Split('/');
        if (parts.Any(part => part == ".." || part.Contains(':')) || parts[0].Length == 0)
            throw new InvalidDataException("Model resource lookup requires a relative virtual path without traversal.");
        var value = string.Join('/', parts.Where(part => part != "." && part.Length != 0));
        if (value.Length == 0 || value.Any(c => c is < ' ' or > '~'))
            throw new InvalidDataException("Model resource virtual path requires nonempty printable ASCII.");
        return AsciiLower(value);
    }

    public static string BiologyResourceHash(string virtualPath)
    {
        var path = NormalizeVirtualPath(virtualPath);
        if (!path.StartsWith("biology/", StringComparison.Ordinal) || path[8..].Contains('/'))
            throw new InvalidDataException("The evidenced KFM resource binding requires an original biology basename.");
        return ModelResourceHash(path);
    }

    // Current player body selection 1403C3970 -> 14047E5D0 uses type6,
    // directory char/model + ../<body>.kfm. Only these four body files are
    // admitted; arbitrary character resources are not implied by this evidence.
    public static string ModelResourceHash(string virtualPath)
    {
        var path = NormalizeVirtualPath(virtualPath);
        var split = path.Split('/');
        if (split.Length != 2 || split[1].Length < 4
            || !(split[0] == "biology" || split[0] == "char"
                && split[1] is "g.kfm" or "b.kfm" or "l.kfm" or "s.kfm"))
            throw new InvalidDataException("The evidenced model binding requires a biology basename or a current player body KFM.");
        ulong hash = 0;
        foreach (var value in split[1] + split[0]) hash = unchecked(hash * 16777619 ^ (byte)value);
        return hash.ToString("x16", System.Globalization.CultureInfo.InvariantCulture);
    }

    private static string AsciiLower(string text) => string.Concat(text.Select(c => c is >= 'A' and <= 'Z' ? (char)(c + 32) : c));
}

public sealed record ClientKfmResourceInput(string VirtualPath, string ResourceHash, string Sha256,
    string ContainerPath, string ContainerSha256, long ContainerOffset, int CompressedSize,
    int UncompressedSize, string IndexChecksumRaw, string IndexStampRaw, byte[] Payload);

public sealed record ClientKfmResource(long Id, string VirtualPath, string ResourceHash, string Sha256,
    string ContainerPath, string ContainerSha256, long ContainerOffset, int CompressedSize,
    int UncompressedSize, string IndexChecksumRaw, string IndexStampRaw, ClientKfmPrefix Prefix)
{
    public string Evidence => ClientKfmResourceStore.Evidence;
}

public sealed record ClientKfmImportReport(string Database, int Existing, int Added, int Total,
    string GameSha256, string PackageIndexSha256);

#if HXSY_SQLITE_COMPATIBILITY
public static class ClientKfmResourceImporter
{
    // Additions retain every existing model identity and payload. A bounded
    // SQLite transaction also materializes the matching action registries;
    // readers see either complete generation, without replacing an open file.
    public static ClientKfmImportReport Append(string databasePath, string gameSha256,
        string packageIndexSha256, IReadOnlyList<ClientKfmResourceInput> resources)
    {
        var selected = resources.Select(input => ClientKfmResourceStore.Validate(0, input)).ToArray();
        if (selected.Select(a => a.Resource.VirtualPath).Distinct(StringComparer.Ordinal).Count() != selected.Length
            || selected.Select(a => a.Resource.ResourceHash).Distinct(StringComparer.Ordinal).Count() != selected.Length)
            throw new InvalidDataException("Model append contains duplicate original identities.");
        using var connection = ClientDataImporter.Connect(databasePath, SqliteOpenMode.ReadWrite);
        connection.DefaultTimeout = 1;
        using var transaction = connection.BeginTransaction(deferred: false);
        ValidateCore(connection, gameSha256, packageIndexSha256, transaction);
        var previous = ClientKfmResourceStore.Read(connection, transaction);
        ClientKfmResourceStore.Create(connection, transaction);
        var added = 0;
        foreach (var item in selected)
        {
            var old = previous.SingleOrDefault(a => a.Resource.VirtualPath == item.Resource.VirtualPath
                || a.Resource.ResourceHash == item.Resource.ResourceHash);
            if (old is not null)
            {
                if (old.Resource with { Id = 0 } != item.Resource || !old.Payload.AsSpan().SequenceEqual(item.Payload))
                    throw new InvalidDataException("Existing model identity, provenance or bytes differ.");
                continue;
            }
            ClientKfmResourceStore.Insert(connection, transaction, item);
            added++;
        }
        var complete = ClientKfmResourceStore.Read(connection, transaction);
        if (complete.Count != previous.Count + added) throw new InvalidDataException("Model append coverage differs.");
        ClientModelActionStore.Synchronize(connection, transaction, complete);
        ClientModelActionStore.Verify(connection, complete, transaction);
        transaction.Commit();
        return new(Path.GetFullPath(databasePath), previous.Count, added, complete.Count, gameSha256, packageIndexSha256);
    }

    // Call after stopping consumers; absence of SQLite sidecars alone does not
    // prove that a read-only server/GM process is offline.
    public static ClientKfmImportReport Publish(string databasePath, string gameSha256,
        string packageIndexSha256, IReadOnlyList<ClientKfmResourceInput> resources)
    {
        var path = Path.GetFullPath(databasePath);
        ClientResourceImporter.EnsureOffline(path);
        var fingerprint = ClientResourceImporter.HashFile(path);
        List<ClientKfmResourceStore.Archive> previous;
        using (var original = ClientDataImporter.Connect(path, SqliteOpenMode.ReadOnly))
        {
            ValidateCore(original, gameSha256, packageIndexSha256);
            previous = ClientKfmResourceStore.Read(original);
        }
        var selected = resources.Select(input => ClientKfmResourceStore.Validate(0, input)).ToArray();
        if (selected.Select(item => item.Resource.VirtualPath).Distinct(StringComparer.Ordinal).Count() != selected.Length
            || selected.Select(item => item.Resource.ResourceHash).Distinct(StringComparer.Ordinal).Count() != selected.Length)
            throw new InvalidDataException("Model import has duplicate virtual paths or resource hashes.");
        foreach (var item in selected)
        {
            var old = previous.SingleOrDefault(value => value.Resource.VirtualPath == item.Resource.VirtualPath
                || value.Resource.ResourceHash == item.Resource.ResourceHash);
            if (old is not null && (old.Resource with { Id = 0 } != item.Resource || !old.Payload.AsSpan().SequenceEqual(item.Payload)))
                throw new InvalidDataException("An existing model source must retain identical identity, provenance and bytes.");
        }
        var added = selected.Where(item => previous.All(old => old.Resource.VirtualPath != item.Resource.VirtualPath)).ToArray();
        var report = new ClientKfmImportReport(path, previous.Count, added.Length, previous.Count + added.Length,
            gameSha256, packageIndexSha256);
        if (added.Length == 0)
        {
            ClientResourceImporter.EnsureOffline(path);
            if (fingerprint != ClientResourceImporter.HashFile(path)) throw new IOException("Reference database changed during model verification.");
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
                ClientKfmResourceStore.Create(connection, transaction);
                foreach (var item in added) ClientKfmResourceStore.Insert(connection, transaction, item);
                ClientModelActionStore.Synchronize(connection, transaction, ClientKfmResourceStore.Read(connection, transaction));
                transaction.Commit();
            }
            using (var verify = ClientDataImporter.Connect(candidate, SqliteOpenMode.ReadOnly))
            {
                ValidateCore(verify, gameSha256, packageIndexSha256);
                if (ClientKfmResourceStore.Read(verify).Count != report.Total) throw new InvalidDataException("Model resource count differs.");
                ClientModelActionStore.Verify(verify, ClientKfmResourceStore.Read(verify));
                using var command = verify.CreateCommand();
                command.CommandText = "PRAGMA integrity_check;";
                if ((string?)command.ExecuteScalar() != "ok") throw new InvalidDataException("Model reference integrity check failed.");
                command.CommandText = "PRAGMA foreign_key_check;";
                using var foreignKeys = command.ExecuteReader();
                if (foreignKeys.Read()) throw new InvalidDataException("Model reference foreign keys differ.");
            }
            ClientResourceImporter.EnsureOffline(path);
            if (fingerprint != ClientResourceImporter.HashFile(path)) throw new IOException("Reference database changed during model import.");
            File.Replace(candidate, path, destinationBackupFileName: null);
            return report;
        }
        finally
        {
            if (File.Exists(candidate)) File.Delete(candidate);
            if (File.Exists(candidate + "-journal")) File.Delete(candidate + "-journal");
        }
    }

    private static void ValidateCore(SqliteConnection connection, string game, string index, SqliteTransaction? transaction = null)
    {
        ClientDataImporter.ValidateIdentity(connection, game, index, transaction);
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "PRAGMA user_version;";
        if (Convert.ToInt32(command.ExecuteScalar()) != ClientResourceSchema.Version)
            throw new InvalidDataException("Model resources require normalized reference schema5.");
    }
}

#endif
internal static class ClientKfmResourceStore
{
    internal const string Evidence = "docs/history/implementation/scene/model-ordinary-action-family-b16-20261009.md; Impact 21b311448cd9: 0x1400459F0 NIF prefix -> 0x140044710 -> 0x140EC37F0/0x140EC4D60 basename -> 0x140238E00 ASCII lower";
    internal sealed record Archive(ClientKfmResource Resource, byte[] Payload);
    private static readonly (string Column, string Meaning)[] Fields =
    [
        ("virtual_path", "Original current package virtual path; canonical relative ASCII lookup"),
        ("payload", "Complete original resource bytes; SHA-256 checked before parsing"),
        ("nif_path", "Current KFM first signed-length string at byte41, native tool+32"),
        ("model_key", "ASCII lowercase basename of actual NIF path, not the KFM filename"),
        ("nif_byte_offset", "Original prefix string byte offset; current supported layout41"),
        ("nif_byte_length", "Original signed int32 byte length at byte37")
    ];

    internal static Archive Validate(long id, ClientKfmResourceInput input)
    {
        var normalized = ClientKfmPrefixReader.NormalizeVirtualPath(input.VirtualPath);
        if (input.VirtualPath != normalized || !normalized.EndsWith(".kfm", StringComparison.Ordinal)
            || !Hex(input.ResourceHash, 16) || input.ResourceHash != ClientKfmPrefixReader.ModelResourceHash(normalized)
            || !Hex(input.Sha256, 64) || !Hex(input.ContainerSha256, 64)
            || !Hex(input.IndexChecksumRaw, 8) || !Hex(input.IndexStampRaw, 8)
            || string.IsNullOrWhiteSpace(input.ContainerPath) || input.ContainerOffset < 0 || input.CompressedSize <= 0
            || input.UncompressedSize != input.Payload.Length || ClientDatasetLoader.Hash(input.Payload) != input.Sha256)
            throw new InvalidDataException("Model source path, provenance, payload size or hash differs.");
        var prefix = ClientKfmPrefixReader.Read(input.Payload);
        return new(new(id, normalized, input.ResourceHash, input.Sha256, input.ContainerPath, input.ContainerSha256,
            input.ContainerOffset, input.CompressedSize, input.UncompressedSize, input.IndexChecksumRaw, input.IndexStampRaw, prefix), input.Payload.ToArray());
    }

#if HXSY_SQLITE_COMPATIBILITY
    internal static List<Archive> Read(SqliteConnection connection, SqliteTransaction? transaction = null,
        string? virtualPath = null)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT count(*) FROM sqlite_master WHERE type='table' AND name IN ('model_resource_metadata','model_resource_fields','model_resources');";
        var count = Convert.ToInt32(command.ExecuteScalar());
        if (count == 0) return [];
        if (count != 3) throw new InvalidDataException("Incomplete model resource extension.");
        command.CommandText = "SELECT singleton,extension_version,evidence FROM model_resource_metadata;";
        using (var metadata = command.ExecuteReader())
            if (!metadata.Read() || metadata.GetInt32(0) != 1 || metadata.GetInt32(1) != 1 || metadata.GetString(2) != Evidence || metadata.Read())
                throw new InvalidDataException("Unsupported model resource extension or evidence.");
        command.CommandText = "SELECT sql_column,meaning_status,meaning,evidence FROM model_resource_fields ORDER BY id;";
        using (var fields = command.ExecuteReader())
        {
            foreach (var field in Fields)
                if (!fields.Read() || fields.GetString(0) != field.Column || fields.GetString(1) != "confirmed"
                    || fields.GetString(2) != field.Meaning || fields.GetString(3) != Evidence)
                    throw new InvalidDataException("Model resource field dictionary differs.");
            if (fields.Read()) throw new InvalidDataException("Unexpected model resource field dictionary row.");
        }
        command.CommandText = """
            SELECT id,virtual_path,resource_hash,sha256,container_path,container_sha256,container_offset,
                compressed_size,uncompressed_size,index_checksum_raw,index_stamp_raw,payload,
                kfm_version,nif_path,model_key,nif_byte_offset,nif_byte_length FROM model_resources
            """;
        command.CommandText += virtualPath is null ? " ORDER BY id;" : " WHERE virtual_path=$path ORDER BY id;";
        if (virtualPath is not null) command.Parameters.AddWithValue("$path", virtualPath);
        var result = new List<Archive>();
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            var item = Validate(reader.GetInt64(0), new(reader.GetString(1), reader.GetString(2), reader.GetString(3),
                reader.GetString(4), reader.GetString(5), reader.GetInt64(6), reader.GetInt32(7), reader.GetInt32(8),
                reader.GetString(9), reader.GetString(10), (byte[])reader[11]));
            var stored = new ClientKfmPrefix(reader.GetString(12), reader.GetString(13), reader.GetString(14), reader.GetInt32(15), reader.GetInt32(16));
            if (item.Resource.Id <= 0 || stored != item.Resource.Prefix) throw new InvalidDataException("Stored model prefix differs from original bytes.");
            result.Add(item);
        }
        if (virtualPath is null && result.Count == 0 || result.Select(item => item.Resource.VirtualPath).Distinct().Count() != result.Count
            || result.Select(item => item.Resource.ResourceHash).Distinct().Count() != result.Count)
            throw new InvalidDataException("Empty or ambiguous model source extension.");
        return result;
    }

    internal static void Create(SqliteConnection connection, SqliteTransaction transaction)
    {
        ClientResourceSchema.Execute(connection, transaction, """
            CREATE TABLE IF NOT EXISTS model_resource_metadata(id INTEGER PRIMARY KEY AUTOINCREMENT,
                singleton INTEGER NOT NULL UNIQUE CHECK(singleton=1),extension_version INTEGER NOT NULL,evidence TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS model_resource_fields(id INTEGER PRIMARY KEY AUTOINCREMENT,
                sql_column TEXT NOT NULL UNIQUE,meaning_status TEXT NOT NULL,meaning TEXT NOT NULL,evidence TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS model_resources(id INTEGER PRIMARY KEY AUTOINCREMENT,
                virtual_path TEXT NOT NULL UNIQUE,resource_hash TEXT NOT NULL UNIQUE,sha256 TEXT NOT NULL,
                container_path TEXT NOT NULL,container_sha256 TEXT NOT NULL,container_offset INTEGER NOT NULL,
                compressed_size INTEGER NOT NULL,uncompressed_size INTEGER NOT NULL,index_checksum_raw TEXT NOT NULL,
                index_stamp_raw TEXT NOT NULL,payload BLOB NOT NULL,kfm_version TEXT NOT NULL,nif_path TEXT NOT NULL,
                model_key TEXT NOT NULL,nif_byte_offset INTEGER NOT NULL,nif_byte_length INTEGER NOT NULL);
            """);
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "INSERT INTO model_resource_metadata(singleton,extension_version,evidence) SELECT 1,1,$evidence WHERE NOT EXISTS(SELECT 1 FROM model_resource_metadata);";
        command.Parameters.AddWithValue("$evidence", Evidence);
        command.ExecuteNonQuery();
        command.CommandText = "INSERT INTO model_resource_fields(sql_column,meaning_status,meaning,evidence) SELECT $column,'confirmed',$meaning,$evidence WHERE NOT EXISTS(SELECT 1 FROM model_resource_fields WHERE sql_column=$column);";
        command.Parameters.AddWithValue("$column", "");
        command.Parameters.AddWithValue("$meaning", "");
        foreach (var field in Fields)
        {
            command.Parameters["$column"].Value = field.Column;
            command.Parameters["$meaning"].Value = field.Meaning;
            command.ExecuteNonQuery();
        }
    }

    internal static void Copy(SqliteConnection connection, SqliteTransaction transaction, IReadOnlyList<Archive> records, long previousSequence)
    {
        Create(connection, transaction);
        foreach (var item in records) Insert(connection, transaction, item);
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "UPDATE sqlite_sequence SET seq=max(seq,$sequence) WHERE name='model_resources';";
        command.Parameters.AddWithValue("$sequence", previousSequence);
        command.ExecuteNonQuery();
    }

    internal static void Insert(SqliteConnection connection, SqliteTransaction transaction, Archive item)
    {
        var r = item.Resource;
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT INTO model_resources(id,virtual_path,resource_hash,sha256,container_path,container_sha256,
                container_offset,compressed_size,uncompressed_size,index_checksum_raw,index_stamp_raw,payload,
                kfm_version,nif_path,model_key,nif_byte_offset,nif_byte_length)
            VALUES($id,$path,$resource,$sha,$container,$containerSha,$offset,$compressed,$size,$checksum,$stamp,
                $payload,$version,$nif,$key,$nifOffset,$nifLength);
            """;
        command.Parameters.AddWithValue("$id", r.Id == 0 ? DBNull.Value : r.Id);
        command.Parameters.AddWithValue("$path", r.VirtualPath);
        command.Parameters.AddWithValue("$resource", r.ResourceHash);
        command.Parameters.AddWithValue("$sha", r.Sha256);
        command.Parameters.AddWithValue("$container", r.ContainerPath);
        command.Parameters.AddWithValue("$containerSha", r.ContainerSha256);
        command.Parameters.AddWithValue("$offset", r.ContainerOffset);
        command.Parameters.AddWithValue("$compressed", r.CompressedSize);
        command.Parameters.AddWithValue("$size", r.UncompressedSize);
        command.Parameters.AddWithValue("$checksum", r.IndexChecksumRaw);
        command.Parameters.AddWithValue("$stamp", r.IndexStampRaw);
        command.Parameters.Add("$payload", SqliteType.Blob).Value = item.Payload;
        command.Parameters.AddWithValue("$version", r.Prefix.Version);
        command.Parameters.AddWithValue("$nif", r.Prefix.NifPath);
        command.Parameters.AddWithValue("$key", r.Prefix.ModelKey);
        command.Parameters.AddWithValue("$nifOffset", r.Prefix.NifByteOffset);
        command.Parameters.AddWithValue("$nifLength", r.Prefix.NifByteLength);
        command.ExecuteNonQuery();
    }

#endif
    private static bool Hex(string value, int length) => value.Length == length && value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
}
