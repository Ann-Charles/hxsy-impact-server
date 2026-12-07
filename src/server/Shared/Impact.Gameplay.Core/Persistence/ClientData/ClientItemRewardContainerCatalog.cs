using System.Collections.Concurrent;
using System.Globalization;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

// Complete item bundles share equipment and static item creation capabilities.
// Orange crafting, custom properties and special groups remain explicit gaps.
public sealed class ClientItemRewardContainerCatalog(ClientResourceCatalog resources,
    ClientFortuneBagCatalog? fortune = null, ClientItemCatalog? itemCatalog = null)
{
    private readonly ClientItemCatalog items = itemCatalog ?? new(new ClientDataCatalog(resources), resources);
    private ClientContainerRewardItemCatalog? rewardItems;
    private readonly ClientDropRewardCatalog drops = new(resources);
    private readonly Lazy<ClientFortuneBagSnapshot?> operational = new(() => (fortune ??
        new ClientFortuneBagCatalog(resources)).GetCurrentSnapshot());
    private readonly ConcurrentDictionary<uint, ItemRewardContainerDefinition> definitions = new();

    public ItemRewardContainerDefinition Get(uint id) => definitions.GetOrAdd(id, Load);

    private ItemRewardContainerDefinition Load(uint id)
    {
        var source = "C_ItemMall.ini";
        var rows = resources.GetByClientId(source, id);
        if (rows.Count == 0) { source = "C_Item.ini"; rows = resources.GetByClientId(source, id); }
        var expectedHash = source == "C_Item.ini" ? "9b85412a4848bfc2ca30806ec82d946a95d4dea4e13eda179c7d879c91435f7e"
            : "fe3007da9123a5a15dd939ed92303b11e25ac2beb1d4094b1e2d7d898fb326be";
        if (resources.GetSourceInfo(source) is not { ColumnCount: 69 } info || info.Sha256 != expectedHash
            || rows.Count != 1 || rows[0].Fields.Length != 69 || rows[0].ClientId != id)
            throw new InvalidDataException($"{source} client_id={id}: current box source differs.");
        var f = rows[0].Fields;
        var type = UInt(f[8]); var flags = ULong(f[10]);
        if (!ClientDropRewardCatalog.IsItemContainerType(type) || (flags & 3) != 1 || UInt(f[11]) is not (1 or 2)
            || UInt(f[18]) != 0 || UInt(f[20]) != 0 || UInt(f[21]) != 0 || f[22].Length != 0
            || UInt(f[15]) != 0 || UInt(f[16]) != 0 || UInt(f[25]) != 0 || UInt(f[26]) != 0
            || f[33..37].Any(raw => raw.Length != 0 && raw != "0"))
            throw new InvalidDataException($"{source} client_id={id}: unsupported box type, target, consumption, timing or mixed effects.");
        var snapshot = operational.Value ?? throw new InvalidDataException($"S46230 client_id={id}: complete canonical snapshot is absent; static fallback cannot establish operational absence.");
        if (snapshot.Version != 5) throw new InvalidDataException($"S46230 client_id={id}: unsupported content version={snapshot.Version}.");
        var bag = snapshot.Bags.SingleOrDefault(b => b.ItemId == id);
        if (bag is not null)
        {
            if (type == 104)
                throw new InvalidDataException($"S46230 client_id={id}: operational optional confirmation and bonus flow remain unmapped.");
            var draw = ClientFortuneBagDrawPlan.Create(bag);
            var rewards = bag.Entries.Select(e => Reward(e.ItemId, e.Quantity, e.ItemPropertyRaw)).ToArray();
            var qualified = rewards.GroupBy(r => (r.ItemId, r.Quantity, r.PropertyId)).ToDictionary(g => g.Key, g => g.First());
            return new(id, false, Array.AsReadOnly(rewards),
                random => draw.Draw(random).Select(e => qualified[(e.ItemId, e.Quantity, e.ItemPropertyRaw)]).ToArray(), "S46230");
        }
        var drop = drops.Get(id) ?? throw new InvalidDataException($"C_DropItem.ini client_id={id}: missing box rewards.");
        if (drop.Normal.Count == 0 || drop.Extra.Count != 0)
            throw new InvalidDataException($"C_DropItem.ini client_id={id}: empty normal rewards or unmapped bonus rewards.");
        var staticRewards = drop.Normal.Select(e => Reward(e.ItemId, e.Quantity, e.PropertyId)).ToArray();
        if (type == 104) return new(id, true, staticRewards, null, "C_DropItem.ini");

        // Current preview140930720 uses the same original box-ID static source.
        // The current client strips the server count/control inputs. Admit only
        // their empty boundary. As with monster drops, one draw per use is an
        // explicit Impact candidate policy, NOT a recovered official count.
        var rawDrop = resources.GetByClientId("C_DropItem.ini", id).Single().Fields;
        if (rawDrop[3..9].Any(raw => raw.Length != 0 && raw != "0"))
            throw new InvalidDataException($"C_DropItem.ini client_id={id}: nonzero original4..9 needs a mapped static draw/control policy.");
        var weights = drop.Normal.Select(e => e.Weight).ToArray();
        if (!weights.Any(weight => weight > 0))
            throw new InvalidDataException($"C_DropItem.ini client_id={id}: static random pool has no positive weights.");
        return new(id, false, staticRewards, random =>
        {
            var selected = CandidateWeightedRewards.Draw(weights, random);
            return selected is { } index ? new[] { staticRewards[index] } : Array.Empty<ItemContainerReward>();
        }, "C_DropItem.ini");

        ItemContainerReward Reward(uint item, ushort quantity, uint property)
        {
            if (property != 0 || quantity == 0)
                throw new InvalidDataException($"box={id},reward={item},property={property}: custom reward state remains unmapped.");
            try
            {
                var creation = LazyInitializer.EnsureInitialized(ref rewardItems,
                    () => new ClientContainerRewardItemCatalog(resources, items)).Get(item);
                return new(item, quantity, property, creation.Equipment)
                { StaticTemplate = creation.Equipment is null ? creation.Template : null };
            }
            catch (InvalidDataException error)
            { throw new InvalidDataException($"box={id},reward={item}: {error.Message}", error); }
        }
    }
    private static uint UInt(string raw) => raw.Length == 0 ? 0 : uint.Parse(raw, NumberStyles.None, CultureInfo.InvariantCulture);
    private static ulong ULong(string raw) => raw.Length == 0 ? 0 : ulong.Parse(raw, NumberStyles.None, CultureInfo.InvariantCulture);
}
