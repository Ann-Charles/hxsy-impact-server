using System.Globalization;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

public sealed record NativePlayerAttributeSlot(int Key, int PlayerDataOffset, float ReceiveScale);
public sealed record PlayerAttributeCatalogIssue(string Identity, string Reason);
public sealed record AttributeMacroInventory(uint Kind, int Occurrences, bool HasQualifiedFactoryDecoder);
public sealed record PlayerAttributeEffectInventory(int DefinitionCount, int InvalidDefinitionCount,
    IReadOnlyList<AttributeMacroInventory> Macros, IReadOnlyList<PlayerAttributeCatalogIssue> Issues);

// Native constants are version-bound protocol/UI mappings, not duplicated
// game definitions. Display text and all effect instances stay in the canonical
// hash-checked resources. An enumerated panel row does not grant a damage consumer.
public sealed class ClientPlayerAttributeCatalog
{
    public const string CurrentGameSha256 = ClientResourceIdentity.GameSha256;
    public const string CurrentPackageIndexSha256 = ClientResourceIdentity.PackageIndexSha256;
    private readonly ClientResourceCatalog resources;

    public ClientPlayerAttributeCatalog(ClientResourceCatalog resources)
    {
        ArgumentNullException.ThrowIfNull(resources);
        if (resources.GameSha256 != CurrentGameSha256 || resources.PackageIndexSha256 != CurrentPackageIndexSha256)
            throw new InvalidDataException("Player attribute native schema requires the exact Impact18.0.1.58 sample.");
        this.resources = resources;
        TextSource = resources.GetSourceInfo("T_TextIndex_cn.ini")
            ?? throw new InvalidDataException("Current attribute text source is missing.");
        if (TextSource.ColumnCount != 2) throw new InvalidDataException("Current attribute text layout changed.");
        var labels = resources.GetAll("T_TextIndex_cn.ini").Where(r => r.ClientId.HasValue)
            .GroupBy(r => r.ClientId!.Value).ToDictionary(g => g.Key, g => g.ToArray());
        var definitions = new List<PlayerAttributeDefinition>();
        var issues = new List<PlayerAttributeCatalogIssue>();
        for (int panel = 0; panel < 4; panel++)
        {
            int panelId = new[] { 10, 11, 20, 21 }[panel];
            int count = new[] { 47, 126, 30, 63 }[panel];
            for (int i = 0; i < count; i++)
            {
                uint textId = panel switch
                {
                    0 => GeneralTextIds[i],
                    1 => checked((uint)(10403 + i)),
                    2 => ReceivedTextIds[i],
                    _ => checked((uint)(10531 + i))
                };
                string id = $"panel.{panelId}.{i}";
                string? name = labels.TryGetValue(textId, out var rows) && rows.Length == 1
                    && rows[0].Fields.Length == 2 && !string.IsNullOrWhiteSpace(rows[0].Fields[1])
                    ? rows[0].Fields[1] : null;
                if (name is null) issues.Add(new(id, $"missing-or-ambiguous-current-text/{textId}"));
                int? nativeKey = panel switch { 0 => 1072 + i, 1 => 1118 + i, 2 => 1244 + i, _ => 1274 + i };
                // UI11 row47 starts at +696, not +700: its126 rows end at1196.
                // UI10 row46 (healing) is a separate display branch, so the UI
                // row index cannot be extended blindly into a S57191 binding.
                if (panel == 0 && i == 46)
                {
                    nativeKey = null;
                    issues.Add(new(id, "healing-display-uses-separate-branch; direct-float-binding-unqualified"));
                }
                var (stage, condition) = Describe(panel, i);
                definitions.Add(new(id, name, stage, AttributeUnit.Unknown, condition, false,
                    "Impact58 UI1406CB270/1406CD270; field aggregation/units/formula require separate qualification",
                    nativeKey, textId, !(panel == 0 && i is >= 36 and <= 39
                        || panel == 2 && i is >= 25 and <= 29)));
            }
        }
        Issues = issues.AsReadOnly();
        NativeSlots = Array.AsReadOnly(Enumerable.Range(1059, 298).Select(key => new NativePlayerAttributeSlot(key,
            key < 1072 ? 4 * key - 2664 : key < 1337 ? 4 * key - 3776 : 4 * key - 3724,
            key == 1115 ? 0.01f : 1f)).ToArray());
        definitions.AddRange(PlayerAttributeMacroFactory.QualifiedDefinitions);
        definitions.AddRange(BuffAttributeProjection.Definitions);
        var mapped = definitions.Where(d => d.NativeKey.HasValue).Select(d => d.NativeKey!.Value).ToHashSet();
        definitions.AddRange(NativeSlots.Where(s => !mapped.Contains(s.Key)).Select(s => new PlayerAttributeDefinition(
            $"native.float.{s.Key}", null, AttributeStage.Pending, AttributeUnit.Unknown, new(), false,
            "Current S57191 float layout confirmed; semantic identity and consumer pending", s.Key,
            ConditionsQualified: false)));
        Definitions = definitions.AsReadOnly();
    }

