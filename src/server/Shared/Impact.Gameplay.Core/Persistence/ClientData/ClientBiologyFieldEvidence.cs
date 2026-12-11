namespace Impact.Server.Persistence.ClientData;

internal static class ClientBiologyFieldEvidence
{
    internal const string SourceSha256 = "f3254975454359811600d538b3a00d09076d2a893fc6c72056d63bd8e57018e2";
    internal const int AiTemplateIndex = 27;
    internal const int MapIconKeysIndex = 4;
    internal const int TemplateLevelIndex = 8, TemplateFlagsIndex = 11;
    internal static IReadOnlyList<ConfirmedResourceFieldName> Names { get; } =
        [new("C_Biology.ini", SourceSha256, 5, "map_icon_keys_raw"),
         new("C_Biology.ini", SourceSha256, 9, "template_level_raw"),
         new("C_Biology.ini", SourceSha256, 11, "interaction_type_raw"),
         new("C_Biology.ini", SourceSha256, 12, "template_flags_raw"),
         new("C_Biology.ini", SourceSha256, 27, "template_attribute_code_raw"),
         new("C_Biology.ini", SourceSha256, 28, "ai_template_id_raw")];

    internal static string? For(string source, string sourceHash, string gameHash, string indexHash, int index)
        => source == "C_Biology.ini" && sourceHash == SourceSha256
            && gameHash == ClientPlayerAttributeCatalog.CurrentGameSha256
            && indexHash == ClientPlayerAttributeCatalog.CurrentPackageIndexSha256
            ? index switch
            {
                4 => "Impact63 f4db40f6dd13eb4d3c366f7f0b1a52a4dca9c2e08f6f9ab1df89428e140bc7d2 parser141222F00 original5 splits semicolon strings -> vector216; map consumer14078A5C0 first key; S25514 reader141155C50 and ZoneMap14078FE30; docs/protocols/storage-map.18.0.1.63.md",
                8 => "Impact58 parser14120F780 original9 -> BYTE212; ordinary init14045E080 -> actorData12; level getter140477D60; special template initialization remains separate; docs/history/research/impact/scene-field-consumers-registration-20261016.md",
                10 => "Impact58 parser14120F780 original11 -> DWORD208; consumer14045F4E0 distinguishes current entity types; same-version S36124 type mapping; docs/history/research/impact/scene-field-consumers-registration-20261016.md",
                11 => "Impact58 parser14120F780 original12 -> uint64+160; consumer14045DD00 tests template mask0x80000, 140CDB630 mask0x4000; individual unverified bits remain unknown; docs/history/research/impact/scene-field-consumers-registration-20261016.md",
                26 => "docs/history/implementation/combat/unified-combat-attributes-20261010.md; Impact58 parser 14120FF5B/14120FF65 original27 -> WORD292; getter14045DB40 fallback WORD292",
                27 => "Impact58 parser14120F780 original28 -> DWORD296; consumers14045F4E0/14086FBB0 query GameData+768 AI getter1411D9510; docs/history/research/impact/ai-scene-core-field-registration-20261016.md",
                _ => null
            }
            : null;
}
