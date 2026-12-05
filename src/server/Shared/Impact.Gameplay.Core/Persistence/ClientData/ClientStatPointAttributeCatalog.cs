using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

// Current EquipmentWnd helpers read Parameter keys1/2/3/4/8/9 explicitly.
// Normal-level no-conversion candidate; advanced conversion/awakening stays outside this scope.
public sealed class ClientStatPointAttributeCatalog(ClientResourceCatalog resources)
{
    private readonly ClientParameterCatalog parameters = new(resources);
    private readonly ClientCharacterGrowthCatalog growth = new(resources);

    public StatPointAttributeContribution Get(CharacterInitialProfile profile)
    {
        var points = profile.StatPoints ?? throw new InvalidDataException("stat-points-profile-null");
        points.Validate();
        if (profile.Level is < 1 or > 100) throw new InvalidDataException("stat-point-attributes-unsupported-level");
        float Parameter(uint key)
        {
            var value = checked((float)parameters.GetNumericValue(key));
            if (!float.IsFinite(value) || value < 0) throw new InvalidDataException($"C_Parameter client_key={key}: invalid stat point coefficient.");
            return value;
        }
        int Round(float value) => checked((int)MathF.Round(value, MidpointRounding.AwayFromZero));
        // Current LevelRecord+338 / column66 controls all four ratings, with no cap280.
        var divisor = growth.GetDefinition(profile.Level).StatPointDemandDivisor;
        var squared = (float)profile.Level * profile.Level;
        var demand = MathF.Max(divisor > 0 ? (squared + 30f) / divisor : squared * 0.05f + 1.5f, 0f);
        return new(Round(points.Damage * Parameter(1) * 100f), Round(points.Hp * Parameter(4) * 100f),
            Round(points.Critical * Parameter(2) * demand), Round(points.Speed * Parameter(3) * demand),
            Round(points.Defence * Parameter(8) * demand), Round(points.Dodge * Parameter(9) * demand));
    }
}
