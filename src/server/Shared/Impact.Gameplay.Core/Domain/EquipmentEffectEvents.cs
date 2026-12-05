using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Impact.Persistence.Contracts;

namespace Impact.Server.Domain;

// Current C_Enchant event map and its raw header; dispatch/timing are the
// documented equipment candidate policy. No alternate item definitions.
[JsonConverter(typeof(EquipmentEffectEventJsonConverter))]
public sealed record EquipmentEffectEvent
{
    private readonly CandidateCombatEffectProgram? program;
    private readonly string? transferredSourceHash;
    public uint EffectId { get; init; }
    public byte Trigger { get; init; }
    public byte Probability { get; init; }
    public int DurationTenths { get; init; }
    public int CooldownTenths { get; init; }
    // Programs contain process-local delegates and abstract execution commands.
    // A transferred source is unusable until the receiving catalog qualifies
    // its source fingerprint and supplies its own pinned compiler result.
    public CandidateCombatEffectProgram Program => program
        ?? throw new InvalidOperationException("Transferred event source has not been rebound to its local canonical program.");
    public bool RequiresPhysicalCritical { get; init; }
    public uint? SourceEffectId { get; init; }
    public WeaponInfusionEventSource? InfusionSource { get; init; }
    public IReadOnlyList<ushort> SpellGroups { get; init; } = [];
    public string? SourceQualifierHash { get; init; }
    public string CooldownSourceIdentity => InfusionSource?.Identity ?? $"effect/{SourceEffectId ?? EffectId}";

    public EquipmentEffectEvent(uint effectId, byte trigger, byte probability,
        int durationTenths, int cooldownTenths, CandidateCombatEffectProgram program)
    {
        ArgumentNullException.ThrowIfNull(program);
        EffectId = effectId; Trigger = trigger; Probability = probability;
        DurationTenths = durationTenths; CooldownTenths = cooldownTenths; this.program = program;
    }
    internal EquipmentEffectEvent(EquipmentEffectEventWireValue value)
    {
        EffectId = value.EffectId; Trigger = value.Trigger; Probability = value.Probability;
        DurationTenths = value.DurationTenths; CooldownTenths = value.CooldownTenths;
        RequiresPhysicalCritical = value.RequiresPhysicalCritical; SourceEffectId = value.SourceEffectId;
        InfusionSource = value.InfusionSource; SpellGroups = Array.AsReadOnly((value.SpellGroups ?? []).ToArray());
        SourceQualifierHash = value.SourceQualifierHash;
        transferredSourceHash = value.SourceDefinitionHash;
    }
    internal string SourceDefinitionHash => transferredSourceHash ?? Convert.ToHexString(SHA256.HashData(
        ArchiveJson.Canonicalize(ArchiveJson.ToElement(new
        {
            Program.Definition.EffectId, Program.Definition.ClientKey, Program.Definition.SourceRow,
            Program.Definition.SourceSha256, Program.Definition.ResourceHash, Program.Definition.RawFields
        })))).ToLowerInvariant();
}

internal sealed record EquipmentEffectEventWireValue(uint EffectId, byte Trigger, byte Probability,
    int DurationTenths, int CooldownTenths, bool RequiresPhysicalCritical, uint? SourceEffectId,
    string SourceDefinitionHash, WeaponInfusionEventSource? InfusionSource = null, IReadOnlyList<ushort>? SpellGroups = null,
    string? SourceQualifierHash = null);

public sealed class EquipmentEffectEventJsonConverter : JsonConverter<EquipmentEffectEvent>
{
    public override EquipmentEffectEvent Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var value = JsonSerializer.Deserialize<EquipmentEffectEventWireValue>(ref reader, options)
            ?? throw new JsonException("Transferred event source is absent.");
        if (value.EffectId == 0 || value.Trigger is not (1 or 2 or 3 or 4 or 8 or 10 or 12 or 16) || value.Probability is < 1 or > 100
            || value.DurationTenths < -2 || value.CooldownTenths < 0 || value.SourceEffectId == 0
            || value.SourceDefinitionHash is not { Length: 64 } hash || hash.Any(c => !Uri.IsHexDigit(c)))
            throw new JsonException("Transferred event source has invalid identity, header or source fingerprint.");
        if ((value.SpellGroups?.Count ?? 0) > 256 || value.SpellGroups?.Any(group => group == 0) == true
            || value.InfusionSource is null && value.SpellGroups is { Count: > 0 }
            || value.InfusionSource is not null && (value.Trigger != 10 || value.SpellGroups is not { Count: > 0 } || value.SourceEffectId is not null))
            throw new JsonException("Transferred event has an invalid source/group selector.");
        if (value.InfusionSource is null && value.SourceQualifierHash is not null
            || value.InfusionSource is not null && (value.SourceQualifierHash is not { Length: 64 } qualifier
                || qualifier.Any(c => !Uri.IsHexDigit(c))))
            throw new JsonException("Transferred event has an invalid canonical qualifier fingerprint.");
        value.InfusionSource?.Validate();
        return new(value);
    }
    public override void Write(Utf8JsonWriter writer, EquipmentEffectEvent value, JsonSerializerOptions options)
        => JsonSerializer.Serialize(writer, new EquipmentEffectEventWireValue(value.EffectId, value.Trigger,
            value.Probability, value.DurationTenths, value.CooldownTenths, value.RequiresPhysicalCritical,
            value.SourceEffectId, value.SourceDefinitionHash, value.InfusionSource, value.SpellGroups, value.SourceQualifierHash), options);
}

public static class EquipmentAttributeChannels
{
    public const string ThreatRate = "combat.threat-rate";
    public static readonly string[] AttackConversions = ["conversion.attack.hp", "conversion.attack.defence", "conversion.attack.dodge"];
    public static IReadOnlyList<PlayerAttributeDefinition> Definitions { get; } =
        AttackConversions.Append(ThreatRate).Select(id => new PlayerAttributeDefinition(id, null,
            AttributeStage.BasePercentage, AttributeUnit.PercentagePoints, new(), true,
            "Impact2089/2123 source inputs; V15 Attack2Attr/AttrHateRate candidate; shared core/threat owners")).ToArray();
}
