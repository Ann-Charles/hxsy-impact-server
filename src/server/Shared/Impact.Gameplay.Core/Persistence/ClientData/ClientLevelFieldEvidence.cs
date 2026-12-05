namespace Impact.Server.Persistence.ClientData;

internal static class ClientLevelFieldEvidence
{
    internal const string GameSha256 = ClientResourceIdentity.GameSha256;
    internal const string PackageIndexSha256 = ClientResourceIdentity.PackageIndexSha256;
    internal const string SourceSha256 = "371a155dde61327d3ce93eaa08d9b7750c1eeb8dd4ba2b0cc2634136cbcfc51d";

    // Zero-based source ordinals. Confirm current UI level inputs, not final server formulas.
    // Register semantic SQL names while keeping original ordinals and every source byte unchanged.
    internal static string? For(string source, string sourceSha256, string gameSha256,
        string packageIndexSha256, int ordinal)
    {
        if (source != "C_Level.ini" || sourceSha256 != SourceSha256 || gameSha256 != GameSha256 ||
            packageIndexSha256 != PackageIndexSha256) return null;
        if (ordinal == 1)
            return "docs/history/implementation/character/character-experience-growth-20261010.md; current normal-mode UI level-arrival experience threshold; " +
                "original column2 -> LevelRecord+8; reader call 0x141235721 -> decimal64 reader 0x141291B60; " +
                "Impact game.bin SHA256=" + GameSha256 + "; base=0x140000000; MCP13336 " +
                "0x140416780 / 0x1404100C0 -> GameData slot704 / 0x1411DBD40; " +
                "query current level low byte + 1; nonzero SurvivalGhost normal mode uses record+8; " +
                "column3 and alternate-mode record+200 unverified; server reward and advancement policy not established by this UI field";
        if (ordinal == 79)
            return "docs/history/research/impact/quest-holy-city-completion-20261018.md; weapon infusion slot current-class expert-level requirement; " +
                "original80 -> LevelRecord+388 in sequential1412356D0, immediately before original81/+392; " +
                "140E98640 queries keys1..24, key%3=1/0/2 -> UI columns0/1/2; " +
                "140E97AF0 compares sum of current-class branch0 and1 levels via1403CA020/140E92230, missing branch defaults1; " +
                "Impact game.bin SHA256=" + GameSha256 + "; base140000000; remote192.168.1.9 MCP13336";
        if (ordinal == 80)
            return "docs/history/implementation/combat/weapon-jade-integration-20261017.md; weapon gem slot total expert level requirement; " +
                "original81 -> LevelRecord+392, sequential reader1412356D0 after original52/+288; positive rows set slot count; " +
                "140E99D70/140E9BF30 query slot+1 and compare with total expert getter1403CA320; " +
                "Impact game.bin SHA256=" + GameSha256 + "; base=0x140000000; LAN MCP13336; class exclusion policy remains a server candidate";
        var field = ordinal switch
        {
            3 => "level base damage; record+20; reader call VA 0x141235739; UI cases8/9 -> 0x14053EEA0 -> 0x140539BD0",
            4 => "level base critical; record+24; reader call VA 0x141235745; UI case10 -> 0x140539F20",
            5 => "level base speed; record+28; reader call VA 0x141235751; UI case11 -> 0x14053ACC0",
            6 => "level base maximum HP; record+32; reader call VA 0x14123575D; UI case12 -> 0x14053EB60",
            7 => "level base defence; record+36; reader call VA 0x141235769; UI case13 -> 0x14053A390",
            8 => "level base dodge; record+40; reader call VA 0x141235775; UI case14 -> 0x14053A7A0",
            9 => "attack point progress percentages; record vector+48; reader1412356D0 splits column10 on semicolons; HUD140780DA0 queries Level+1 and enables quarter markers+75..78",
            10 => "defence point progress percentages; record vector+72; reader1412356D0 splits column11 on semicolons; HUD140780DA0 queries Level+1 and enables quarter markers+71..74",
            65 => "stat point rating demand divisor; original column66 -> signed short record+338; reader1412356D0 sequential fields after column35/record+208; critical14053C0B0, speed14053EEC0, defence14053CCE0, dodge14053DDC0 -> (level squared+30)/divisor when positive, otherwise level squared*0.05+1.5; helper14053D950; no280 cap",
            _ => null
        };
        return field is null ? null : (ordinal is 9 or 10 or 65 ? "docs/history/implementation/character/player-stat-points-current-20261011.md; "
            : "docs/history/implementation/character/character-level-growth-current-20261010.md; ") + field +
            "; Impact game.bin SHA256=" + GameSha256 + "; base=0x140000000; " +
            "MCP13336 reader=0x1412356D0 -> level query=0x1411DBD40 -> EquipmentWnd=0x140C7FE00; " +
            "level lookup has no class input; current UI basis only, final server formula unverified";
    }
}
