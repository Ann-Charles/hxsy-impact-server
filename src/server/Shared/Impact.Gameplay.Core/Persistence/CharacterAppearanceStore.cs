using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;

namespace Impact.Server.Persistence;

public sealed class CharacterAppearanceStore(ClientCharacterAppearanceCatalog catalog, Func<uint, ItemDefinition?> definitions)
{
    public CharacterAssetMutation<CharacterAppearance> Plan(CharacterAssetMutationContext context,
        long character, CharacterAppearanceSelection selection)
    {
        catalog.Validate(selection);
        var state = context.State;
        var before = state.Appearance ?? throw new InvalidDataException("appearance-current-state-unavailable");
        var groups = state.Inventory.Containers.Where(c => c.Kind == InventoryContainerKind.Equipment)
            .ToDictionary(c => c.Id);
        foreach (var item in state.Inventory.Items.Where(i => groups.ContainsKey(i.ContainerId)))
        {
            if (item.CharacterId != character) throw new InvalidDataException("appearance-equipment-owner-mismatch");
            var container = groups[item.ContainerId];
            // Current FaceChange eligibility140890A30 requires empty ordinary weapon/body slots.
            if (container.GroupId == 0 && item.Slot is 1 or 2)
                throw new InvalidDataException("appearance-remove-weapon-and-body-equipment");
            var definition = definitions(item.TemplateId)
                ?? throw new InvalidDataException($"appearance-equipment-definition-missing/client_id={item.TemplateId}");
            if (definition.BodyTypeMask is { } mask && (mask & (1u << selection.BodyType)) == 0)
                throw new InvalidDataException($"appearance-equipped-body-incompatible/client_id={item.TemplateId}");
        }
        var after = before.Apply(selection);
        return new(state.Inventory, state.Profile, after) { Appearance = after, Changed = before != after };
    }
}
