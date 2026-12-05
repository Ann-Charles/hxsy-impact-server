using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using Impact.Server.Persistence.ClientData;

internal static class KfmResourceManifest
{
    // An import manifest is only transport/provenance. Consumers read the
    // original bytes and typed mapping from the single reference SQLite DB.
    internal static IReadOnlyList<ClientKfmResourceInput> Load(string path, string sample, string gameHash, string indexHash)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        var root = document.RootElement;
        if (Text(root, "game_sha256") != gameHash || Text(root, "packageindex_sha256") != indexHash)
            throw new InvalidDataException("Model manifest and current snapshot identity differ.");
        var installation = Text(root.GetProperty("installed_identity"), "source");
        CheckInstallation(installation, gameHash, indexHash);
        var index = File.ReadAllBytes(Path.Combine(sample, "packageindex"));
        if (index.Length < 4 || BinaryPrimitives.ReadUInt32LittleEndian(index) != 0x20190503 || (index.Length - 4) % 24 != 0)
            throw new InvalidDataException("Unsupported or truncated current package index.");
        var entries = new Dictionary<ulong, (uint Offset, uint Size, uint Checksum, uint Stamp)>();
        for (var offset = 4; offset < index.Length; offset += 24)
        {
            var row = index.AsSpan(offset, 24);
            var key = BinaryPrimitives.ReadUInt64LittleEndian(row);
            if (!entries.TryAdd(key, (BinaryPrimitives.ReadUInt32LittleEndian(row[8..]) ^ (uint)key,
                BinaryPrimitives.ReadUInt32LittleEndian(row[12..]) ^ (uint)key,
                BinaryPrimitives.ReadUInt32LittleEndian(row[16..]), BinaryPrimitives.ReadUInt32LittleEndian(row[20..]))))
                throw new InvalidDataException("Duplicate package resource hash.");
        }
        var containers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<ClientKfmResourceInput>();
        foreach (var entry in root.GetProperty("resources").EnumerateArray())
        {
            var name = Text(entry, "filename");
            var virtualPath = Text(entry, "virtual_path");
            if (name != ClientKfmPrefixReader.NormalizeVirtualPath(name) || name.Contains('/')
                || virtualPath != ClientKfmPrefixReader.NormalizeVirtualPath(virtualPath)
                || virtualPath.Split('/').Last() != name || name.Length < 4)
                throw new InvalidDataException("Model manifest requires an evidenced original KFM basename.");
            var key = ulong.Parse(ClientKfmPrefixReader.ModelResourceHash(virtualPath), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            var group = (uint)NameHash(name[..4]);
            var resourceHash = key.ToString("x16", CultureInfo.InvariantCulture);
            if (resourceHash != Text(entry, "resource_hash") || !entries.TryGetValue(key, out var expected))
                throw new InvalidDataException("Model virtual path differs from the current package index.");
            var container = Path.GetFullPath(Text(entry, "container"));
            var expectedContainer = Path.GetFullPath(Path.Combine(installation, "nfs", (group >> 28).ToString("x"), group.ToString("x8")));
            if (!container.Equals(expectedContainer, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Model container differs from its current resource-name bucket.");
            var containerHash = Text(entry, "container_sha256");
            if (!containers.TryGetValue(container, out var actualContainerHash))
            {
                using var input = File.OpenRead(container);
                actualContainerHash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(input)).ToLowerInvariant();
                containers.Add(container, actualContainerHash);
            }
            if (actualContainerHash != containerHash) throw new InvalidDataException("Model container hash differs.");
            using var containerStream = File.OpenRead(container);
            var offset = entry.GetProperty("offset").GetInt64();
            var size = entry.GetProperty("uncompressed_size").GetInt32();
            var compressed = entry.GetProperty("compressed_size").GetInt32();
            var checksum = Text(entry, "index_checksum_raw");
            var stamp = Text(entry, "index_stamp_raw");
            if (offset != expected.Offset || size != expected.Size || checksum != expected.Checksum.ToString("x8")
                || stamp != expected.Stamp.ToString("x8") || offset < 0 || offset > containerStream.Length - 16 || compressed <= 0
                || compressed > containerStream.Length - offset - 16 || size <= 0)
                throw new InvalidDataException("Model package-index provenance differs.");
            containerStream.Position = offset;
            var header = new byte[16];
            containerStream.ReadExactly(header);
            if (BinaryPrimitives.ReadUInt64LittleEndian(header) != key
                || (BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(12)) ^ (uint)key) != compressed)
                throw new InvalidDataException("Model compressed resource header differs.");
            var rawFile = Path.GetFullPath(Text(entry, "raw_file"));
            var allowed = Path.GetFullPath("work") + Path.DirectorySeparatorChar;
            if (!rawFile.StartsWith(allowed, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Raw model export must remain under work/.");
            var payload = File.ReadAllBytes(rawFile);
            if (payload.Length != size || ClientDatasetLoader.Hash(payload) != Text(entry, "resource_sha256"))
                throw new InvalidDataException("Raw model resource hash or size differs.");
            var compressedBytes = new byte[compressed];
            containerStream.ReadExactly(compressedBytes);
            using var compressedStream = new MemoryStream(compressedBytes, writable: false);
            using var decoder = new ZLibStream(compressedStream, CompressionMode.Decompress);
            var decoded = new byte[size];
            decoder.ReadExactly(decoded);
            if (decoder.ReadByte() != -1 || !decoded.AsSpan().SequenceEqual(payload))
                throw new InvalidDataException("Exported model bytes differ from the hash-matched current container.");
            result.Add(new(virtualPath, resourceHash, Text(entry, "resource_sha256"), container, containerHash,
                offset, compressed, size, checksum, stamp, payload));
        }
        CheckInstallation(installation, gameHash, indexHash);
        return result;
    }

    private static void CheckInstallation(string installation, string game, string index)
    {
        if (ClientDatasetLoader.Hash(File.ReadAllBytes(Path.Combine(installation, "game.bin"))) != game
            || ClientDatasetLoader.Hash(File.ReadAllBytes(Path.Combine(installation, "packageindex"))) != index)
            throw new InvalidDataException("Installed current client changed or differs from the registered snapshot.");
    }

    private static ulong NameHash(string text)
    {
        ulong value = 0;
        foreach (var c in text)
        {
            if (c > 127) throw new InvalidDataException("Resource-name hash requires ASCII.");
            value = unchecked(value * 16777619 ^ (byte)c);
        }
        return value;
    }

    private static string Text(JsonElement element, string name) => element.GetProperty(name).GetString()
        ?? throw new InvalidDataException("Missing model manifest string: " + name);
}
