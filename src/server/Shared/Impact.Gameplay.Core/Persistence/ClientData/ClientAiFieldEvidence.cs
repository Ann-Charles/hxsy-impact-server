using System.Globalization;

namespace Impact.Server.Persistence.ClientData;

// Skill references are current-client facts. Phase/chance/timing remain separate candidates.
internal static class ClientAiFieldEvidence
{
    internal const string SourceSha256 = "99a6c0d8282796a9036e708b35a0f0d817333aac02848612c51e8f8e6f9cbd73";
    internal const string Evidence = "Impact58 SHA21b311448cd9; C_Ai parser141238660 original15/25/35 -> DWORD48+64*i, "
        + "original18/28/38 -> vector<ushort>56+64*i; consumer14086FBB0 queries GameData+832 "
        + "(1411E27A0 tree1352; loader1411EF820 C_Spell.ini holder1296); AI getter1411D9510; "
        + "docs/history/research/impact/ai-scene-core-field-registration-20261016.md";
    internal static IReadOnlyList<ConfirmedResourceFieldName> Names { get; } = Array.AsReadOnly(
        Enumerable.Range(0, 3).SelectMany(group => new[]
        {
            new ConfirmedResourceFieldName("C_Ai.ini", SourceSha256, 15 + group * 10, $"skill_group_{group + 1}_primary_skill_id_raw"),
            new ConfirmedResourceFieldName("C_Ai.ini", SourceSha256, 18 + group * 10, $"skill_group_{group + 1}_skill_ids_raw"),
            new ConfirmedResourceFieldName("C_Ai.ini", SourceSha256, 20 + group * 10, $"skill_group_{group + 1}_whiff_skill_id_raw")
        }).ToArray());

    internal static string? For(string source, string sourceHash, string game, string index, int at)
        => source == "C_Ai.ini" && sourceHash == SourceSha256
            && game == ClientPlayerAttributeCatalog.CurrentGameSha256 && index == ClientPlayerAttributeCatalog.CurrentPackageIndexSha256
            && Names.Any(field => field.SourceColumn == at + 1)
            ? at is 19 or 29 or 39
                ? "Impact58 parser141238660 original20/30/40 -> DWORD88+64*i; nonzero equality check against group primary skill; "
                    + "diagnostic141599040 CP950: 戰鬥技能與揮空技能相同; original20 configured IDs all resolve current C_Spell; "
                    + "TRIGGER_UNCONFIRMED; V15 Zone SHA363784bd6787 readerC548F0 consumes9 fields/group, no whiff slot; "
                    + "Impact getter1411D9510 and audited GameData+768 consumers do not prove execution trigger; "
                    + "docs/history/research/impact/ai-whiff-trigger-20261016.md"
                : Evidence
            : null;

    internal static (uint Primary, IReadOnlyList<ushort> Skills, uint Whiff) ReadSkillReferences(IReadOnlyList<string> fields, int group)
    {
        if (fields.Count != 48 || group is < 0 or > 2) throw new InvalidDataException("ai-skill-reference-layout-unavailable");
        return (Number(fields[14 + group * 10]), Array.AsReadOnly(fields[17 + group * 10]
            .Split(';', StringSplitOptions.RemoveEmptyEntries).Select(value => checked((ushort)Number(value))).ToArray()),
            ReadWhiffSkillReference(fields, group));
    }

    internal static uint ReadWhiffSkillReference(IReadOnlyList<string> fields, int group)
    {
        if (fields.Count != 48 || group is < 0 or > 2) throw new InvalidDataException("ai-whiff-reference-layout-unavailable");
        return Number(fields[19 + group * 10]);
    }

    private static uint Number(string value) => value.Length == 0 ? 0 : uint.Parse(value, NumberStyles.None, CultureInfo.InvariantCulture);
}
