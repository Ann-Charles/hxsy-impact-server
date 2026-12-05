using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;

internal static class CombatEffectAttributeOverrideTests
{
    private static readonly CombatEffectEntity Caster = new(1, Guid.NewGuid());
    private static readonly CombatEffectEntity Target = new(0xC0000001, Guid.NewGuid());
    private static readonly CandidateEffectAttributeQualification Qualified = new(ushort.MaxValue,
        CandidateEffectAttributePolicy.LatestActiveApplication, true, true, "explicit stable baseline and exclusive slot fixture");

    public static Task Run()
    {
        var resources = new ClientResourceCatalog("work/runtime/sqlite/impact_client_18_0_1_58.db",
            "21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2",
            "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388");
        var programs = new ClientCombatEffectProgramCatalog(new(resources), new(resources));
        CandidateCombatEffectRuntime Runtime(Func<CurrentCombatEffectDefinition, CombatEffectEntity, CombatEffectEntity,
            CandidateEffectAttributeQualification?>? qualify = null)
        {
            var runtime = new CandidateCombatEffectRuntime(programs.Get, (_, _, _) => null, _ => 0, (_, _, _) => null,
                qualifyAttributeOverride: qualify ?? ((_, _, _) => Qualified));
            runtime.RegisterOwner(Caster, SceneKnownEnchantState.KnownEmpty);
            runtime.RegisterOwner(Target, SceneKnownEnchantState.KnownEmpty);
            return runtime;
        }

        for (ushort code = 0; code <= 6; code++)
        {
            var id = 130321u + code;
            var program = programs.Get(id).Program!;
            Require(program.Gaps.Count == 0 && program.AttributeOverrides.Single() == new CandidateEffectAttributeCommand(1, code),
                "Canonical2164 parameter or physical zero was lost.");
            var runtime = Runtime();
            Require(!runtime.AttributeState(Target).Qualified && runtime.Apply(id, Caster, Target, 1, 1, 20, TimeSpan.Zero).Accepted
                && runtime.AttributeState(Target).NativeOverride == code, "Canonical target attribute did not execute.");
            Require(runtime.Advance(TimeSpan.FromSeconds(2)).Accepted && runtime.AttributeState(Target).NativeOverride == ushort.MaxValue,
                "Final expiry did not restore the exact no-override sentinel.");
        }
        Require(programs.Get(120683).Program!.AttributeOverrides.Single().NativeCode == 4
            && programs.Get(120683).Program!.GeneratedStart.Single().Kind == CandidateGeneratedSystemEffectKind.AntiStun,
            "Attribute mapping omitted the separately qualified hidden system graph.");

        var overlap = Runtime();
        Require(overlap.Apply(130322, Caster, Target, 1, 1, 50, TimeSpan.Zero).Accepted
            && overlap.Apply(130325, Caster, Target, 1, 1, 10, TimeSpan.FromMilliseconds(100)).Accepted
            && overlap.Snapshot(Target).Count == 2 && overlap.AttributeState(Target).NativeOverride == 4,
            "Independent active overrides did not use the explicit latest-application policy.");
        Require(overlap.Advance(TimeSpan.FromMilliseconds(1100)).Accepted && overlap.AttributeState(Target).NativeOverride == 1,
            "Expiry of the newest override erased an older active override.");
        Require(overlap.Apply(130325, Caster, Target, 1, 1, 50, TimeSpan.FromMilliseconds(1200)).Accepted
            && overlap.Apply(130322, Caster, Target, 1, 1, 50, TimeSpan.FromMilliseconds(1300)).Accepted
            && overlap.AttributeState(Target).NativeOverride == 1, "A refresh did not renew override precedence.");
        Require(overlap.RemoveIds(Target, [130325]).Accepted && overlap.AttributeState(Target).NativeOverride == 1
            && overlap.RemoveIds(Target, [130322]).Accepted && overlap.AttributeState(Target).NativeOverride == ushort.MaxValue,
            "Removing a hidden override or the last override restored the wrong state.");

        var direct = Runtime();
        Require(direct.Apply(130325, Caster, Target, 1, 1, -1, TimeSpan.Zero).Accepted
            && direct.Snapshot(Target).Count == 0 && !direct.AttributeState(Target).Qualified,
            "Direct execution installed a Start-only attribute override or a baseline.");
        var refused = Runtime((_, _, _) => null);
        var rejected = refused.PrepareBatch([new(120675, Caster, Target, 1, 1, 50), new(130325, Caster, Target, 1, 1, 50)], TimeSpan.Zero);
        Require(!rejected.CanCommit && refused.Snapshot(Target).Count == 0 && !refused.AttributeState(Target).Qualified,
            "An unqualified override partially published an earlier effect root.");
        foreach (var invalid in new[] { Qualified with { OwnsOverrideSlot = false }, Qualified with { BaselineOverride = 7 },
            Qualified with { Policy = (CandidateEffectAttributePolicy)9 }, Qualified with { Provenance = "" } })
            Require(!Runtime((_, _, _) => invalid).Apply(130325, Caster, Target, 1, 1, 20, TimeSpan.Zero).Accepted,
                "An unknown baseline or unsupported ownership policy executed.");
        var suppressed = Runtime((_, _, _) => Qualified with { CanExecute = false });
        Require(suppressed.Apply(130325, Caster, Target, 1, 1, 20, TimeSpan.Zero) is { Accepted: true, Suppressed: true }
            && !suppressed.AttributeState(Target).Qualified, "Failed attribute admission wrote native state.");

        var baseline = Qualified with { BaselineOverride = 0 };
        var physical = Runtime((_, _, _) => baseline);
        Require(physical.Apply(130325, Caster, Target, 1, 1, 20, TimeSpan.Zero).Accepted, "Qualified physical baseline failed.");
        baseline = baseline with { BaselineOverride = 6 };
        Require(!physical.Apply(130322, Caster, Target, 1, 1, 20, TimeSpan.Zero).Accepted
            && physical.AttributeState(Target).NativeOverride == 4, "Changed external baseline corrupted an existing override.");
        Require(physical.Advance(TimeSpan.FromSeconds(2)).Accepted && physical.AttributeState(Target).NativeOverride == 0,
            "Physical zero was mistaken for the unset sentinel during restoration.");

        var staged = Runtime();
        var execution = staged.BeginExecution(TimeSpan.Zero);
        Require(execution.ApplyBatch([new(130325, Caster, Target, 1, 1, 20)]).Accepted
            && execution.AttributeState(Target).NativeOverride == 4 && !staged.AttributeState(Target).Qualified,
            "A staged attribute was invisible to ordered damage or leaked into live state.");
        var templates = new CurrentBiologyAttributeInputs(ushort.MaxValue, false, null, true, 5);
        var input = new CandidatePlayerSkillElementModifiers(false, 0, 0, 0, 100, 0, 0, 0, false, 20, 0, 0, "qualified modifier fixture");
        var source = new CandidateEffectElementSnapshot(new Dictionary<(CandidateEffectElementField, byte), short>
            { [(CandidateEffectElementField.AttackAgainstElementRate, 2)] = 25,
              [(CandidateEffectElementField.AttackAgainstElementRate, 4)] = 80 });
        var empty = new CandidateEffectElementSnapshot(new Dictionary<(CandidateEffectElementField, byte), short>());
        var modifiers = CandidateCombatEffectElementComposition.ComposeWithTargetAttribute(4, 2, templates,
            execution.AttributeState(Target), input, source, empty, true, "staged override fixture");
        Require(CandidatePlayerSkillElementDamage.Apply(100, 4, modifiers) == 100,
            "Independent target definition selected fire-indexed25%; ice override must affect only matching-target20% reduction.");
        var otherSelector = CandidateCombatEffectElementComposition.ComposeWithTargetAttribute(4, 4, templates,
            execution.AttributeState(Target), input, source, empty, true, "separately qualified against-ice selector fixture");
        Require(CandidatePlayerSkillElementDamage.Apply(100, 4, otherSelector) == 144,
            "A separately selected against-target index was replaced by the biology matcher.");
        try
        {
            CandidateCombatEffectElementComposition.ComposeWithTargetAttribute(4, null, templates,
                execution.AttributeState(Target), input, source, empty, true, "unknown against-target selector fixture");
            throw new Exception("An unknown against-target owner was guessed from the known runtime override.");
        }
        catch (InvalidDataException) { }
        foreach (var invalid in new[] { CandidateEffectAttributeSnapshot.Unknown, new CandidateEffectAttributeSnapshot(4, null),
            new CandidateEffectAttributeSnapshot(7, "unsupported code fixture") })
        {
            try
            {
                CandidateCombatEffectElementComposition.ComposeWithTargetAttribute(4, 2, templates, invalid, input, source, empty, true,
                    "invalid override fixture");
                throw new Exception("Unqualified target attribute entered damage composition.");
            }
            catch (InvalidDataException) { }
        }
        var proposal = execution.Seal();
        var hpObservedBefore = false;
        Require(proposal.TryCommit(() => hpObservedBefore = !staged.AttributeState(Target).Qualified) && hpObservedBefore
            && staged.AttributeState(Target).NativeOverride == 4, "Attribute state published before the HP commit.");
        Require(staged.Advance(TimeSpan.FromSeconds(2)).Accepted && staged.AttributeState(Target).Resolve(templates).Code == 5,
            "Expiry failed to restore current template selection for damage.");
        var restored = CandidateCombatEffectElementComposition.ComposeWithTargetAttribute(4, 2, templates,
            staged.AttributeState(Target), input, source, empty, true, "restored intrinsic template fixture");
        Require(CandidatePlayerSkillElementDamage.Apply(100, 4, restored) == 125 && restored.AttackAgainstTargetElementRate == 25,
            "Removing the intrinsic override changed the independent against-target index or retained ice reduction.");

        var stale = Runtime();
        var old = stale.PrepareBatch([new(130325, Caster, Target, 1, 1, 20)], TimeSpan.Zero);
        var hpChanged = false;
        stale.RegisterOwner(new(2, Guid.NewGuid()), SceneKnownEnchantState.KnownEmpty);
        Require(!old.TryCommit(() => hpChanged = true) && !hpChanged && !stale.AttributeState(Target).Qualified,
            "A stale attribute proposal changed HP or native state.");
        Require(stale.RemoveOwner(Target), "Owner removal failed.");
        var replacement = Target with { Incarnation = Guid.NewGuid() };
        stale.RegisterOwner(replacement, SceneKnownEnchantState.KnownEmpty);
        Require(!stale.AttributeState(replacement).Qualified, "Reused actor ID inherited an old incarnation's override.");
        return Task.CompletedTask;
    }

    private static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }
}
