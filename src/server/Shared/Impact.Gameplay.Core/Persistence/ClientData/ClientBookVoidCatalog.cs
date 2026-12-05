using System.Globalization;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

// Current selector3/bit37 definitions form logical families by original75.
// One equal-weight draw per distinct family is an explicit local policy. Same
// group aliases do not create additional probability or interchangeable input.
public sealed class ClientBookVoidCatalog(ClientResourceCatalog resources)
{
    private readonly Lazy<CurrentBookVoidDefinition> definition = new(() => Load(resources));
    public CurrentBookVoidDefinition Definition => definition.Value;

    private static CurrentBookVoidDefinition Load(ClientResourceCatalog resources)
    {
        var source = resources.GetSourceInfo("C_Spell.ini");
        if (source is not { Version: "V.16", ColumnCount: 87 }
            || source.Sha256 != ClientSpellRootFieldEvidence.SourceSha256)
            throw new InvalidDataException("book-void-current-spell-source-mismatch");
        var rows = resources.GetAll("C_Spell.ini");
        var controls = rows.Where(row => row.Fields.Length == 87 && row.Fields[31] == "3"
            && row.Fields[33] == "64" && row.Fields[28] == "2" && row.Fields[32] == "1"
            && row.Fields[62].Length == 0 && row.Fields[3].Length == 0).ToArray();
        if (controls.Length != 1 || controls[0].ClientId is null or 0 or > ushort.MaxValue)
            throw new InvalidDataException("book-void-release-control-missing-or-ambiguous");
        var generated = rows.Where(row => row.Fields.Length == 87
            && row.Fields[31] == "3" && row.Fields[33] == "64"
            && row.Fields[28] == "2" && row.Fields[32] is "1" or "3" or "4"
            && row.Fields[62].Length != 0 && ulong.TryParse(row.Fields[30], NumberStyles.None,
                CultureInfo.InvariantCulture, out var flags) && (flags & (1UL << 37)) != 0).ToArray();
        if (generated.Length == 0 || generated.Any(row => row.ClientId is null or 0 or > ushort.MaxValue)
            || generated.Select(row => row.ClientId).Distinct().Count() != generated.Length)
            throw new InvalidDataException("book-void-generation-family-missing-or-ambiguous");
        foreach (var row in generated)
            if (!ulong.TryParse(row.Fields[30], NumberStyles.None, CultureInfo.InvariantCulture, out var flags)
                || (flags & (1UL << 37)) == 0 || row.Fields.Skip(79).Take(4).Any(value => value.Length != 0))
                throw new InvalidDataException($"spell/{row.ClientKey}: book-void-generation-controls-unqualified");
        var families = generated.GroupBy(row => row.Fields[74]).Select(group =>
        {
            if (!ushort.TryParse(group.Key, NumberStyles.None, CultureInfo.InvariantCulture, out var skillGroup)
                || skillGroup == 0 || group.Any(row => row.ClientId is null or 0 or > ushort.MaxValue))
                throw new InvalidDataException("book-void-generation-group-identity-invalid");
            var ids = group.Select(row => checked((ushort)row.ClientId!.Value)).Order().ToArray();
            // The local alias representative is safe only when every field
            // except the raw identity is identical. Variant rows with distinct
            // parameters require an explicit rank/variant consumer instead.
            if (ids.Distinct().Count() != ids.Length
                || group.Skip(1).Any(row => !row.Fields.Skip(1).SequenceEqual(group.First().Fields.Skip(1))))
                throw new InvalidDataException("book-void-generation-alias-layout-ambiguous");
            var roots = group.SelectMany(row => row.Fields[62].Split(';', StringSplitOptions.RemoveEmptyEntries))
                .Select(value => uint.Parse(value, NumberStyles.None, CultureInfo.InvariantCulture)).Distinct().Order().ToArray();
            if (roots.Any(value => value == 0))
                throw new InvalidDataException("book-void-generation-root-identity-invalid");
            return new CurrentBookVoidGenerationFamily(skillGroup, ids[0], Array.AsReadOnly(ids), Array.AsReadOnly(roots));
        }).OrderBy(group => group.SkillGroup).ToArray();
        return new(Array.AsReadOnly(families.Select(family => family.CanonicalSkill).ToArray()),
            Array.AsReadOnly(controls.Select(row => checked((ushort)row.ClientId!.Value)).ToArray()),
            $"Impact C_Spell {source.Sha256}: selector3/mask64/bit37 roots grouped by original75; "
            + "local equal logical-family single draw, minimum current client_id representative; "
            + "Impact TextIndex5812 threshold50; official generation weights and eligibility unconfirmed")
        {
            GenerationFamilies = Array.AsReadOnly(families),
            HistoricalGenerationPolicy = "Retired five-family candidate: V15 363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f/9E2E90; "
                + "S_Parameter412..416 + GetIntRand(5). Historical trace only; no longer bounds current family admission."
        };
    }
}