    public ClientResourceSourceInfo TextSource { get; }
    public IReadOnlyList<PlayerAttributeDefinition> Definitions { get; }
    public IReadOnlyList<NativePlayerAttributeSlot> NativeSlots { get; }
    public IReadOnlyList<PlayerAttributeCatalogIssue> Issues { get; }
    public PlayerAttributeFactory CreateFactory(uint actorId) => new(actorId, Definitions);

    // Explicit coverage operation: avoid scanning68061 effects at every login.
    public PlayerAttributeEffectInventory ReadEffectInventory()
    {
        var effects = new ClientCombatEffectCatalog(resources).ReadAll();
        var rows = resources.GetAll("C_Enchant.ini");
        var kinds = new List<uint>();
        var issues = new List<PlayerAttributeCatalogIssue>();
        if (rows.Count != effects.Count) throw new InvalidDataException("Effect inventory read changed.");
        for (int i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            var identity = $"C_Enchant.ini/{row.ClientKey}/sourceRow{row.SourceRow}";
            if (effects[i].Definition is null) issues.Add(new(identity, effects[i].Reason ?? "invalid-current-effect"));
            if (row.Fields.Length != 63) continue;
            // Inventory even a malformed definition's raw numeric kind; it
            // remains visible without acquiring program/consumer qualification.
            for (int slot = 0; slot < 4; slot++)
            {
                var raw = row.Fields[9 + 7 * slot];
                if (raw.Length == 0) continue;
                if (!uint.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out var kind))
                    issues.Add(new(identity + $"/macroSlot{slot + 1}", "invalid-macro-kind:" + raw));
                else if (kind != 0) kinds.Add(kind);
            }
        }
        return new(effects.Count, effects.Count(e => e.Definition is null), Array.AsReadOnly(kinds
            .GroupBy(k => k).OrderBy(g => g.Key)
            .Select(g => new AttributeMacroInventory(g.Key, g.Count(), g.Key is 2085 or 2043 or 2091)).ToArray()),
            issues.AsReadOnly());
    }

    private static (AttributeStage Stage, AttributeCondition Condition) Describe(int panel, int i)
    {
        if (panel == 1)
            return (i % 3 == 0 ? AttributeStage.OutgoingDamage : AttributeStage.Critical,
                i < 63 ? new(WeaponType: 7 + i / 3) : new(TargetWeaponType: 7 + (i - 63) / 3));
        if (panel == 3) return (AttributeStage.IncomingDamage, new(WeaponType: 7 + i / 3));
        if (panel == 2)
        {
            if (i < 12) return (AttributeStage.IncomingDamage,
                i < 3 ? new() : new(AttackerCategory: new[] { "all", "boss", "elite", "hostile-player" }[i / 3]));
            if (i is 12 or 13) return (AttributeStage.Healing, new());
            if (i is 16 or 17) return (AttributeStage.Reward, new());
            if (i is >= 18 and <= 24) return (AttributeStage.IncomingDamage, new(SkillElement: i - 18));
            return (AttributeStage.Pending, new());
        }
        if (i < 6) return (i % 3 == 0 ? AttributeStage.OutgoingDamage : AttributeStage.Critical,
            new(WeaponSlot: i < 3 ? "main" : "secondary"));
        if (i < 22) return ((i - 6) % 4 is 1 or 2 ? AttributeStage.Critical : AttributeStage.OutgoingDamage,
            i < 10 ? new() : new(TargetCategory: new[] { "all", "boss", "elite", "hostile-player" }[(i - 6) / 4]));
        if (i < 29) return (AttributeStage.OutgoingDamage, new(TargetAttribute: i - 22));
        if (i < 36) return (AttributeStage.OutgoingDamage, new(SkillElement: i - 29));
        return (AttributeStage.Pending, new());
    }

    private static readonly uint[] GeneralTextIds =
    [5661, 5662, 5663, 5664, 5665, 5666, 4435, 4436, 4437, 11532, 5667, 5668, 5669, 11533,
     5670, 5671, 5672, 11534, 5673, 5674, 5675, 11535, 4461, 5676, 5677, 5678, 5679, 5680, 5681,
     9599, 9600, 9601, 9602, 9603, 9604, 9605, 11918, 11919, 11920, 6503, 11529, 11530,
     9380, 9381, 4438, 4439, 4213];
    private static readonly uint[] ReceivedTextIds =
    [2409, 2410, 2411, 5682, 5683, 5684, 5685, 5686, 5687, 5688, 5689, 5690, 5691, 5692, 5693,
     5694, 5695, 5696, 9461, 9208, 9209, 9210, 9211, 9212, 9213, 11921, 11922, 11923, 4441, 11537];
}
