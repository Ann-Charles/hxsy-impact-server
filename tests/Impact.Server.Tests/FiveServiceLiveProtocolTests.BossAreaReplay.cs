using System.Text.Json;
using Impact.Server.Persistence.ClientData;

internal static partial class FiveServiceLiveProtocolTests
{
    internal static void BossAreaObserverRepro()
    {
        var path = Environment.GetEnvironmentVariable("HXSY_BOSS_AREA_REPLAY")
            ?? throw new InvalidOperationException("HXSY_BOSS_AREA_REPLAY must name retained B43680 CUT10-002 team-B.json; no login, fixture or PG is used.");
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        var frames = document.RootElement.GetProperty("Frames").Deserialize<BossNativeFrame[]>()
            ?? throw new InvalidDataException("Actual retained native frames are absent.");
        var boss = document.RootElement.GetProperty("Engagements")[0].GetProperty("Boss").GetUInt32();
        var resources = Resources();
        var scene = new ClientSceneCatalog(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256);
        var profile = new ClientMonsterSkillCatalog(resources).Get(scene.GetBiologyDefinition(43680))
            ?? throw new InvalidDataException("Current canonical Boss profile is absent.");
        var players = frames.Select(frame => checked((uint)frame.Observer)).ToHashSet();
        var casts = ObserveBossAreaCasts(frames, boss, profile, players).OrderBy(cast => cast.StartedAt).ToArray();
        Require(casts.Length == 3 && casts.All(cast => cast.Skill == 58040), "Replay must retain the three exact Boss58040 casts.");
        Require(casts[0].ResultTargets.Length == 0 && casts[0].HpLossTargets.Length == 0,
            "The actual first dual Miss was promoted to damage/HP.");
        Require(casts[1].ResultTargets.Length == 1 && casts[1].HpLossTargets.Length == 1,
            "The actual second single-victim hit lost its own HP or gained a synthetic second victim.");
        Require(casts[2].ResultTargets.Length == 2 && casts[2].HpLossTargets.Length == 2,
            "The actual third dual-victim cast lost its bounded HP-before-action evidence.");
        Console.WriteLine("PASS actual Boss area observer replay: " + JsonSerializer.Serialize(new { Boss = boss,
            Frames = frames.Length, Casts = casts.Select(cast => new { cast.Cast, cast.Skill, cast.ResultTargets, cast.HpLossTargets }),
            Boundary = "Unmodified retained real native frames and current Catalog only; first dual Miss, second single hit, third dual hit with early committed own HP. No actor/account creation, PG, socket, new gameplay result or Boss victory." }));
    }
}
