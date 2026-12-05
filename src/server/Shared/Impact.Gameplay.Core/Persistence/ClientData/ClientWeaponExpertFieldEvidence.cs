namespace Impact.Server.Persistence.ClientData;

internal static class ClientWeaponExpertFieldEvidence
{
    internal const string SourceSha256 = "9da40f7d0b24f1cd1a6bb689790d36cfad29f77b966c7d471c945b80658df4b3";
    internal static IReadOnlyList<ConfirmedResourceFieldName> Names { get; } = Array.AsReadOnly(new[]
    {
        Field(2, "weapon_class_mask_raw"), Field(3, "expert_branch_raw"), Field(4, "expert_icon_raw"),
        Field(5, "name_text_key_raw"), Field(6, "first_effect_progression_raw"),
        Field(7, "second_effect_progression_raw"), Field(8, "third_effect_progression_raw"),
        Field(9, "common_effect_id_raw"), Field(10, "first_cost_min_rank_raw"),
        Field(11, "first_cost_max_rank_raw"), Field(12, "first_cost_points_raw"),
        Field(13, "second_cost_min_rank_raw"), Field(14, "second_cost_max_rank_raw"), Field(15, "second_cost_points_raw"),
        Field(16, "third_cost_min_rank_raw"), Field(17, "third_cost_max_rank_raw"), Field(18, "third_cost_points_raw"),
        new ConfirmedResourceFieldName("C_Level.ini", ClientLevelFieldEvidence.SourceSha256, 52, "weapon_expert_experience_threshold_raw")
    });
    private static ConfirmedResourceFieldName Field(int ordinal, string name) => new("C_WeaponExpert.ini", SourceSha256, ordinal, name);
    internal static string? For(string source, string sha256, string game, string index, int ordinal)
    {
        if (game != ClientLevelFieldEvidence.GameSha256 || index != ClientLevelFieldEvidence.PackageIndexSha256
            || !Names.Any(field => field.Source == source && field.SourceSha256 == sha256 && field.SourceColumn == ordinal + 1)) return null;
        return "docs/history/implementation/combat/weapon-expert-integration-20261013.md; Impact58 MCP13336; game.bin SHA256=" + game
            + "; reader14126D350 column2->record+4 class,3->+8 signed branch,4->+16 icon,5->+48 text,"
            + "6..8->+56 three effect maps effect IDs:$upper bound;9->+80 common effect;10..18 three min/max/cost triplets"
            + "; UI140CB0BF0/140CB0980/140CAB9D0; C_Level column52->record+288 reader1412356D0, UI140CB1C90 reads expert level+1";
    }
}
