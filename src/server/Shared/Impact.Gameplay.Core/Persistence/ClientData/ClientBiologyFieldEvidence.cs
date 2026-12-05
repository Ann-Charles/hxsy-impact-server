namespace Impact.Server.Persistence.ClientData;

internal static class ClientBiologyFieldEvidence
{
    internal const string SourceSha256 = "d5d5fe2cc98a0b562a7f3f3ae504b03cb8decfccddaffbf037024c36fefd759e";
    internal const int AiTemplateIndex = 27;
    internal const int TemplateLevelIndex = 8, TemplateFlagsIndex = 11;
    internal static IReadOnlyList<ConfirmedResourceFieldName> Names { get; } =
        [new("C_Biology.ini", SourceSha256, 9, "template_level_raw"),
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
                8 => "Impact58 parser14120F780 original9 -> BYTE212; ordinary init14045E080 -> actorData12; level getter140477D60; special template initialization remains separate; docs/history/research/impact/scene-field-consumers-registration-20261016.md",
                10 => "Impact58 parser14120F780 original11 -> DWORD208; consumer14045F4E0 distinguishes current entity types; same-version S36124 type mapping; docs/history/research/impact/scene-field-consumers-registration-20261016.md",
                11 => "Impact58 parser14120F780 original12 -> uint64+160; consumer14045DD00 tests template mask0x80000, 140CDB630 mask0x4000; individual unverified bits remain unknown; docs/history/research/impact/scene-field-consumers-registration-20261016.md",
                26 => "docs/history/implementation/combat/unified-combat-attributes-20261010.md; Impact58 parser 14120FF5B/14120FF65 original27 -> WORD292; getter14045DB40 fallback WORD292",
                27 => "Impact58 parser14120F780 original28 -> DWORD296; consumers14045F4E0/14086FBB0 query GameData+768 AI getter1411D9510; docs/history/research/impact/ai-scene-core-field-registration-20261016.md",
                _ => null
            }
            : null;
}
