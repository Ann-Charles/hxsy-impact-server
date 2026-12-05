using System.Globalization;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

public sealed record ClientCurrencyDefinition(CurrentCurrencyDefinition Mapping, string DisplayName, uint UiMaximum);

/// <summary>Current .58 names and UI limits from the canonical, hash-checked resource database.</summary>
public sealed class ClientCurrencyCatalog(ClientResourceCatalog resources)
{
    public IReadOnlyList<ClientCurrencyDefinition> GetAll() => CurrentCurrencies.Definitions.Select(Resolve).ToArray();

    public ClientCurrencyDefinition? GetByKey(ushort key) => CurrentCurrencies.Get(key) is { } mapping ? Resolve(mapping) : null;

    private ClientCurrencyDefinition Resolve(CurrentCurrencyDefinition mapping)
    {
        var names = resources.GetByClientId("T_TextIndex_cn.ini", mapping.NameTextClientId);
        var parameters = resources.GetByClientId("C_Parameter.ini", mapping.UiMaximumParameterClientId);
        if (names.Count != 1 || names[0].Fields.Length != 2 || string.IsNullOrWhiteSpace(names[0].Fields[1]) ||
            parameters.Count != 1 || parameters[0].Fields.Length != 3 ||
            !uint.TryParse(parameters[0].Fields[1], NumberStyles.None, CultureInfo.InvariantCulture, out var maximum) || maximum == 0)
            throw new InvalidDataException($"Missing or ambiguous current currency resources for key {mapping.Key}.");
        // This is the client's displayed limit, not proof of server/account policy or an XP cap.
        return new(mapping, names[0].Fields[1], maximum);
    }
}
