using Impact.Server.Persistence.ClientData;

internal static class LinkedDirectionalSkillTests
{
    // The launch-first projectile contract replaces the earlier immediate-hit
    // fixture; keep the existing concentrated-test registration entry.
    public static void Run(ClientResourceCatalog resources)
    {
        LinkedRadialGeometryTests.Run(resources);
        LinkedDirectionalLaunchTests.Run(resources);
    }
}
