using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

namespace Impact.Server.Hosting;

// Name check (5161), creation name (27843), then appearance (27094).
// Evidence: 0x14038E210, 0x140B057B0, 0x140B03EB0, 0x1404520F0.
public sealed class CharacterSession(long accountId, CharacterStore store, InventoryStore? inventory = null)
{
    private string? pendingName;

    public async Task<bool> HandleAsync(ushort message, PacketReader reader, IGameConnection connection, CancellationToken token)
    {
        switch (message)
        {
            case 5161:
                var checkedName = reader.String();
                reader.End();
                await connection.SendAsync(CharacterPackets.CreationResult(NameError(checkedName), 1), token);
                return true;
            case 27843:
                var name = reader.String();
                reader.String(); // Character password, unused in loopback research mode.
                reader.U32(); // -1 in CreateCharacterWndV2; other uses need separate analysis.
                reader.End();
                var error = NameError(name);
                if (store.List(accountId).Count >= CharacterSlotPolicy.MaximumCharacters) error = 4;
                pendingName = error == 0 ? name : null;
                await connection.SendAsync(CharacterPackets.CreationResult(error, 0), token);
                return true;
            case 27094:
                var classMask = reader.U32();
                reader.Byte(); reader.Byte();
                reader.U16(); reader.U16(); reader.U16();
                var appearance = reader.Raw(32);
                reader.Byte();
                reader.End();
                if (pendingName is null || classMask == 0 || classMask > 0x100000 || (classMask & (classMask - 1)) != 0)
                    throw new InvalidDataException("Appearance requires a pending name and a known class bit.");
                var occupied = store.List(accountId).Select(character => character.Slot).ToHashSet();
                var slot = Enumerable.Range(0, CharacterSlotPolicy.MaximumCharacters)
                    .FirstOrDefault(value => !occupied.Contains(value), -1);
                if (slot < 0) throw new InvalidDataException("All local character slots are occupied.");
                Character created;
                try
                {
                    created = store.Create(accountId, slot, pendingName, checked((int)classMask), appearance);
                }
                catch (Exception exception) when (Impact.Server.Persistence.StorageFailure.IsUnique(exception))
                {
                    await connection.SendAsync(CharacterPackets.CreationResult(3, 0), token);
                    pendingName = null;
                    return true;
                }
                if (inventory is not null)
                {
                    var starter = StarterInventory.ForCharacter(classMask, appearance, inventory.GetDefinition)
                        .Select(item => new InitialInventoryItem(item.ContainerId, item.Slot, item.TemplateId,
                            item.Quantity, item.BindFlags, item.Field58))
                        .ToArray();
                    if (starter.Length > 0)
                        inventory.EnsureInitial(accountId, created.Id, StarterInventory.ProfileKey,
                            StarterInventory.InitialContainers, starter);
                }
                pendingName = null;
                await SendListAsync(connection, token);
                return true;
            case 38752:
                reader.End();
                await SendListAsync(connection, token);
                return true;
            case CharacterPackets.DeleteCheckRequestMessage:
                var checkCharacterId = reader.U32();
                reader.Byte(); // 0 on initial delete-button pre-check (0x14060B98F).
                reader.End();
                if (!store.List(accountId).Any(character => character.Id == checkCharacterId))
                {
                    await SendListAsync(connection, token);
                    return true;
                }
                await connection.SendAsync(CharacterPackets.DeleteConfirmPrompt(extraWarning: false), token);
                return true;
            case CharacterPackets.DeleteRequestMessage:
                var deleteCharacterId = reader.U32();
                reader.String(); // Confirmation input ("DELETE" or secondary text, verified client-side at 0x14060C136).
                reader.End();
                if (store.List(accountId).Any(character => character.Id == deleteCharacterId))
                    store.Delete(accountId, deleteCharacterId);
                await SendListAsync(connection, token);
                return true;
            default:
                return false;
        }
    }

    public async Task SendListAsync(IGameConnection connection, CancellationToken token)
    {
        // Get is an owner-checked read-only snapshot: listing does not seed starter items,
        // add containers or change the current equipment. Read again after every list request.
        var progress = new CharacterProgressStore(store.DatabasePath);
        var characters = store.List(accountId);
        var allowance = CharacterPackets.SelectionAllowance(characters.Count);
        var packet = inventory is null ? CharacterPackets.List(characters, progress: progress.ReadListProgress)
            : CharacterPackets.List(characters, character => inventory.Get(accountId, character.Id),
                inventory.GetDefinition, progress.ReadListProgress);
        // Apply counters before stage2 builds the controls. S63789 also retains key21.
        await connection.SendBatchAsync([allowance, packet, CharacterPackets.Complete()], token);
    }

    private ushort NameError(string name) =>
        string.IsNullOrWhiteSpace(name) || name.Length > 16 || name.Any(char.IsControl) ? (ushort)1 :
        store.NameExists(name) ? (ushort)3 : (ushort)0;

}
