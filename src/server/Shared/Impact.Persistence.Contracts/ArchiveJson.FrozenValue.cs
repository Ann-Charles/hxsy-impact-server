using System.Security.Cryptography;
using System.Text.Json;

namespace Impact.Persistence.Contracts;

public static partial class ArchiveJson
{
    private readonly record struct ValueShape(int Nodes, int Depth);

    // A validation capability, not a caller-supplied "already validated" flag.
    // Only the enclosing factories can construct one. JsonElement is immutable
    // and every root owns its document; no caller can mutate its cached bytes.
    public sealed class FrozenValue
    {
        private readonly object gate = new();
        private readonly ArchiveProtocolLimits limits;
        private ValueShape? shape;
        private JsonElement? element;
        private byte[]? encoded;
        private byte[]? canonical;
        private string? hash;

        private FrozenValue(JsonElement? element, byte[]? encoded, byte[]? canonical,
            ValueShape? shape, ArchiveProtocolLimits limits)
        { this.element = element; this.encoded = encoded; this.canonical = canonical; this.shape = shape; this.limits = limits; }

        public JsonElement Element
        {
            get
            {
                lock (gate)
                {
                    // Composition has already validated every child and the
                    // aggregate shape/bytes. Parsing only materializes the DTO
                    // view; it never accepts a new unvalidated input.
                    if (element is null) element = ParseOwned(encoded!, limits);
                    return element.Value;
                }
            }
        }

        public int CanonicalLength { get { lock (gate) return CanonicalCore().Length; } }
        public int EncodedLength { get { lock (gate) return EncodedCore().Length; } }
        public string Sha256
        {
            get { lock (gate) return hash ??= Convert.ToHexString(SHA256.HashData(CanonicalCore())).ToLowerInvariant(); }
        }

        public FrozenValue Property(string name)
        {
            // Selecting an immutable descendant preserves complete value
            // validation. Its own canonical/hash cache is scoped to that exact
            // descendant, not the parent's hash or a mutable DTO.
            var value = Element.GetProperty(name);
            return new(value, null, null, null, limits);
        }

        public T DeserializeValue<T>() => DeserializeValueCore<T>(Element);

        public byte[] CopyEncodedBytes()
        { lock (gate) return EncodedCore().ToArray(); }
        public byte[] CopyCanonicalBytes()
        { lock (gate) return CanonicalCore().ToArray(); }

        private byte[] CanonicalCore()
        {
            if (canonical is not null) return canonical;
            canonical = CanonicalizeCore(Element, limits, out var measured);
            shape = measured;
            return canonical;
        }
        private ValueShape ShapeCore()
        { if (shape is null) _ = CanonicalCore(); return shape!.Value; }
        private byte[] EncodedCore() => encoded ??= Serialize(Element, limits.MaximumPayloadBytes, limits);
        // Serialize a mutable DTO exactly once. The owned value is then validated
        // and canonicalized in the same pass; subsequent wrappers reuse its bytes.
        internal static FrozenValue Freeze<T>(T value, ArchiveProtocolLimits? limits = null)
        {
            var configured = RequireLimits(limits);
            var encoded = Serialize(value, configured.MaximumPayloadBytes, configured);
            var element = ParseOwned(encoded, configured);
            var canonical = CanonicalizeCore(element, configured, out var shape);
            return new(element, encoded, canonical, shape, configured);
        }

        internal static FrozenValue FreezeElement(JsonElement value, ArchiveProtocolLimits? limits = null)
        {
            var configured = RequireLimits(limits);
            var canonical = CanonicalizeCore(value, configured, out var shape);
            return new(value.Clone(), null, canonical, shape, configured);
        }

        // Untrusted wire input always performs its complete duplicate-key, Unicode,
        // number, array/property/node/depth and byte checks before issuing a token.
        internal static FrozenValue ParseFrozen(ReadOnlyMemory<byte> utf8, ArchiveProtocolLimits? limits = null)
        {
            var configured = RequireLimits(limits);
            var element = ParseOwned(utf8, configured);
            var shape = ValidateValueCore(element, configured);
            return new(element, null, null, shape, configured);
        }

