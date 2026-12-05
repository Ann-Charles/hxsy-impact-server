using Impact.Server.Persistence.ClientData;

internal static partial class SharedSceneMonsterSkillTests
{
    private static void VerifyOuterAiByteFields()
    {
        var resources = new ClientResourceCatalog("work/runtime/sqlite/impact_client_18_0_1_58.db",
            ClientPlayerAttributeCatalog.CurrentGameSha256, ClientPlayerAttributeCatalog.CurrentPackageIndexSha256);
        var lookup = new ClientAiMovementCatalog(resources).Get(1542);
        Require(lookup is { IssueKind: null, Definition.Runtime: { } }
            && lookup.Definition!.RawFields[9] == "" && lookup.Definition.Runtime!.Field10 == 0,
            "An empty optional native BYTE removed the current AI runtime.");
        var runtime = lookup.Definition!.Runtime!;
        Require(runtime.PhaseHpThresholds is { Count: 3 }, "Retreat lost its current typed phase thresholds.");
        Require((runtime with { Field9 = 255 }).KeepDistanceChance == -1
            && (runtime with { Field9 = 100 }).KeepDistanceChance == 100,
            "Keep-distance admission ignored the reference consumer's signed BYTE interpretation.");
    }
}
