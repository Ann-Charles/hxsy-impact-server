using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace Impact.Server.Persistence.ClientData;

internal static class ClientCutsceneResourceStore
{
    internal sealed record Archive(ClientCutsceneResourceInput Input, ClientCutsceneTiming Timing);
    internal const string Evidence = "Impact18.0.1.58 SHA21b311448cd9/base140000000; 14129F580 current cutscene/stem.txt; "
        + "1412A0A80 TimeLength->channel44, StartTime->48, RepeatStartTime->52; 1412A1A30 natural completion; "
        + "docs/history/implementation/quests/scene-client-trigger-completion-20261018.md";

    private static bool Exists(SqliteConnection db, SqliteTransaction? tx = null)
    {
        using var query = db.CreateCommand(); query.Transaction = tx;
        query.CommandText = "SELECT count(*) FROM sqlite_master WHERE type='table' AND name='cutscene_resources';";
        return Convert.ToInt32(query.ExecuteScalar()) == 1;
    }

    internal static void Create(SqliteConnection db, SqliteTransaction tx)
    {
        ClientResourceSchema.Execute(db, tx, """
            CREATE TABLE IF NOT EXISTS cutscene_resources(
                virtual_path TEXT PRIMARY KEY,stem TEXT NOT NULL,resource_hash TEXT NOT NULL UNIQUE,payload_sha256 TEXT NOT NULL,
                container_path TEXT NOT NULL,container_sha256 TEXT NOT NULL,container_offset INTEGER NOT NULL,
                compressed_size INTEGER NOT NULL,uncompressed_size INTEGER NOT NULL,index_checksum_raw TEXT NOT NULL,
                index_stamp_raw TEXT NOT NULL,payload BLOB NOT NULL,time_length_seconds REAL NOT NULL,
                start_time_raw REAL NOT NULL,repeat_start_time_raw REAL NOT NULL,game_sha256 TEXT NOT NULL,index_sha256 TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS cutscene_resource_sources(
                virtual_path TEXT NOT NULL REFERENCES cutscene_resources(virtual_path),scene_key TEXT NOT NULL,event_key TEXT NOT NULL,
                source_table TEXT NOT NULL,source_table_sha256 TEXT NOT NULL,raw_macro TEXT NOT NULL,
                PRIMARY KEY(virtual_path,scene_key,event_key,raw_macro));
            CREATE TABLE IF NOT EXISTS cutscene_resource_field_dictionary(
                header_key TEXT PRIMARY KEY,sql_column TEXT NOT NULL UNIQUE,meaning_status TEXT NOT NULL,evidence TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS package_resource_index(
                virtual_path TEXT PRIMARY KEY,resource_hash TEXT NOT NULL,index_sha256 TEXT NOT NULL,
                is_present INTEGER NOT NULL CHECK(is_present IN(0,1)),container_offset INTEGER,uncompressed_size INTEGER,evidence TEXT NOT NULL);
            """);
        foreach (var field in new[] { ("TimeLength", "time_length_seconds"), ("StartTime", "start_time_raw"), ("RepeatStartTime", "repeat_start_time_raw") })
        {
            using var query = db.CreateCommand(); query.Transaction = tx;
            query.CommandText = "INSERT OR IGNORE INTO cutscene_resource_field_dictionary VALUES($key,$column,'confirmed',$evidence);";
            query.Parameters.AddWithValue("$key", field.Item1); query.Parameters.AddWithValue("$column", field.Item2);
            query.Parameters.AddWithValue("$evidence", Evidence); query.ExecuteNonQuery();
        }
    }

