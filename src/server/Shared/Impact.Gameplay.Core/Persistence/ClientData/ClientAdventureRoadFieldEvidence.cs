namespace Impact.Server.Persistence.ClientData;

internal static class ClientAdventureRoadFieldEvidence
{
    internal const string SourceSha256 = "24860021e2db17080c5f3bd6f1cae0ae377dadf8ff7b229846eca6feaaa212af";
    internal static IReadOnlyList<ConfirmedResourceFieldName> Names { get; } = Array.AsReadOnly(
        Enumerable.Range(0, 9).Select(column => new ConfirmedResourceFieldName("C_AdventureRoad.ini",
            SourceSha256, column + 3, $"column_{column}_definition_ids_raw")).Append(
            new("C_Level.ini", ClientLevelFieldEvidence.SourceSha256, 35, "adventure_road_reset_gold_raw")).ToArray());

    internal static string? For(string source, string sourceSha256, string gameSha256,
        string packageIndexSha256, int ordinal)
    {
        if (gameSha256 != ClientLevelFieldEvidence.GameSha256
            || packageIndexSha256 != ClientLevelFieldEvidence.PackageIndexSha256) return null;
        var description = source == "C_AdventureRoad.ini" && sourceSha256 == SourceSha256 && ordinal is >= 2 and <= 10
            ? $"source column{ordinal + 1} -> grid column{ordinal - 2}; reader141237870 reads nine semicolon-separated u32 definition vectors at record+8; UI140CA9990 uses first definition as displayed skill, position=row*9+column"
            : source == "C_Level.ini" && sourceSha256 == ClientLevelFieldEvidence.SourceSha256 && ordinal == 34
                ? "source column35 -> LevelRecord+208; reader1412356D0; AdventureRoadWnd140CAA950 reads current level record+208 for reset cost"
                : null;
        return description is null ? null : "docs/history/implementation/character/adventure-road-current-20261011.md; " + description
            + "; MCP13336; game.bin SHA256=" + gameSha256 + "; base=0x140000000; original bytes and ordinals retained";
    }
}
