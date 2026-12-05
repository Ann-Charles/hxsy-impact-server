using System.Collections.Concurrent;
using System.Globalization;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

public sealed partial class ClientItemUseCatalog
{
    private readonly ConcurrentDictionary<uint, Lazy<TargetToolLookup>> targetTools = new();

    public TargetToolLookup LookupTargetTool(uint id) => targetTools.GetOrAdd(id,
        key => new Lazy<TargetToolLookup>(() => LoadTargetTool(key))).Value;

    private TargetToolLookup LoadTargetTool(uint id)
    {
        var item = Inspect(id);
        TargetToolLookup Reject(string why) => new(null,
            $"item={id},source={item.Source},row={item.SourceRow},type={item.ItemType}:target-tool:{why}");
        try
        {
            if (item.Diagnostic is not null) return Reject(item.Diagnostic);
            if (item.ItemType != 57 || !item.HasUseFlag || item.TargetMode is not (4 or 5)
                || item.CastTimeRaw != 0 || item.StackLimit is < 1 or > ushort.MaxValue)
                return Reject("requires-zero-cast-biology-target");
            var rows = resources.GetByClientId(item.Source, id);
            var f = rows.Single().Fields;
            if (Unsigned(f[33]) != 0 || Unsigned(f[36]) != 0) return Reject("unmapped-control-parameter0-or3");
            var skill = checked((ushort)Unsigned(f[34]));
            var parameter2 = checked((uint)Unsigned(f[35]));
            var spell = ReadItemSpellPreparation(skill);
            // Col39's float layout is mapped; use distance is explicitly a candidate,
            // not a new confirmed field semantic or a V15 ID/range bound.
            var range = (float)Number(f[38]);
            if (!float.IsFinite(range) || range <= 0) return Reject("missing-positive-range-candidate-col39");
            var cooldownUnit = item.CooldownUnitRaw switch
            { 0 or 1 => 100L, 2 => 1000L, 3 => 60000L, 4 => 3600000L, 5 => 86400000L, _ => 0L };
            if (cooldownUnit == 0) return Reject("unmapped-cooldown-unit");
            var cooldown = checked((int)(item.CooldownValueRaw * cooldownUnit));
            // Group0 is an item-specific local key, disjoint from native u16 shared groups.
            if (id >= 0x80000000) return Reject("item-specific-cooldown-key-overflow");
            var key = item.CooldownGroup == 0 ? 0x80000000u | id : item.CooldownGroup;
            var checks = new List<ToolMonsterCheck>(); var events = new List<SceneEventProgram>();
            if (item.Effects.Count == 0) return Reject("missing-effect");
            var catalog = new ClientCombatEffectCatalog(resources);
            var removeCount = 0;
            foreach (var effect in item.Effects)
            {
                var lookup = catalog.Get(effect.EffectId);
                if (lookup.Definition is not { Kind: 1, PeriodTenths: 0, EventKind: 0 } definition
                    || definition.Flags is not (0 or 4096) || definition.EventMacroSlots.Count != 0)
                    return Reject($"effect={effect.EffectId}:unmapped-lifetime-or-flags:{lookup.Reason}");
                for (var slot = 0; slot < 4; slot++)
                    if (Unsigned(definition.RawFields[9 + slot * 7]) == 0
                        && Enumerable.Range(10 + slot * 7, 6).Any(i => Number(definition.RawFields[i]) != 0))
                        return Reject($"effect={effect.EffectId}:parameters-in-empty-slot={slot + 1}");
                foreach (var macro in definition.Macros)
                {
                    if (macro.Command is not { } command) return Reject($"effect={effect.EffectId},slot={macro.SourceSlot}:nonnumeric-macro");
                    var p = command.Parameters;
                    if (p.Any(v => v < 0 || v != decimal.Truncate(v) || v > uint.MaxValue)
                        || p.Skip(2).Any(v => v != 0)) return Reject($"effect={effect.EffectId},macro={command.Kind}:unmapped-parameters");
                    var first = (uint)p[0]; var second = (uint)p[1];
                    switch (command.Kind)
                    {
                        case 6024:
                            if (first == 0) first = second;
                            if (second == 0) second = first;
                            if (first == 0) return Reject("MonsterCheck-empty-range");
                            checks.Add(new(Math.Min(first, second), Math.Max(first, second))); break;
                        case 1076:
                            var scene = resources.GetSceneForMap(first);
                            if (scene is null || second == 0) return Reject($"ItemTriggerEvent-unmapped-map={first},event={second}");
                            var ev = LoadToolEvent(scene, second, out var reason);
                            if (ev is null) return Reject($"scene={scene},event={second}:{reason}");
                            events.Add(ev); break;
                        case 1092:
                            if (first != 0 || second != 0) return Reject("RemoveMonster-unmapped-flags-or-effect");
                            removeCount++; break;
                        default: return Reject($"effect={effect.EffectId},slot={macro.SourceSlot}:unsupported-macro={command.Kind}");
                    }
                }
            }
            if (checks.Count == 0 || removeCount != 1) return Reject("requires-MonsterCheck-and-one-RemoveMonster");
            return new(new(id, skill, item.TargetMode, parameter2, range,
                checked((byte)Unsigned(f[13])), checked((byte)Unsigned(f[14])), checked((uint)Unsigned(f[68])),
                key, cooldown, item.Consumption, checks.AsReadOnly(), events.AsReadOnly()) { Spell = spell }, null);
        }
        catch (Exception error) when (error is FormatException or OverflowException or InvalidDataException)
        { return Reject("malformed-field:" + error.Message); }
    }

    private SceneEventProgram? LoadToolEvent(string scene, uint id, out string? reason)
    {
        var rows = resources.GetSceneSection(scene, "event").Where(r => r.ClientKey == id.ToString(CultureInfo.InvariantCulture)).ToArray();
        if (rows.Length != 1) { reason = $"scene={scene},event={id}:missing-or-ambiguous-event"; return null; }
        var compiled = SceneEventCompiler.Compile(scene, new(rows[0].ClientKey, rows[0].Fields),
            SceneEventCapabilities.PlayerCondition | SceneEventCapabilities.ScreenMessage, screenText: ReadScreenText);
        reason = compiled.Diagnostic;
        return compiled.Program;
    }

    private string? ReadScreenText(uint id)
    {
        var texts = resources.GetByClientId("T_TextIndex_cn.ini", id);
        if (texts.Count == 1 && texts[0].Fields.Length == 2) return texts[0].Fields[1];
        texts = resources.GetByClientId("C_TextIndex.ini", id);
        return texts.Count == 1 && texts[0].Fields.Length == 3 ? texts[0].Fields[2] : null;
    }
}
