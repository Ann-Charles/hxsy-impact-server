using System.Globalization;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

// Current Impact member/reward layout. Cumulative thresholds and active-instance
// counting are the documented V15 candidate, not an Impact server formula claim.
public sealed class ClientEquipmentSetCatalog(ClientResourceCatalog resources)
{
    internal const string SourceSha256 = "798d74183d7095830306be5ec620f458bdf0bcac1e4ad0f5489c8d9061ab4df2";
    private readonly Lazy<IReadOnlyList<EquipmentSetDefinition>> definitions = new(() => Load(resources));

    internal static IReadOnlyList<ConfirmedResourceFieldName> Names { get; } = Array.AsReadOnly(
        new[] { new ConfirmedResourceFieldName("C_EquipSet.ini", SourceSha256, 2, "name_base") }
        .Concat(Enumerable.Range(0, 15).Select(i => new ConfirmedResourceFieldName("C_EquipSet.ini", SourceSha256,
            i + 4, $"member_group_{i + 1}_item_ids_raw")))
        .Concat(Enumerable.Range(0, 6).Select(i => new ConfirmedResourceFieldName("C_EquipSet.ini", SourceSha256,
            i + 19, $"reward_slot_{i + 1}_item_id_raw"))).ToArray());

    internal static string? Evidence(string source, string hash, string game, string index, int ordinal)
        => source == "C_EquipSet.ini" && hash == SourceSha256 && game == ClientLevelFieldEvidence.GameSha256
            && index == ClientLevelFieldEvidence.PackageIndexSha256 && (ordinal == 1 || ordinal is >= 3 and <= 23)
            ? $"docs/history/implementation/items/equipment-set-attributes-20261013.md; MCP13336 game.bin SHA256={game}; "
                + $"source column{ordinal + 1}; reader14123C6C0, member parser14123CAA0; "
                + "member groups+48..384, reward vector+408, item template type61; "
                + "reward thresholds2..7 use separately documented V15 9E5400 candidate; original bytes retained" : null;

    public IReadOnlyList<EquipmentSetDefinition> GetDefinitions() => definitions.Value;

    public IReadOnlyList<EquipmentSetActivation> Activate(IReadOnlyList<StrengthenedItemContribution> equipment)
    {
        var active = equipment.Where(item => item.Active).ToArray();
        return Array.AsReadOnly(definitions.Value.SelectMany(set =>
        {
            var members = active.Where(item => set.MemberGroups.Any(group => group.Contains(item.Item.TemplateId))).ToArray();
            var instances = Array.AsReadOnly(members.Select(item => item.Item.InstanceId).ToArray());
            return set.Rewards.Where(reward => members.Length >= reward.RequiredPieces)
                .Select(reward => new EquipmentSetActivation(set.Id, set.Name, members.Length, reward, instances));
        }).ToArray());
    }

    private static IReadOnlyList<EquipmentSetDefinition> Load(ClientResourceCatalog resources)
    {
        if (resources.GameSha256 != ClientLevelFieldEvidence.GameSha256
            || resources.PackageIndexSha256 != ClientLevelFieldEvidence.PackageIndexSha256
            || resources.GetSourceInfo("C_EquipSet.ini") is not { ColumnCount: 24, Sha256: SourceSha256 })
            throw new InvalidDataException("equipment-set-source-identity-or-layout-unavailable");
        var rows = resources.GetAll("C_EquipSet.ini");
        var result = new List<EquipmentSetDefinition>();
        foreach (var row in rows.OrderBy(row => row.SourceRow))
        {
            if (row.ClientId is not > 0 || row.Fields.Length != 24 || Number(row.Fields[0]) != row.ClientId
                || Number(row.Fields[2]) != 0)
                throw new InvalidDataException($"equipment-set/{row.ClientKey}: invalid-key-layout-or-unmapped-column3");
            var groups = row.Fields.Skip(3).Take(15).Select(raw => (IReadOnlyList<uint>)Array.AsReadOnly(
                raw.Split(';', StringSplitOptions.RemoveEmptyEntries).Select(Number).Where(id => id != 0).ToArray())).ToArray();
            var members = groups.SelectMany(group => group).ToArray();
            if (members.Length != members.Distinct().Count())
                throw new InvalidDataException($"equipment-set/{row.ClientId}: duplicate-member-reference");
            var rewards = row.Fields.Skip(18).Select((raw, index) => new EquipmentSetReward(index + 2, Number(raw)))
                .Where(reward => reward.ItemId != 0).ToArray();
            result.Add(new(row.ClientId.Value, row.Fields[1], Array.AsReadOnly(groups), Array.AsReadOnly(rewards)));
        }
        // V15 ordinary equipment uses only the first linked set. Current data has
        // no cross-set members; do not invent a tie breaker for a future overlap.
        var overlap = result.SelectMany(set => set.MemberGroups.SelectMany(group => group).Select(item => (set.Id, Item: item)))
            .GroupBy(row => row.Item).FirstOrDefault(group => group.Select(row => row.Id).Distinct().Count() > 1);
        if (result.Select(set => set.Id).Distinct().Count() != result.Count || overlap is not null)
            throw new InvalidDataException($"equipment-set-ambiguous-key-or-membership/{overlap?.Key}");
        return result.AsReadOnly();
    }

    private static uint Number(string raw) => string.IsNullOrWhiteSpace(raw) ? 0 :
        uint.Parse(raw.Trim(), NumberStyles.None, CultureInfo.InvariantCulture);
}
