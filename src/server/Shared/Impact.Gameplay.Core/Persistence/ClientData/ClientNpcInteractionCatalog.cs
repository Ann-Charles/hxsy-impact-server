using System.Globalization;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

// Queries the existing hash-checked SQLite reference, using original client IDs.
// Service 1/2/3 ordinary-store interpretation is a documented candidate mapping.
public sealed class ClientNpcInteractionCatalog(ClientResourceCatalog resources)
{
    private readonly Lazy<ClientTransportCatalog> transport = new(() => new(resources));
    public ClientTransportCatalog Transport => transport.Value;

    public bool IsBankNpc(uint biologyId)
    {
        var rows = resources.GetByClientId("C_Biology.ini", biologyId);
        return biologyId != 0 && rows.Count == 1 && rows[0].Fields.Length == 71
            && rows[0].Fields[10] == "3" && rows[0].Fields[48].Trim() == "#5##";
    }

    // C_Biology col11 == 3 (friendly NPC) and col49 == "#6##" marks world transport crystals
    // that open TransportWnd (S14600) instead of a standard text dialogue.
    public bool IsTransportNpc(uint biologyId)
    {
        var rows = resources.GetByClientId("C_Biology.ini", biologyId);
        if (biologyId == 0 || rows.Count != 1 || rows[0].Fields.Length != 71) return false;
        var fields = rows[0].Fields;
        return fields[10] == "3" && fields[48].Trim() == "#6##";
    }

    public NpcDialogueDefinition? GetDialogue(uint biologyId)
    {
        var rows = resources.GetByClientId("C_Biology.ini", biologyId);
        if (biologyId == 0 || rows.Count != 1 || rows[0].Fields.Length != 71) return null;
        var fields = rows[0].Fields;
        // Current C_Biology col11 is interaction type; type3 is a friendly NPC.
        if (fields[10] != "3") return null;
        var greeting = fields[48].Split('#');
        if (!Number(greeting[0], out var greetingId) || !DialogueExists(greetingId)
            || greeting.Skip(1).Any(part => !EmptyCommands(part))) return null;
        var options = new List<NpcDialogueOption>();
        var issues = new List<string>();
        for (var i = 49; i <= 56; i++)
        {
            if (string.IsNullOrWhiteSpace(fields[i])) continue;
            var segments = fields[i].Split('#');
            // Conditional/effect/event scripts require their own authoritative subsystem.
            // Never flatten them into a permanently available service or execute their effects.
            if (segments.Length < 4 || !EmptyCommands(segments[0])
                || segments.Skip(2).Any(part => !EmptyCommands(part)))
            {
                issues.Add($"C_Biology column {i + 1}: conditional/effect script is deferred.");
                continue;
            }
            var command = segments[1].Trim().TrimStart(':').Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (command.Length < 3 || !Number(command[1], out var menuId) || !DialogueExists(menuId))
            {
                issues.Add($"C_Biology column {i + 1}: unsupported or missing menu dialogue.");
                continue;
            }
            if (command[0] == "Talk" && command.Length is 3 or 4
                && (command.Length == 3 || command[3] == "0") && Number(command[2], out var nextId)
                && DialogueExists(nextId))
                options.Add(new(menuId, NpcDialogueActionKind.Talk, NextDialogueId: nextId));
            else if (command[0] == "Service" && command.Length == 4 && command[2] is "1" or "2" or "3"
                && Number(command[3], out var storeId) && storeId is > 0 and <= ushort.MaxValue && StoreExists(storeId))
                options.Add(new(menuId, NpcDialogueActionKind.Shop, StoreId: (ushort)storeId,
                    ShopType: command[2] == "3" ? "item_shop" : "equipment_shop"));
            else issues.Add($"C_Biology column {i + 1}: service/command is deferred.");
        }
        return new(biologyId, greetingId, options.AsReadOnly(), issues.AsReadOnly());
    }

    private bool DialogueExists(uint id) => id != 0 && resources.GetByClientId("C_Dialogue.ini", id).Count == 1;

    private bool StoreExists(uint id)
    {
        var rows = resources.GetByClientId("C_Store.ini", id);
        return rows.Count == 1 && rows[0].Fields.Length == 123;
    }

    private static bool EmptyCommands(string value) => value.All(c => char.IsWhiteSpace(c) || c == ':');
    private static bool Number(string value, out uint result) =>
        uint.TryParse(value.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out result);
}
