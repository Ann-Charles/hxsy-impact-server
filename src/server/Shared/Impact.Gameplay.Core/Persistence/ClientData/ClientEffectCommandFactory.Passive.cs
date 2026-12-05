using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

public sealed partial class ClientEffectCommandFactory
{
    // Permanent producers share the same validated2215 decoder as live Buffs.
    // This projects metadata only; the common hit execution owns RNG/children/HP.
    internal AttributeMacroProjection ProjectPassiveSpellHits(CurrentCombatEffectDefinition effect,
        AttributeSource source, PlayerAttributeFactory factory)
    {
        var contributions = new List<PlayerAttributeContribution>();
        var gaps = new List<AttributeMacroGap>();
        foreach (var macro in effect.OrdinaryMacros.Where(m => m.Kind == 2215))
        {
            var program = Compile(effect with { Macros = [macro], EventMacroSlots = [] });
            if (program.Gaps.Count != 0)
            {
                gaps.Add(new(effect.EffectId, macro.SourceSlot, macro.Kind,
                    string.Join(';', program.Gaps), macro.RawParameters));
                continue;
            }
            foreach (var hit in program.SpellHits)
                contributions.Add(factory.Create(source, macro.SourceSlot,
                    PlayerPassiveAttributeChannels.HitEffectId(hit.SpellGroup, hit.EffectId), hit.DurationTenths,
                    new(AttributeMerge.Latest, "Complete source-owned2215 hit effect duration"), effectId: effect.EffectId)
                    with { MacroKind = macro.Kind });
            if (program.SpellHits.Count == 0)
                contributions.Add(ClientPassiveSourceMarkers.Create(factory, source, effect.EffectId,
                    macro.SourceSlot, macro.Kind));
        }
        return new(contributions.AsReadOnly(), gaps.AsReadOnly());
    }
}
