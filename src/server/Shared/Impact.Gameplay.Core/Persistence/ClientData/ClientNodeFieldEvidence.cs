namespace Impact.Server.Persistence.ClientData;

public static class ClientNodeFieldEvidence
{
    public const string SourceSha256 = "e85b16a8fdfb590513487c111109bfd4e5bb2daf098ceb47de32cb77bc1690d1";
    public static IReadOnlyList<ConfirmedResourceFieldName> Names { get; } =
        [new("C_Node.ini", SourceSha256, 11, "node_type_raw")];
    public static string? For(string source, string hash, string game, string index, int ordinal)
        => source == "C_Node.ini" && hash == SourceSha256 && ordinal == 10
            && game == ClientLevelFieldEvidence.GameSha256 && index == ClientLevelFieldEvidence.PackageIndexSha256
            ? "docs/protocols/mounts.18.0.1.58.md; Impact1411E8D50@1411E9030/1411E903B original11 to DWORD+112; 1403CD690 Node+112 category restrictions; only category code confirmed"
            : null;
}
