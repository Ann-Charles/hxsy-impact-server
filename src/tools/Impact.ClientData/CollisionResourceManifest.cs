using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Impact.Server.Persistence.ClientData;

namespace Impact.ClientData;

internal static class CollisionResourceManifest
{
    public static IReadOnlyList<ClientCollisionResourceInput> Read(string path, string sample, string game, string indexHash)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(path)); var root = document.RootElement;
        string Text(JsonElement item, string key) => item.GetProperty(key).GetString() ?? throw new InvalidDataException(key);
        if (Text(root, "game_sha256") != game || Text(root, "packageindex_sha256") != indexHash)
            throw new InvalidDataException("Collision manifest sample differs.");
        var install = Path.GetFullPath(Text(root, "installation"));
        CheckInstallation();
        var bytes = File.ReadAllBytes(Path.Combine(sample, "packageindex"));
        if (Hash(bytes) != indexHash || bytes.Length < 4 || BinaryPrimitives.ReadUInt32LittleEndian(bytes) != 0x20190503
            || (bytes.Length - 4) % 24 != 0) throw new InvalidDataException("Collision package index differs.");
        var entries = new Dictionary<ulong, (uint Offset, uint Size, uint Checksum, uint Stamp)>();
        for (var at = 4; at < bytes.Length; at += 24)
        {
            var row = bytes.AsSpan(at, 24); var key = BinaryPrimitives.ReadUInt64LittleEndian(row);
            if (!entries.TryAdd(key, (BinaryPrimitives.ReadUInt32LittleEndian(row[8..]) ^ (uint)key,
                BinaryPrimitives.ReadUInt32LittleEndian(row[12..]) ^ (uint)key, BinaryPrimitives.ReadUInt32LittleEndian(row[16..]),
                BinaryPrimitives.ReadUInt32LittleEndian(row[20..])))) throw new InvalidDataException("Duplicate collision package key.");
        }
        var containers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<ClientCollisionResourceInput>();
        foreach (var item in root.GetProperty("resources").EnumerateArray())
        {
            var name = Text(item, "resource_name"); var hash = Text(item, "resource_hash");
            var key = ulong.Parse(hash, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            if (key != ClientPackageResourceIndex.ResourceHash(ClientSceneCollisionResourceStore.VirtualPath(name))
                || !entries.TryGetValue(key, out var expected))
                throw new InvalidDataException("Collision key absent from current package index.");
            uint bucket = 0;
            foreach (var c in name[..4].ToLowerInvariant()) bucket = unchecked(bucket * 16777619 ^ (byte)c);
            var container = Path.GetFullPath(Text(item, "container"));
            var expectedContainer = Path.GetFullPath(Path.Combine(install, "nfs", (bucket >> 28).ToString("x"), bucket.ToString("x8")));
            if (!container.Equals(expectedContainer, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Collision resource basename bucket differs.");
            if (!containers.TryGetValue(container, out var actualContainer))
            {
                using var input = File.OpenRead(container);
                actualContainer = Convert.ToHexString(SHA256.HashData(input)).ToLowerInvariant(); containers.Add(container, actualContainer);
            }
            if (actualContainer != Text(item, "container_sha256")) throw new InvalidDataException("Collision container hash differs.");
            var offset = item.GetProperty("offset").GetInt64(); var compressed = item.GetProperty("compressed_size").GetInt32();
            if (offset != expected.Offset || item.GetProperty("uncompressed_size").GetInt64() != expected.Size
                || Text(item, "index_checksum_raw") != expected.Checksum.ToString("x8") || Text(item, "index_stamp_raw") != expected.Stamp.ToString("x8"))
                throw new InvalidDataException("Collision index provenance differs.");
            var rawPath = Path.GetFullPath(Text(item, "raw_file"));
            if (!rawPath.StartsWith(Path.GetFullPath("work") + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Collision raw archive must stay under work/.");
            var payload = File.ReadAllBytes(rawPath);
            if (payload.LongLength != expected.Size || Hash(payload) != Text(item, "resource_sha256"))
                throw new InvalidDataException("Collision raw payload hash differs.");
            using var file = File.OpenRead(container);
            if (compressed <= 0 || offset < 0 || offset > file.Length - 16 - compressed)
                throw new InvalidDataException("Collision resource outside container.");
            file.Position = offset; var header = new byte[16]; file.ReadExactly(header);
            if (BinaryPrimitives.ReadUInt64LittleEndian(header) != key
                || (BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(12)) ^ (uint)key) != compressed)
                throw new InvalidDataException("Collision NFS header differs.");
            var encoded = new byte[compressed]; file.ReadExactly(encoded);
            using var source = new MemoryStream(encoded, writable: false); using var decoder = new ZLibStream(source, CompressionMode.Decompress);
            var decoded = new byte[payload.Length]; decoder.ReadExactly(decoded);
            if (decoder.ReadByte() != -1 || !decoded.AsSpan().SequenceEqual(payload)) throw new InvalidDataException("Collision decoded bytes differ.");
            _ = ClientSmpReader.Read(payload);
            result.Add(new(name, hash, Text(item, "resource_sha256"), container, actualContainer, offset, compressed,
                Text(item, "index_checksum_raw"), Text(item, "index_stamp_raw"), payload));
        }
        CheckInstallation(); return result;

        void CheckInstallation()
        {
            if (Hash(File.ReadAllBytes(Path.Combine(install, "game.bin"))) != game
                || Hash(File.ReadAllBytes(Path.Combine(install, "packageindex"))) != indexHash)
                throw new InvalidDataException("Collision installation identity differs.");
        }
    }
    private static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
}
