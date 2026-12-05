using System.Buffers;
using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Impact.Persistence.Contracts;

public static partial class ArchiveJson
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        NumberHandling = JsonNumberHandling.Strict,
        MaxDepth = 128,
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false), new ArchiveReadOnlySetJsonConverter() }
    };

    public static JsonElement ToElement<T>(T value, ArchiveProtocolLimits? limits = null)
    {
        var configured = RequireLimits(limits);
        var bytes = Serialize(value, configured.MaximumPayloadBytes, configured);
        return Parse(bytes, configured);
    }

    public static T Deserialize<T>(JsonElement value, ArchiveProtocolLimits? limits = null)
    {
        ValidateValue(value, limits);
        RequireContractFields<T>(value);
        return DeserializeValueCore<T>(value);
    }

    // Shared bounded value decoder. A different closed protocol supplies its
    // own required-field/identity validation instead of Archive's field names.
    public static T DeserializeValue<T>(JsonElement value, ArchiveProtocolLimits? limits = null)
    {
        ValidateValue(value, limits);
        return DeserializeValueCore<T>(value);
    }

    private static T DeserializeValueCore<T>(JsonElement value)
    {
        try
        {
            return value.Deserialize<T>(Options)
                ?? throw new ArchiveProtocolException(ArchiveFailureCode.InvalidRequest, "An Archive payload cannot be null.");
        }
        catch (JsonException ex)
        {
            throw new ArchiveProtocolException(ArchiveFailureCode.InvalidRequest, "Archive payload fields do not match the declared message contract.", ex);
        }
    }

    public static JsonElement Parse(ReadOnlyMemory<byte> utf8, ArchiveProtocolLimits? limits = null)
    {
        var configured = RequireLimits(limits);
        if (utf8.Length == 0 || utf8.Length > configured.MaximumPayloadBytes)
            throw Invalid("Archive JSON exceeds its payload byte limit or is empty.");
        try
        {
            using var document = JsonDocument.Parse(utf8, new JsonDocumentOptions
            {
                MaxDepth = configured.MaximumJsonDepth,
                AllowTrailingCommas = false,
                CommentHandling = JsonCommentHandling.Disallow
            });
            ValidateValue(document.RootElement, configured);
            return document.RootElement.Clone();
        }
        catch (JsonException ex)
        {
            throw new ArchiveProtocolException(ArchiveFailureCode.InvalidRequest, "Archive JSON is malformed, truncated or exceeds its depth limit.", ex);
        }
    }

    public static byte[] Canonicalize(JsonElement value, ArchiveProtocolLimits? limits = null)
        => CanonicalizeCore(value, RequireLimits(limits), out _);

    private static byte[] CanonicalizeCore(JsonElement value, ArchiveProtocolLimits configured, out ValueShape shape)
    {
        var buffer = new BoundedJsonBuffer(configured.MaximumPayloadBytes);
        var nodes = 0; var maximumDepth = 0;
        // Validate while writing this private bounded buffer. Walking the
        // complete payload first duplicated every string/number traversal on
        // each authenticated service hop; no partial output escapes on error.
        try
        {
            using var writer = NewWriter(buffer, configured);
            WriteCanonical(writer, value, 1, ref nodes, ref maximumDepth, configured);
        }
        catch (InvalidOperationException ex)
        {
            throw new ArchiveProtocolException(ArchiveFailureCode.InvalidRequest, "Archive JSON contains an invalid value or Unicode encoding.", ex);
        }
        shape = new(nodes, maximumDepth);
        return buffer.ToArray();
    }

    public static void ValidateValue(JsonElement value, ArchiveProtocolLimits? limits = null)
        => _ = ValidateValueCore(value, RequireLimits(limits));

    private static ValueShape ValidateValueCore(JsonElement value, ArchiveProtocolLimits configured)
    {
        var nodes = 0; var maximumDepth = 0;
        try { Walk(value, 1, ref nodes, ref maximumDepth, configured); }
        catch (InvalidOperationException ex)
        {
            throw new ArchiveProtocolException(ArchiveFailureCode.InvalidRequest, "Archive JSON contains an invalid value or Unicode encoding.", ex);
        }
        return new(nodes, maximumDepth);
    }

    // Positional records do not make missing JSON constructor arguments required. Explicit
    // wire requirements prevent omitted enum/boolean/version/watermark fields defaulting.
    private static void RequireContractFields<T>(JsonElement value)
    {
        string[] fields = typeof(T) switch
        {
            var t when t == typeof(ArchiveEnvelope) => ["contractVersion", "kind", "correlationId", "gameInstanceId", "transportSessionId", "payload"],
            var t when t == typeof(ArchiveHello) => ["gameBuild", "channel", "supportedContractVersions", "requiredSchemaRevision", "deploymentId"],
            var t when t == typeof(ArchiveHelloChallenge) => ["archiveInstanceId", "archiveBuild", "negotiatedContractVersion", "nonce", "expiresUtcMilliseconds"],
            var t when t == typeof(ArchiveHelloProof) => ["proof"],
            var t when t == typeof(ArchiveHelloAccepted) => ["archiveBuild", "archiveInstanceId", "negotiatedContractVersion", "capabilities", "persistenceReady", "readinessReason", "schemaRevision", "authenticationProof"],
            var t when t == typeof(ArchiveHealthRequest) => [],
            var t when t == typeof(ArchiveHealthResponse) => ["archiveInstanceId", "persistenceReady", "readinessReason", "capabilities", "schemaRevision"],
            var t when t == typeof(ArchiveFailure) => ["code", "diagnostic"],
            var t when t == typeof(ArchiveOwnerIdentity) => ["accountId", "characterId", "ownerToken", "ownerEpoch"],
            var t when t == typeof(ArchiveRequestIdentity) => ["operationKind", "producerGameInstanceId", "owner", "batchId", "operationId", "expectedAssetVersion", "firstSequence", "lastSequence", "payloadSchemaVersion", "canonicalizationVersion"],
            var t when t == typeof(ArchiveSubmitBatch) => ["identity", "fixedResults", "canonicalPayloadHash"],
            var t when t == typeof(ArchiveResolveReceipt) => ["identity", "canonicalPayloadHash"],
            var t when t == typeof(ArchiveReceipt) => ["identity", "canonicalPayloadHash", "status"],
            var t when t == typeof(ArchiveOwnerRequest) => ["action", "owner", "expectedAssetVersion", "lastCommittedSequence"],
            var t when t == typeof(ArchiveOwnerReceipt) => ["owner", "status"],
            var t when t == typeof(ArchivePayloadChunk) => ["transferId", "messageKind", "totalBytes", "chunkIndex", "chunkCount", "payloadSha256", "bytes"],
            var t when t == typeof(ArchiveConfirmReceipt) => ["identity", "canonicalPayloadHash", "assetVersion", "lastSequence"],
            var t when t == typeof(ArchiveConfirmedReceipt) => ["identity", "canonicalPayloadHash", "confirmedSequence"],
            _ => []
        };
        if (value.ValueKind != JsonValueKind.Object) throw Invalid("An Archive message must be a JSON object.");
        foreach (var field in fields)
            if (!value.TryGetProperty(field, out _)) throw Invalid($"Required Archive field '{field}' is missing.");
        if (value.TryGetProperty("identity", out var identity) && typeof(T) != typeof(ArchiveRequestIdentity))
            RequireContractFields<ArchiveRequestIdentity>(identity);
        if (value.TryGetProperty("owner", out var owner) && typeof(T) != typeof(ArchiveOwnerIdentity))
            RequireContractFields<ArchiveOwnerIdentity>(owner);
    }

    // Pure bounded value encoding is shared by the contracts and transport
    // assemblies. Wire callers validate the envelope and RequireLimits first.
    public static byte[] Serialize<T>(T value, int byteLimit, ArchiveProtocolLimits limits)
    {
        var buffer = new BoundedJsonBuffer(byteLimit);
        using (var writer = NewWriter(buffer, limits)) JsonSerializer.Serialize(writer, value, Options);
        return buffer.ToArray();
    }

    public static ArchiveProtocolLimits RequireLimits(ArchiveProtocolLimits? limits)
    {
        var configured = limits ?? new ArchiveProtocolLimits();
        configured.Validate();
        return configured;
    }

    private static Utf8JsonWriter NewWriter(IBufferWriter<byte> buffer, ArchiveProtocolLimits limits)
        => new(buffer, new JsonWriterOptions
        {
            Indented = false, SkipValidation = false, Encoder = JavaScriptEncoder.Default,
            MaxDepth = limits.MaximumJsonDepth
        });

    private static void Walk(JsonElement value, int depth, ref int nodes, ref int maximumDepth, ArchiveProtocolLimits limits)
    {
        maximumDepth = Math.Max(depth, maximumDepth);
        if (++nodes > limits.MaximumJsonNodes || depth > limits.MaximumJsonDepth)
            throw Invalid("Archive JSON exceeds its node or depth limit.");
        switch (value.ValueKind)
        {
            case JsonValueKind.Object:
                var names = new HashSet<string>(StringComparer.Ordinal);
                foreach (var property in value.EnumerateObject())
                {
                    if (!names.Add(property.Name)) throw Invalid("Duplicate JSON object keys are forbidden.");
                    if (names.Count > limits.MaximumObjectProperties) throw Invalid("Archive JSON object exceeds its property limit.");
                    ValidateString(property.Name, limits);
                    Walk(property.Value, depth + 1, ref nodes, ref maximumDepth, limits);
                }
                break;
            case JsonValueKind.Array:
                if (value.GetArrayLength() > limits.MaximumArrayLength) throw Invalid("Archive JSON array exceeds its element limit.");
                foreach (var child in value.EnumerateArray()) Walk(child, depth + 1, ref nodes, ref maximumDepth, limits);
                break;
            case JsonValueKind.String:
                ValidateString(value.GetString()!, limits);
                break;
            case JsonValueKind.Number:
                _ = CanonicalNumber(value.GetRawText(), limits);
                break;
            case JsonValueKind.True:
            case JsonValueKind.False:
            case JsonValueKind.Null:
                break;
            default:
                throw Invalid("Undefined or non-JSON values cannot cross the Archive boundary.");
        }
    }

    private static void ValidateString(string text, ArchiveProtocolLimits limits)
    {
        if (Encoding.UTF8.GetByteCount(text) > limits.MaximumStringBytes)
            throw Invalid("Archive JSON string exceeds its byte limit.");
        // JsonDocument accepts lone escaped UTF-16 surrogates until string materialization.
        for (var index = 0; index < text.Length; index++)
        {
            if (!char.IsSurrogate(text[index])) continue;
            if (!char.IsHighSurrogate(text[index]) || index + 1 >= text.Length || !char.IsLowSurrogate(text[++index]))
                throw Invalid("Archive JSON strings must contain valid Unicode scalar values.");
        }
    }

    private static void WriteCanonical(Utf8JsonWriter writer, JsonElement value, int depth, ref int nodes, ref int maximumDepth, ArchiveProtocolLimits limits)
    {
        maximumDepth = Math.Max(depth, maximumDepth);
        if (++nodes > limits.MaximumJsonNodes || depth > limits.MaximumJsonDepth)
            throw Invalid("Archive JSON exceeds its node or depth limit.");
        switch (value.ValueKind)
        {
            case JsonValueKind.Object:
                var names = new HashSet<string>(StringComparer.Ordinal);
                var properties = new List<JsonProperty>();
                foreach (var property in value.EnumerateObject())
                {
                    if (!names.Add(property.Name)) throw Invalid("Duplicate JSON object keys are forbidden.");
                    if (names.Count > limits.MaximumObjectProperties) throw Invalid("Archive JSON object exceeds its property limit.");
                    ValidateString(property.Name, limits);
                    properties.Add(property);
                }
                properties.Sort(static (left, right) => StringComparer.Ordinal.Compare(left.Name, right.Name));
                writer.WriteStartObject();
                foreach (var property in properties)
                {
                    writer.WritePropertyName(property.Name);
                    WriteCanonical(writer, property.Value, depth + 1, ref nodes, ref maximumDepth, limits);
                }
                writer.WriteEndObject();
                break;
            case JsonValueKind.Array:
                if (value.GetArrayLength() > limits.MaximumArrayLength) throw Invalid("Archive JSON array exceeds its element limit.");
                writer.WriteStartArray();
                foreach (var element in value.EnumerateArray()) WriteCanonical(writer, element, depth + 1, ref nodes, ref maximumDepth, limits);
                writer.WriteEndArray();
                break;
            case JsonValueKind.String:
                var text = value.GetString()!;
                ValidateString(text, limits);
                writer.WriteStringValue(text);
                break;
            case JsonValueKind.Number: writer.WriteRawValue(CanonicalNumber(value.GetRawText(), limits)); break;
            case JsonValueKind.True: writer.WriteBooleanValue(true); break;
            case JsonValueKind.False: writer.WriteBooleanValue(false); break;
            case JsonValueKind.Null: writer.WriteNullValue(); break;
            default: throw Invalid("Undefined values cannot be canonicalized.");
        }
    }

    // Exact base-ten normalization, never round via double/decimal. Thus 1, 1.0 and 1e0
    // have the same bytes, large UInt64 IDs stay exact, and negative zero becomes zero.
    // Decimal expansion keeps integer DTOs readable after canonicalization.
    private static string CanonicalNumber(string raw, ArchiveProtocolLimits limits)
    {
        if (raw.Length > limits.MaximumNumberCharacters) throw Invalid("Archive number exceeds its character limit.");
        // JsonElement already enforces JSON number syntax. All ordinary
        // integer IDs/versions/sequences are already in their exact canonical
        // form, including trailing zeroes; avoid decimal expansion allocations.
        if (raw.AsSpan().IndexOfAny('.', 'e', 'E') < 0) return raw == "-0" ? "0" : raw;
        var negative = raw.StartsWith('-');
        var unsigned = negative ? raw[1..] : raw;
        var exponentAt = unsigned.IndexOfAny(['e', 'E']);
        var mantissa = exponentAt < 0 ? unsigned : unsigned[..exponentAt];
        var exponent = 0;
        if (exponentAt >= 0 && (!int.TryParse(unsigned[(exponentAt + 1)..],
                NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out exponent)
            || Math.Abs((long)exponent) > limits.MaximumAbsoluteNumberExponent))
            throw Invalid("Archive number has an unsupported exponent.");
        var point = mantissa.IndexOf('.');
        var fraction = point < 0 ? 0 : mantissa.Length - point - 1;
        var digits = point < 0 ? mantissa : mantissa.Remove(point, 1);
        digits = digits.TrimStart('0');
        if (digits.Length == 0) return "0";
        var scale = exponent - fraction;
        var trimmed = digits.TrimEnd('0');
        scale += digits.Length - trimmed.Length;
        digits = trimmed;
        string normalized;
        if (scale >= 0) normalized = digits + new string('0', scale);
        else
        {
            var position = digits.Length + scale;
            normalized = position > 0 ? digits.Insert(position, ".") : "0." + new string('0', -position) + digits;
        }
        return negative ? "-" + normalized : normalized;
    }

    private static ArchiveProtocolException Invalid(string diagnostic)
        => new(ArchiveFailureCode.InvalidRequest, diagnostic);

    private sealed class BoundedJsonBuffer(int maximum) : IBufferWriter<byte>
    {
        private byte[] buffer = new byte[Math.Min(256, maximum)];
        private int written;
        // Utf8JsonWriter asks for worst-case escaping/transcoding scratch,
        // e.g. ~1803 bytes for a 600-character ASCII string whose JSON is 602.
        // The hint is not a committed output byte count. Keep scratch bounded
        // as well, but enforce the original exact output cap in Advance.
        private readonly int maximumScratch = checked((int)(maximum * 6L + 4096));
        public void Advance(int count)
        {
            if (count < 0 || count > buffer.Length - written) throw new ArgumentOutOfRangeException(nameof(count));
            if (count > maximum - written) throw Invalid("Archive JSON exceeds its configured byte limit.");
            written += count;
        }
        public Memory<byte> GetMemory(int sizeHint = 0) { Ensure(sizeHint); return buffer.AsMemory(written); }
        public Span<byte> GetSpan(int sizeHint = 0) { Ensure(sizeHint); return buffer.AsSpan(written); }
        public byte[] ToArray() => buffer.AsSpan(0, written).ToArray();
        private void Ensure(int sizeHint)
        {
            sizeHint = Math.Max(1, sizeHint);
            if (sizeHint > maximumScratch - written) throw Invalid("Archive JSON encoding scratch exceeds its configured bounded reserve.");
            if (sizeHint <= buffer.Length - written) return;
            var capacity = (int)Math.Min(maximumScratch, Math.Max((long)written + sizeHint, buffer.Length * 2L));
            Array.Resize(ref buffer, capacity);
        }
    }
}
