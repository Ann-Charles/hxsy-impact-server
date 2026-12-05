using Impact.Server.Domain;

internal static partial class SharedSceneMonsterSkillTests
{
    private static void VerifyStageDialogueLifecycle()
    {
        var phase = new SceneMonsterSkillPhase(100, 100, 500, 0, [])
            { StageDialogue = "stage", BattleDialogue = "battle" };
        var f = new Fixture(phase: phase);
        f.Engage();
        Require(f.World.DispatchMonsterSkills().Started == 1, "Stage dialogue prevented a qualified cast.");
        var initial = f.World.Snapshot();
        Require(initial.GeneratorActions.Select(e => e.Dialogue).SequenceEqual(["stage", "battle"])
            && initial.GeneratorActions.All(e => e.ActionId == 0
                && initial.GeneratorActionOwners.GetValueOrDefault(e.ActorId) == e.Incarnation),
            "Speech invented an animation or lost a stationary monster's incarnation.");
        for (var i = 0; i < 5; i++) _ = f.World.Snapshot();
        _ = f.World.DispatchMonsterSkills();
        f.World.UnregisterPlayer(f.Lease);
        _ = f.World.RegisterPlayer(2, 2, new(0, 0), 100, 100);
        Require(f.World.Snapshot().GeneratorActions.Count(e => e.Dialogue == "stage") == 1,
            "Observation or a different character restarted stage speech.");
        var stageOnly = new Fixture(phase: phase, noActions: true);
        stageOnly.Engage();
        Require(stageOnly.World.DispatchMonsterSkills().Started == 0
            && stageOnly.World.Snapshot().GeneratorActions.Single().Dialogue == "stage",
            "A stage without executable damage actions lost its independent side effects.");
        var buff = new Fixture(phase: phase with { StageEffectId = 58018, StageEffectQualified = true }, qualifiedBiology: true);
        buff.Engage();
        Require(buff.World.DispatchMonsterSkills().Started == 0, "Damage overtook a queued stage attribute effect.");
        var applied = buff.World.Snapshot();
        var entity = new CombatEffectEntity(buff.Monster, applied.GeneratorActionOwners[buff.Monster]);
        Require(buff.World.TryReadCombatEnchantState(entity, out var known) && known!.Stacks.ContainsKey(58018)
            && applied.CombatBuffs!.Active.Count(e => e.Owner == entity && e.Instance.Definition.EffectId == 58018) == 1,
            "Stage self effect bypassed common enchant state or Buff publication.");
        _ = buff.World.DispatchMonsterSkills();
        Require(buff.World.Snapshot().CombatBuffs!.Active.Count(e => e.Owner == entity && e.Instance.Definition.EffectId == 58018) == 1,
            "A later decision duplicated the committed stage effect.");
    }
}
