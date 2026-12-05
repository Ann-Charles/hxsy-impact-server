using Impact.Server.Domain;

namespace Impact.Server.Protocol;

public static class ItemUsePackets
{
    // S17962 reader 1411370D0 -> handler14116EED0 -> bridge140431670 updates the addressed item
    // and refreshes InventoryWndV2. This is authoritative state, not a fabricated UseResult ACK.
    // Use after a committed consumption, or resynchronize the unchanged slot on a rejected use.
    // HP effects use the existing ActorStatePackets codec; cooldown UI remains separate.
    public static byte[] SlotState(InventoryAddress source, InventoryItem? currentItem,
        Func<uint, ItemDefinition?> resolve) => InventoryPackets.SlotUpdate(source, currentItem, resolve);

    public static byte[] Resynchronize(ItemUseRequest request, InventoryItem? currentItem,
        Func<uint, ItemDefinition?> resolve) => SlotState(request.Source, currentItem, resolve);

    public static byte[] Resynchronize(ItemBatchUseRequest request, InventoryItem? currentItem,
        Func<uint, ItemDefinition?> resolve) => SlotState(request.Source, currentItem, resolve);

    // S30580 reader1411376A0, callback141173B00 -> 14042BA30 assigns this exact u16 key
    // in PlayerData+1992. CoinWnd 1409FD0F0 reads the same map via 1404CDD60.
    // This is the native immediate award result/state, not a fabricated UseItem success ACK.
    public static byte[] Currency(ItemCurrencyBalance balance) => CurrencyPackets.Balance(balance.CurrencyKey, balance.After);
}
