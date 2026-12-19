using System.Collections.Concurrent;
using System.Globalization;

namespace Impact.Server.Persistence.ClientData;

public sealed record ClientCardSkill(uint SkillId, uint Level);
public sealed record ClientCardDefinition(uint Id, string Name, ushort Attribute, ushort Quality,
    uint AttackIndex, uint HealthIndex, ushort InitialLevel, ushort MaximumLevel,
    IReadOnlyList<ClientCardSkill> Active, IReadOnlyList<ClientCardSkill> Passive, string SourceSha256, string BattleModel)
{
    // Material classification remains a separate capability; a nonzero skill
    // alone does not authorize an unsupported battle effect graph.
    public bool HasCombatSkills => Active.Concat(Passive).Any(skill => skill.SkillId != 0);
    public bool IsExperienceMaterial => InitialLevel == 1 && MaximumLevel == 1 && BattleModel.Length == 0 && !HasCombatSkills;
}

// Candidate business mapping from V18 source cases, always resolved against the
// selected current C tables. No imported S table or alternate static copy.
public sealed class ClientCardCatalog(ClientResourceCatalog resources)
{
    private readonly ConcurrentDictionary<uint, ClientCardDefinition> cards = new();

    public ClientCardDefinition ForItem(Impact.Server.Domain.ItemDefinition item)
    {
        var use = new ClientItemUseCatalog(resources).Inspect(item.Id);
        if (item.ItemType != 81 || item.EquipmentSlot is not null || item.LifetimeValue != 0
            || use.Diagnostic is not null || !use.HasUseFlag || use.TargetMode != 2
            || use.CastTimeRaw != 0 || use.CooldownGroup != 0 || use.Effects.Count != 0
            || use.Consumption != Impact.Server.Domain.ItemUseConsumption.ConsumeOne
            || use.ControlParametersRaw.Count != 4 || use.ControlParametersRaw[1] is not ("" or "0" or "1")
            || use.ControlParametersRaw.Skip(2).Any(v => v is not ("" or "0"))
            || !uint.TryParse(use.ControlParametersRaw[0], NumberStyles.None, CultureInfo.InvariantCulture, out var template))
            throw new InvalidDataException("card-item-capability-unavailable");
        var card = Get(template); _ = BaseStats(template, card.InitialLevel); return card;
    }

    public ClientCardDefinition Get(uint id) => cards.GetOrAdd(id, key =>
    {
        var source = resources.GetSourceInfo("C_Card.ini");
        var rows = resources.GetByClientId("C_Card.ini", key);
        if (key == 0 || source is not { Version: "V.2", ColumnCount: 32 } || rows.Count != 1
            || rows[0].Fields.Length != 32) throw new InvalidDataException($"card-definition-unavailable/{key}");
        var f = rows[0].Fields;
        uint Number(int i) => string.IsNullOrEmpty(f[i]) ? 0 : uint.Parse(f[i], NumberStyles.None, CultureInfo.InvariantCulture);
        var initial = Number(9); var maximum = Number(10);
        if (initial == 0 || initial > maximum || maximum > ushort.MaxValue
            || Number(7) is 0 or > 20 || Number(8) is 0 or > 20)
            throw new InvalidDataException($"card-definition-growth-unqualified/{key}");
        ClientCardSkill Pair(int i) => new(Number(i), Number(i + 1));
        return new(key, f[1], checked((ushort)Number(5)), checked((ushort)Number(6)), Number(7), Number(8),
            checked((ushort)initial), checked((ushort)maximum),
            Array.AsReadOnly(new[] { Pair(14), Pair(16) }), Array.AsReadOnly(new[] { Pair(18), Pair(20), Pair(22) }), source.Sha256, f[2]);
    });

    public (uint Attack, uint Health) BaseStats(uint template, ushort level)
    {
        var definition = Get(template);
        var source = resources.GetSourceInfo("C_CardGrow.ini");
        var rows = resources.GetByClientId("C_CardGrow.ini", level);
        if (level < definition.InitialLevel || level > definition.MaximumLevel
            || source is not { Version: "V.2", ColumnCount: 41 } || rows.Count != 1 || rows[0].Fields.Length != 41)
            throw new InvalidDataException($"card-growth-unavailable/{template}/{level}");
        var f = rows[0].Fields;
        var attack = uint.Parse(f[checked((int)definition.AttackIndex)], NumberStyles.None, CultureInfo.InvariantCulture);
        var health = uint.Parse(f[20 + checked((int)definition.HealthIndex)], NumberStyles.None, CultureInfo.InvariantCulture);
        if (attack == 0 || health == 0) throw new InvalidDataException($"card-growth-zero/{template}/{level}");
        return (attack, health);
    }
}
