using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Cryptography;
using Impact.Persistence.Contracts;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

// Current C-table values and native group consumer; explicit local combat
// policy: each owned star contributes its corresponding source row, original3
// percent, original4 tenths, field28 group damage coefficient. Unknown extra
// parameters reject the source. They remain unconfirmed source ordinals.
public sealed class ClientWeaponInfusionEffectCatalog(ClientResourceCatalog resources)
{
    private readonly ClientWeaponInfusionCatalog slots = new(resources);
    private readonly ClientCombatEffectCatalog effects = new(resources);
    private readonly ClientEffectCommandFactory commands = new(new(resources), new(resources));
    private readonly ConcurrentDictionary<(uint Mask, ushort Slot), IReadOnlyList<ushort>> weaponGroups = new();
    private readonly ConcurrentDictionary<uint, ClientResourceRow> weaponRows = new();
    private readonly ConcurrentDictionary<uint, ClientResourceRow> soulRows = new();
    private readonly ConcurrentDictionary<WeaponInfusionEventSource, EquipmentEffectEvent> events = new();
    private const string Evidence = "Current Impact WeaponExpertWnd140E95E00 group consumer; C_PartnerSoulInfusion original2/3/4/28 and descriptions; explicit local cast-percent/tenths/group-coefficient policy";

    public WeaponInfusionEffectProjection Project(CharacterInitialProfile profile, PlayerAttributeFactory factory)
    {
        profile.WeaponInfusion.Validate();
        if (!profile.WeaponInfusion.Weapons.TryGetValue(profile.ClassMask, out var selected)) return new([], []);
        var sources = new List<PlayerAttributeSourceUpdate>(); var triggers = new List<EquipmentEffectEvent>();
        foreach (var (slot, partners) in selected.OrderBy(p => p.Key))
            for (ushort tier = 0; tier < partners.Count; tier++)
            {
                var partner = partners[tier]; if (partner == 0) continue;
                slots.RequireSlot(profile, slot, tier);
                if (!profile.WeaponInfusion.PartnerStars.TryGetValue(partner, out var star))
                    throw new InvalidDataException($"weapon-infusion-authoritative-star-projection-missing/{partner}");
                slots.RequirePartner(partner, star);
                foreach (var rowId in slots.PartnerSources(partner).Take(star))
                {
                    var identity = new WeaponInfusionEventSource(profile.ClassMask, slot, tier, partner, star, rowId);
                    var row = Row(rowId); var f = row.Fields;
                    var source = new AttributeSource(AttributeSourceKind.Passive, identity.Identity);
                    var contribution = new List<PlayerAttributeContribution>();
                    var coefficient = Number(f[27]);
                    foreach (var group in Groups(profile.ClassMask, slot))
                        if (coefficient != 0)
                            contribution.Add(factory.Create(source, 27, CombatModifierAttributeChannels.SpellModifierId(1, group),
                                coefficient, new(AttributeMerge.Add, Evidence)));
                    sources.Add(new(source, contribution.AsReadOnly()));
                    if (Number(f[1]) != 0) triggers.Add(Event(identity));
                }
            }
        return new(sources.AsReadOnly(), triggers.AsReadOnly());
    }

    public EquipmentEffectEvent Event(WeaponInfusionEventSource source) => events.GetOrAdd(source, BuildEvent);

    public void RequireInstalledSource(CharacterInitialProfile profile, WeaponInfusionEventSource source)
    {
        source.Validate(); slots.RequireSlot(profile, source.Slot, source.Tier);
        if (profile.ClassMask != source.ClassMask
            || profile.WeaponInfusion.Partner(source.ClassMask, source.Slot, source.Tier) != source.PartnerId
            || profile.WeaponInfusion.PartnerStars.GetValueOrDefault(source.PartnerId) != source.Star)
            throw new InvalidDataException("Transferred infusion event changed its installed character source.");
        if (!slots.PartnerSources(source.PartnerId).Take(source.Star).Contains(source.SoulRowId))
            throw new InvalidDataException("Transferred infusion event has a row outside the owned star source.");
    }

    private EquipmentEffectEvent BuildEvent(WeaponInfusionEventSource source)
    {
        source.Validate(); slots.RequirePartner(source.PartnerId, source.Star);
        if (!slots.PartnerSources(source.PartnerId).Take(source.Star).Contains(source.SoulRowId))
            throw new InvalidDataException("weapon-infusion-event-row-is-not-an-owned-star-source");
        var row = Row(source.SoulRowId); var f = row.Fields;
        var effectId = Number(f[1]);
        if (effectId == 0 || Number(f[2]) is 0 or > 100 || Number(f[3]) is 0 or > int.MaxValue || f[4] != "1")
            throw new InvalidDataException($"weapon-infusion-cast-header-unqualified/{source.SoulRowId}");
        var definition = effects.Get(effectId).Definition
            ?? throw new InvalidDataException($"weapon-infusion-effect-missing/{source.SoulRowId}/{effectId}");
        commands.QualifyAttackTriggerGraph(definition);
        var program = commands.Compile(definition);
        var qualifierHash = Convert.ToHexString(SHA256.HashData(ArchiveJson.Canonicalize(ArchiveJson.ToElement(new
        {
            SoulSource = resources.GetSourceInfo("C_PartnerSoulInfusion.ini"), Soul = row.Fields,
            WeaponSource = resources.GetSourceInfo("C_WeaponSkill.ini"), Weapon = WeaponRow(source.ClassMask).Fields,
            PartnerSource = resources.GetSourceInfo("C_Partner.ini"),
            Partner = resources.GetByClientId("C_Partner.ini", source.PartnerId).Single().Fields
        })))).ToLowerInvariant();
        return new(effectId, 10, checked((byte)Number(f[2])), checked((int)Number(f[3])), 0, program)
        { InfusionSource = source, SpellGroups = Groups(source.ClassMask, source.Slot), SourceQualifierHash = qualifierHash };
    }

