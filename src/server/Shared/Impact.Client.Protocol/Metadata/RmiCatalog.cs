using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Impact.Server.Protocol;

public enum RmiChannel { Login, World, Zone }
public enum RmiDirection { C2S, S2C }
public enum RmiKnowledgeStatus { Unknown, Partial, Confirmed }
public enum RmiHandlingStatus { Unimplemented, ParsedOnly, RejectOnly, Partial, Implemented }
public enum RmiClientValidationStatus { Pending, PacketObserved, ConfirmedSubset }

public sealed record RmiFieldAnnotation(string Name, string WireType, RmiKnowledgeStatus MeaningStatus,
    string Meaning, int? BodyOffset = null, int? ObjectOffset = null);
public sealed record RmiImplementationAnnotation(bool CodecImplemented, RmiHandlingStatus Handling,
    string Scope, IReadOnlyList<string> LocalPolicies);
public sealed record RmiClientValidationAnnotation(RmiClientValidationStatus Status, string Scope);
public sealed record RmiEvidenceAnnotation(IReadOnlyList<string> Documents, IReadOnlyList<string> SourceFiles,
    IReadOnlyList<string> Addresses);
public sealed record RmiAnnotation(RmiChannel Channel, int Ordinal, ushort WireId, string FactoryRva,
    RmiDirection Direction, string AnalysisName, string NameOrigin, RmiKnowledgeStatus WireStatus,
    RmiKnowledgeStatus SemanticStatus, string Layout, IReadOnlyList<RmiFieldAnnotation> Fields,
    RmiImplementationAnnotation Implementation, RmiClientValidationAnnotation ClientValidation,
    RmiEvidenceAnnotation Evidence);

// This is a curated overlay, not the source registry. An absent entry means unannotated;
// it does not mean the client lacks that message or that its factory mapping failed.
public sealed class RmiCatalog
{
    public const string SupportedVersion = "18.0.1.58";
    public const string SupportedGameSha256 = "21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2";
    private readonly IReadOnlyDictionary<(RmiChannel Channel, ushort WireId), RmiAnnotation> byId;
    public string Version { get; }
    public string GameSha256 { get; }
    public string RegistryMapSha256 { get; }
    public string RegistryMapPath { get; }
    public IReadOnlyList<RmiAnnotation> Entries { get; }

    private RmiCatalog(Document document, IReadOnlyList<RmiAnnotation> entries)
    {
        Version = document.Version;
        GameSha256 = document.GameSha256;
        RegistryMapSha256 = document.RegistryMapSha256;
        RegistryMapPath = document.RegistryMapPath;
        Entries = entries;
        byId = new ReadOnlyDictionary<(RmiChannel, ushort), RmiAnnotation>(
            entries.ToDictionary(entry => (entry.Channel, entry.WireId)));
    }

    public RmiAnnotation? Find(RmiChannel channel, ushort wireId, RmiDirection? direction = null) =>
        byId.TryGetValue((channel, wireId), out var entry) &&
        (direction is null || entry.Direction == direction) ? entry : null;