    internal static IReadOnlyList<Archive> Read(SqliteConnection db, string? path = null, SqliteTransaction? tx = null)
    {
        if (!Exists(db, tx)) return [];
        var rows = new List<Archive>();
        using (var query = db.CreateCommand())
        {
            query.Transaction = tx;
            query.CommandText = """
                SELECT stem,resource_hash,payload_sha256,container_path,container_sha256,container_offset,compressed_size,
                    uncompressed_size,index_checksum_raw,index_stamp_raw,payload,time_length_seconds,start_time_raw,repeat_start_time_raw,
                    game_sha256,index_sha256 FROM cutscene_resources
                """ + (path is null ? " ORDER BY virtual_path;" : " WHERE virtual_path=$path;");
            if (path is not null) query.Parameters.AddWithValue("$path", path);
            using var row = query.ExecuteReader();
            while (row.Read())
            {
                var input = new ClientCutsceneResourceInput(row.GetString(0), row.GetString(1), row.GetString(2), row.GetString(3),
                    row.GetString(4), row.GetInt64(5), row.GetInt32(6), (byte[])row[10])
                    { UncompressedSize = row.GetInt32(7), IndexChecksumRaw = row.GetString(8), IndexStampRaw = row.GetString(9) };
                rows.Add(new(input, new(input.Stem, row.GetDouble(11), row.GetDouble(12), row.GetDouble(13), input.ResourceHash,
                    input.Sha256, row.GetString(14), row.GetString(15))));
            }
        }
        return rows.Select(archive =>
        {
            using var query = db.CreateCommand(); query.Transaction = tx;
            query.CommandText = "SELECT scene_key,event_key,source_table,source_table_sha256,raw_macro FROM cutscene_resource_sources WHERE virtual_path=$path ORDER BY scene_key,event_key,raw_macro;";
            query.Parameters.AddWithValue("$path", ClientCutsceneTimingCatalog.VirtualPath(archive.Input.Stem));
            var sources = new List<ClientCutsceneSourceReference>(); using var row = query.ExecuteReader();
            while (row.Read()) sources.Add(new(row.GetString(0), row.GetString(1), row.GetString(2), row.GetString(3), row.GetString(4)));
            var input = archive.Input with { References = sources.AsReadOnly() };
            if (ClientCutsceneTimingCatalog.Validate(input, archive.Timing.GameSha256, archive.Timing.PackageIndexSha256) != archive.Timing)
                throw new InvalidDataException("cutscene-stored-header-differs-from-archived-bytes/" + input.Stem);
            return archive with { Input = input };
        }).ToArray();
    }

    internal static void Insert(SqliteConnection db, SqliteTransaction tx, Archive archive)
    {
        var input = archive.Input; var timing = archive.Timing;
        var path = ClientCutsceneTimingCatalog.VirtualPath(input.Stem);
        using var query = db.CreateCommand(); query.Transaction = tx;
        query.CommandText = """
            INSERT INTO cutscene_resources VALUES($path,$stem,$key,$sha,$container,$containerSha,$offset,$compressed,$size,
                $checksum,$stamp,$payload,$duration,$start,$repeat,$game,$index);
            """;
        foreach (var pair in new (string, object)[] { ("path", path), ("stem", input.Stem), ("key", input.ResourceHash), ("sha", input.Sha256),
            ("container", input.ContainerPath), ("containerSha", input.ContainerSha256), ("offset", input.ContainerOffset), ("compressed", input.CompressedSize),
            ("size", input.UncompressedSize), ("checksum", input.IndexChecksumRaw), ("stamp", input.IndexStampRaw), ("payload", input.Payload),
            ("duration", timing.TimeLengthSeconds), ("start", timing.StartTimeRaw), ("repeat", timing.RepeatStartTimeRaw),
            ("game", timing.GameSha256), ("index", timing.PackageIndexSha256) }) query.Parameters.AddWithValue("$" + pair.Item1, pair.Item2);
        query.ExecuteNonQuery();
        query.CommandText = "SELECT resource_hash,index_sha256,is_present,container_offset,uncompressed_size FROM package_resource_index WHERE virtual_path=$path;";
        using (var prior = query.ExecuteReader())
            if (prior.Read() && (prior.GetString(0) != input.ResourceHash || prior.GetString(1) != timing.PackageIndexSha256
                || prior.GetInt32(2) != 1 || prior.IsDBNull(3) || prior.GetInt64(3) != input.ContainerOffset
                || prior.IsDBNull(4) || prior.GetInt32(4) != input.UncompressedSize))
                throw new InvalidDataException("cutscene-existing-package-fact-differs/" + input.Stem);
        query.CommandText = "INSERT OR IGNORE INTO package_resource_index VALUES($path,$key,$index,1,$offset,$size,$evidence);";
        query.Parameters.AddWithValue("$evidence", Evidence); query.ExecuteNonQuery();
    }

