using System.Collections.Concurrent;
using System.Globalization;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

public sealed class ClientEquipmentEventCatalog(ClientResourceCatalog resources)
{
    private readonly ClientCombatEffectCatalog effects = new(resources);
    private readonly ClientEffectCommandFactory commands = new(new(resources), new(resources));
    private readonly ConcurrentDictionary<uint, EquipmentEffectEvent?> events = new();

    public EquipmentEffectEvent? Get(uint id) => events.GetOrAdd(id, Build);

    private EquipmentEffectEvent? Build(uint id)
    {
        var source = effects.Get(id).Definition ?? throw new InvalidDataException($"equipment-event/{id}:missing-current-definition");
        // Ordinary2148 belongs to the common received-critical runtime. A
        // timed child can itself contain another2148 and an End cooldown;
        // it need not have an unrelated event header.
        if (source.EventMacroSlots.Count == 0) return null;
        return BuildHeader(source);
    }

    private EquipmentEffectEvent BuildHeader(CurrentCombatEffectDefinition source)
    {
        // One shared event compiler owns headers and all Runtime command phases.
        var eventProgram = commands.QualifyPassiveEvent(source);
        if (eventProgram.Trigger is not (1 or 2 or 3 or 4 or 8 or 10 or 12 or 16))
            throw new InvalidDataException($"equipment-event/{source.EffectId}:trigger-owner-unavailable");
        return new(source.EffectId, (byte)eventProgram.Trigger, eventProgram.Probability,
            eventProgram.DurationTenths, eventProgram.CooldownTenths, eventProgram.Program);
    }

}
