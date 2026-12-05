using System.Globalization;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

// One current canonical source. No class/skill success exceptions or fallback
// definitions. The entire 21-profession catalog is parsed on first use.
public sealed class ClientWeaponExpertCatalog
{
    private readonly Lazy<IReadOnlyDictionary<uint, WeaponExpertDefinition>> definitions;
    private readonly Lazy<IReadOnlyDictionary<ushort, ulong>> thresholds;
    private readonly ClientParameterCatalog parameters;
    public ClientWeaponExpertCatalog(ClientResourceCatalog resources)
    {
        parameters = new(resources);
        definitions = new(() => Load(resources));
        thresholds = new(() => LoadThresholds(resources));
    }
    public ushort OpeningLevel => checked((ushort)parameters.GetNumericValue(1166));
    public IReadOnlyDictionary<uint, WeaponExpertDefinition> Definitions => definitions.Value;
    public IReadOnlyList<WeaponExpertDefinition> Route(uint classMask, short branch)
    {
        var result = Definitions.Values.Where(row => row.ClassMask == classMask && row.Branch == branch).OrderBy(row => row.Id).ToArray();
        if (branch is < 0 or > 1 || result.Length == 0) throw new InvalidDataException($"weapon-expert-route-missing/{classMask}/{branch}");
        return Array.AsReadOnly(result);
    }
    public IReadOnlyList<WeaponExpertDefinition> Common(uint classMask) => Array.AsReadOnly(Definitions.Values
        .Where(row => row.Branch == -1 && (row.ClassMask == 0 || row.ClassMask == classMask)).OrderBy(row => row.Id).ToArray());
    public ulong Threshold(ushort level) => thresholds.Value.TryGetValue(checked((ushort)(level + 1)), out var value)
        ? value : throw new InvalidDataException($"weapon-expert-threshold-missing/{level + 1}");

    public int AllocationCost(uint classMask, IReadOnlyDictionary<uint, ushort> allocation)
    {
        var cost = 0;
        foreach (var (id, rank) in allocation)
        {
            if (rank == 0 || !Definitions.TryGetValue(id, out var definition) || definition.Branch != -1
                || definition.ClassMask != 0 && definition.ClassMask != classMask)
                throw new InvalidDataException($"weapon-expert-allocation-definition/{classMask}/{id}");
            cost = checked(cost + definition.Cost(rank));
        }
        return cost;
    }
    public WeaponExpertState Initialize(ushort characterLevel, uint classMask, WeaponExpertState state)
    {
        state.Validate();
        if (characterLevel < OpeningLevel || state.Weapons.ContainsKey(classMask)) return state;
        _ = Route(classMask, 0); _ = Route(classMask, 1);
        return state.Replace(classMask, 0, WeaponExpertBranch.Initial);
    }

    public WeaponExpertState Select(ushort characterLevel, uint classMask, WeaponExpertState state,
        short branch, long nowUtcMs, long cooldownMilliseconds, bool inCombat, bool producing)
    {
        if (characterLevel < OpeningLevel || inCombat || producing || nowUtcMs < 0 || cooldownMilliseconds < 0)
            throw new InvalidDataException("weapon-expert-change-ineligible");
        _ = Route(classMask, branch);
        var current = Initialize(characterLevel, classMask, state);
        if (current.SelectedBranch == branch) return current;
        if (current.ChangeReadyUtcMs > nowUtcMs) throw new InvalidDataException("weapon-expert-change-cooldown");
        return current with { SelectedBranch = branch, ChangeReadyUtcMs = checked(nowUtcMs + cooldownMilliseconds) };
    }

