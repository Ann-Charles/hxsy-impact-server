using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Numerics;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

public sealed class ClientAdventureRoadCatalog
{
    private readonly ClientResourceCatalog resources;
    private readonly ClientParameterCatalog parameters;
    private readonly ConcurrentDictionary<uint, AdventureRoadDefinition> definitions = new();

    public ClientAdventureRoadCatalog(ClientResourceCatalog resources, ClientParameterCatalog parameters)
    {
        if (resources.GameSha256 != ClientPlayerAttributeCatalog.CurrentGameSha256
            || resources.PackageIndexSha256 != ClientPlayerAttributeCatalog.CurrentPackageIndexSha256)
            throw new InvalidDataException("Adventure road requires the mapped current Impact sample.");
        RequireSource(resources, "C_AdventureRoad.ini", ClientAdventureRoadFieldEvidence.SourceSha256, 11);
        RequireSource(resources, "C_Level.ini", ClientLevelFieldEvidence.SourceSha256, 102);
        this.resources = resources;
        this.parameters = parameters;
    }

    public AdventureRoadDefinition Get(uint classMask) => definitions.GetOrAdd(classMask, Compile);

    public uint ResetGold(ushort level)
    {
        var rows = resources.GetByClientId("C_Level.ini", level);
        if (rows.Count != 1 || rows[0].Fields.Length != 102) throw new InvalidDataException($"adventure-road-level-source/{level}");
        return Parse(rows[0].Fields[34], $"C_Level.ini/{level}/column35");
    }

    private AdventureRoadDefinition Compile(uint classMask)
    {
        if (classMask == 0 || classMask > 0x100000 || !BitOperations.IsPow2(classMask))
            throw new InvalidDataException("adventure-road-main-class-mask-invalid");
        var firstKey = checked((uint)BitOperations.TrailingZeroCount(classMask) * 9 + 1);
        var nodes = new Dictionary<uint, AdventureRoadNode>();
        for (uint row = 0; row < 9; row++)
        {
            var rows = resources.GetByClientId("C_AdventureRoad.ini", firstKey + row);
            if (rows.Count != 1 || rows[0].Fields.Length != 11)
                throw new InvalidDataException($"adventure-road-row-source/{firstKey + row}");
            for (uint col = 0; col < 9; col++)
            {
                var raw = rows[0].Fields[col + 2];
                if (string.IsNullOrWhiteSpace(raw) || raw == "0") continue;
                var ids = raw.Split(';').Select(value => Parse(value, $"C_AdventureRoad.ini/{firstKey + row}/column{col + 3}")).ToArray();
                if (ids.Any(id => id == 0)) throw new InvalidDataException("adventure-road-definition-id-zero");
                var position = row * 9 + col;
                nodes.Add(position, new(position, Array.AsReadOnly(ids)));
            }
        }
        if (!nodes.ContainsKey(AdventureRoadDefinition.CenterPosition)) throw new InvalidDataException("adventure-road-center-missing");
        var cap = parameters.GetNumericValue(337);
        if (!double.IsFinite(cap) || cap != Math.Truncate(cap) || cap is < 3 or > ushort.MaxValue)
            throw new InvalidDataException("adventure-road-point-cap-invalid/C_Parameter.ini/337");
        return new(classMask, new ReadOnlyDictionary<uint, AdventureRoadNode>(nodes), checked((int)cap),
            $"Impact58:C_AdventureRoad.ini/{firstKey}..{firstKey + 8}; SHA256={ClientAdventureRoadFieldEvidence.SourceSha256}; point-cap=C_Parameter.ini/337; opening=V15-candidate");
    }

    private static uint Parse(string value, string source) => uint.TryParse(value, NumberStyles.None,
        CultureInfo.InvariantCulture, out var parsed) ? parsed : throw new InvalidDataException($"adventure-road-invalid-integer/{source}");

    private static void RequireSource(ClientResourceCatalog resources, string name, string sha, int columns)
    {
        var source = resources.GetSourceInfo(name);
        if (source?.Sha256 != sha || source.ColumnCount != columns) throw new InvalidDataException($"adventure-road-source-mismatch/{name}");
    }
}
