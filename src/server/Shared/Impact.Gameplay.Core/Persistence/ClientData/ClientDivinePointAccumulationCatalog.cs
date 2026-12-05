using System.Globalization;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

// Current C_Level original44..46 -> DWORD+256/+260/+264 in
// reader1412356D0. Role as DKP threshold/reward/count is a V15 business
// candidate (native V15 Level+108/+10C/+110), not a confirmed Impact UI
// semantic rename. Raw ordinals and field_xxx names deliberately remain.
public sealed class ClientDivinePointAccumulationCatalog(ClientResourceCatalog resources, ClientItemCatalog items)
{
    private readonly Lazy<DivinePointAccumulationDefinition> definition = new(() => Load(resources, items));
    public DivinePointAccumulationDefinition Get() => definition.Value;

    private static DivinePointAccumulationDefinition Load(ClientResourceCatalog resources, ClientItemCatalog items)
    {
        if (resources.GameSha256 != ClientLevelFieldEvidence.GameSha256
            || resources.PackageIndexSha256 != ClientLevelFieldEvidence.PackageIndexSha256
            || resources.GetSourceInfo("C_Level.ini") is not { ColumnCount: 102 } info
            || info.Sha256 != ClientLevelFieldEvidence.SourceSha256)
            throw new InvalidDataException("divine-point-current-level-source-differs");
        var tiers = new List<DivinePointTier>();
        for (uint level = 1; level <= 5; level++)
        {
            var rows = resources.GetByClientId("C_Level.ini", level);
            if (rows.Count != 1 || rows[0].Fields.Length != 102 || rows[0].ClientId != level)
                throw new InvalidDataException($"divine-point-tier={level}:level-row-unavailable");
            var fields = rows[0].Fields;
            var threshold = Number(fields[43]);
            var rewardId = Number(fields[44]);
            var quantity = checked((ushort)Number(fields[45]));
            var reward = items.GetItem(rewardId) ?? throw new InvalidDataException($"divine-point-tier={level}:reward={rewardId}:missing-template");
            ItemLifetime.RequireCreation(reward);
            // This candidate's tier rewards must be ordinary static consumables;
            // no arbitrary random equipment/special property producer is guessed.
            if (threshold == 0 || quantity == 0 || reward.ItemType != 57 || reward.WireUsesDurability || reward.EquipmentSlot is not null)
                throw new InvalidDataException($"divine-point-tier={level}:unsupported-reward-family");
            tiers.Add(new(threshold, reward, quantity));
        }
        var result = new DivinePointAccumulationDefinition(Array.AsReadOnly(tiers.ToArray()));
        CandidateDivinePointAccumulation.ValidateDefinition(result);
        return result;
    }
    private static uint Number(string raw) => uint.Parse(raw, NumberStyles.None, CultureInfo.InvariantCulture);
}
