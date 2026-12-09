namespace Impact.Server.Persistence.ClientData;

// One selected resource generation for runtime composition and source-bound
// catalogs. Database identity still validates both complete hashes on opening.
public static class ClientResourceIdentity
{
    public const string GameSha256 = "2800d548e6ad9c4a2e71bc1ace97c1c0585b6962c4cf28fd598cb1a1ba843247";
    public const string PackageIndexSha256 = "3821b30c953e45272ddaf381b32ca935fbd441a4ba89931c50aedec34771b9f3";
    public const string DatabaseFileName = "impact_client_18_0_1_62_idx_3821b30c9f3.db";

    public static string DataDirectory(string workspace) => Path.GetFullPath(Path.Combine(workspace, "work", "runtime", "Data"));

    public static ClientResourceCatalog OpenData(string workspace) =>
        ClientResourceCatalog.OpenDirectory(DataDirectory(workspace), GameSha256, PackageIndexSha256);

    public static string DatabasePath(string workspace) =>
        Path.GetFullPath(Path.Combine(workspace, "work", "runtime", "sqlite", DatabaseFileName));
}
