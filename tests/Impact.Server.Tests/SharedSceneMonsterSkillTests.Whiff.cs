using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;

internal static partial class SharedSceneMonsterSkillTests
{
    private static void VerifyWhiffSourceBoundary()
    {
        const string database = "work/runtime/sqlite/impact_client_18_0_1_58.db";
        var resources = new ClientResourceCatalog(database, ClientPlayerAttributeCatalog.CurrentGameSha256,
            ClientPlayerAttributeCatalog.CurrentPackageIndexSha256);
        var scenes = new ClientSceneCatalog(database, resources.GameSha256, resources.PackageIndexSha256);
        var skills = new ClientMonsterSkillCatalog(resources);
        foreach (var (biology, whiff) in new (uint, uint)[] { (55715, 58305), (55718, 58596), (64749, 61246) })
        {
            var profile = skills.Get(scenes.GetBiologyDefinition(biology))!;
            var reference = profile.WhiffSkills.Single();
            Require(reference.Phase == 0 && reference.SkillId == whiff
                && reference.Definition is { TargetMode: 0 } definition && definition.SkillId == whiff
                && reference.Gaps.Any(g => g.Contains("trigger-unqualified", StringComparison.Ordinal))
                && profile.Actions.Values.All(a => SceneMonsterSkillAction.SupportsPlayerTarget(a.Definition))
                && !profile.Actions.ContainsKey(checked((ushort)whiff)),
                "Whiff binding changed its original ID/mode or was promoted to an executable decision.");
        }
        // This current source is outside the qualified biology formula range.
        // Its DWORD reference must still survive with a precise capability gap.
        var high = skills.Get(scenes.GetBiologyDefinition(49947))!.WhiffSkills.Single();
        Require(high.SkillId == 35148 && high.Definition is null
            && high.Gaps.Contains("biology-formula-level-unqualified"),
            "A high-level source lost its whiff reference or acquired a fabricated formula level.");
        var rejectedProbability = new Fixture(phase: new(100, 0, 500, 0, []) { WhiffSkillId = 500 });
        rejectedProbability.Engage();
        Require(rejectedProbability.World.DispatchMonsterSkills().Started == 0,
            "A failed battle roll invented a whiff trigger.");
        var location = new Fixture(targetMode: 0);
        location.Engage();
        Require(location.World.DispatchMonsterSkills().Started == 0
            && location.World.Snapshot().MonsterSkillEvents.Count == 0,
            "Mode0 was silently dispatched through the player-target handler.");
    }
}
