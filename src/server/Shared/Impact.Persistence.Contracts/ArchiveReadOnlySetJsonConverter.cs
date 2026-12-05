using System.Collections.Frozen;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Impact.Persistence.Contracts;

// IReadOnlySet is a value boundary used by Game/Map snapshots. Keep its
// existing JSON array representation; framework collection decoding otherwise
// cannot instantiate even an empty set declared through this interface.
internal sealed class ArchiveReadOnlySetJsonConverter : JsonConverterFactory
{
    public override bool CanConvert(Type typeToConvert)
        => typeToConvert.IsGenericType && typeToConvert.GetGenericTypeDefinition() == typeof(IReadOnlySet<>);

    public override JsonConverter CreateConverter(Type typeToConvert, JsonSerializerOptions options)
        => (JsonConverter)Activator.CreateInstance(typeof(SetConverter<>).MakeGenericType(typeToConvert.GetGenericArguments()[0]),
            nonPublic: true)!;

    private sealed class SetConverter<T> : JsonConverter<IReadOnlySet<T>>
    {
        public override IReadOnlySet<T> Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType != JsonTokenType.StartArray) throw new JsonException("A read-only set must be an array.");
            var values = new HashSet<T>();
            while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
                if (!values.Add(JsonSerializer.Deserialize<T>(ref reader, options)!))
                    throw new JsonException("A read-only set cannot contain duplicate values.");
            if (reader.TokenType != JsonTokenType.EndArray) throw new JsonException("A read-only set array is incomplete.");
            return values.ToFrozenSet();
        }

        public override void Write(Utf8JsonWriter writer, IReadOnlySet<T> value, JsonSerializerOptions options)
        {
            // A set has no wire order. Freeze/rehydration can change its CLR
            // enumeration even when membership is identical, so fixed request
            // hashes must depend on canonical element values instead.
            var limits = new ArchiveProtocolLimits(MaximumJsonDepth: options.MaxDepth);
            var ordered = value.Select(entry => ArchiveJson.Canonicalize(JsonSerializer.SerializeToElement(entry, options), limits)).ToList();
            ordered.Sort(static (left, right) => left.AsSpan().SequenceCompareTo(right));
            writer.WriteStartArray();
            foreach (var entry in ordered) writer.WriteRawValue(entry);
            writer.WriteEndArray();
        }
    }
}
