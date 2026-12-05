using System.Buffers.Binary;
using System.Text;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

public enum ModelActionIssueKind { None, MissingResource, InvalidPayload }
public sealed record ModelActionLookup(ModelActionDefinition? Definition, ModelActionIssueKind IssueKind, string? Detail);
public sealed record ModelActionCatalogIssue(string VirtualPath, string SourceSha256, string Detail);

public sealed class ClientModelActionCatalog
{
    private readonly ClientDefinitionCache<string, ModelActionLookup> models = new(StringComparer.Ordinal);
    private readonly ClientResourceCatalog resources;
    public IReadOnlyList<ModelActionCatalogIssue> Issues => Array.AsReadOnly(resources.GetModelActions()
        .Where(input => input.Lookup.IssueKind == ModelActionIssueKind.InvalidPayload)
        .Select(input => new ModelActionCatalogIssue(input.Source.VirtualPath, input.Source.Sha256, input.Lookup.Detail!)).ToArray());

    public ClientModelActionCatalog(ClientResourceCatalog resources)
    {
        ArgumentNullException.ThrowIfNull(resources);
        this.resources = resources;
    }

    public ModelActionLookup Get(string virtualPath)
    {
        var key = ClientKfmPrefixReader.NormalizeVirtualPath(virtualPath);
        return models.Get(key, path => resources.GetModelAction(path)?.Lookup
            ?? new(null, ModelActionIssueKind.MissingResource, $"No canonical KFM payload for '{path}'."));
    }
}

public static class ClientKfmActionReader
{
    public static ModelActionDefinition Read(ClientKfmResource source, ReadOnlySpan<byte> payload)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (payload.Length != source.UncompressedSize || ClientDatasetLoader.Hash(payload.ToArray()) != source.Sha256)
            throw new InvalidDataException("KFM action input differs from its canonical payload identity.");
        var prefix = ClientKfmPrefixReader.Read(payload);
        if (prefix != source.Prefix) throw new InvalidDataException("KFM action input prefix differs from its canonical source.");
        var input = new Reader(payload, prefix.NifByteOffset + prefix.NifByteLength);
        var root = input.Text("root name");
        // Original default conversion type words and duration words. Their
        // runtime business meaning is not needed for static action eligibility.
        input.Skip(16);
        var count = input.Count(16, "action count");
        var actions = new List<KfmActionDefinition>();
        var ids = new HashSet<int>();
        for (var i = 0; i < count; i++)
        {
            var offset = input.Position;
            var id = input.Int32();
            if (!ids.Add(id)) throw new InvalidDataException($"KFM duplicate action ID {id} is ambiguous; native overwrite is not reproduced.");
            var path = input.Text("KF path");
            if (path.Length == 0 || !path.EndsWith(".kf", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"KFM action {id} requires a nonempty original KF reference.");
            var sequence = input.Int32();
            if (sequence < 0) throw new InvalidDataException($"KFM action {id} has a negative sequence index.");
            var transitions = input.Count(8, "transition count");
            for (var j = 0; j < transitions; j++)
            {
                input.Int32(); // Target action ID.
                var type = input.Int32();
                if (type is 4 or 5) continue; // Shared default records; no inline body.
                input.Skip(4); // Original scalar word, not an attack deadline.
                var pairs = input.Count(8, "transition string pair count");
                for (var k = 0; k < pairs; k++)
                {
                    input.Text("transition source key");
                    input.Text("transition destination key");
                }
                input.Skip(checked(input.Count(8, "transition word pair count") * 8));
            }
            actions.Add(new(id, path, sequence, offset, input.Position - offset));
        }
        var groups = input.Count(12, "group count");
        for (var i = 0; i < groups; i++)
        {
            input.Int32();
            input.Text("group name");
            input.Skip(checked(input.Count(24, "group entry count") * 24));
        }
        if (input.Position != payload.Length) throw new InvalidDataException("KFM action parser did not consume the complete current resource.");
        return new(source, root, actions.AsReadOnly(), input.Position);
    }

    private ref struct Reader
    {
        private readonly ReadOnlySpan<byte> payload;
        public int Position { get; private set; }
        public Reader(ReadOnlySpan<byte> payload, int position)
        {
            this.payload = payload;
            Position = position;
        }
        public int Int32()
        {
            var offset = Position;
            Skip(4);
            return BinaryPrimitives.ReadInt32LittleEndian(payload.Slice(offset, 4));
        }
        public int Count(int minimumBytes, string field)
        {
            var count = unchecked((uint)Int32());
            if (count > (uint)((payload.Length - Position) / minimumBytes))
                throw new InvalidDataException($"KFM {field} exceeds the remaining resource.");
            return (int)count;
        }
        public string Text(string field)
        {
            var count = Int32();
            if (count < 0) throw new InvalidDataException($"KFM {field} has a negative signed length.");
            var offset = Position;
            Skip(count);
            var bytes = payload.Slice(offset, count);
            foreach (var value in bytes)
                if (value is < 32 or > 126) throw new InvalidDataException($"KFM {field} requires the evidenced printable ASCII subset.");
            return Encoding.ASCII.GetString(bytes);
        }
        public void Skip(int count)
        {
            if (count < 0 || count > payload.Length - Position) throw new InvalidDataException("KFM action field extends beyond the current resource.");
            Position += count;
        }
    }
}
