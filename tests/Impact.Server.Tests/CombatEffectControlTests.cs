using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;

internal static class CombatEffectControlTests
{
    private static readonly CombatEffectEntity Player = new(100, Guid.NewGuid());
    private static readonly CombatEffectEntity Target = new(101, Guid.NewGuid());
    public static void Run(ClientCombatEffectProgramCatalog programs)
    {
        CandidateCombatEffectRuntime Runtime(bool known = true,
            Func<CurrentCombatEffectDefinition, CandidateEffectControlCommand, CombatEffectEntity, CombatEffectEntity,
                CandidateEffectControlQualification?>? qualify = null,
            Func<uint, CandidateCombatEffectProgramLookup>? lookup = null)
        {
            var result = new CandidateCombatEffectRuntime(lookup ?? programs.Get, (_, _, _) => null, _ => 0, (_, _, _) => null,
                qualify ?? ((_, _, _, _) => new(true, true, "qualified ordinary alive fixture")));
            result.RegisterOwner(Player, SceneKnownEnchantState.KnownEmpty, CandidateEffectControlSnapshot.KnownEmpty);
            result.RegisterOwner(Target, SceneKnownEnchantState.KnownEmpty, known ? CandidateEffectControlSnapshot.KnownEmpty : null);
            return result;
        }
        short Count(CandidateCombatEffectRuntime runtime, CandidateEffectControl field)
        {
            Require(runtime.ControlState(Target).TryGet(field, out var value), "Controls became a partial/default snapshot.");
            return value;
        }
        var control = programs.Get(43713).Program!;
        Require(control.Gaps.Count == 0 && control.Controls.Select(c => c.Control)
            .SequenceEqual(new[] { CandidateEffectControl.NoAttack, CandidateEffectControl.NoMagic })
            && programs.Get(11237).Program!.Gaps.Count == 0
            && programs.Get(120683).Program!.GeneratedStart.Single().Kind == CandidateGeneratedSystemEffectKind.AntiStun
            && programs.Get(120683).Program!.PreventRepeat,
            "Current control switches or the typed generated child/repeat policy were lost.");
        var runtime = Runtime();
        var proposal = runtime.PrepareBatch([new(43713, Player, Target, 1, 1, 10)], TimeSpan.Zero);
        Require(proposal.CanCommit && proposal.CommittedControlStates is null && Count(runtime, CandidateEffectControl.NoMagic) == 0
            && proposal.Result.ControlChanges.Count == 2 && proposal.ProposedControlStates[Target].Counts[CandidateEffectControl.NoMagic] == 1
            && proposal.TryCommit(() => Require(Count(runtime, CandidateEffectControl.NoMagic) == 0, "Control counter published before HP."))
            && Count(runtime, CandidateEffectControl.NoMagic) == 1, "Control graph preparation/commit lost its native Start contribution.");
        Require(runtime.Apply(43713, Player, Target, 1, 1, 10, TimeSpan.Zero).Accepted
            && Count(runtime, CandidateEffectControl.NoMagic) == 1,
            "Max-one Once refresh executed Start or duplicated the control counter.");
        Require(runtime.Apply(43719, Player, Target, 1, 1, 20, TimeSpan.Zero).Accepted
            && Count(runtime, CandidateEffectControl.NoMagic) == 2
            && runtime.Advance(TimeSpan.FromSeconds(1)).Accepted && Count(runtime, CandidateEffectControl.NoMagic) == 1
            && runtime.Advance(TimeSpan.FromSeconds(2)).Accepted && Count(runtime, CandidateEffectControl.NoMagic) == 0,
            "Expiry of one source removed another source's control contribution.");
        var immune = Runtime();
        Require(immune.Apply(47285, Player, Target, 1, 1, 10, TimeSpan.Zero).Accepted
            && Count(immune, CandidateEffectControl.NoBuff) == 1 && Count(immune, CandidateEffectControl.NoDebuff) == 1,
            "Buff and debuff control channels were conflated.");
        var refused = immune.ApplyBatch([new(43713, Player, Target, 1, 1, 50), new(37089, Player, Target, 1, 1, 50)], TimeSpan.Zero);
        Require(refused.Accepted && refused.Outcomes.All(o => !o.Accepted)
            && refused.ControlChanges.Count == 0 && immune.Snapshot(Target).Count == 1
            && immune.Advance(TimeSpan.FromSeconds(1)).Accepted
            && immune.Apply(37089, Player, Target, 1, 1, 10, TimeSpan.FromSeconds(1)).Accepted,
            "NoBuff/NoDebuff failed to refuse incoming kinds or remained after expiry.");
        var direct = Runtime(false);
        Require(direct.Apply(11237, Player, Target, 1, 1, -1, TimeSpan.Zero).Accepted
            && direct.Snapshot(Target).Count == 0 && direct.ControlState(Target).Counts.Count == 0,
            "Direct Start preflight applied counters or unnecessarily demanded an unconsumed external counter owner.");
        Require(!direct.Apply(11237, Player, Target, 1, 1, 10, TimeSpan.Zero).Accepted,
            "A missing external control baseline was guessed empty for registration.");
        var skipped = Runtime(qualify: (_, command, _, _) => new(true, command.Control != CandidateEffectControl.NoMove,
            "explicit native type11 move skip fixture"));
        Require(skipped.Apply(11237, Player, Target, 1, 1, 10, TimeSpan.Zero).Accepted
            && Count(skipped, CandidateEffectControl.NoMove) == 0 && Count(skipped, CandidateEffectControl.NoMagic) == 1,
            "A qualified skipped NoMove counter suppressed the unrelated Magic command.");
        var falseGate = Runtime(qualify: (_, _, _, _) => new(false, false, "qualified CanExecute false fixture"));
        Require(falseGate.Apply(43713, Player, Target, 1, 1, 10, TimeSpan.Zero) is { Accepted: true, Suppressed: true }
            && falseGate.Snapshot(Target).Count == 0, "Known false control CanExecute was not a normal suppression.");
        var missingGate = Runtime(qualify: (_, _, _, _) => null);
        Require(!missingGate.Apply(43713, Player, Target, 1, 1, 10, TimeSpan.Zero).Accepted,
            "Unknown control CanExecute was guessed true.");
        var failed = Runtime();
        var rejected = failed.PrepareBatch([new(43713, Player, Target, 1, 1, 10),
            new(120683, Player, Target, 1, 1, 10)], TimeSpan.Zero);
        Require(!rejected.CanCommit && rejected.Result.ControlChanges.Count == 0 && Count(failed, CandidateEffectControl.NoMagic) == 0,
            "A later unknown effect leaked an earlier control counter/receipt.");
        CandidateCombatEffectRuntime Full(bool childAllowed = true, CandidateCombatEffectProgram? replacement = null)
        {
            var result = new CandidateCombatEffectRuntime(id => replacement is not null && id == replacement.Definition.EffectId
                    ? new(replacement, null) : programs.Get(id), (_, _, _) => null, _ => 0,
                (_, _, _, _) => new(true, true, "explicit alive current player self fixture"),
                qualifyGenerated: (_, caster, target) => caster == target
                    ? new(childAllowed, "explicit both-player self fixture") : null);
            result.RegisterOwner(Player, SceneKnownEnchantState.KnownEmpty, CandidateEffectControlSnapshot.KnownEmpty);
            result.RegisterOwner(Target, SceneKnownEnchantState.KnownEmpty, CandidateEffectControlSnapshot.KnownEmpty);
            return result;
        }
        var full = Full();
        var self = full.PrepareBatch([new(45132, Player, Player, 0, 1, 100)], TimeSpan.Zero);
        Require(self.CanCommit && full.GeneratedSnapshot(Player).Count == 0
            && self.Result.Transitions.Count == 1 && self.Result.ControlChanges.Count == 3,
            "Self full-control preparation lost its graph or published a native system-ID transition.");
        try { self.TryCommit(() => throw new InvalidDataException("generated rollback fixture")); }
        catch (InvalidDataException) { }
        Require(full.GeneratedSnapshot(Player).Count == 0 && full.Snapshot(Player).Count == 0,
            "Failed shared commit leaked a hidden generated instance.");
        Require(full.Apply(45132, Player, Player, 0, 1, 100, TimeSpan.Zero).Accepted
            && full.GeneratedSnapshot(Player).Single() is { AttrAntiStunRate: 50, Level: 0 }
            && full.GeneratedSnapshot(Player).Single().ExpiresAt == TimeSpan.FromSeconds(12),
            "Full control silently omitted the hidden child, inherited level or independent deadline.");
        Require(!full.Apply(45132, Player, Player, 0, 1, 100, TimeSpan.FromSeconds(1)).Accepted
            && full.GeneratedSnapshot(Player).Single().AppliedAt == TimeSpan.Zero
            && full.ControlState(Player).Counts[CandidateEffectControl.NoMove] == 1,
            "Compiler-added no-repeat policy refreshed the child or duplicated counters.");
        Require(!full.Apply(45132, Player, Target, 0, 1, 100, TimeSpan.FromSeconds(1)).Accepted,
            "Unmapped different-participant system qualification was guessed eligible.");
        Require(full.Advance(TimeSpan.FromSeconds(10)).Accepted && full.Snapshot(Player).Count == 0
            && full.ControlState(Player).Counts.GetValueOrDefault(CandidateEffectControl.NoMove) == 0
            && full.GeneratedSnapshot(Player).Count == 1 && full.NextAt == TimeSpan.FromSeconds(12)
            && full.Advance(TimeSpan.FromSeconds(12)).Accepted && full.GeneratedSnapshot(Player).Count == 0,
            "Parent expiry removed the independent child early or left controls/system state stuck.");
        var refusedChild = Full(false);
        Require(refusedChild.Apply(45132, Player, Player, 0, 1, 100, TimeSpan.Zero).Accepted
            && refusedChild.Snapshot(Player).Count == 1 && refusedChild.GeneratedSnapshot(Player).Count == 0,
            "Known generated-child refusal incorrectly rejected its parent NextID invocation.");
        var fullProgram = programs.Get(45132).Program!;
        var orderedChild = Full(replacement: fullProgram with
        { Controls = fullProgram.Controls.Concat([new CandidateEffectControlCommand(1, CandidateEffectControl.NoBuff)]).ToArray() });
        Require(orderedChild.Apply(45132, Player, Player, 0, 1, 100, TimeSpan.Zero).Accepted
            && orderedChild.GeneratedSnapshot(Player).Count == 1
            && orderedChild.ControlState(Player).Counts[CandidateEffectControl.NoBuff] == 1
            && orderedChild.RemoveIds(Player, [45132]).Accepted && orderedChild.GeneratedSnapshot(Player).Count == 1
            && orderedChild.ControlState(Player).Counts.GetValueOrDefault(CandidateEffectControl.NoBuff) == 0,
            "A later NoBuff blocked the preceding child or parent removal incorrectly rolled it back.");
        var capped = control with { Definition = control.Definition with { RawMaximumStack = 3 } };
        var layered = Runtime(lookup: id => id == 43713 ? new(capped, null) : programs.Get(id));
        Require(layered.Apply(43713, Player, Target, 1, 2, 10, TimeSpan.Zero).Accepted
            && Count(layered, CandidateEffectControl.NoMagic) == 1
            && layered.Apply(43713, Player, Target, 1, 1, 10, TimeSpan.Zero).Accepted
            && Count(layered, CandidateEffectControl.NoMagic) == 2
            && !layered.Apply(43713, Player, Target, 1, -1, 10, TimeSpan.Zero).Accepted
            && layered.RemoveIds(Target, [43713]).Accepted && Count(layered, CandidateEffectControl.NoMagic) == 0,
            "Captured control contributions multiplied the initial stack or subtracted old layers instead of actual Start executions.");
    }
    private static void Require(bool value, string message)
    { if (!value) throw new InvalidOperationException(message); }
}
