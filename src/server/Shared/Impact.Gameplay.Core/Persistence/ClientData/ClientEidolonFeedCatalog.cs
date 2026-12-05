using System.Globalization;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

public sealed class ClientEidolonFeedCatalog(ClientResourceCatalog resources)
{
    public (ushort Level, uint Experience, uint Granted) Plan(uint item, int quantity, EidolonState partner, ushort playerLevel)
    {
        var rows = resources.GetByClientId("C_Item.ini", item);
        if (rows.Count == 0) rows = resources.GetByClientId("C_ItemMall.ini", item);
        if (rows.Count != 1 || rows[0].Fields is not { Length: 69 } f || f[8] != "69" || quantity <= 0
            || !uint.TryParse(f[33], NumberStyles.None, CultureInfo.InvariantCulture, out var amount) || amount == 0
            || f.Skip(34).Take(3).Any(v => v is not ("" or "0")))
            throw new InvalidDataException($"item={item}: unsupported current Eidolon food type/parameters.");
        var gain = checked(amount * (uint)quantity);
        if (ushort.TryParse(f[13], out var required) && playerLevel < required)
            throw new InvalidDataException("Player is below the current food requirement.");
        var xp = checked(partner.Experience + gain); var level = partner.Level;
        // Explicit local progression candidate: next-level C_Level original13,
        // capped by the actual player and the common level100 combat domain.
        // Original13 stays unverified in the dictionary; no official formula claim.
        while (level < Math.Min(playerLevel, (ushort)100))
        {
            var next = resources.GetByClientId("C_Level.ini", checked((uint)level + 1));
            if (next.Count != 1 || next[0].Fields.Length != 102
                || !uint.TryParse(next[0].Fields[12], out var threshold) || threshold == 0)
                throw new InvalidDataException($"C_Level.ini/{level + 1}/original13: partner experience candidate is unavailable.");
            if (xp < threshold) break;
            xp -= threshold; level++;
        }
        return (level, xp, gain);
    }
}
