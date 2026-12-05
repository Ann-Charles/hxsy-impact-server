using System.Collections.Frozen;
using System.Collections.ObjectModel;
using System.Buffers;
using System.Text.Json;
using System.Text.Json.Serialization;
using Impact.Persistence.Contracts;

namespace Impact.Server.Persistence.Archive;

// Domain values have typed tuple/object dictionary keys. Their wire keys are
// canonical encodings of the declared key type, never CLR type names or code.
public static class ArchiveDomainJson
{
    private static readonly JsonSerializerOptions Options = Create();
    private static JsonSerializerOptions Create()
    {
        var result = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase, IncludeFields = true,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            MaxDepth = 128, NumberHandling = JsonNumberHandling.Strict
        };
        result.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false));
        result.Converters.Add(new DictionaryFactory());
        result.Converters.Add(new SetFactory());
        return result;
    }
    public static JsonElement Encode<T>(T value, ArchiveProtocolLimits? limits = null)
    {
        var configured = limits ?? new ArchiveProtocolLimits(); configured.Validate();
        var buffer = new BoundedBuffer(configured.MaximumPayloadBytes);
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { MaxDepth = configured.MaximumJsonDepth }))
            JsonSerializer.Serialize(writer, value, Options);
        return ArchiveJson.Parse(buffer.Written, configured);
    }
    public static T Decode<T>(JsonElement value, ArchiveProtocolLimits? limits = null)
    {
        ArchiveJson.ValidateValue(value, limits);
        return value.Deserialize<T>(Options)!;
    }
    private sealed class DictionaryFactory : JsonConverterFactory
    {
        private static Type? Shape(Type type) => new[] { type }.Concat(type.GetInterfaces()).FirstOrDefault(candidate =>
            candidate.IsGenericType && candidate.GetGenericTypeDefinition() is var definition
            && (definition == typeof(IReadOnlyDictionary<,>) || definition == typeof(IDictionary<,>)));
        public override bool CanConvert(Type type) => Shape(type) is not null;
        public override JsonConverter CreateConverter(Type type, JsonSerializerOptions options)
        {
            var arguments = Shape(type)!.GetGenericArguments();
            return (JsonConverter)Activator.CreateInstance(typeof(DictionaryConverter<,,>)
                .MakeGenericType(type, arguments[0], arguments[1]), nonPublic: true)!;
        }
    }
    private sealed class DictionaryConverter<TDictionary, TKey, TValue> : JsonConverter<TDictionary> where TKey : notnull
    {
        public override TDictionary Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
        {
            if (reader.TokenType != JsonTokenType.StartObject) throw new JsonException("Typed dictionary must be an object.");
            var values = new Dictionary<TKey, TValue>();
            while (reader.Read() && reader.TokenType != JsonTokenType.EndObject)
            {
                if (reader.TokenType != JsonTokenType.PropertyName) throw new JsonException();
                var encoded = reader.GetString()!;
                if (!encoded.StartsWith("k:", StringComparison.Ordinal)) throw new JsonException("Typed key encoding differs.");
                var keyBytes = Convert.FromBase64String(encoded[2..]);
                if (Convert.ToBase64String(keyBytes) != encoded[2..]) throw new JsonException("Typed key base64 is not canonical.");
                var keyElement = ArchiveJson.Parse(keyBytes);
                if (!keyBytes.AsSpan().SequenceEqual(ArchiveJson.Canonicalize(keyElement)))
                    throw new JsonException("Typed key encoding is not canonical.");
                var key = JsonSerializer.Deserialize<TKey>(keyBytes, options)!;
                if (key is null) throw new JsonException("Typed dictionary key cannot be null.");
                if (!reader.Read()) throw new JsonException();
                var value = JsonSerializer.Deserialize<TValue>(ref reader, options)!;
                if (!values.TryAdd(key, value)) throw new JsonException("Duplicate typed dictionary key.");
            }
            if (reader.TokenType != JsonTokenType.EndObject) throw new JsonException("Typed dictionary is incomplete.");
            object result;
            if (typeof(FrozenDictionary<TKey, TValue>).IsAssignableFrom(type)) result = values.ToFrozenDictionary();
            else if (type.IsAssignableFrom(typeof(Dictionary<TKey, TValue>))) result = values;
            else if (type.IsAssignableFrom(typeof(ReadOnlyDictionary<TKey, TValue>))) result = new ReadOnlyDictionary<TKey, TValue>(values);
            else if (type == typeof(SortedDictionary<TKey, TValue>)) result = new SortedDictionary<TKey, TValue>(values);
            else if (type == typeof(SortedList<TKey, TValue>)) result = new SortedList<TKey, TValue>(values);
            else throw new JsonException("This declared dictionary implementation is not a supported inert domain value.");
            if (!type.IsInstanceOfType(result)) throw new JsonException("Decoded dictionary does not match its declared type.");
            return (TDictionary)result;
        }
        public override void Write(Utf8JsonWriter writer, TDictionary value, JsonSerializerOptions options)
        {
            writer.WriteStartObject();
            foreach (var entry in (IEnumerable<KeyValuePair<TKey, TValue>>)(object)value!)
            {
                var key = JsonSerializer.SerializeToElement(entry.Key, options);
                var encoded = Convert.ToBase64String(ArchiveJson.Canonicalize(key));
                writer.WritePropertyName("k:" + encoded);
                JsonSerializer.Serialize(writer, entry.Value, options);
            }
            writer.WriteEndObject();
        }
    }

    private sealed class SetFactory : JsonConverterFactory
    {
        private static Type? Shape(Type type) => new[] { type }.Concat(type.GetInterfaces()).FirstOrDefault(candidate =>
            candidate.IsGenericType && candidate.GetGenericTypeDefinition() is var definition
            && (definition == typeof(IReadOnlySet<>) || definition == typeof(ISet<>)));
        public override bool CanConvert(Type type) => Shape(type) is not null;
        public override JsonConverter CreateConverter(Type type, JsonSerializerOptions options)
            => (JsonConverter)Activator.CreateInstance(typeof(SetConverter<,>).MakeGenericType(type,
                Shape(type)!.GetGenericArguments()[0]), nonPublic: true)!;
    }
    private sealed class SetConverter<TSet, TElement> : JsonConverter<TSet>
    {
        public override TSet Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
        {
            if (reader.TokenType != JsonTokenType.StartArray) throw new JsonException("Typed set must be an array.");
            var values = new HashSet<TElement>();
            while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
                if (!values.Add(JsonSerializer.Deserialize<TElement>(ref reader, options)!))
                    throw new JsonException("Typed set contains duplicate elements.");
            if (reader.TokenType != JsonTokenType.EndArray) throw new JsonException("Typed set is incomplete.");
            object result;
            if (typeof(FrozenSet<TElement>).IsAssignableFrom(type)) result = values.ToFrozenSet();
            else if (type.IsAssignableFrom(typeof(HashSet<TElement>))) result = values;
            else if (type == typeof(SortedSet<TElement>)) result = new SortedSet<TElement>(values);
            else throw new JsonException("This declared set implementation is not a supported inert domain value.");
            if (!type.IsInstanceOfType(result)) throw new JsonException("Decoded set does not match its declared type.");
            return (TSet)result;
        }
        public override void Write(Utf8JsonWriter writer, TSet value, JsonSerializerOptions options)
        {
            writer.WriteStartArray();
            foreach (var element in (IEnumerable<TElement>)(object)value!) JsonSerializer.Serialize(writer, element, options);
            writer.WriteEndArray();
        }
    }

    private sealed class BoundedBuffer(int maximum) : IBufferWriter<byte>
    {
        private byte[] buffer = new byte[Math.Min(256, maximum)];
        private int written;
        public ReadOnlyMemory<byte> Written => buffer.AsMemory(0, written);
        public void Advance(int count)
        {
            if (count < 0 || count > buffer.Length - written) throw new ArgumentOutOfRangeException(nameof(count));
            written += count;
        }
        public Memory<byte> GetMemory(int sizeHint = 0) { Ensure(sizeHint); return buffer.AsMemory(written); }
        public Span<byte> GetSpan(int sizeHint = 0) { Ensure(sizeHint); return buffer.AsSpan(written); }
        private void Ensure(int sizeHint)
        {
            sizeHint = Math.Max(1, sizeHint);
            if (sizeHint > maximum - written)
                throw new ArchiveProtocolException(ArchiveFailureCode.InvalidRequest, "Archive domain value exceeds its payload byte limit.");
            if (sizeHint <= buffer.Length - written) return;
            Array.Resize(ref buffer, (int)Math.Min(maximum, Math.Max((long)written + sizeHint, buffer.Length * 2L)));
        }
    }
}
