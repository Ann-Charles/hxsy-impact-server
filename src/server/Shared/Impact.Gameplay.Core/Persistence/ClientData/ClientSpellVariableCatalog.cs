using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.Globalization;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

public sealed record ClientSpellVariableData(ushort SkillId, uint DefinitionSelectorRaw,
    uint TargetModeRaw, uint WeaponClassMask, IReadOnlyDictionary<ushort, IReadOnlyList<int>> Variables,
    string SourceSha256, int SourceRow)
{
    // Original31 belongs to the same canonical row as selector/variables.
    // Keeping key0 is a time limit, not a profession-resource increment.
    public ulong DefinitionFlagsRaw { get; init; }
    public int? First(ushort key) => Variables.TryGetValue(key, out var values) && values.Count != 0 ? values[0] : null;
}

// Current parser1411EC750 ->1411EC390: original columns80..83 become
// map<ushort,vector<int>> keys0..3 at definition+752 and raw string map+768.
// This Catalog admits the complete integer subset; other raw strings remain
// available in ClientResourceCatalog and are rejected here, not silently zeroed.
// Ordered vectors and their zero positions must be preserved for variant/token
// consumers. First is an explicit resource-policy choice, not native1411EF6E0,
// which can choose randomly;1411EF7D0 returns the complete ordered vector.
// This maps canonical data; it does not grant learned/weapon/cast eligibility.
public sealed class ClientSpellVariableCatalog
{
    private readonly ClientResourceCatalog resources;
    internal ClientResourceCatalog Resources => resources;
    private readonly ClientResourceSourceInfo source;
    private readonly ConcurrentDictionary<ushort, Lazy<ClientSpellVariableData?>> cache = new();
    public ClientBookVoidCatalog BookVoid { get; }
    private ClientLanceChargeCatalog? lance;
    public ClientLanceChargeCatalog Lance => LazyInitializer.EnsureInitialized(ref lance, () => new(resources));
    private ClientDragonStaffCatalog? dragonStaff;
    public ClientDragonStaffCatalog DragonStaff => LazyInitializer.EnsureInitialized(ref dragonStaff, () => new(resources, this));
    private ClientResonanceStringCatalog? resonance;
    public ClientResonanceStringCatalog Resonance => LazyInitializer.EnsureInitialized(ref resonance, () => new(resources));
    private ClientDualPistolCatalog? dualPistol;
    public ClientDualPistolCatalog DualPistol => LazyInitializer.EnsureInitialized(ref dualPistol, () => new(resources));
    private ClientDragonPuppetCatalog? dragonPuppet;
    public ClientDragonPuppetCatalog DragonPuppet => LazyInitializer.EnsureInitialized(ref dragonPuppet, () => new(resources));

    public ClientSpellVariableCatalog(ClientResourceCatalog resources)
    {
        this.resources = resources;
        BookVoid = new(resources);
        source = resources.GetSourceInfo("C_Spell.ini") ?? throw new InvalidDataException("Current Spell provenance is missing.");
        if (source.Version != "V.16" || source.ColumnCount != 87)
            throw new InvalidDataException("Spell variables require the current C_Spell V.16/87-column source.");
    }

    public ClientSpellVariableData? GetByClientId(ushort skillId) => cache.GetOrAdd(skillId,
        id => new(() => Read(id))).Value;

    // Expert substitutions can retain a logical/request SkillId while their
    // current source row changes. Resource variables belong to that actual row.
    public ClientSpellVariableData? GetForDefinition(CurrentTargetedSkillDefinition definition)
    {
        if (definition.RawFields.Count != 87 || definition.SpellSha256 != source.Sha256
            || !ushort.TryParse(definition.RawFields[0], out var sourceId) || sourceId == 0)
            throw new InvalidDataException("spell-variable-current-definition-identity-unavailable");
        return GetByClientId(sourceId);
    }

    // V15 D04550 half-second charge step = round(5*P534). Current .58
    // P534=8.4; mapping remains an explicit business candidate.
    public int HolySwordChargeStep => checked((int)Math.Round(5 * new ClientParameterCatalog(resources).GetNumericValue(534), MidpointRounding.AwayFromZero));
    // V15 recovery reads AllFormulaParas[801] in 100ms units. Current
    // C_Parameter801=30; use the canonical current value, not the V15 value.
    public int ShurikenRechargeTenths => checked((int)Math.Truncate(new ClientParameterCatalog(resources).GetNumericValue(801)));

    private ClientSpellVariableData? Read(ushort id)
    {
        var rows = resources.GetByClientId("C_Spell.ini", id);
        if (rows.Count == 0) return null;
        if (rows.Count != 1 || rows[0].Fields.Length != 87)
            throw new InvalidDataException("Spell variable identity or layout is ambiguous.");
        var fields = rows[0].Fields;
        var variables = new Dictionary<ushort, IReadOnlyList<int>>();
        for (ushort key = 0; key < 4; key++)
        {
            var raw = fields[ClientSpellFieldEvidence.SpecialParametersIndex + key];
            if (raw.Length == 0) continue; // native empty split yields no map entry
            if (raw.IndexOfAny(['\r', '\n', '\0']) >= 0)
                throw new InvalidDataException("Spell variable raw text has an unsupported native terminator.");
            var tokens = raw.Split(';').ToList();
            // Native splitter appends at each delimiter but not an empty tail.
            if (tokens[^1].Length == 0) tokens.RemoveAt(tokens.Count - 1);
            var values = tokens.Select(NativeInteger).ToArray();
            if (values.Length != 0) variables.Add(key, Array.AsReadOnly(values));
        }
        // 1411EC750 writes original32 to +376 (definition selector) and
        // separately normalizes original33 at +380 (target mode). Keep the raw
        // target value explicit; it must not stand in for the resource selector.
        return new(id, NativeUnsigned(fields[ClientSpellFieldEvidence.SpecialExecutionSelectorIndex]), NativeUnsigned(fields[ClientSpellFieldEvidence.TargetModeIndex]), NativeUnsigned(fields[33]),
            new ReadOnlyDictionary<ushort, IReadOnlyList<int>>(variables), source.Sha256, rows[0].SourceRow)
        {
            DefinitionFlagsRaw = fields[30].Length == 0 ? 0
                : ulong.Parse(fields[30], NumberStyles.None, CultureInfo.InvariantCulture)
        };
    }

    private static uint NativeUnsigned(string value) => value.Length == 0 ? 0 :
        uint.Parse(value, NumberStyles.Integer, CultureInfo.InvariantCulture);

    private static int NativeInteger(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return 0;
        if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var signed)) return signed;
        if (uint.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var native)) return unchecked((int)native);
        throw new InvalidDataException("Spell variable is outside the admitted complete native DWORD integer subset.");
    }
}
