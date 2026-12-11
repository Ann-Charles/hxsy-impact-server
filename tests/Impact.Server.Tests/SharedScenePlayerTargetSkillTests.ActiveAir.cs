using Impact.Server.Domain;
using Impact.Server.Protocol;

internal static partial class SharedScenePlayerTargetSkillTests
{
    // Pending concentrated execution: real shared admission, delayed effects,
    // one-use report, dive without a report and snapshot/retirement boundaries.
    internal static void VerifyActiveAirSkillAdmission()
    {
        var f = new Fixture();
        var glide = AirProgram(1, 0x20000, new CandidateEffectActiveFloatCommand(1, TimeSpan.FromSeconds(1.5), true));
        var dive = AirProgram(2, 0, new CandidateEffectFloatDownCommand(1));
        var roots = new Dictionary<uint, CandidateCombatEffectProgram> { [1] = glide, [2] = dive };
        Require(f.World.TrySelectCombatEffectRuntime(new(new('a', 64), new('b', 16), "air-skill-admission-fixture"),
            random => new CandidateCombatEffectRuntime(id => new(roots[id], null), (_, _, _) => null, _ => 0), out var runtime)
            && f.World.TryPrepareSpellParticipants(f.Player, runtime!, out _), "Active-air fixture could not bind the common runtime.");
        var owner = new CombatEffectEntity(f.Player.ActorId, f.Player.Token);
        ScenePlayerTargetSkillProfile Profile(uint id, ScenePlayerAirSkillKind kind) => f.Profile with
        {
            Definition = f.Profile.Definition with { Kind = 13, WeaponMask = 0, TargetMode = 1,
                SkillId = checked((ushort)(62047 + id)), EffectIds = new[] { id },
                Damage = f.Profile.Definition.Damage with { Attribute = 7, Damage = 0, AttackOffset = 0 } },
            HitOffsets = [TimeSpan.FromMilliseconds(400)], CooldownTenths = 0, CastGateTenths = 0,
            ActiveAirSkill = new(runtime!, kind),
            SelfEffects = now => runtime!.PrepareBatch([new(id, owner, owner, 1, 1, 300)], now),
            BuffNotifications = new((batch, _) => CurrentOrdinaryEffectBuffBindings.Resolve(batch,
                _ => 1, "Owned active-air graph publication"), "Owned active-air graph publication")
        };
        var glideProfile = Profile(1, ScenePlayerAirSkillKind.Glide);
        var calls = 0;
        ScenePlayerSkillResourceCommit Commit() { calls++; return new(true); }
        Require(f.World.TryBeginPlayerCenteredSkill(f.Player, glideProfile, Commit, out _) == ScenePlayerTargetSkillError.SourceControlled
            && calls == 0, "Grounded utility consumed resources before air admission.");
        Require(f.World.RecordPlayerJumpMotion(f.Player, new(0, .88f, .88f, 4), true), "Initial jump was not retained.");
        f.Clock.Advance(TimeSpan.FromMilliseconds(200));
        var height = CandidateActiveAirMotion.Begin(0, 0, .88f, 4, TimeSpan.Zero).HeightAt(TimeSpan.FromMilliseconds(200));
        Require(f.World.ReportPlayerAirHeight(f.Player, height), "Glide report was not retained.");
        Require(f.World.TryBeginPlayerCenteredSkill(f.Player, glideProfile, Commit, out _) is null && calls == 1,
            "A learned-compatible active-air plan failed shared admission.");
        Require(f.World.TryBeginPlayerCenteredSkill(f.Player, glideProfile, Commit, out _) == ScenePlayerTargetSkillError.SkillPending
            && calls == 1, "A pending duplicate consumed resources twice.");
        f.Clock.Advance(TimeSpan.FromMilliseconds(400));
        Require(f.World.DispatchPlayerTargetSkills() == 1
            && f.World.Snapshot().ActiveAirMotions.Single().Motion.Mode == 8,
            "A valid accepted report expired before the real motion cut.");
        Require(!f.World.CanBeginPlayerJump(f.Player)
            && !f.World.RecordPlayerJumpMotion(f.Player, new(0, .88f, .88f, 4), true),
            "Ordinary jump reset a currently gliding actor.");
        Require(f.World.TryBeginPlayerCenteredSkill(f.Player, glideProfile, Commit, out _) == ScenePlayerTargetSkillError.SourceControlled,
            "A glide was reactivated from the consumed report/active glide.");
        Require(f.World.TryBeginPlayerCenteredSkill(f.Player, Profile(2, ScenePlayerAirSkillKind.Dive), Commit, out _) is null,
            "Dive incorrectly required another height report.");
        f.Clock.Advance(TimeSpan.FromMilliseconds(400));
        Require(f.World.DispatchPlayerTargetSkills() == 1
            && f.World.Snapshot().ActiveAirMotions.Single().Motion.Mode == 6,
            "The shared descent cut did not retain mode6.");
        var eventItem = f.World.Snapshot().WorldEffectEvents.Last(item => item.ActiveAirMotion?.Mode == 6);
        var later = WorldEffectPackets.FromEvent(eventItem, eventItem.At + TimeSpan.FromSeconds(1));
        Require(BitConverter.ToUInt16(later, 18) == 0, "A late descent event restarted an expired flight.");
        f.Clock.Advance(TimeSpan.FromSeconds(1));
        Require(f.World.Snapshot().ActiveAirMotions.Count == 0 && f.World.CanBeginPlayerJump(f.Player),
            "Estimated landing failed to retire the active motion.");
        Require(f.World.RecordPlayerJumpMotion(f.Player, new(0, .88f, .88f, 4), true),
            "The next owned jump was not admitted after landing.");
        f.Clock.Advance(TimeSpan.FromMilliseconds(200));
        Require(f.World.RecordPlayerJumpMotion(f.Player, new(2.38f, 1.36f, 1.36f, 4), false),
            "The owned second jump was not retained.");
        f.Clock.Advance(TimeSpan.FromMilliseconds(300));
        Require(f.World.TryBeginPlayerCenteredSkill(f.Player, glideProfile, Commit, out _) is null,
            "Glide required an extra height report after an already accepted second jump.");
        f.Clock.Advance(TimeSpan.FromMilliseconds(400));
        Require(f.World.DispatchPlayerTargetSkills() == 1
            && f.World.Snapshot().ActiveAirMotions.Single().Motion.Mode == 8,
            "The retained second-jump trajectory did not transition to glide.");
        Require(f.World.TryBeginPlayerCenteredSkill(f.Player, Profile(2, ScenePlayerAirSkillKind.Dive), Commit, out _) is null,
            "Report-free glide could not begin descent.");
        f.Clock.Advance(TimeSpan.FromMilliseconds(400));
        Require(f.World.DispatchPlayerTargetSkills() == 1
            && f.World.Snapshot().ActiveAirMotions.Single().Motion.Mode == 6,
            "Report-free glide did not transition to descent.");
        f.Clock.Advance(TimeSpan.FromSeconds(2));
        Require(f.World.Snapshot().ActiveAirMotions.Count == 0 && f.World.CanBeginPlayerJump(f.Player),
            "Report-free glide/descent failed to restore grounded jump admission.");

    }

    private static CandidateCombatEffectProgram AirProgram(uint id, uint flags, params CandidateEffectOnceCommand[] commands)
    {
        var definition = new CurrentCombatEffectDefinition(id, id.ToString(), 0, 1, flags, 0, 0, 0, 1,
            [], [], 0, 0, new('a', 64), new('b', 64), Enumerable.Repeat("", 63).ToArray());
        return new(definition, [], [], commands, []);
    }
}
