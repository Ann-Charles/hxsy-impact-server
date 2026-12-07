using System.Globalization;
using System.Security.Cryptography;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

public sealed record FashionWashPolicy(ushort Tier, int PotionCount, int PatternCount, ulong Gold,
    IReadOnlyList<ItemQualityComboCandidate> Pool);

public sealed class ClientFashionAbilityCatalog(ClientResourceCatalog resources)
{
    private readonly ClientParameterCatalog parameters = new(resources);
    private readonly ClientEquipmentQualityComboCatalog combos = new(resources);
    private readonly ClientCombatEffectCatalog effects = new(resources);
    private readonly ClientEquipmentEventCatalog events = new(resources);
    public uint Effect(uint comboId) => combos.GetDefinition(comboId).EffectId;
    private string[] Item(uint id)
    {
        string table = resources.GetByClientId("C_ItemMall.ini", id).Count != 0 ? "C_ItemMall.ini" : "C_Item.ini";
        var info = resources.GetSourceInfo(table);
        var rows = resources.GetByClientId(table, id);
        if (resources.GameSha256 != ClientLevelFieldEvidence.GameSha256 || resources.PackageIndexSha256 != ClientLevelFieldEvidence.PackageIndexSha256
            || info is not { ColumnCount: 69 } || info.Sha256 != (table == "C_Item.ini"
                ? "9b85412a4848bfc2ca30806ec82d946a95d4dea4e13eda179c7d879c91435f7e"
                : "fe3007da9123a5a15dd939ed92303b11e25ac2beb1d4094b1e2d7d898fb326be")
            || rows.Count != 1 || rows[0].Fields.Length != 69 || rows[0].ClientId != id)
            throw new InvalidDataException($"fashion-material/{table}/{id}: source-layout-unavailable");
        return rows[0].Fields;
    }
    public ushort PatternPart(uint id)
    {
        var f = Item(id);
        if (Number(f[8]) != 121) throw new InvalidDataException("fashion-pattern-type-required");
        return Number(f[9]) switch
        {
            1 => 32,
            2 => 33,
            4 => 34,
            8 => 35,
            9 => 31,
            _ => throw new InvalidDataException("fashion-pattern-part-unmapped")
        };
    }
    public FashionWashPolicy Wash(uint potion, ushort part, uint pattern)
    {
        var f = Item(potion);
        if (Number(f[8]) != 122 || part is < 31 or > 35) throw new InvalidDataException("fashion-wash-type-or-part-invalid");
        ushort tier = Number(f[17]) switch { 3 => 0, 5 => 1, 6 => 2, _ => throw new InvalidDataException("fashion-wash-quality-unmapped") };
        if (f[33].Contains(';') || Enumerable.Range(34, 3).Any(i => Number(f[i]) != 0))
            throw new InvalidDataException("fashion-wash-parameters-unmapped");
        var group = Number(f[66]);
        if (group == 0) throw new InvalidDataException("fashion-wash-pool-reference-missing");
        var pool = ReadPool(part, group, checked((ushort)Number(Item(pattern)[13])));
        if (pool.Count == 0) throw new InvalidDataException($"fashion-wash-pool-empty/part/{part}/tier/{tier}");
        int Count(uint key)
        {
            var value = Math.Truncate(parameters.GetNumericValue(key));
            return value is > 0 and <= 32767 ? checked((int)value) : throw new InvalidDataException($"fashion-wash-count/{key}: invalid");
        }
        // Current B6D540 maps quality3/5/6 -> tier0/1/2 and P1331..36 material counts.
        // Type122 original67 supplies its current preview pool; do not derive it from quality.
        return new(tier, Count((uint)(1331 + tier)), Count((uint)(1334 + tier)), Number(f[33]), pool);
    }
    private IReadOnlyList<ItemQualityComboCandidate> ReadPool(ushort part, uint group, ushort level)
    {
        if (resources.GetSourceInfo("C_ItemCombo.ini") is not
            {
                ColumnCount: 26,
                Sha256: "c5348b20a78c3186789a4d78bd276d8a46b6eb2d35a77be185f04ef7136cf46a"
            })
            throw new InvalidDataException("fashion-combo-source-identity-unavailable");
        return resources.GetAll("C_ItemCombo.ini").Where(r => r.ClientId.HasValue && r.Fields.Length == 26)
            .Where(r => r.Fields[3].Split('#', StringSplitOptions.RemoveEmptyEntries).Select(Number).Contains(part)
                && Number(r.Fields[4]) == 1 && Number(r.Fields[23]) == group
                && (level == 0 || level >= Number(r.Fields[5]) && level <= Number(r.Fields[6])))
            .OrderBy(r => r.ClientId).Select(r => Number(r.Fields[22]) != 0 || Number(r.Fields[24]) != 0 || Number(r.Fields[25]) != 0
                ? throw new InvalidDataException($"fashion-combo/{r.ClientId}: locale-or-extra-input-unmapped")
                : new ItemQualityComboCandidate(r.ClientId!.Value, checked((ushort)Number(r.Fields[7])), checked((int)Number(r.Fields[8]))))
            .Where(c => c.Weight > 0).ToArray();
    }
    public ushort Draw(FashionWashPolicy policy)
    {
        int total = checked(policy.Pool.Sum(candidate => candidate.Weight));
        int roll = RandomNumberGenerator.GetInt32(total);
        foreach (var candidate in policy.Pool)
        {
            if (roll < candidate.Weight) return checked((ushort)candidate.ReferenceId);
            roll -= candidate.Weight;
        }
        throw new InvalidDataException("fashion-wash-weight-selection-invalid");
    }
    public IReadOnlyList<PlayerAttributeSourceUpdate> Project(CharacterInitialProfile profile, PlayerAttributeFactory factory,
        IDictionary<uint, EquipmentEffectEvent>? triggers = null)
    {
        profile.FashionAbilities.Validate();
        var sources = new List<PlayerAttributeSourceUpdate>();
        foreach (var ability in profile.FashionAbilities.Entries.Where(e => e.Preset == profile.FashionAbilities.SelectedPreset && e.ComboId != 0))
        {
            var combo = combos.GetDefinition(ability.ComboId);
            if (combo.Attributes != EquipmentAttributeValues.Zero || combo.AdditionalAttributes.Count != 0 || combo.AttackAttribute != 0 || combo.EffectId == 0)
                throw new InvalidDataException($"fashion-ability/{ability.ComboId}: non-effect-attribute-input-unmapped");
            var source = new AttributeSource(AttributeSourceKind.Passive, $"fashion/{ability.Preset}/{ability.Part}/{ability.Tier}");
            var values = new List<PlayerAttributeContribution>(); var gaps = new List<PlayerAttributeDiagnostic>();
            foreach (var effect in new ClientOwnedPermanentEffectCatalog(effects).Expand([combo.EffectId]))
            {
                if (effect.PeriodTenths != 0)
                {
                    gaps.AddRange(effect.Macros.Select(m => new PlayerAttributeDiagnostic("fashion-ability-macro-unmapped", null,
                        "periodic-effect-requires-lifecycle-owner", source, effect.EffectId, m.SourceSlot, m.RawParameters, MacroKind: m.Kind)));
                    continue;
                }
                if (effect.EventMacroSlots.Count != 0 && triggers is not null)
                {
                    var capability = events.Get(effect.EffectId) ?? throw new InvalidDataException($"fashion-event/{effect.EffectId}: unavailable");
                    triggers[effect.EffectId] = capability;
                }
                var ordinary = triggers is null ? effect : effect with
                {
                    Macros = triggers.TryGetValue(effect.EffectId, out var eventOwner)
                        ? CandidateEffectEventCapabilities.OrdinarySourceMacros(effect, eventOwner.Program)
                        : effect.OrdinaryMacros.ToArray(), EventMacroSlots = []
                };
                var projected = PlayerAttributeMacroFactory.Project(ordinary, source, factory, mainWeaponMask: profile.ClassMask,
                    damageRateLimit: checked((int)parameters.GetNumericValue(439)), againstTargetRateLimit: checked((int)parameters.GetNumericValue(440)),
                    spellGroupExists: effects.HasCurrentSpellGroup, resolveSpellGroupSelector: effects.ResolveCurrentSpellGroupSelector);
                values.AddRange(projected.Contributions);
                gaps.AddRange(projected.Gaps.Select(g => new PlayerAttributeDiagnostic("fashion-ability-macro-unmapped", null, g.Reason,
                    source, g.EffectId, g.SourceSlot, g.RawParameters, MacroKind: g.MacroKind)));
            }
            sources.Add(new(source, values.Select(c => c with { EvaluationOrder = 64 + ability.Part * 3 + ability.Tier }).ToArray(), gaps));
        }
        return sources;
    }
    private static uint Number(string raw) => string.IsNullOrWhiteSpace(raw) ? 0 : uint.Parse(raw.Trim(), NumberStyles.None, CultureInfo.InvariantCulture);
}
