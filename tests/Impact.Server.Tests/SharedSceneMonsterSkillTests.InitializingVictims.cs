using System.Text.Json;
using Impact.Server.Domain;

internal static partial class SharedSceneMonsterSkillTests
{
    internal static async Task InitializingVictimProposal()
    {
        var evidence = Path.GetFullPath(Environment.GetEnvironmentVariable("HXSY_EXISTING_QUEST_EVIDENCE")
            ?? throw new InvalidDataException("Select the initializing victim evidence directory."));
        Directory.CreateDirectory(evidence);
        var cases = new List<object>();
        foreach (var shape in new uint[] { 0, 1 })
        {
            // Pure component state only: no persistent identity, PG, login,
            // owner takeover or live character mutation is constructed here.
            var state = new Fixture(separated: true, qualifiedBiology: true, areaShapeMode: shape, areaShapeExtent: 6);
            var initializingCalls = 0; var normalCalls = 0;
            var initializing = state.World.RegisterPlayer(2, 2, new(110, 100), 100, 100,
                combatCache: AutomaticCombatTestData.Cache,
                combatAuthority: ScenePlayerCombatAuthority.LocalLevelOneClass4((_, _, max, after, _) =>
                { initializingCalls++; return new(true, after, max); }), initializingMapActor: true);
            var normal = state.World.RegisterPlayer(3, 3, new(110, 100), 100, 100,
                combatCache: AutomaticCombatTestData.Cache,
                combatAuthority: ScenePlayerCombatAuthority.LocalLevelOneClass4((_, _, max, after, _) =>
                { normalCalls++; return new(true, after, max); }));
            state.Engage();
            Require(state.World.DispatchMonsterSkills().Started == 1, "Published primary did not start its ordinary monster skill.");
            state.Clock.Advance(TimeSpan.FromMilliseconds(200));
            var first = state.World.DispatchMonsterSkills();
            Require(first.CommittedCuts == 2 && normalCalls == 1 && initializingCalls == 0,
                $"Shape{shape} included the unpublished initializing secondary: cuts={first.CommittedCuts}, normal={normalCalls}, initializing={initializingCalls}, faults="
                + string.Join(';', first.Faults.Select(fault => fault.Reason)));
            Require(state.World.TryReadPlayerState(initializing, out var hidden, out _) && hidden.CurrentHp == 100,
                "Unpublished player HP changed before its actual ready boundary.");
            // A normal published victim already in this fixed cast can wait
            // for an unrelated real reservation without consuming its slice.
            var held = state.World.TryReserveMapAction(Guid.NewGuid(), normal, [])
                ?? throw new InvalidDataException("Published secondary reservation was not available.");
            state.World.MarkMapPlayerReady(initializing);
            state.Clock.Advance(TimeSpan.FromMilliseconds(200));
            var duringHold = state.World.DispatchMonsterSkills();
            Require(duringHold.CommittedCuts == 1 && normalCalls == 1 && initializingCalls == 0,
                "Reserved secondary consumed its second slice, or late-ready secondary entered an already fixed cast.");
            held.AbortBeforeCommit();
            var resumed = state.World.DispatchMonsterSkills();
            Require(resumed.CommittedCuts == 1 && normalCalls == 2 && initializingCalls == 0,
                "Original reserved secondary slice did not resume exactly once after its actual release.");
            Require(state.World.DispatchMonsterSkills().CommittedCuts == 0 && normalCalls == 2,
                "Released secondary slice repeated.");
            state.Clock.Advance(TimeSpan.FromMilliseconds(600));
            Require(state.World.DispatchMonsterSkills() is { Started: 0, CommittedCuts: 0 },
                "The original cast did not close at its genuine model end.");
            // A new genuinely started cast can select the now-ready player.
            state.Clock.Advance(TimeSpan.FromSeconds(3));
            Require(state.World.DispatchMonsterSkills().Started == 1, "Ready player test did not reach the next genuine cast.");
            state.Clock.Advance(TimeSpan.FromMilliseconds(200));
            var next = state.World.DispatchMonsterSkills();
            Require(next.CommittedCuts == 3 && initializingCalls == 1 && normalCalls == 3,
                "A genuinely ready player remained permanently excluded from future AoE casts.");
            Require(state.World.TryReadPlayerState(initializing, out var ready, out _) && ready.CurrentHp < 100,
                "Ready player had an action event without actual damage.");
            cases.Add(new { Shape = shape, InitializingExcluded = true, OldCastDidNotExpandAfterReady = true,
                ReservedSliceResumedOnce = true, ReadyPlayerDamagedInNextCast = true, InitializingPlayerFinalHp = ready!.CurrentHp });
        }
        await File.WriteAllTextAsync(Path.Combine(evidence, "monster-initializing-victims.json"), JsonSerializer.Serialize(new
        {
            Cases = cases,
            Boundary = "Pure in-memory real dispatcher/HP/component test; no database, retained-character login, persistent fixture or live scene acceptance."
        }, new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine("PASS monster circle/line initializing victim admission, fixed-cast membership, held secondary slice retry and real damage after ready; memory only.");
    }
}
