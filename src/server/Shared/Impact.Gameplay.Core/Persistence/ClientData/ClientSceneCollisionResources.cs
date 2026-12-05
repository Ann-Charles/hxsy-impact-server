using System.Buffers.Binary;
using System.Text;
using Impact.Server.Domain;
#if HXSY_SQLITE_COMPATIBILITY
using Microsoft.Data.Sqlite;
#endif

namespace Impact.Server.Persistence.ClientData;

public sealed record ClientSmpDefinition(string Version, string HeaderLabelRaw, short OriginX, short OriginY,
    ushort Width, ushort Height, int GridOffset, int GridLength)
{
    public SceneCollisionGrid CreateGrid(ReadOnlySpan<byte> payload, byte blockMask) => new(OriginX, OriginY, Width, Height,
        blockMask,
        payload.Slice(GridOffset, GridLength));
}

public static class ClientSmpReader
{
    // .58 140F36D50 -> 141022C80/BE0/C30/F10; raw labels are
    // retained as raw labels; package identity comes from map/sknodemap + original filename.
    public static ClientSmpDefinition Read(ReadOnlySpan<byte> payload)
    {
        var offset = 0;
        var version = Text(payload, ref offset);
        var name = Text(payload, ref offset);
        if (version != "SMP2.0") throw new InvalidDataException("collision-smp-version-unavailable");
        if (offset > payload.Length - 12) throw new InvalidDataException("collision-smp-prefix-truncated");
        var x = BinaryPrimitives.ReadInt16LittleEndian(payload[offset..]);
        var y = BinaryPrimitives.ReadInt16LittleEndian(payload[(offset + 2)..]);
        var width = BinaryPrimitives.ReadUInt16LittleEndian(payload[(offset + 4)..]);
        var height = BinaryPrimitives.ReadUInt16LittleEndian(payload[(offset + 6)..]);
        var length = BinaryPrimitives.ReadUInt32LittleEndian(payload[(offset + 8)..]); offset += 12;
        if (width is 0 or > 4096 || height is 0 or > 4096 || length != (long)width * height || length != payload.Length - offset)
            throw new InvalidDataException("collision-smp-grid-length-or-dimensions-unavailable");
        return new(version, name, x, y, width, height, offset, checked((int)length));
    }
    private static string Text(ReadOnlySpan<byte> payload, ref int offset)
    {
        if (offset > payload.Length - 2) throw new InvalidDataException("collision-smp-string-truncated");
        var length = BinaryPrimitives.ReadUInt16LittleEndian(payload[offset..]); offset += 2;
        if (length > 128 || offset > payload.Length - length)
            throw new InvalidDataException("collision-smp-string-length-unavailable");
        var bytes = payload.Slice(offset, length); offset += length;
        foreach (var b in bytes) if (b is < 32 or > 126) throw new InvalidDataException("collision-smp-string-not-ascii");
        return Encoding.ASCII.GetString(bytes);
    }
}

public sealed record ClientCollisionResourceInput(string ResourceName, string ResourceHash, string Sha256,
    string ContainerPath, string ContainerSha256, long ContainerOffset, int CompressedSize,
    string IndexChecksumRaw, string IndexStampRaw, byte[] Payload);
public sealed record ClientCollisionArchive(ClientCollisionResourceInput Input, ClientSmpDefinition Definition);

