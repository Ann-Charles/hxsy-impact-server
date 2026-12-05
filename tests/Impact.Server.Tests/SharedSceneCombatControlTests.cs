using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;

internal static partial class SharedScenePlayerTargetSkillTests
{
    private static void VerifyCombatControlPublication()
    {
        var resources = new ClientResourceCatalog("work/runtime/sqlite/impact_client_18_0_1_58.db",
            "21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2",
            "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388");
        var programs = new ClientCombatEffectProgramCatalog(new(resources), new(resources));
        var skillDefinitions = new ClientTargetedSkillCatalog(resources);
        var kind2 = skillDefinitions.Get(52333, 1)!;
        var kind18 = skillDefinitions.Get(51180, 1)!;
        var classifiedKind2 = CandidatePlayerSkillControlClassification.Resolve(kind2);
        Require(kind2.Kind == 2 && classifiedKind2 is { Kind: CandidateSpellControlKind.Magic }
            && !string.IsNullOrWhiteSpace(classifiedKind2.Provenance)
            && kind18.Kind == 18 && CandidatePlayerSkillControlClassification.Resolve(kind18) is null
            && CandidatePlayerSkillControlClassification.Resolve(kind2 with { RawFields = [] }) is null,
            "Current kind2 candidate classification used the flags/element column or guessed the current kind18 extension.");
        CandidateCombatEffectRuntime Runtime(Fixture fixture, bool wrongTargetBaseline = false)
        {
            var runtime = new CandidateCombatEffectRuntime(programs.Get, (_, _, _) => null, _ => 0, (_, _, _) => null,
                (_, _, _, _) => new(true, true, "qualified alive ordinary fixture control command"));
            runtime.RegisterOwner(new(fixture.Player.ActorId, fixture.Player.Token), SceneKnownEnchantState.KnownEmpty,
                CandidateEffectControlSnapshot.KnownEmpty);
            runtime.RegisterOwner(new(fixture.Target.Actor.ActorId, fixture.Target.Incarnation), SceneKnownEnchantState.KnownEmpty,
                wrongTargetBaseline ? new(true, new Dictionary<CandidateEffectControl, short> { [CandidateEffectControl.NoMagic] = 1 },
                    "deliberately stale target control baseline") : CandidateEffectControlSnapshot.KnownEmpty);
            return runtime;
        }
        var f = new Fixture();
        var own = new CombatEffectEntity(f.Player.ActorId, f.Player.Token);
        var victim = new CombatEffectEntity(f.Target.Actor.ActorId, f.Target.Incarnation);
        var runtime = Runtime(f);
        f.Profile = f.Profile with { ControlQualification = classifiedKind2 };
        var calls = 0;
        Require(f.Begin(() => { calls++; return new(true); }, out _) is null, "Magic control fixture could not begin.");
        Require(f.World.TryCommitCombatEffectState(runtime.PrepareBatch([new(43713, victim, own, 1, 1, 10)], TimeSpan.Zero))
            && f.World.TryReadCombatControls(own, out var state) && state!.Counts[CandidateEffectControl.NoMagic] == 1,
            "Committed control state did not reach its exact scene owner.");
        f.Clock.Advance(TimeSpan.FromMilliseconds(200));
        Require(f.World.DispatchPlayerTargetSkills() == 0 && f.Hp == 1000
            && f.World.ReadPlayerTargetSkillFaults().Single().Reason == "skill-interrupted-by-control-effect"
            && f.Begin(() => { calls++; return new(true); }, out _) == ScenePlayerTargetSkillError.SourceControlled && calls == 1,
            "NoMagic did not interrupt pending cuts or refused new casts after consuming their resources.");
        f.Clock.Advance(TimeSpan.FromMilliseconds(800));
        f.World.Snapshot();
        Require(runtime.Snapshot(own).Count == 0 && f.World.ReadCombatEffectFaults().Count == 0
            && f.Begin(() => { calls++; return new(true); }, out _) is null && calls == 2,
            "Control expiry did not restore casting at the native cooldown equality.");
        foreach (var classification in new CandidateSpellControlKind?[] { null, CandidateSpellControlKind.Kungfu })
        {
            var classified = new Fixture();
            var graph = Runtime(classified);
            var player = new CombatEffectEntity(classified.Player.ActorId, classified.Player.Token);
            var target = new CombatEffectEntity(classified.Target.Actor.ActorId, classified.Target.Incarnation);
            Require(classified.World.TryCommitCombatEffectState(graph.PrepareBatch([new(43713, target, player, 1, 1, 10)], TimeSpan.Zero)),
                "Classified control grant failed.");
            classified.Profile = classified.Profile with { ControlQualification = classification is { } kind
                ? new(kind, "explicit kungfu fixture") : null };
            var result = classified.Begin(() => new(true), out _);
            Require(classification is null ? result == ScenePlayerTargetSkillError.SourceControlled : result is null,
                "Unknown cast classification was guessed, or NoMagic blocked an explicitly distinct Kungfu cast.");
        }
        foreach (var ordered in new[] { false, true })
        {
            var mismatch = new Fixture();
            var graph = Runtime(mismatch, true);
            var player = new CombatEffectEntity(mismatch.Player.ActorId, mismatch.Player.Token);
            var target = new CombatEffectEntity(mismatch.Target.Actor.ActorId, mismatch.Target.Incarnation);
            IReadOnlyList<CandidateCombatEffectApplication> Roots() => [new(43713, player, target, 1, 1, 10)];
            mismatch.Profile = mismatch.Profile with
            {
                Definition = mismatch.Profile.Definition with { EnchantId = 43713, EffectIds = [43713] },
                EffectKeys = [true, false],
                Effects = ordered ? null : new(contexts => graph.PrepareBatch(Roots(), contexts[0].At), "qualified stale control fixture"),
                OrderedEffects = ordered ? new(graph, (context, _) => new(context.Profile.Attacker, TargetAttributes, EmptyElements),
                    (_, _) => Roots(), "qualified ordered stale control fixture") : null
            };
            Require(mismatch.Begin(() => new(true), out _) is null, "Stale control fixture did not reserve.");
            mismatch.Clock.Advance(TimeSpan.FromMilliseconds(200));
            Require(mismatch.World.DispatchPlayerTargetSkills() == 0 && mismatch.Hp == 1000 && graph.Snapshot(target).Count == 0
                && mismatch.World.ReadPlayerTargetSkillFaults().Single().Reason == "skill-effect-control-owner-state-mismatch",
                "Stale control counts in a regular/ordered cut published HP or effects.");
        }
        var replaced = new Fixture();
        var oldGraph = Runtime(replaced);
        var old = new CombatEffectEntity(replaced.Player.ActorId, replaced.Player.Token);
        var oldTarget = new CombatEffectEntity(replaced.Target.Actor.ActorId, replaced.Target.Incarnation);
        var stale = oldGraph.PrepareBatch([new(43713, oldTarget, old, 1, 1, 10)], TimeSpan.Zero);
        replaced.World.RegisterPlayer(1, 1, new(0, 0), 351, 351, offensiveCache: replaced.Profile.SourceCache);
        Require(!replaced.World.TryCommitCombatEffectState(stale) && oldGraph.Snapshot(old).Count == 0,
            "A replacement login inherited an old incarnation's control proposal.");
        var inactive = new Fixture();
        var inactiveGraph = Runtime(inactive);
        var inactivePlayer = new CombatEffectEntity(inactive.Player.ActorId, inactive.Player.Token);
        var inactiveTarget = new CombatEffectEntity(inactive.Target.Actor.ActorId, inactive.Target.Incarnation);
        Require(inactive.World.TryCommitCombatEffectState(inactiveGraph.PrepareBatch([new(11237, inactiveTarget, inactivePlayer, 1, 1, 1)], TimeSpan.Zero)),
            "Inactive movement/cast control grant failed.");
        var unchangedClockProposal = inactiveGraph.PrepareBatch([new(10017, inactivePlayer, inactiveTarget, 1, 1, 50)], TimeSpan.Zero);
        inactive.World.Snapshot();
        Require(unchangedClockProposal.CanCommit && inactive.World.TryCommitCombatEffectState(unchangedClockProposal),
            "A non-due scene tick invalidated an already prepared graph with an empty runtime commit.");
        inactive.Clock.Advance(TimeSpan.FromMilliseconds(100));
        inactive.World.Snapshot();
        Require(inactiveGraph.Snapshot(inactivePlayer).Count == 0 && inactive.World.MovePlayer(inactive.Player, new(1, 0))
            && inactive.World.ReadCombatEffectFaults().Count == 0,
            "Snapshot-only ticks failed to expire a completed/no-cast control or restore movement.");
        var bound = new Fixture();
        var boundGraph = Runtime(bound);
        var boundPlayer = new CombatEffectEntity(bound.Player.ActorId, bound.Player.Token);
        var boundTarget = new CombatEffectEntity(bound.Target.Actor.ActorId, bound.Target.Incarnation);
        Require(bound.World.TryCommitCombatEffectState(boundGraph.PrepareBatch([new(11237, boundTarget, boundPlayer, 1, 1, 10)], TimeSpan.Zero)),
            "Scene-bound mutation fixture grant failed.");
        var prepared = boundGraph.PrepareRemoval(boundPlayer, [11237]);
        foreach (Action mutate in new Action[]
        {
            () => boundGraph.Apply(10017, boundPlayer, boundTarget, 1, 1, 10, TimeSpan.Zero),
            () => boundGraph.ApplyBatch([new(10017, boundPlayer, boundTarget, 1, 1, 10)], TimeSpan.Zero),
            () => boundGraph.Advance(TimeSpan.FromSeconds(2)),
            () => boundGraph.RemoveIds(boundPlayer, [11237]),
            () => boundGraph.RemoveOwner(boundPlayer),
            () => boundGraph.RegisterOwner(new(999, Guid.NewGuid()), SceneKnownEnchantState.KnownEmpty),
            () => boundGraph.UpdateKnownExternal(boundPlayer, SceneKnownEnchantState.KnownEmpty),
            () => boundGraph.UpdateExternalControls(boundPlayer, CandidateEffectControlSnapshot.KnownEmpty)
        })
        {
            var refused = false;
            try { mutate(); }
            catch (InvalidOperationException) { refused = true; }
            Require(refused && prepared.CanCommit && boundGraph.Snapshot(boundPlayer).Count == 1
                && !bound.World.MovePlayer(bound.Player, new(1, 0)),
                "A direct bound-runtime mutation changed effects, scene movement or the detached proposal revision.");
        }
        var callbackCalls = 0;
        Require(!prepared.TryCommit(() => callbackCalls++) && callbackCalls == 0 && prepared.CanCommit,
            "Public proposal publication bypassed its bound scene or consumed the proposal on refusal.");
        var invalidRemoval = boundGraph.PrepareRemoval(new(boundPlayer.ActorId, Guid.NewGuid()), [11237]);
        Require(!invalidRemoval.CanCommit && !bound.World.TryCommitCombatEffectState(invalidRemoval),
            "A replacement incarnation removed an old owner's controls.");
        var staleGrant = boundGraph.PrepareBatch([new(10017, boundPlayer, boundTarget, 1, 1, 10)], TimeSpan.Zero);
        Require(bound.World.TryCommitCombatEffectState(prepared) && !staleGrant.CanCommit
            && boundGraph.Snapshot(boundPlayer).Count == 0 && boundGraph.KnownState(boundPlayer).Stacks.Count == 0
            && bound.World.TryReadCombatControls(boundPlayer, out var released)
            && released!.Counts.GetValueOrDefault(CandidateEffectControl.NoMove) == 0
            && bound.World.MovePlayer(bound.Player, new(1, 0)),
            "Detached removal did not atomically settle marker/counter/movement and invalidate older graphs.");
        var grantAfterRemoval = boundGraph.PrepareBatch([new(11237, boundTarget, boundPlayer, 1, 1, 1)], TimeSpan.Zero);
        Require(!grantAfterRemoval.TryCommit(() => callbackCalls++) && callbackCalls == 0
            && bound.World.TryCommitCombatEffectState(grantAfterRemoval),
            "Removing the last effect reopened direct publication or prevented the next scene grant.");
        bound.Clock.Advance(TimeSpan.FromMilliseconds(100));
        bound.World.Snapshot();
        Require(boundGraph.Snapshot(boundPlayer).Count == 0 && bound.World.ReadCombatEffectFaults().Count == 0
            && bound.World.MovePlayer(bound.Player, new(2, 0)),
            "Bound publication protection blocked natural expiry or left movement controlled.");
        var beforeLeave = boundGraph.PrepareBatch([], TimeSpan.FromMilliseconds(100));
        Require(bound.World.UnregisterPlayer(bound.Player), "Bound player fixture could not leave.");
        bound.World.Snapshot();
        Require(!beforeLeave.CanCommit && !bound.World.TryCommitCombatEffectState(beforeLeave)
            && bound.World.ReadCombatEffectFaults().Count == 0
            && bound.World.TryCommitCombatEffectState(boundGraph.PrepareRemoval(boundTarget, [10017])),
            "Scene-authorized owner pruning failed, left an old proposal valid or discarded another live owner.");
        VerifySharedEffectOwnerRegistration(programs);
    }

