using System.Globalization;

namespace Impact.Server.Persistence.ClientData;

public sealed record EidolonGrowthAttribute(int Value, byte Grade, int PartnerSourceColumn, int GrowSourceColumn);

public sealed record EidolonGrowthDefinition(uint PartnerClientId, ushort Level, byte Star,
    EidolonGrowthAttribute Attack, EidolonGrowthAttribute Critical, EidolonGrowthAttribute Speed,
    EidolonGrowthAttribute MaxHp, EidolonGrowthAttribute Defence, EidolonGrowthAttribute Evasion,
    string PartnerSourceSha256, string GrowSourceSha256);

// Current Impact source values and the current client's named growth getters.
// Additional guardian, equipment and other combat contributions are separate.
public sealed class ClientEidolonGrowthCatalog(ClientResourceCatalog resources)
{
    private readonly ClientDefinitionCache<(uint Partner, ushort Level, byte Star), EidolonGrowthDefinition> definitions = new();

    public EidolonGrowthDefinition Get(uint partner, ushort level, byte star)
        => definitions.Get((partner, level, star), key => Read(key.Partner, key.Level, key.Star));

    private EidolonGrowthDefinition Read(uint partner, ushort level, byte star)
    {
        if (partner == 0 || level is < 1 or > 150 || star is < 1 or > 4)
            throw new InvalidDataException($"C_Partner.ini/{partner}: current growth table requires level1..150/star1..4; actual={level}/{star}.");
        if (resources.GameSha256 != ClientLevelFieldEvidence.GameSha256
            || resources.PackageIndexSha256 != ClientLevelFieldEvidence.PackageIndexSha256)
            throw new InvalidDataException("Eidolon growth requires the mapped current Impact sample.");
        var partnerSource = resources.GetSourceInfo(ClientEidolonGrowthFieldEvidence.PartnerSource);
        var growSource = resources.GetSourceInfo(ClientEidolonGrowthFieldEvidence.GrowSource);
        if (partnerSource is not { ColumnCount: 137 }
            || partnerSource.Sha256 != ClientEidolonGrowthFieldEvidence.PartnerSha256
            || growSource is not { ColumnCount: 61 }
            || growSource.Sha256 != ClientEidolonGrowthFieldEvidence.GrowSha256)
            throw new InvalidDataException("Current Eidolon partner/growth source identity differs.");
        var partnerRows = resources.GetByClientId(ClientEidolonGrowthFieldEvidence.PartnerSource, partner);
        var growRows = resources.GetByClientId(ClientEidolonGrowthFieldEvidence.GrowSource, level);
        if (partnerRows.Count != 1 || partnerRows[0].ClientId != partner || partnerRows[0].Fields.Length != 137)
            throw new InvalidDataException($"C_Partner.ini/{partner}: unique current 137-column partner row unavailable.");
        if (growRows.Count != 1 || growRows[0].ClientId != level || growRows[0].Fields.Length != 61
            || growRows[0].ClientKey != level.ToString(CultureInfo.InvariantCulture))
            throw new InvalidDataException($"C_PartnerGrow.ini/{level}: unique current 61-column level row unavailable.");
        var partnerFields = partnerRows[0].Fields;
        var growFields = growRows[0].Fields;
        EidolonGrowthAttribute Attribute(int axis)
        {
            var partnerColumn = ClientEidolonGrowthFieldEvidence.PartnerGradeColumn(star, axis);
            var grade = Nonnegative(partnerFields[partnerColumn - 1], $"C_Partner.ini/{partner}/original{partnerColumn}");
            if (grade is < 1 or > 10)
                throw new InvalidDataException($"C_Partner.ini/{partner}/original{partnerColumn}: unsupported growth grade {grade}.");
            var growColumn = 2 + axis * 10 + grade - 1;
            var value = Nonnegative(growFields[growColumn - 1], $"C_PartnerGrow.ini/{level}/original{growColumn}");
            return new(value, checked((byte)grade), partnerColumn, growColumn);
        }
        var attack = Attribute(0);
        var critical = Attribute(1);
        var speed = Attribute(2);
        var maxHp = Attribute(3);
        var defence = Attribute(4);
        var evasion = Attribute(5);
        if (maxHp.Value == 0)
            throw new InvalidDataException($"C_PartnerGrow.ini/{level}/original{maxHp.GrowSourceColumn}: selected maximum HP is zero.");
        return new(partner, level, star, attack, critical, speed, maxHp, defence, evasion,
            partnerSource.Sha256, growSource.Sha256);
    }

    private static int Nonnegative(string value, string source)
        => int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number >= 0
            ? number : throw new InvalidDataException($"{source}: nonnegative original integer required; actual='{value}'.");
}