    // Calculates the whole proposal before returning any state. The caller owns its transaction or
    // ordinary asset sequence; it must not replay a committed delta on send failure.
    public WeaponExpertState Learn(ushort characterLevel, uint classMask, WeaponExpertState state,
        IReadOnlyDictionary<uint, short> deltas)
    {
        state.Validate();
        if (characterLevel < OpeningLevel || state.SelectedBranch is < 0 or > 1 || deltas.Count == 0
            || !state.Weapons.TryGetValue(classMask, out var branches))
            throw new InvalidDataException("weapon-expert-learn-ineligible");
        var current = branches[state.SelectedBranch];
        var values = current.Allocation.ToDictionary(pair => pair.Key, pair => pair.Value);
        foreach (var (id, delta) in deltas)
        {
            // The UI can undo its pending increments locally. Persisted ranks
            // are cleared by the paid reset owner, never by a negative learn packet.
            if (id == 0 || delta <= 0) throw new InvalidDataException("weapon-expert-learn-invalid-delta");
            var rank = checked(values.GetValueOrDefault(id) + delta);
            if (rank is < 0 or > short.MaxValue) throw new InvalidDataException($"weapon-expert-rank-invalid/{id}");
            // Validate every source before the complete proposal can be returned.
            _ = AllocationCost(classMask, new Dictionary<uint, ushort> { [id] = 1 });
            values[id] = checked((ushort)rank);
        }
        if (AllocationCost(classMask, values) > state.Budget(classMask)) throw new InvalidDataException("weapon-expert-points-insufficient");
        return state.Replace(classMask, state.SelectedBranch, current with { Allocation = values });
    }

    // Pure threshold consumer. Source reward conversion/bonus and the asset
    // admission belong to their owners. Positive zero/missing thresholds are
    // terminal/gap respectively, never made-up XP or silent missing-data zero.
    public WeaponExpertState Advance(ushort characterLevel, uint classMask, WeaponExpertState state, ulong experience)
        => Advance(characterLevel, classMask, state, experience, out _);