    private static void SaveSources(SqliteConnection db, SqliteTransaction tx, ClientCutsceneResourceInput input)
    {
        foreach (var source in input.References)
        {
            using var query = db.CreateCommand(); query.Transaction = tx;
            query.CommandText = """
                SELECT e.raw_text FROM scene_event e JOIN source_tables s ON s.id=e.source_id
                WHERE e.resource_scene_key=$scene AND e.client_key=$event AND s.table_name=$table AND s.table_sha256=$hash;
                """;
            query.Parameters.AddWithValue("$scene", source.SceneKey); query.Parameters.AddWithValue("$event", source.EventKey);
            query.Parameters.AddWithValue("$table", source.SourceTable); query.Parameters.AddWithValue("$hash", source.SourceTableSha256);
            if (query.ExecuteScalar() is not string raw || !raw.Contains(source.RawMacro, StringComparison.Ordinal)
                || !System.Text.RegularExpressions.Regex.IsMatch(source.RawMacro,
                    "^Event_Play(?:Event)?CutScene\\s+" + System.Text.RegularExpressions.Regex.Escape(input.Stem) + "(?:\\s|$)",
                    System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant))
                throw new InvalidDataException("cutscene-original-script-reference-differs/" + input.Stem);
            query.CommandText = "INSERT OR IGNORE INTO cutscene_resource_sources VALUES($path,$scene,$event,$table,$hash,$macro);";
            query.Parameters.AddWithValue("$path", ClientCutsceneTimingCatalog.VirtualPath(input.Stem));
            query.Parameters.AddWithValue("$macro", source.RawMacro); query.ExecuteNonQuery();
        }
    }

    internal static void Copy(SqliteConnection db, SqliteTransaction tx, SqliteConnection original)
    {
        var rows = Read(original); if (rows.Count == 0) return;
        Create(db, tx);
        foreach (var row in rows) { Insert(db, tx, row); SaveSources(db, tx, row.Input); }
    }

