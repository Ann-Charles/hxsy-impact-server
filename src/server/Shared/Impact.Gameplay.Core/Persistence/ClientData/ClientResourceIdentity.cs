namespace Impact.Server.Persistence.ClientData;

// One selected resource generation for runtime composition and source-bound
// catalogs. Database identity still validates both complete hashes on opening.
public static class ClientResourceIdentity
{
    public const string GameSha256 = "798360b01a81bb1dd5b38d5b05488cbb6282e9ff70926ea626ad2cab46c247b4";
    public const string PackageIndexSha256 = "c87b38beffde6cd8a0ecf2519d15b59b15d7c1cff9145a25b79e1600a8e141e4";
    public const string DatabaseFileName = "impact_client_18_0_1_62_idx_c87b38beffde.db";

    public static string DataDirectory(string workspace) => Path.GetFullPath(Path.Combine(workspace, "work", "runtime", "Data"));

    public static ClientResourceCatalog OpenData(string workspace) =>
        ClientResourceCatalog.OpenDirectory(DataDirectory(workspace), GameSha256, PackageIndexSha256);

    public static string DatabasePath(string workspace) =>
        Path.GetFullPath(Path.Combine(workspace, "work", "runtime", "sqlite", DatabaseFileName));
}
