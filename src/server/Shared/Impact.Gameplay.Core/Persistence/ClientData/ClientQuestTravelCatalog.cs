using System.Collections.Frozen;
using System.Globalization;

namespace Impact.Server.Persistence.ClientData;

// Current1412070C0: raw=node*100+event51..59; PMS family7 target
// is node*10+event-50. Neither normal_area keys nor raw values are PMS.
public sealed class ClientQuestTravelCatalog(ClientResourceCatalog resources)
{
    private readonly ClientSceneGatewayCatalog gateways = new(resources);
    private readonly Lazy<FrozenSet<uint>> referenced = new(() => resources.GetAll("C_Mission.ini")
        .SelectMany(r => r.Fields[15].Split(':')).Select(s => s.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        .Where(a => a.Length == 2 && a[0] == "AreaTravel" && uint.TryParse(a[1], out _))
        .Select(a => uint.Parse(a[1], CultureInfo.InvariantCulture)).ToFrozenSet());
    public bool References(uint map, uint eventId) => map <= uint.MaxValue / 100 && eventId is >= 51 and <= 59
        && referenced.Value.Contains(map * 100 + eventId);
    public string? Validate(uint value) => value / 100 > 0 && value % 100 is >= 51 and <= 59
        && gateways.Get(value / 100).Gateways.Any(g => g.EventId == value % 100)
            ? null : $"AreaTravel={value}: current node/gateway event51..59 source is missing.";
    public static uint PmsTarget(uint value) => checked(value / 100 * 10 + value % 100 - 50);
}
