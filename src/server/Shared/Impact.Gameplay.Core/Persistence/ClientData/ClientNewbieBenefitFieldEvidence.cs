namespace Impact.Server.Persistence.ClientData;
internal static class ClientNewbieBenefitFieldEvidence
{
    internal static IReadOnlyList<ConfirmedResourceFieldName> Names { get; } = new[]
    {
        (2, "benefit_group_id"), (3, "tab_text_id"), (4, "hint_text_id"), (5, "display_order"),
        (6, "title_text_id"), (7, "description_text_id"), (8, "background_image"),
        (12, "goal_kind"), (13, "goal_arguments_raw"), (14, "reward_script"), (15, "hide_when_claimed")
    }.Select(p => new ConfirmedResourceFieldName("C_NewbieBenefit.ini", ClientNewbieBenefitCatalog.SourceSha256, p.Item1, p.Item2)).ToArray();
    internal static string? For(string source, string sha, string game, string index, int ordinal)
        => source == "C_NewbieBenefit.ini" && sha == ClientNewbieBenefitCatalog.SourceSha256
            && game == ClientPlayerAttributeCatalog.CurrentGameSha256 && index == ClientPlayerAttributeCatalog.CurrentPackageIndexSha256
            && Names.Any(n => n.SourceColumn == ordinal + 1)
            ? "docs/modules/newbie-benefits.md; Impact .58 base140000000 reader141290D10; NewbieBenefitWnd140C3B810/140C394A0/140C3CEF0; original ordinal preserved; current presentation and script only, server calendar/eligibility remain candidate" : null;
}