public static class ClientSceneCollisionResourceStore
{
    public static string VirtualPath(string name)
    {
        if (name.Length < 5 || name.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '_' && c != '.')
            || !(name.EndsWith(".smp", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".fsmp", StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("collision-original-resource-name-unavailable");
        return "map/sknodemap/" + name.ToLowerInvariant();
    }

    public const string Evidence = "Impact .58 SHA21b311448cd9: 1402F6230/140EB4ED0 map/sknodemap identity; 140F36D50 SMP2.0 reader; 141022C80 u16-sized strings; "
        + "140F25A30/140F237F0 half-cell MSB two-bit masks; docs/history/implementation/scene/scene-collision-adaptation-20261011.md";

#if HXSY_SQLITE_COMPATIBILITY
    internal static void Create(SqliteConnection db, SqliteTransaction tx)
    {
        ClientResourceSchema.Execute(db, tx, """
            CREATE TABLE IF NOT EXISTS scene_collision_resources(
              resource_name TEXT PRIMARY KEY COLLATE NOCASE,resource_hash TEXT NOT NULL UNIQUE,
              sha256 TEXT NOT NULL,container_path TEXT NOT NULL,container_sha256 TEXT NOT NULL,
              container_offset INTEGER NOT NULL,compressed_size INTEGER NOT NULL,
              index_checksum_raw TEXT NOT NULL,index_stamp_raw TEXT NOT NULL,payload BLOB NOT NULL,
              smp_version TEXT NOT NULL,origin_x INTEGER NOT NULL,origin_y INTEGER NOT NULL,
              width INTEGER NOT NULL,height INTEGER NOT NULL,grid_byte_offset INTEGER NOT NULL,grid_byte_length INTEGER NOT NULL,header_label_raw TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS scene_collision_field_dictionary(
              source_ordinal INTEGER PRIMARY KEY,sql_column TEXT NOT NULL UNIQUE,
              meaning_status TEXT NOT NULL,evidence TEXT NOT NULL);
            """);
        var fields = new[] { "smp_version", "header_label_raw", "origin_x", "origin_y", "width", "height", "grid_byte_length" };
        for (var i = 0; i < fields.Length; i++)
        {
            using var q = db.CreateCommand(); q.Transaction = tx;
            q.CommandText = "INSERT OR IGNORE INTO scene_collision_field_dictionary VALUES($ordinal,$column,'confirmed',$evidence);";
            q.Parameters.AddWithValue("$ordinal", i + 1); q.Parameters.AddWithValue("$column", fields[i]);
            q.Parameters.AddWithValue("$evidence", Evidence); q.ExecuteNonQuery();
        }
    }
    private static bool Exists(SqliteConnection db, SqliteTransaction? tx)
    {
        using var q = db.CreateCommand(); q.Transaction = tx;
        q.CommandText = "SELECT count(*) FROM sqlite_master WHERE type='table' AND name='scene_collision_resources';";
        return Convert.ToInt32(q.ExecuteScalar()) == 1;
    }
    internal static IReadOnlyList<ClientCollisionArchive> Read(SqliteConnection db, string? name = null, SqliteTransaction? tx = null)
    {
        if (!Exists(db, tx)) return [];
        using var q = db.CreateCommand(); q.Transaction = tx;
        q.CommandText = "SELECT resource_name,resource_hash,sha256,container_path,container_sha256,container_offset,compressed_size,"
            + "index_checksum_raw,index_stamp_raw,payload,smp_version,origin_x,origin_y,width,height,grid_byte_offset,grid_byte_length,header_label_raw "
            + "FROM scene_collision_resources" + (name is null ? ";" : " WHERE resource_name=$name COLLATE NOCASE;");
        if (name is not null) q.Parameters.AddWithValue("$name", name);
        var result = new List<ClientCollisionArchive>();
        using var r = q.ExecuteReader();
        while (r.Read())
        {
            var input = new ClientCollisionResourceInput(r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4),
                r.GetInt64(5), r.GetInt32(6), r.GetString(7), r.GetString(8), (byte[])r[9]);
            var archive = Validate(input);
            if (archive.Definition != new ClientSmpDefinition(r.GetString(10), r.GetString(17), checked((short)r.GetInt32(11)),
                checked((short)r.GetInt32(12)), checked((ushort)r.GetInt32(13)), checked((ushort)r.GetInt32(14)), r.GetInt32(15), r.GetInt32(16)))
                throw new InvalidDataException("collision-stored-prefix-differs-from-archived-bytes");
            result.Add(archive);
        }
        return result.AsReadOnly();
    }
#endif
    internal static ClientCollisionArchive Validate(ClientCollisionResourceInput input)
    {
        var definition = ClientSmpReader.Read(input.Payload);
        if (input.ResourceHash != ClientPackageResourceIndex.ResourceHash(VirtualPath(input.ResourceName)).ToString("x16")
            || input.Sha256 != ClientDatasetLoader.Hash(input.Payload)
            || input.ResourceHash.Length != 16 || !ulong.TryParse(input.ResourceHash, System.Globalization.NumberStyles.HexNumber,
                System.Globalization.CultureInfo.InvariantCulture, out _) || input.ContainerSha256.Length != 64
            || input.ContainerOffset < 0 || input.CompressedSize <= 0)
            throw new InvalidDataException("collision-resource-identity-or-provenance-differs");
        return new(input with { Payload = input.Payload.ToArray() }, definition);
    }
#if HXSY_SQLITE_COMPATIBILITY
    internal static void Insert(SqliteConnection db, SqliteTransaction tx, ClientCollisionArchive item)
    {
        using var q = db.CreateCommand(); q.Transaction = tx;
        q.CommandText = "INSERT INTO scene_collision_resources VALUES($name,$key,$hash,$container,$containerHash,$offset,$compressed,"
            + "$checksum,$stamp,$payload,$version,$x,$y,$width,$height,$gridOffset,$gridLength,$label);";
        var i = item.Input; var d = item.Definition;
        foreach (var pair in new (string, object)[] { ("name", i.ResourceName), ("key", i.ResourceHash), ("hash", i.Sha256),
            ("container", i.ContainerPath), ("containerHash", i.ContainerSha256), ("offset", i.ContainerOffset), ("compressed", i.CompressedSize),
            ("checksum", i.IndexChecksumRaw), ("stamp", i.IndexStampRaw), ("payload", i.Payload), ("version", d.Version),
            ("x", d.OriginX), ("y", d.OriginY), ("width", d.Width), ("height", d.Height), ("gridOffset", d.GridOffset), ("gridLength", d.GridLength), ("label", d.HeaderLabelRaw) })
            q.Parameters.AddWithValue("$" + pair.Item1, pair.Item2);
        q.ExecuteNonQuery();
    }
    public static int Append(string path, string gameHash, string indexHash, IReadOnlyList<ClientCollisionResourceInput> inputs,
        bool registerFieldEvidence = true)
    {
        var selected = inputs.Select(Validate).ToArray();
        if (selected.Select(i => i.Input.ResourceName).Distinct(StringComparer.OrdinalIgnoreCase).Count() != selected.Length
            || selected.Select(i => i.Input.ResourceHash).Distinct().Count() != selected.Length)
            throw new InvalidDataException("collision-import-duplicate-original-key");
        ClientResourceImporter.EnsureOffline(path);
        using var db = ClientDataImporter.Connect(path, SqliteOpenMode.ReadWrite);
        db.DefaultTimeout = 1; ClientDataImporter.ValidateIdentity(db, gameHash, indexHash);
        using var tx = db.BeginTransaction(deferred: false);
        Create(db, tx); var added = 0;
        foreach (var item in selected)
        {
            var prior = Read(db, item.Input.ResourceName, tx);
            if (prior.Count != 0)
            {
                if (prior.Single().Input.ResourceHash != item.Input.ResourceHash || prior.Single().Input.Sha256 != item.Input.Sha256)
                    throw new InvalidDataException("collision-import-would-replace-existing-sample");
                continue;
            }
            Insert(db, tx, item); added++;
        }
        // A new resource revision can archive verified SMP bytes before its
        // source-bound SQL field evidence has been reviewed. Existing callers
        // retain the combined archive + confirmed-field migration contract.
        if (registerFieldEvidence) ClientSceneCollisionFieldEvidence.Refresh(db, tx, gameHash, indexHash);
        tx.Commit(); return added;
    }
#endif
}