    private ClientResourceRow Row(uint id) => soulRows.GetOrAdd(id, key =>
    {
        if (resources.GetSourceInfo("C_PartnerSoulInfusion.ini") is not { ColumnCount: 35,
            Sha256: "8e82c5ed611cd6ed494f03fe74ce853ad949c9f460494a4abba7f0607d699423" })
            throw new InvalidDataException("weapon-infusion-soul-source-differs");
        var row = resources.GetByClientId("C_PartnerSoulInfusion.ini", key).SingleOrDefault()
            ?? throw new InvalidDataException($"weapon-infusion-soul-row-missing/{key}");
        var f = row.Fields;
        for (var index = 5; index <= 30; index++)
            if (index != 27 && f[index] is not ("" or "0") && !(index is 13 or 14 or 26 && f[index] == "-1"))
                throw new InvalidDataException($"weapon-infusion-soul-extra-parameter-unqualified/{key}/original{index + 1}/{f[index]}");
        // Original34/35 are UI references to the real child graph. Never
        // register that skill permanently or apply the associated shield twice.
        if (Number(f[33]) is > ushort.MaxValue || Number(f[34]) != 0 && effects.Get(Number(f[34])).Definition is null)
            throw new InvalidDataException($"weapon-infusion-soul-associated-definition-missing/{key}");
        return row;
    });

    public IReadOnlyList<ushort> Groups(uint mask, ushort slot)
    {
        if (!CharacterClassRules.IsClassMask(mask) || slot >= 8) throw new InvalidDataException("weapon-infusion-group-address-invalid");
        return weaponGroups.GetOrAdd((mask, slot), key =>
        {
            if (resources.GetSourceInfo("C_WeaponSkill.ini") is not { ColumnCount: 45,
                Sha256: "c223fa182b073cda37f437454981a7bad335c973a216673cb0bbc87a658aa122" })
                throw new InvalidDataException("weapon-infusion-weapon-source-differs");
            var row = WeaponRow(key.Mask);
            var groups = row.Fields[17 + key.Slot].Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(s => checked((ushort)Number(s))).Distinct().ToArray();
            // Native +152 is a separate special vector which may occupy an
            // empty row. Its source ordinal/placement is not mapped here.
            if (groups.Length == 0)
                throw new InvalidDataException($"weapon-infusion-special-group-slot-unqualified/{key.Mask}/{key.Slot}");
            if (groups.Any(group => group == 0 || !effects.HasCurrentSpellGroup(group)))
                throw new InvalidDataException($"weapon-infusion-weapon-group-unqualified/{key.Mask}/{key.Slot}");
            return Array.AsReadOnly(groups);
        });
    }

    private ClientResourceRow WeaponRow(uint mask) => weaponRows.GetOrAdd(mask, key =>
        resources.GetAll("C_WeaponSkill.ini").SingleOrDefault(r => Number(r.Fields[1]) == key)
            ?? throw new InvalidDataException($"weapon-infusion-weapon-source-missing/{key}"));

    // Definition-only audit. No account creation, no business mutation and no
    // assertion that a supported row was exercised in a real client session.
    public IReadOnlyList<WeaponInfusionRowAssessment> AuditCurrentRows()
    {
        var result = new List<WeaponInfusionRowAssessment>();
        foreach (var partner in resources.GetAll("C_Partner.ini").Where(p => p.ClientId.HasValue).OrderBy(p => p.ClientId))
        {
            var ids = partner.Fields.Skip(132).Take(4).Select(Number).ToArray();
            for (byte index = 0; index < ids.Length; index++)
            {
                var rowId = ids[index]; if (rowId == 0) continue;
                try
                {
                    var row = Row(rowId);
                    if (Number(row.Fields[1]) != 0)
                        _ = Event(new(1, 0, 0, partner.ClientId!.Value, 4, rowId));
                    else if (Number(row.Fields[27]) == 0)
                        throw new InvalidDataException("weapon-infusion-source-has-no-qualified-combat-value");
                    result.Add(new(partner.ClientId!.Value, checked((byte)(index + 1)), rowId, true, "qualified-definition-only"));
                }
                catch (Exception error) when (error is InvalidDataException or FormatException or OverflowException)
                { result.Add(new(partner.ClientId!.Value, checked((byte)(index + 1)), rowId, false, error.Message)); }
            }
        }
        return result.AsReadOnly();
    }

    private static uint Number(string value) => string.IsNullOrWhiteSpace(value) ? 0
        : uint.Parse(value, NumberStyles.None, CultureInfo.InvariantCulture);
}
