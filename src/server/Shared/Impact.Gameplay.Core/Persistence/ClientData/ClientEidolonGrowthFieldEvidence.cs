namespace Impact.Server.Persistence.ClientData;

// Current source layout, native getters and localized tooltip consumers.
// This confirms table baselines and indices, not all final combat modifiers.
internal static class ClientEidolonGrowthFieldEvidence
{
    internal const string PartnerSource = "C_Partner.ini";
    internal const string GrowSource = "C_PartnerGrow.ini";
    internal const string PartnerSha256 = "b78f0aab54698202f61e33dad43bb8670c9d9a812be073666e0e4055b1eb2629";
    internal const string GrowSha256 = "95b5d3456ee91e0bf056a083da8dc7c6edcb21d700de112582d432251cee602c";
    private static readonly (string Name, string Getter, int Tooltip)[] axes =
    [
        ("attack", "1404F1990", 1278), ("critical", "1404F19C0", 1279),
        ("speed", "1404F1A80", 1280), ("max_hp", "1404F1A50", 5400),
        ("defence", "1404F19F0", 1282), ("dodge", "1404F1A20", 2812)
    ];

    internal static IReadOnlyList<ConfirmedResourceFieldName> Names { get; } = Array.AsReadOnly(CreateNames().ToArray());

    private static IEnumerable<ConfirmedResourceFieldName> CreateNames()
    {
        for (byte star = 1; star <= 4; star++)
            for (var axis = 0; axis < axes.Length; axis++)
                yield return new(PartnerSource, PartnerSha256, PartnerGradeColumn(star, axis),
                    $"star_{star}_{axes[axis].Name}_grade_raw");
        for (var axis = 0; axis < axes.Length; axis++)
            for (var grade = 1; grade <= 10; grade++)
                yield return new(GrowSource, GrowSha256, 1 + axis * 10 + grade,
                    $"{axes[axis].Name}_grade_{grade}_raw");
    }

    internal static int PartnerGradeColumn(byte star, int axis)
    {
        if (star is < 1 or > 4 || axis is < 0 or > 5) throw new ArgumentOutOfRangeException(nameof(star));
        return 12 + (star - 1) * 6 + axis;
    }

    internal static string? For(string source, string sha, string game, string index, int ordinal)
    {
        if (game != ClientLevelFieldEvidence.GameSha256 || index != ClientLevelFieldEvidence.PackageIndexSha256
            || !Names.Any(field => field.Source == source && field.SourceSha256 == sha && field.SourceColumn == ordinal + 1))
            return null;
        var axis = source == PartnerSource ? (ordinal - 11) % 6 : (ordinal - 1) / 10;
        var entry = axes[axis];
        var layout = source == PartnerSource
            ? "C_Partner loader141257FD0/parser141255790@141255B6E..141255C53 original12..35 -> short+228, four bands x six; native star+530 (selector22), address216+12*star+2*axis"
            : "C_PartnerGrow loader141258BB0/parser141258920 original2..61 -> DWORD+4/44/84/124/164/204, six groups x ten; level-key lookup1404F71D0";
        return "docs/history/research/impact/eidolon-growth-mapping-20261018.md; Impact .58 base140000000; "
            + layout + $"; {entry.Name} getter{entry.Getter}, tooltip140DF4610/T_TextIndex_cn[{entry.Tooltip}]; "
            + "grade1..10 directly selects current table value; baseline and selector semantics confirmed, guardian/equipment/final-server-formula outside this evidence";
    }
}
