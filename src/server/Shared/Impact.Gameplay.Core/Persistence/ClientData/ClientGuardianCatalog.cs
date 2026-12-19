using System.Globalization;

namespace Impact.Server.Persistence.ClientData;

public sealed record GuardianPolicy(int MinimumLevel, int BaseCapacity, long InitialBond);

public sealed class ClientGuardianCatalog(ClientResourceCatalog resources)
{
    // Explicit V18 candidate policies use current raw resources. These are
    // not evidence that every social restriction or official formula is known.
    public GuardianPolicy Policy()
    {
        var parameters = new ClientParameterCatalog(resources);
        int Parameter(uint key)
        {
            var value = parameters.GetNumericValue(key);
            if (value != Math.Truncate(value) || value < 1 || value > ushort.MaxValue)
                throw new InvalidDataException($"guardian-parameter-invalid/{key}");
            return checked((int)value);
        }
        var source = resources.GetSourceInfo("C_CoupleTitle.ini");
        var rows = resources.GetByClientId("C_CoupleTitle.ini", 1);
        if (source is not { Version: "V.4", ColumnCount: 8 } || rows.Count != 1 || rows[0].Fields.Length != 8
            || !long.TryParse(rows[0].Fields[2], NumberStyles.None, CultureInfo.InvariantCulture, out var bond) || bond <= 0 || bond > uint.MaxValue)
            throw new InvalidDataException("guardian-initial-bond-unavailable");
        return new(Parameter(728), Parameter(770), bond);
    }
}