    internal static int AppendManifest(string database, string game, string index, string path)
    {
        var manifest = JsonSerializer.Deserialize<ClientCutsceneImportManifest>(File.ReadAllText(path),
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? throw new InvalidDataException("cutscene-manifest-missing");
        if (manifest.GameSha256 != game || manifest.PackageIndexSha256 != index || manifest.Resources.Count > 4096)
            throw new InvalidDataException("cutscene-manifest-sample-or-count-differs");
        var rows = manifest.Resources.Select(input => new Archive(input,
            ClientCutsceneTimingCatalog.Validate(input, manifest.GameSha256, manifest.PackageIndexSha256))).ToArray();
        if (rows.Length == 0 || rows.Select(row => ClientCutsceneTimingCatalog.VirtualPath(row.Input.Stem)).Distinct().Count() != rows.Length)
            throw new InvalidDataException("cutscene-import-empty-or-duplicate-original-path");
        VerifyPackage(manifest);
        // Additive metadata transaction, like model-append: no database file
        // replacement or consumer restart, and no unrelated definition rewrite.
        using var db = ClientDataImporter.Connect(database, SqliteOpenMode.ReadWrite); db.DefaultTimeout = 1;
        ClientDataImporter.ValidateIdentity(db, manifest.GameSha256, manifest.PackageIndexSha256);
        using var tx = db.BeginTransaction(deferred: false); Create(db, tx); var added = 0;
        foreach (var row in rows)
        {
            var prior = Read(db, ClientCutsceneTimingCatalog.VirtualPath(row.Input.Stem), tx).SingleOrDefault();
            if (prior is null) { Insert(db, tx, row); added++; }
            else if (prior.Timing != row.Timing || prior.Input != row.Input with { References = prior.Input.References, Payload = prior.Input.Payload }
                || !prior.Input.Payload.AsSpan().SequenceEqual(row.Input.Payload))
                throw new InvalidDataException("cutscene-import-cannot-replace-existing-source/" + row.Input.Stem);
            SaveSources(db, tx, row.Input);
        }
        tx.Commit(); return added;
    }

    private static void VerifyPackage(ClientCutsceneImportManifest manifest)
    {
        var install = Path.GetFullPath(manifest.Installation);
        string Hash(string file) { using var stream = File.OpenRead(file); return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant(); }
        if (Hash(Path.Combine(install, "game.bin")) != manifest.GameSha256 || Hash(Path.Combine(install, "packageindex")) != manifest.PackageIndexSha256)
            throw new InvalidDataException("cutscene-installation-sample-differs");
        var index = File.ReadAllBytes(Path.Combine(install, "packageindex"));
        if (index.Length < 4 || BinaryPrimitives.ReadUInt32LittleEndian(index) != 0x20190503 || (index.Length - 4) % 24 != 0)
            throw new InvalidDataException("cutscene-package-index-layout-differs");
        var entries = new Dictionary<ulong, (uint Offset, uint Size, uint Checksum, uint Stamp)>();
        for (var at = 4; at < index.Length; at += 24)
        {
            var key = BinaryPrimitives.ReadUInt64LittleEndian(index.AsSpan(at));
            if (!entries.TryAdd(key, (BinaryPrimitives.ReadUInt32LittleEndian(index.AsSpan(at + 8)) ^ (uint)key,
                BinaryPrimitives.ReadUInt32LittleEndian(index.AsSpan(at + 12)) ^ (uint)key,
                BinaryPrimitives.ReadUInt32LittleEndian(index.AsSpan(at + 16)), BinaryPrimitives.ReadUInt32LittleEndian(index.AsSpan(at + 20)))))
                throw new InvalidDataException("cutscene-package-index-duplicate-key");
        }
        var hashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var input in manifest.Resources)
        {
            var key = ulong.Parse(input.ResourceHash, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            if (!entries.TryGetValue(key, out var entry) || input.ContainerOffset != entry.Offset || input.UncompressedSize != entry.Size
                || input.IndexChecksumRaw != entry.Checksum.ToString("x8") || input.IndexStampRaw != entry.Stamp.ToString("x8"))
                throw new InvalidDataException("cutscene-package-original-entry-differs");
            var name = input.Stem.ToLowerInvariant() + ".txt"; uint bucket = 0;
            foreach (var c in name[..4]) bucket = unchecked(bucket * 16777619 ^ (byte)c);
            var expected = Path.GetFullPath(Path.Combine(install, "nfs", (bucket >> 28).ToString("x"), bucket.ToString("x8")));
            var container = Path.GetFullPath(input.ContainerPath);
            if (!container.Equals(expected, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("cutscene-container-bucket-differs");
            if (!hashes.TryGetValue(container, out var hash)) hashes[container] = hash = Hash(container);
            if (hash != input.ContainerSha256) throw new InvalidDataException("cutscene-container-source-hash-differs");
            using var stream = File.OpenRead(container);
            if (input.ContainerOffset > stream.Length - 16L - input.CompressedSize) throw new InvalidDataException("cutscene-resource-outside-container");
            stream.Position = input.ContainerOffset; var header = new byte[16]; stream.ReadExactly(header);
            if (BinaryPrimitives.ReadUInt64LittleEndian(header) != key
                || (BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(12)) ^ (uint)key) != input.CompressedSize)
                throw new InvalidDataException("cutscene-resource-header-differs");
            var compressed = new byte[input.CompressedSize]; stream.ReadExactly(compressed);
            using var bytes = new MemoryStream(compressed, writable: false); using var decoder = new ZLibStream(bytes, CompressionMode.Decompress);
            var decoded = new byte[input.UncompressedSize]; decoder.ReadExactly(decoded);
            if (decoder.ReadByte() != -1 || !decoded.AsSpan().SequenceEqual(input.Payload)) throw new InvalidDataException("cutscene-resource-decoded-payload-differs");
        }
        if (Hash(Path.Combine(install, "game.bin")) != manifest.GameSha256 || Hash(Path.Combine(install, "packageindex")) != manifest.PackageIndexSha256)
            throw new InvalidDataException("cutscene-installation-changed-during-verification");
    }
}
