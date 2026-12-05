using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

// Shared ordinary passive grant/replacement shape. The caller qualifies the
// source node and owns the complete learned-set transition and publication.
public static class ClientPassiveSkillGrants
{
    public static PlayerAttributeContribution AccumulateProjected(CurrentCombatEffectMacro macro, Func<ushort, bool> spellExists,
        ISet<ushort> grants, IDictionary<ushort, ushort> swaps, PlayerAttributeFactory factory, AttributeSource source, uint effectId)
    {
        if (source.Kind != AttributeSourceKind.Passive) throw new InvalidDataException("passive-skill-grant-source-unqualified");
        Accumulate(macro, spellExists, grants, swaps);
        return ClientPassiveSourceMarkers.Create(factory, source, effectId, macro.SourceSlot, macro.Kind);
    }

    public static void Accumulate(CurrentCombatEffectMacro macro, Func<ushort, bool> spellExists,
        ISet<ushort> grants, IDictionary<ushort, ushort> swaps)
    {
        var p = macro.Command?.Parameters;
        if (macro.Kind is not (2301 or 2304) || p is not { Count: 6 }
            || p.Any(v => v != decimal.Truncate(v)))
            throw new InvalidDataException("passive-skill-grant-input-unqualified");
        if (macro.Kind == 2301)
        {
            // Current grant roots also use mode1 (original P4), including
            // named expertise skills. Both modes use the source-owned learned
            // set; the raw mode remains in the definition, without claiming
            // a complete native presentation distinction or accepting other controls.
            if (p.Take(3).Any(v => v is < 0 or > ushort.MaxValue) || p.Take(3).All(v => v == 0)
                || p[3] is not (0 or 1) || p.Skip(4).Any(v => v != 0))
                throw new InvalidDataException("passive-skill-grant-controls-unmapped");
            foreach (var raw in p.Take(3).Where(v => v != 0)) grants.Add(Spell(raw));
        }
        else
        {
            if (p.All(v => v == 0)) throw new InvalidDataException("passive-skill-swap-empty");
            for (var offset = 0; offset < 6; offset += 2)
            {
                if (p[offset] == 0 && p[offset + 1] == 0) continue;
                var from = Spell(p[offset]); var to = Spell(p[offset + 1]);
                if (from == to || swaps.TryGetValue(from, out var existing) && existing != to)
                    throw new InvalidDataException($"passive-skill-swap-conflict/{from}");
                swaps[from] = to; grants.Add(to);
            }
        }
        ushort Spell(decimal raw)
        {
            if (raw is <= 0 or > ushort.MaxValue || !spellExists((ushort)raw))
                throw new InvalidDataException($"passive-skill-definition-unavailable/{raw}");
            return (ushort)raw;
        }
    }
}