    public static RmiCatalog Load(string path, string expectedGameSha256 = SupportedGameSha256,
        string? expectedMapSha256 = null)
    {
        var options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
        };
        options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false));
        Document document;
        try
        {
            document = JsonSerializer.Deserialize<Document>(File.ReadAllText(path), options)
                ?? throw new InvalidDataException("RMI annotations are missing.");
        }
        catch (JsonException error) { throw new InvalidDataException("Invalid RMI annotation JSON.", error); }
        if (document.SchemaVersion != 1 || document.Module != "game.bin" || document.Version != SupportedVersion ||
            !HashEquals(document.GameSha256, SupportedGameSha256) || !HashEquals(document.GameSha256, expectedGameSha256) ||
            !ValidHash(document.RegistryMapSha256) ||
            (expectedMapSha256 is not null && !HashEquals(document.RegistryMapSha256, expectedMapSha256)) ||
            ParseHex(document.ImageBase) != 0x140000000UL)
            throw new InvalidDataException("RMI annotation sample or schema differs.");
        RequireRelativePath(document.RegistryMapPath);
        if (document.RegistryCounts is null || document.RegistryCounts.Count != 3 ||
            document.RegistryCounts.GetValueOrDefault("Login") != 9 ||
            document.RegistryCounts.GetValueOrDefault("World") != 139 ||
            document.RegistryCounts.GetValueOrDefault("Zone") != 992 || document.Annotations is null)
            throw new InvalidDataException("RMI registry counts differ from the verified sample.");
        var keys = new HashSet<(RmiChannel, ushort)>();
        var ordinals = new HashSet<(RmiChannel, int)>();
        var entries = new List<RmiAnnotation>();
        foreach (var entry in document.Annotations)
        {
            if (entry is null || !Enum.IsDefined(entry.Channel) || !Enum.IsDefined(entry.Direction) ||
                !Enum.IsDefined(entry.WireStatus) || !Enum.IsDefined(entry.SemanticStatus) ||
                entry.Ordinal < 0 || entry.Ordinal >= document.RegistryCounts[entry.Channel.ToString()] ||
                ParseHex(entry.FactoryRva) == 0 || !keys.Add((entry.Channel, entry.WireId)) ||
                !ordinals.Add((entry.Channel, entry.Ordinal)) || string.IsNullOrWhiteSpace(entry.AnalysisName) ||
                entry.NameOrigin != "analysis" || string.IsNullOrWhiteSpace(entry.Layout) || entry.Fields is null ||
                entry.Implementation is null || entry.ClientValidation is null || entry.Evidence is null)
                throw new InvalidDataException("Invalid or duplicate RMI annotation identity.");
            if (!Enum.IsDefined(entry.Implementation.Handling) || !Enum.IsDefined(entry.ClientValidation.Status) ||
                string.IsNullOrWhiteSpace(entry.Implementation.Scope) || string.IsNullOrWhiteSpace(entry.ClientValidation.Scope) ||
                entry.Implementation.LocalPolicies is null || entry.Evidence.Documents is null ||
                entry.Evidence.SourceFiles is null || entry.Evidence.Addresses is null || entry.Evidence.Documents.Count == 0)
                throw new InvalidDataException("RMI annotation status needs an evidence scope.");
            foreach (var policy in entry.Implementation.LocalPolicies)
                if (string.IsNullOrWhiteSpace(policy)) throw new InvalidDataException("An empty local policy is ambiguous.");
            foreach (var source in entry.Evidence.Documents.Concat(entry.Evidence.SourceFiles)) RequireRelativePath(source);
            foreach (var address in entry.Evidence.Addresses)
                if (ParseHex(address) < 0x140000000UL) throw new InvalidDataException("Expected a sample VA in RMI evidence.");
            var fieldNames = new HashSet<string>(StringComparer.Ordinal);
            foreach (var field in entry.Fields)
            {
                if (field is null || !fieldNames.Add(field.Name) || string.IsNullOrWhiteSpace(field.Name) ||
                    string.IsNullOrWhiteSpace(field.WireType) || string.IsNullOrWhiteSpace(field.Meaning) ||
                    !Enum.IsDefined(field.MeaningStatus) || field.BodyOffset < 0 || field.ObjectOffset < 0 ||
                    (field.MeaningStatus == RmiKnowledgeStatus.Unknown &&
                        !field.Name.StartsWith("Field", StringComparison.Ordinal) && field.Name != "OpaquePayload"))
                    throw new InvalidDataException("Unknown RMI fields must retain their offsets or an opaque payload marker.");
            }
            entries.Add(entry with
            {
                Fields = Array.AsReadOnly(entry.Fields.ToArray()),
                Implementation = entry.Implementation with { LocalPolicies = Array.AsReadOnly(entry.Implementation.LocalPolicies.ToArray()) },
                Evidence = entry.Evidence with
                {
                    Documents = Array.AsReadOnly(entry.Evidence.Documents.ToArray()),
                    SourceFiles = Array.AsReadOnly(entry.Evidence.SourceFiles.ToArray()),
                    Addresses = Array.AsReadOnly(entry.Evidence.Addresses.ToArray())
                }
            });
        }
        return new(document, entries.AsReadOnly());
    }

    private sealed record Document(int SchemaVersion, string Module, string Version, string GameSha256,
        string ImageBase, string RegistryMapSha256, string RegistryMapPath,
        Dictionary<string, int> RegistryCounts, IReadOnlyList<RmiAnnotation> Annotations);

    private static bool ValidHash(string? value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);
    private static bool HashEquals(string? first, string? second) => ValidHash(first) && ValidHash(second) &&
        string.Equals(first, second, StringComparison.OrdinalIgnoreCase);

    private static ulong ParseHex(string? value)
    {
        if (value is null || !value.StartsWith("0x", StringComparison.Ordinal) ||
            !ulong.TryParse(value.AsSpan(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var result))
            throw new InvalidDataException("Invalid RMI address.");
        return result;
    }

    private static void RequireRelativePath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || Path.IsPathRooted(path) || path.Contains(':') ||
            path.Contains('\\') || path.Split('/').Any(part => part is "" or "." or ".."))
            throw new InvalidDataException("RMI evidence must use a workspace-relative path.");
    }
}
