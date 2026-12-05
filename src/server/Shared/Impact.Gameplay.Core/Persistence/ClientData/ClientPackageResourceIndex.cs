using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
#if HXSY_SQLITE_COMPATIBILITY
using Microsoft.Data.Sqlite;
#endif

namespace Impact.Server.Persistence.ClientData;

public sealed record ClientPackageResource(string VirtualPath, string ResourceHash, bool Present,
    uint? Offset, uint? UncompressedSize);

// Materialized facts from the selected immutable packageindex, not a second item-definition source.
public static class ClientPackageResourceIndex
{
    public static string? ItemIconPath(string reference) => string.IsNullOrWhiteSpace(reference) ||
        reference.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '_')
        ? null : "ui/itemicon/" + reference.ToLowerInvariant() + ".dds";

    public static ulong ResourceHash(string virtualPath)
    {
        var split = virtualPath.LastIndexOf('/');
        if (split < 1 || split == virtualPath.Length - 1 || virtualPath != virtualPath.ToLowerInvariant())
            throw new InvalidDataException("Expected a normalized virtual resource path.");
        ulong hash = 0;
        foreach (var value in Encoding.ASCII.GetBytes(virtualPath[(split + 1)..] + virtualPath[..split]))
            hash = unchecked(hash * 16777619) ^ value;
        return hash;
    }

#if HXSY_SQLITE_COMPATIBILITY
    public static IReadOnlyDictionary<string, ClientPackageResource> Read(SqliteConnection db, string indexHash)
    {
        using var query = db.CreateCommand();
        query.CommandText = "SELECT count(*) FROM sqlite_master WHERE type='table' AND name='package_resource_index';";
        if (Convert.ToInt32(query.ExecuteScalar()) == 0) return new Dictionary<string, ClientPackageResource>();
        query.CommandText = "SELECT virtual_path,resource_hash,is_present,container_offset,uncompressed_size,index_sha256 FROM package_resource_index;";
        using var reader = query.ExecuteReader();
        var result = new Dictionary<string, ClientPackageResource>(StringComparer.Ordinal);
        while (reader.Read())
        {
            var path = reader.GetString(0);
            if (reader.GetString(5) != indexHash || reader.GetString(1) != ResourceHash(path).ToString("x16"))
                throw new InvalidDataException($"Package resource identity differs: {path}.");
            result.Add(path, new(path, reader.GetString(1), reader.GetInt32(2) == 1,
                reader.IsDBNull(3) ? null : checked((uint)reader.GetInt64(3)),
                reader.IsDBNull(4) ? null : checked((uint)reader.GetInt64(4))));
        }
        return result;
    }

    public static int AppendItemIcons(string database, string packageIndex, string gameHash, string indexHash)
    {
        var bytes = File.ReadAllBytes(packageIndex);
        if (Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant() != indexHash || bytes.Length < 4 ||
            BinaryPrimitives.ReadUInt32LittleEndian(bytes) != 0x20190503 || (bytes.Length - 4) % 24 != 0)
            throw new InvalidDataException("Packageindex identity or layout differs.");
        var entries = new Dictionary<ulong, (uint Offset, uint Size)>();
        for (var i = 4; i < bytes.Length; i += 24)
        {
            var key = BinaryPrimitives.ReadUInt64LittleEndian(bytes.AsSpan(i));
            var offset = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(i + 8)) ^ (uint)key;
            var size = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(i + 12)) ^ (uint)key;
            if (!entries.TryAdd(key, (offset, size))) throw new InvalidDataException("Duplicate package resource hash.");
        }
        var resources = new ClientResourceCatalog(database, gameHash, indexHash);
        var paths = new[] { "C_Item.ini", "C_ItemMall.ini" }.SelectMany(resources.GetAll)
            .Select(row => row.Fields.Length == 69 ? ItemIconPath(row.Fields[1]) :
                throw new InvalidDataException("Item icon source layout differs."))
            .Where(path => path is not null).Select(path => path!).Distinct(StringComparer.Ordinal).Order().ToArray();
        ClientResourceImporter.EnsureOffline(database);
        using var db = ClientDataImporter.Connect(database, SqliteOpenMode.ReadWrite);
        db.DefaultTimeout = 1;
        ClientDataImporter.ValidateIdentity(db, gameHash, indexHash);
        using var tx = db.BeginTransaction(deferred: false);
        using var query = db.CreateCommand();
        query.Transaction = tx;
        query.CommandText = """
            CREATE TABLE IF NOT EXISTS package_resource_index(
              virtual_path TEXT PRIMARY KEY, resource_hash TEXT NOT NULL, index_sha256 TEXT NOT NULL,
              is_present INTEGER NOT NULL CHECK(is_present IN (0,1)), container_offset INTEGER,
              uncompressed_size INTEGER, evidence TEXT NOT NULL,
              CHECK((is_present=0 AND container_offset IS NULL AND uncompressed_size IS NULL) OR
                    (is_present=1 AND container_offset IS NOT NULL AND uncompressed_size IS NOT NULL)));
            """;
        query.ExecuteNonQuery();
        query.CommandText = "PRAGMA table_info(package_resource_index);";
        var columns = new HashSet<string>();
        using (var reader = query.ExecuteReader()) while (reader.Read()) columns.Add(reader.GetString(1));
        if (columns.Contains("container_size") && !columns.Contains("uncompressed_size"))
        {
            // Initial materialization used an imprecise label for the decoded index size.
            query.CommandText = "ALTER TABLE package_resource_index RENAME COLUMN container_size TO uncompressed_size;";
            query.ExecuteNonQuery();
        }
        foreach (var path in paths)
        {
            var key = ResourceHash(path);
            var present = entries.TryGetValue(key, out var entry);
            query.Parameters.Clear();
            query.CommandText = """
                INSERT INTO package_resource_index VALUES($path,$key,$hash,$present,$offset,$size,$evidence)
                ON CONFLICT(virtual_path) DO UPDATE SET resource_hash=excluded.resource_hash,
                index_sha256=excluded.index_sha256,is_present=excluded.is_present,
                container_offset=excluded.container_offset,uncompressed_size=excluded.uncompressed_size,evidence=excluded.evidence;
                """;
            query.Parameters.AddWithValue("$path", path);
            query.Parameters.AddWithValue("$key", key.ToString("x16"));
            query.Parameters.AddWithValue("$hash", indexHash);
            query.Parameters.AddWithValue("$present", present ? 1 : 0);
            query.Parameters.AddWithValue("$offset", present ? entry.Offset : DBNull.Value);
            query.Parameters.AddWithValue("$size", present ? entry.Size : DBNull.Value);
            query.Parameters.AddWithValue("$evidence", "docs/history/implementation/items/item-mall-search-listing-20261011.md; hash-verified packageindex; index presence only, DDS pixels not validated");
            query.ExecuteNonQuery();
        }
        tx.Commit();
        return paths.Length;
    }
#endif
}