    private static void VerifySharedEffectOwnerRegistration(ClientCombatEffectProgramCatalog programs)
    {
        var f = new Fixture();
        var player = new CombatEffectEntity(f.Player.ActorId, f.Player.Token);
        var target = new CombatEffectEntity(f.Target.Actor.ActorId, f.Target.Incarnation);
        var second = f.World.RegisterPlayer(2, 2, new(0, 1), 100, 100);
        var secondPlayer = new CombatEffectEntity(second.ActorId, second.Token);
        CandidateCombatEffectRuntime NewRuntime() => new(programs.Get, (_, _, _) => null, _ => 0, (_, _, _) => null,
            (_, _, _, _) => new(true, true, "qualified shared scene registration fixture"));
        var mismatch = new Fixture();
        var mismatched = NewRuntime();
        var mismatchOwner = new CombatEffectEntity(mismatch.Player.ActorId, mismatch.Player.Token);
        mismatched.RegisterOwner(mismatchOwner, new(true, new Dictionary<uint, ushort> { [120834] = 1 }),
            CandidateEffectControlSnapshot.KnownEmpty);
        Require(!mismatch.World.TryCommitCombatEffectState(mismatched.PrepareBatch([], TimeSpan.Zero))
            && mismatch.World.TryReadCombatEnchantState(mismatchOwner, out var unchanged) && unchanged!.Stacks.Count == 0,
            "Binding silently imported a foreign marker baseline that was absent from the scene.");
        var legacy = new Fixture();
        var legacyOwner = new CombatEffectEntity(legacy.Player.ActorId, legacy.Player.Token);
        var legacyGraph = NewRuntime();
        legacyGraph.RegisterOwner(legacyOwner, SceneKnownEnchantState.KnownEmpty);
        Require(legacy.World.TryCommitCombatEffectState(legacyGraph.PrepareBatch([], TimeSpan.Zero))
            && !legacyGraph.ControlState(legacyOwner).IsComplete
            && legacy.World.TryCommitCombatEffectState(legacyGraph.PrepareExternalStateUpdate(legacyOwner,
                SceneKnownEnchantState.KnownEmpty, CandidateEffectControlSnapshot.KnownEmpty))
            && legacyGraph.ControlState(legacyOwner).IsComplete,
            "A previously unknown zero-valued control baseline could not acquire a later qualified external source.");
        var graph = NewRuntime();
        var oldEmpty = graph.PrepareBatch([], TimeSpan.Zero);
        Require(!f.World.TryEnsureCombatEffectOwners(graph, [player, new(target.ActorId, Guid.NewGuid())])
            && oldEmpty.CanCommit && oldEmpty.ProposedKnownStates.Count == 0,
            "Invalid participant registration leaked its earlier valid owner or invalidated the live graph.");
        Require(f.World.TryEnsureCombatEffectOwners(graph, [player, target, player])
            && !oldEmpty.CanCommit && graph.ControlState(player).IsComplete
            && graph.KnownState(target).IsComplete,
            "Scene registration did not capture exact participant baselines, deduplicate input or bind the graph.");
        Require(f.World.TryCommitCombatEffectState(graph.PrepareBatch([new(11237, target, player, 1, 1, 10)], TimeSpan.Zero)),
            "Registered participant could not receive its control effect.");
        var external = new Dictionary<uint, ushort> { [120834] = 2 };
        var externalControls = new Dictionary<CandidateEffectControl, short> { [CandidateEffectControl.NoMove] = 1 };
        var update = graph.PrepareExternalStateUpdate(player, new(true, external),
            new(true, externalControls, "qualified independent external control source"));
        external.Clear();
        externalControls.Clear();
        Require(f.World.TryCommitCombatEffectState(update) && graph.Snapshot(player).Count == 1
            && graph.ControlState(player).Counts[CandidateEffectControl.NoMove] == 2
            && f.World.TryReadCombatEnchantState(player, out var known) && known!.Stacks[120834] == 2,
            "External state update failed to freeze inputs or overwrote the existing runtime contribution/marker state.");
        var overflow = graph.PrepareExternalStateUpdate(player, SceneKnownEnchantState.KnownEmpty,
            new(true, new Dictionary<CandidateEffectControl, short> { [CandidateEffectControl.NoMove] = short.MaxValue }, "overflow fixture"));
        Require(!overflow.CanCommit && overflow.Result.Reason == "effect-control-counter-domain-unavailable"
            && graph.ControlState(player).Counts[CandidateEffectControl.NoMove] == 2,
            "An overflowing external control update published partial state.");
        Require(f.World.TryCommitCombatEffectState(graph.PrepareRemoval(player, [11237]))
            && graph.ControlState(player).Counts[CandidateEffectControl.NoMove] == 1
            && !f.World.MovePlayer(f.Player, new(1, 0)),
            "Removing the runtime control released its independent external control source.");
        Require(f.World.TryCommitCombatEffectState(graph.PrepareExternalStateUpdate(player,
                SceneKnownEnchantState.KnownEmpty, CandidateEffectControlSnapshot.KnownEmpty))
            && f.World.MovePlayer(f.Player, new(1, 0))
            && f.World.TryReadCombatEnchantState(player, out known) && known!.Stacks.Count == 0,
            "Replacing the external source did not publish marker deletion and movement restoration together.");
        var stale = graph.PrepareBatch([], TimeSpan.Zero);
        Require(f.World.TryEnsureCombatEffectOwners(graph, [secondPlayer]) && !stale.CanCommit
            && f.World.TryCommitCombatEffectState(graph.PrepareBatch([
                new(43713, player, target, 1, 1, 1), new(43719, secondPlayer, target, 1, 1, 10)], TimeSpan.Zero))
            && graph.Snapshot(target).Count == 2 && graph.ControlState(target).Counts[CandidateEffectControl.NoMagic] == 2,
            "A participant added after binding could not share the target's independent caster contribution ledgers.");
        var beforeEnsure = graph.PrepareBatch([], TimeSpan.Zero);
        Require(f.World.TryEnsureCombatEffectOwners(graph, [secondPlayer, target, player]) && beforeEnsure.CanCommit,
            "An idempotent participant check invalidated an already prepared effect graph.");
        var competing = NewRuntime();
        Require(!f.World.TryEnsureCombatEffectOwners(competing, [secondPlayer, target])
            && competing.PrepareBatch([], TimeSpan.Zero).ProposedKnownStates.Count == 0,
            "A competing runtime split one scene target into a second effect owner.");
        f.Clock.Advance(TimeSpan.FromMilliseconds(100));
        f.World.Snapshot();
        Require(graph.Snapshot(target).Count == 1 && graph.ControlState(target).Counts[CandidateEffectControl.NoMagic] == 1,
            "Shared target expiry lost its other caster's contribution.");
        Require(f.World.TryCommitCombatEffectState(graph.PrepareExternalStateUpdate(player,
                new(false, new Dictionary<uint, ushort>()), CandidateEffectControlSnapshot.Unknown))
            && f.World.TryReadCombatEnchantState(player, out known) && !known!.IsComplete
            && f.Begin(() => throw new Exception("Unknown external controls consumed resources."), out _) == ScenePlayerTargetSkillError.SourceControlled,
            "An unknown external baseline was upgraded to an authoritative empty source or failed to block casting.");
        Require(f.World.TryCommitCombatEffectState(graph.PrepareExternalStateUpdate(player,
                SceneKnownEnchantState.KnownEmpty, CandidateEffectControlSnapshot.KnownEmpty))
            && f.Begin(() => new(true), out _) is null,
            "A newly qualified external baseline could not restore the previously unknown control source.");
    }
}