        // Closed transport wrappers use only factory-issued values. All children
        // must have identical limits; no token can bypass stricter limits later.
        // Aggregate node/depth/byte budgets are checked even when each child fits.
        internal static FrozenValue ComposeObject(ArchiveProtocolLimits limits,
            params (string Name, FrozenValue Value)[] properties)
        {
            var configured = RequireLimits(limits);
            if (properties.Length > configured.MaximumObjectProperties)
                throw Invalid("Archive JSON object exceeds its property limit.");
            var names = new HashSet<string>(StringComparer.Ordinal);
            var nodes = 1; var depth = 1;
            foreach (var (name, value) in properties)
            {
                ArgumentNullException.ThrowIfNull(value);
                if (value.limits != configured) throw Invalid("Frozen JSON composition requires identical value limits.");
                if (!names.Add(name)) throw Invalid("Duplicate JSON object keys are forbidden.");
                ValidateString(name, configured);
                ValueShape childShape;
                lock (value.gate) childShape = value.ShapeCore();
                nodes = checked(nodes + childShape.Nodes);
                depth = Math.Max(depth, checked(childShape.Depth + 1));
            }
            if (nodes > configured.MaximumJsonNodes || depth > configured.MaximumJsonDepth)
                throw Invalid("Archive JSON exceeds its node or depth limit.");
            var encoded = WriteObject(properties, configured, canonical: false);
            var canonical = WriteObject(properties.OrderBy(p => p.Name, StringComparer.Ordinal), configured, canonical: true);
            return new(null, encoded, canonical, new(nodes, depth), configured);
        }

        private static byte[] WriteObject(IEnumerable<(string Name, FrozenValue Value)> properties,
            ArchiveProtocolLimits limits, bool canonical)
        {
            var buffer = new BoundedJsonBuffer(limits.MaximumPayloadBytes);
            using (var writer = NewWriter(buffer, limits))
            {
                writer.WriteStartObject();
                foreach (var (name, value) in properties)
                {
                    writer.WritePropertyName(name);
                    lock (value.gate)
                        // Factory-issued bytes are a complete validated JSON value.
                        // Preserve raw number spelling on the wire: canonical
                        // decimal expansion may exceed the input number-char bound.
                        writer.WriteRawValue(canonical ? value.CanonicalCore() : value.EncodedCore(), skipInputValidation: true);
                }
                writer.WriteEndObject();
            }
            return buffer.ToArray();
        }

        private static JsonElement ParseOwned(ReadOnlyMemory<byte> utf8, ArchiveProtocolLimits limits)
        {
            if (utf8.Length == 0 || utf8.Length > limits.MaximumPayloadBytes)
                throw Invalid("Archive JSON exceeds its payload byte limit or is empty.");
            try
            {
                using var document = JsonDocument.Parse(utf8, new JsonDocumentOptions
                {
                    MaxDepth = limits.MaximumJsonDepth, AllowTrailingCommas = false,
                    CommentHandling = JsonCommentHandling.Disallow
                });
                return document.RootElement.Clone();
            }
            catch (JsonException ex)
            {
                throw new ArchiveProtocolException(ArchiveFailureCode.InvalidRequest,
                    "Archive JSON is malformed, truncated or exceeds its depth limit.", ex);
            }
        }
    }

    public static FrozenValue Freeze<T>(T value, ArchiveProtocolLimits? limits = null) => FrozenValue.Freeze(value, limits);
    public static FrozenValue FreezeElement(JsonElement value, ArchiveProtocolLimits? limits = null) => FrozenValue.FreezeElement(value, limits);
    public static FrozenValue ParseFrozen(ReadOnlyMemory<byte> utf8, ArchiveProtocolLimits? limits = null) => FrozenValue.ParseFrozen(utf8, limits);
    public static FrozenValue ComposeObject(ArchiveProtocolLimits limits, params (string Name, FrozenValue Value)[] properties)
        => FrozenValue.ComposeObject(limits, properties);
}
