namespace Impact.Server.Persistence.ClientData;

// One selected resource generation for runtime composition and source-bound
// catalogs. Database identity still validates both complete hashes on opening.
public static class ClientResourceIdentity
{
    public const string GameSha256 = "f4db40f6dd13eb4d3c366f7f0b1a52a4dca9c2e08f6f9ab1df89428e140bc7d2";
    public const string PackageIndexSha256 = "a7c0f515eeb7846a4e6e001991d597ed31197f0dee15c1e9f2ca3580a37ba1b1";
    public const string DatabaseFileName = "impact_client_18_0_1_63_idx_a7c0f515eeb7.db";

    public static string DataDirectory(string workspace) => Path.GetFullPath(Path.Combine(workspace, "work", "runtime", "Data"));

    public static ClientResourceCatalog OpenData(string workspace) =>
        ClientResourceCatalog.OpenDirectory(DataDirectory(workspace), GameSha256, PackageIndexSha256);

    public static string DatabasePath(string workspace) =>
        Path.GetFullPath(Path.Combine(workspace, "work", "runtime", "sqlite", DatabaseFileName));
}
