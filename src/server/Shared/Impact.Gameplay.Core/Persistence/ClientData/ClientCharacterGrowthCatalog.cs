using System.Collections.Concurrent;
using System.Globalization;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

// Current .58 reader 1412356D0 -> GameData.QueryLevel 1411DBD40 ->
// EquipmentWnd 140C7FE00. See character-level-growth-current-20261010.md.
// This supplies current level inputs, not an official final growth calculator.
public sealed class ClientCharacterGrowthCatalog(ClientResourceCatalog resources)
{
    public const string SourceTable = "C_Level.ini";
    public const string SourceSha256 = PlayerEquipmentAttributeBaseline.LevelOneCandidateSourceSha256;
    private readonly ConcurrentDictionary<ushort, CharacterLevelGrowthDefinition> definitions = new();
    private readonly Lazy<ClientResourceSourceInfo> source = new(() => ReadSource(resources));

    public CharacterLevelGrowthDefinition GetDefinition(ushort level)
    {
        if (level is < 1 or > 150)
            throw new ArgumentOutOfRangeException(nameof(level), "Expected a current C_Level client ID in 1..150.");
        return definitions.GetOrAdd(level, ReadDefinition);
    }

    private CharacterLevelGrowthDefinition ReadDefinition(ushort level)
    {
        var identity = source.Value;
        var rows = resources.GetByClientId(SourceTable, level);
        if (rows.Count != 1 || rows[0].ClientId != level || rows[0].Fields.Length != 102
            || rows[0].ClientKey != level.ToString(CultureInfo.InvariantCulture))
            throw new InvalidDataException("The current level input lacks a unique canonical client-key row.");
        var values = new int[6];
        for (var axis = 0; axis < values.Length; axis++)
            if (!int.TryParse(rows[0].Fields[axis + 3], NumberStyles.Integer,
                CultureInfo.InvariantCulture, out values[axis]) || values[axis] < 0)
                throw new InvalidDataException("The current level input has an invalid signed attribute field.");
        if (values[3] == 0)
            throw new InvalidDataException("The current level input has no positive maximum HP.");
        if (!ulong.TryParse(rows[0].Fields[1], NumberStyles.None, CultureInfo.InvariantCulture, out var experience)
            || (level is >= 2 and <= 100 && experience == 0))
            throw new InvalidDataException("The current level input has an invalid normal experience threshold.");
        return new(level, new(values[0], values[1], values[2], values[3], values[4], values[5]),
            identity.Sha256,
            "Impact58CurrentLevelInputs: C_Level original columns4..9; reader1412356D0, "
            + "QueryLevel1411DBD40, EquipmentWnd140C7FE00; final character growth not fully restored")
        {
            NormalExperienceThreshold = experience,
            AttackPointProgress = ReadProgress(rows[0].Fields[9], level, 10),
            DefencePointProgress = ReadProgress(rows[0].Fields[10], level, 11),
            StatPointDemandDivisor = short.TryParse(rows[0].Fields[65], NumberStyles.Integer, CultureInfo.InvariantCulture, out var divisor)
                ? divisor : throw new InvalidDataException($"C_Level client_key={level} column=66: invalid stat point demand divisor.")
        };
    }

    private static IReadOnlyList<byte> ReadProgress(string raw, ushort key, int ordinal)
    {
        if (raw.Length == 0) return [];
        var values = raw.Split(';').Select(value => byte.TryParse(value, NumberStyles.None,
            CultureInfo.InvariantCulture, out var mark) && mark is 25 or 50 or 75 or 100
            ? mark : throw new InvalidDataException($"C_Level client_key={key} column={ordinal}: invalid point progress.")).ToArray();
        if (values.Distinct().Count() != values.Length)
            throw new InvalidDataException($"C_Level client_key={key} column={ordinal}: duplicate point progress.");
        return Array.AsReadOnly(values);
    }

    // Current HUD140780DA0 uses source Level+1. V15 GainExp uses f32 quarter buckets.
    // Reconstruct totals from retained progress so reconnect/republication cannot grant twice.
    public CharacterInitialProfile ReconcileStatPoints(CharacterInitialProfile profile, bool administrative = false)
    {
        if (profile.Level is < 1 or > CharacterExperiencePolicy.MaximumNormalLevel)
            throw new InvalidDataException("stat-points-unsupported-normal-level");
        int attack = 0, defence = 0;
        for (ushort key = 1; key <= profile.Level; key++)
        {
            var row = GetDefinition(key);
            attack += row.AttackPointProgress.Count;
            defence += row.DefencePointProgress.Count;
        }
        if (profile.Level < CharacterExperiencePolicy.MaximumNormalLevel)
        {
            var next = GetDefinition(checked((ushort)(profile.Level + 1)));
            if (profile.Experience >= next.NormalExperienceThreshold)
                throw new InvalidDataException("stat-points-invalid-experience-remainder");
            var bucket = Math.Clamp((int)((float)profile.Experience / (float)next.NormalExperienceThreshold * 4f), 0, 4);
            attack += next.AttackPointProgress.Count(mark => mark / 25 <= bucket);
            defence += next.DefencePointProgress.Count(mark => mark / 25 <= bucket);
        }
        else if (profile.Experience != 0) throw new InvalidDataException("stat-points-capped-experience-remainder");
        return profile with { StatPoints = (profile.StatPoints ?? throw new InvalidDataException("stat-points-profile-null"))
            .Reconcile(attack, defence, administrative) };
    }

    public ulong GetNormalExperienceRequired(ushort currentLevel)
    {
        if (currentLevel is < 1 or >= 100)
            throw new ArgumentOutOfRangeException(nameof(currentLevel), "Expected a supported normal level below the local cap100.");
        return GetDefinition(checked((ushort)(currentLevel + 1))).NormalExperienceThreshold;
    }

    private static ClientResourceSourceInfo ReadSource(ClientResourceCatalog resources)
    {
        var identity = resources.GetSourceInfo(SourceTable);
        if (identity is not { Version: "V.36", ColumnCount: 102, ResourceHash: "9c7b02405e3eb335" }
            || identity.Sha256 != SourceSha256)
            throw new InvalidDataException("The current level input source differs from the mapped Impact sample.");
        return identity;
    }
}