    internal WeaponExpertState Advance(ushort characterLevel, uint classMask, WeaponExpertState state, ulong experience,
        out ulong credited)
    {
        credited = 0;
        state.Validate();
        if (experience == 0 || characterLevel < OpeningLevel || state.SelectedBranch is < 0 or > 1) return state;
        if (!state.Weapons.TryGetValue(classMask, out var branches)) throw new InvalidDataException("weapon-expert-xp-state-missing");
        var value = branches[state.SelectedBranch]; var level = value.Level;
        var threshold = Threshold(level);
        if (threshold == 0) return state;
        var remaining = checked(value.Experience + experience);
        if (remaining > long.MaxValue) throw new InvalidDataException("weapon-expert-xp-overflow");
        while (threshold != 0 && remaining >= threshold)
        {
            remaining -= threshold; level = checked((ushort)(level + 1)); threshold = Threshold(level);
        }
        credited = checked(experience - (threshold == 0 ? remaining : 0));
        if (threshold == 0) remaining = 0;
        return state.Replace(classMask, state.SelectedBranch, value with { Level = level, Experience = remaining });
    }
    private static IReadOnlyDictionary<uint, WeaponExpertDefinition> Load(ClientResourceCatalog resources)
    {
        Require(resources, "C_WeaponExpert.ini", ClientWeaponExpertFieldEvidence.SourceSha256, 18);
        var result = new Dictionary<uint, WeaponExpertDefinition>();
        foreach (var row in resources.GetAll("C_WeaponExpert.ini"))
        {
            var f = row.Fields;
            if (f.Length != 18 || row.ClientId is not { } id || id != Number(f[0]))
                throw new InvalidDataException($"weapon-expert-layout/{row.ClientKey}");
            var mask = Number(f[1]); var branch = short.Parse(f[2], NumberStyles.Integer, CultureInfo.InvariantCulture);
            if (branch is < -1 or > 1 || mask > 0x100000 || mask != 0 && (mask & (mask - 1)) != 0
                || branch >= 0 && mask == 0) throw new InvalidDataException($"weapon-expert-identity/{id}");
            var costs = new List<WeaponExpertPointCost>();
            for (var offset = 9; offset < 18; offset += 3)
            {
                var min = Number(f[offset]); var max = Number(f[offset + 1]); var points = Number(f[offset + 2]);
                if (min == 0 && max == 0 && points == 0) continue;
                if (min == 0 || min > max || max > short.MaxValue || points == 0 || points > int.MaxValue)
                    throw new InvalidDataException($"weapon-expert-cost-layout/{id}/column{offset + 1}");
                costs.Add(new(checked((ushort)min), checked((ushort)max), checked((int)points)));
            }
            var definition = new WeaponExpertDefinition(id, mask, branch, f[3], Number(f[4]),
                Array.AsReadOnly(f.Skip(5).Take(3).Select(value => ReadTiers(id, value)).ToArray()), Number(f[8]), costs.AsReadOnly());
            if (branch == -1 && (definition.CommonEffectId == 0 || costs.Count == 0)
                || branch >= 0 && (definition.CommonEffectId != 0 || costs.Count != 0))
                throw new InvalidDataException($"weapon-expert-route-common-layout/{id}");
            if (branch >= 0) _ = definition.GetEffectMaximumLevel();
            result.Add(id, definition);
        }
        foreach (var route in result.Values.Where(row => row.Branch >= 0).GroupBy(row => (row.ClassMask, row.Branch)))
            if (route.Select(row => row.GetEffectMaximumLevel()).Distinct().Count() != 1)
                throw new InvalidDataException($"weapon-expert-route-level-range-inconsistent/{route.Key.ClassMask}/{route.Key.Branch}");
        return new System.Collections.ObjectModel.ReadOnlyDictionary<uint, WeaponExpertDefinition>(result);
    }
    private static IReadOnlyList<WeaponExpertEffectTier> ReadTiers(uint id, string text)
    {
        var result = new SortedDictionary<ushort, WeaponExpertEffectTier>();
        if (text.Length != 0)
            foreach (var item in text.Split(';'))
            {
                var parts = item.Split('$');
                if (parts.Length != 2) throw new InvalidDataException($"weapon-expert-progression-layout/{id}");
                var upper = checked((ushort)Number(parts[1]));
                var ids = parts[0].Split(':').Select(Number).ToArray();
                if (upper == 0 || ids.Length == 0 || ids.Any(value => value == 0) || ids.Distinct().Count() != ids.Length
                    || !result.TryAdd(upper, new(upper, Array.AsReadOnly(ids))))
                    throw new InvalidDataException($"weapon-expert-progression-invalid/{id}");
            }
        return Array.AsReadOnly(result.Values.ToArray());
    }
    private static IReadOnlyDictionary<ushort, ulong> LoadThresholds(ClientResourceCatalog resources)
    {
        Require(resources, "C_Level.ini", ClientLevelFieldEvidence.SourceSha256, 102);
        return resources.GetAll("C_Level.ini").ToDictionary(row => checked((ushort)(row.ClientId
            ?? throw new InvalidDataException("weapon-expert-level-key-missing"))), row => row.Fields.Length == 102
                ? row.Fields[51].Length == 0 ? 0 : ulong.Parse(row.Fields[51], NumberStyles.None, CultureInfo.InvariantCulture)
                : throw new InvalidDataException("weapon-expert-level-layout"));
    }
    private static uint Number(string value) => value.Length == 0 ? 0 : uint.Parse(value, NumberStyles.None, CultureInfo.InvariantCulture);
    private static void Require(ClientResourceCatalog resources, string name, string hash, int columns)
    {
        if (resources.GameSha256 != ClientLevelFieldEvidence.GameSha256 || resources.PackageIndexSha256 != ClientLevelFieldEvidence.PackageIndexSha256
            || resources.GetSourceInfo(name) is not { } source || source.Sha256 != hash || source.ColumnCount != columns)
            throw new InvalidDataException($"weapon-expert-source-identity/{name}");
    }
}
