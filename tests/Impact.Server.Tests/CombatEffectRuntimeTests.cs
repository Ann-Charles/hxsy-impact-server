using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;

public static class CombatEffectRuntimeTests
{
    public static Task Run()
    {
        var path = Path.Combine("work", "runtime", "sqlite", "impact_client_18_0_1_58.db");
        if (!File.Exists(path)) return Task.CompletedTask;
        var resources = new ClientResourceCatalog(path,
            "21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2",
            "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388");
        var programs = new ClientCombatEffectProgramCatalog(new(resources), new(resources));
        CannonWithoutPassive(programs);
        CannonWithPassive(programs);
        RejectedDescendantIsAtomic(programs);
        NativePhaseAndCapturedContribution(programs);
        WholeSpellVectorIsAtomic(programs);
        LiveExternalStateIsExplicit(programs);
        PreparedBatchCommitsAfterHp(programs);
        OrderedExecution(programs);
        CombatEffectShieldTests.Run(programs);
        CombatEffectMultiStrokeTests.Run(programs);
        CombatEffectBloodEnergyTests.Run(programs, resources);
        BookVoidResourceTests.Run(programs, resources);
        SpellRootProbability(programs, resources);
        DirectAndPastDueCommands(programs);
        NativeZeroLevelChild(programs);
        NextOtherMacro(programs);
        CombatEffectControlTests.Run(programs);
        return CombatEffectAttributeOverrideTests.Run();
    }

    private static readonly CombatEffectEntity Player = new(100, Guid.NewGuid());

    private static void NextOtherMacro(ClientCombatEffectProgramCatalog programs)
    {
        foreach (var effect in new uint[] { 111316, 111317 })
        {
            var actual = programs.Get(effect).Program!;
            Require(actual.Gaps.Count == 0 && actual.Once.OfType<CandidateEffectChildCommand>().Single()
                is { SwapParticipants: true, ForceZeroLevel: false, DurationTenths: 36000 }, "Current1081 mapping differs.");
            // Isolate the actual effect macro from its separately gated event
            // generator. This proves routing/lifetime, not those item scenes.
            var isolated = actual with { Once = actual.Once.Where(c => c is not CandidateEffectSceneEventCommand).ToArray() };
            var runtime = new CandidateCombatEffectRuntime(id => id == effect ? new(isolated, null) : programs.Get(id),
                (_, _, _) => null, _ => 0);
            runtime.RegisterOwner(Player, SceneKnownEnchantState.KnownEmpty);
            runtime.RegisterOwner(Monster, SceneKnownEnchantState.KnownEmpty);
            Require(runtime.Apply(effect, Player, Monster, 7, 1, -1, TimeSpan.Zero).Accepted, "1081 direct execution failed.");
            var child = runtime.Snapshot(Player).Single();
            Require(child.Caster == Monster && child.Level == 7 && child.Stack == 1
                && child.ExpiresAt == TimeSpan.FromSeconds(3600) && runtime.Snapshot(Monster).Count == 0,
                "1081 lost exchanged participants, level or independent child lifetime.");
            Require(runtime.Advance(TimeSpan.FromSeconds(3600)).Accepted && runtime.Snapshot(Player).Count == 0,
                "1081 child failed common expiry.");
        }
    }

    private static void NativeZeroLevelChild(ClientCombatEffectProgramCatalog programs)
    {
        // This actual current row preserves1082 p5=1 even though its other
        // commands still need consumers. The executable fixture below varies
        // only the mapped switch/route on the already supported ice graph.
        Require(programs.Get(51503).Program!.Once.OfType<CandidateEffectChildCommand>()
            .Any(command => command.ForceZeroLevel), "Current1082 p5=1 did not select literal zero.");
        var original = programs.Get(120678).Program!;
        var inherited = original.Once.OfType<CandidateEffectChildCommand>().Single(command => !command.RandomChoice);
        foreach (var swap in new[] { false, true })
        foreach (var forceZero in new[] { false, true })
        {
            var raw = original.Definition.RawFields.ToArray();
            raw[13] = swap ? "1" : "0";
            raw[14] = forceZero ? "1" : "0";
            var fixture = original with
            {
                Definition = original.Definition with { RawFields = Array.AsReadOnly(raw) },
                Once = original.Once.Select(command => command == inherited
                    ? inherited with { SwapParticipants = swap, ForceZeroLevel = forceZero } : command).ToArray()
            };
            var legacyResolverCalled = false;
            var runtime = new CandidateCombatEffectRuntime(id => id == 120678 ? new(fixture, null) : programs.Get(id),
                (_, _, _) => null, _ => 0, (_, _, _) => { legacyResolverCalled = true; return null; });
            runtime.RegisterOwner(Player, SceneKnownEnchantState.KnownEmpty);
            runtime.RegisterOwner(Monster, SceneKnownEnchantState.KnownEmpty);
            var childTarget = swap ? Player : Monster;
            var childCaster = swap ? Monster : Player;
            Require(runtime.Apply(120678, Player, Monster, 7, 1, 10, TimeSpan.Zero).Accepted,
                "Zero-level child was refused for an unavailable definition-level owner.");
            var child = runtime.Snapshot(childTarget).Single(effect => effect.Definition.EffectId == 120679);
            Require(child.Level == (forceZero ? 0 : 7) && child.Caster == childCaster
                && runtime.Snapshot(Monster).Single(effect => effect.Definition.EffectId == 120678).Level == 7
                && !legacyResolverCalled, "1082 zero/inherited level or full participant routing changed.");
            Require(runtime.RemoveIds(Monster, [120678]).Accepted, "Fixture parent removal failed.");
            Require(runtime.Apply(120679, childCaster, childTarget, 9, 1, 100, TimeSpan.Zero).Accepted,
                "Higher-level existing child fixture failed.");
            var before = runtime.Snapshot(childTarget).Single();
            Require(runtime.Apply(120678, Player, Monster, 7, 1, 10, TimeSpan.FromMilliseconds(100)).Accepted,
                "Child-level refusal incorrectly failed its parent.");
            var after = runtime.Snapshot(childTarget).Single(effect => effect.Definition.EffectId == 120679);
            Require(forceZero ? after.Level == 0 && after.InstanceId == before.InstanceId : after == before,
                "Literal zero lost its level-admission bypass, or inherited lower level replaced an existing child.");
            Require(!legacyResolverCalled, "A refresh invoked the obsolete definition-level resolver.");
            if (forceZero)
            {
                Require(runtime.RemoveIds(Monster, [120678]).Accepted
                    && runtime.RemoveIds(childTarget, [120679]).Accepted
                    && runtime.Apply(120678, Player, Monster, 7, 1, -1, TimeSpan.FromMilliseconds(200)).Accepted,
                    "Direct zero-level child execution failed.");
                Require(runtime.Snapshot(Monster).All(effect => effect.Definition.EffectId != 120678)
                    && runtime.Snapshot(childTarget).Single().Level == 0 && !legacyResolverCalled,
                    "Direct branch installed its parent or replaced literal zero with a definition level.");
            }
        }
        // New consumers do not need to supply the removed semantic dependency.
        _ = new CandidateCombatEffectRuntime(programs.Get, (_, _, _) => null, _ => 0);
    }
    private static void SpellRootProbability(ClientCombatEffectProgramCatalog programs, ClientResourceCatalog resources)
    {
        var fields = new CurrentSpellRootEffectFields(100, 50, "current mapped root fields fixture");
        Require(CandidateSpellRootDuration.Resolve(fields, new(2, 3, "qualified additions")) == 55
            && CandidateSpellRootDuration.Resolve(fields with { DurationBits = unchecked((uint)-2) }, new(0, 0, "known empty")) == -2
            && CandidateSpellRootDuration.Resolve(fields with { DurationBits = int.MaxValue }, new(1, 0, "overflow fixture")) == int.MinValue
            && (fields with { ProbabilityByte = 200 }).CandidateProbabilityPercent == -56,
            "Native DWORD additions, duration sentinel or signed probability byte were clamped.");
        try { CandidateSpellRootDuration.Resolve(fields, new(null, 0, "unknown spell duration owner")); throw new Exception("Unknown adjustment defaulted to zero."); }
        catch (InvalidDataException) { }
        var spell = new ClientTargetedSkillCatalog(resources).Get(52333, 1)! with { EffectIds = [120675, 0, 120675] };
        var gates = new Dictionary<uint, CandidateSpellRootEffectEligibility> { [120675] = new(true, true, "qualified fixture immunity and target") };
        var roots = CandidatePlayerSpellEffectRoots.Create(spell, Player, Monster, 7, new(2, 3, "known additions"), gates);
        Require(roots.Count == 2 && roots.All(root => root is { EffectId: 120675, Level: 7, StackDelta: 1, DurationTenths: 50 }
            && root.Caster == Player && root.Target == Monster && root.RootAdmission!.ProbabilityPercent == 100
            && root.RootAdmission.DurationModifiers is { SpellAdditionTenths: 2, GroupAdditionTenths: 3 }),
            "Canonical roots lost order, duplicate IDs, sentinel filtering or qualified level/duration.");
        try { CandidatePlayerSpellEffectRoots.Create(spell, Player, Monster, 7, new(0, 0, "known zero"), new Dictionary<uint, CandidateSpellRootEffectEligibility>());
            throw new Exception("Unknown root immunity defaulted to eligible."); }
        catch (InvalidDataException) { }
        foreach (var test in new (bool Before, bool After, sbyte Rate, int Roll, bool Accept, int Count)[] { (false, true, 100, 0, false, 0),
            (true, false, (sbyte)100, 99, false, 1), (true, true, (sbyte)50, 50, false, 1),
            (true, true, (sbyte)50, 49, true, 2), (true, true, (sbyte)0, 0, false, 1),
            (true, true, (sbyte)-56, 0, false, 1) })
        {
            var draws = new List<int>();
            var runtime = new CandidateCombatEffectRuntime(programs.Get, (_, _, _) => null,
                bound => { draws.Add(bound); return bound == 100 ? test.Roll : 0; }, (_, _, _) => null);
            runtime.RegisterOwner(Player, SceneKnownEnchantState.KnownEmpty);
            runtime.RegisterOwner(Monster, SceneKnownEnchantState.KnownEmpty);
            var root = new CandidateCombatEffectApplication(120675, Player, Monster, 7, 1, 50)
            { RootAdmission = new(new(test.Before, test.After, "complete fixture admission"), test.Rate, fields.Provenance)
                { DurationModifiers = new(2, 3, "qualified owner additions") } };
            var result = runtime.ApplyBatch([root], TimeSpan.Zero);
            Require(result.Accepted && result.Outcomes.Single().Accepted == test.Accept && draws.Count == test.Count
                && (draws.Count == 0 || draws[0] == 100) && runtime.Snapshot(Monster).Count == (test.Accept ? 1 : 0),
                "Root admission/strict probability boundary changed its native RNG phase.");
            if (test.Accept) Require(runtime.Snapshot(Monster).Single() is { Level: 7, Stack: 1 }
                && runtime.Snapshot(Monster).Single().ExpiresAt == TimeSpan.FromMilliseconds(5500),
                "Root application lost master level, stack1 or adjusted duration.");
        }
        var direct = Runtime(programs, SceneKnownEnchantState.KnownEmpty);
        var immediate = direct.ApplyBatch([new(120675, Player, Monster, 1, 1, -1)
        { RootAdmission = new(new(true, true, "qualified fixture"), 100, fields.Provenance) }], TimeSpan.Zero);
        Require(immediate.Accepted && immediate.Outcomes.Single().Accepted && immediate.Transitions.Count == 0
            && direct.Snapshot(Monster).Count == 0
            && direct.ElementState(Monster).Get(CandidateEffectElementField.ReceivedSpellRate, 4) == 0,
            "Direct root skipped its commands or installed a Start/clock instance.");
        foreach (var chance in new sbyte[] { 0, 100 })
        {
            var unknownDuration = Runtime(programs, SceneKnownEnchantState.KnownEmpty);
            var result = unknownDuration.ApplyBatch([new(120675, Player, Monster, 1, 1, 50)
            { RootAdmission = new(new(true, true, "qualified fixture"), chance, fields.Provenance)
                { DurationModifiers = new(null, 0, "unknown per-spell duration owner") } }], TimeSpan.Zero);
            Require(chance == 0 ? result.Accepted && !result.Outcomes.Single().Accepted
                : !result.Accepted && result.Reason == "spell-root-duration-owner-unavailable",
                "Duration was read before probability or an unknown duration was treated as known zero.");
            Require(unknownDuration.Snapshot(Monster).Count == 0, "Unknown/refused duration registered an instance.");
        }
    }
    private static void DirectAndPastDueCommands(ClientCombatEffectProgramCatalog programs)
    {
        var draws = new List<int>();
        var runtime = Runtime(programs, SceneKnownEnchantState.KnownEmpty, draws);
        var immediate = runtime.Apply(120678, Player, Monster, 7, 1, -1, TimeSpan.Zero);
        Require(immediate.Accepted && immediate.Transitions.All(t => t.Change.Before.Definition.EffectId != 120678)
            && runtime.Snapshot(Monster).Count == 0 && runtime.Snapshot(Player).Single() is { Level: 7, Stack: 1 }
            && runtime.Snapshot(Player).Single().Definition.EffectId == 120679
            && runtime.ElementState(Player).Get(CandidateEffectElementField.SelfSpellRate, 4) == 3
            && draws.SequenceEqual(new[] { 100, 100, 1 }),
            "Direct parent did not execute Once children in order without registering itself.");
        var before = runtime.Snapshot(Player).Single();
        Require(runtime.Apply(120679, Monster, Player, 1, 1, -1, TimeSpan.FromSeconds(1)).Accepted
            && runtime.Snapshot(Player).Single() == before
            && runtime.ElementState(Player).Get(CandidateEffectElementField.SelfSpellRate, 4) == 3,
            "Direct same-ID execution used repeat/level admission, refreshed the clock or duplicated Start contributions.");
        runtime.Apply(120834, Player, Monster, 1, 1, 50, TimeSpan.FromSeconds(1));
        var removed = runtime.Apply(120702, Player, Monster, 1, 1, -1, TimeSpan.FromSeconds(1));
        Require(removed.Accepted && removed.Transitions.Single().Change is { Kind: CandidateEffectChangeKind.Removed }
            && runtime.Snapshot(Monster).Count == 0, "Direct removal failed or registered its marker parent.");
        var eventOnly = programs.Get(10044).Program!;
        Require(eventOnly.Definition.EventMacroSlots.Count != 0 && eventOnly.Gaps.Count != 0
            && eventOnly.DirectGaps is { Count: 0 }, "Compiler lost the distinction between ordinary and event commands.");
        Require(runtime.Apply(10044, Player, Monster, 1, 1, -1, TimeSpan.FromSeconds(1)).Accepted
            && !runtime.Apply(10044, Player, Monster, 1, 1, 50, TimeSpan.FromSeconds(1)).Accepted
            && runtime.Snapshot(Monster).Count == 0, "Direct execution registered events or ordinary registration ignored its event gap.");
        Require(!runtime.Apply(120683, Player, Monster, 1, 1, -1, TimeSpan.FromSeconds(1)).Accepted,
            "Direct execution silently discarded an unknown ordinary command.");
        var negativeChildren = programs.Get(122667).Program!;
        Require(negativeChildren.Gaps.Count == 0 && negativeChildren.Once.OfType<CandidateEffectChildCommand>()
            .Select(c => c.DurationTenths).SequenceEqual(new[] { -3, -3 }),
            "Current macro durations were replaced by defaults or rejected before their conditions could suppress them.");
        Require(runtime.Apply(122667, Player, Monster, 1, 1, -1, TimeSpan.FromSeconds(1)).Accepted
            && runtime.Snapshot(Monster).Count == 0,
            "Known-false child conditions did not suppress unsupported descendants of the canonical -3 graph.");
        var unknown = Runtime(programs, new(false, new Dictionary<uint, ushort>()));
        Require(!unknown.Apply(120675, Player, Monster, 1, 1, -1, TimeSpan.Zero).Accepted
            && unknown.Snapshot(Monster).Count == 0, "Direct execution treated an unknown condition as a known absence.");
        var aborted = Runtime(programs, SceneKnownEnchantState.KnownEmpty);
        var rejected = aborted.PrepareBatch([new(120678, Player, Monster, 1, 1, -1),
            new(120683, Player, Monster, 1, 1, -1)], TimeSpan.Zero);
        Require(!rejected.CanCommit && !rejected.TryCommit(() => throw new Exception("Rejected graph committed HP."))
            && aborted.Snapshot(Player).Count == 0 && aborted.Snapshot(Monster).Count == 0,
            "A later unknown direct command published an earlier child graph.");
        foreach (var duration in new[] { -3, 0 })
        {
            var pastDue = Runtime(programs, SceneKnownEnchantState.KnownEmpty);
            var now = TimeSpan.FromSeconds(1);
            var proposal = pastDue.PrepareBatch([new(120675, Player, Monster, 1, 1, duration),
                new(120834, Player, Monster, 1, 1, duration)], now);
            Require(proposal.CanCommit && pastDue.Snapshot(Monster).Count == 0
                && proposal.TryCommit(() => Require(pastDue.Snapshot(Monster).Count == 0, "Past-due effects published before HP."))
                && pastDue.Snapshot(Monster).Count == 2
                && pastDue.Snapshot(Monster).All(e => e.ExpiresAt == now + TimeSpan.FromMilliseconds(duration * 100))
                && pastDue.ElementState(Monster).Get(CandidateEffectElementField.ReceivedSpellRate, 4) == 3,
                "Newly due siblings were expired inside their command graph or reinterpreted as permanent/default durations.");
            var expiry = pastDue.PrepareBatch([], now);
            Require(expiry.Result.Transitions.Count == 2 && pastDue.Snapshot(Monster).Count == 2
                && expiry.TryCommit(() => { }) && pastDue.Snapshot(Monster).Count == 0
                && pastDue.ElementState(Monster).Get(CandidateEffectElementField.ReceivedSpellRate, 4) == 0,
                "Next-dispatch expiry failed to withdraw past-due contributions transactionally.");
        }
    }
    private static void OrderedExecution(ClientCombatEffectProgramCatalog programs)
    {
        var draws = new List<int>();
        var runtime = Runtime(programs, SceneKnownEnchantState.KnownEmpty, draws);
        var execution = runtime.BeginExecution(TimeSpan.Zero);
        Require(execution.Next(10000) == 0 && execution.ApplyBatch([new(120678, Player, Monster, 1, 1, 50)]).Accepted
            && execution.ElementState(Player).Get(CandidateEffectElementField.SelfSpellRate, 4) == 3
            && execution.KnownState(Player).Stacks.ContainsKey(120679)
            && runtime.Snapshot(Player).Count == 0, "Ordered execution did not expose its detached graph.");
        execution.Next(10000);
        Require(draws.SequenceEqual(new[] { 10000, 100, 100, 1, 10000 }), "Damage and effects lost their shared random order.");
        var proposal = execution.Seal();
        Require(proposal.CanCommit && proposal.TryCommit(() => Require(runtime.Snapshot(Player).Count == 0,
            "Effects published before HP callback.")) && runtime.ElementState(Player).Get(CandidateEffectElementField.SelfSpellRate, 4) == 3,
            "Sealing did not commit the staged execution.");
        try { execution.Next(1); throw new Exception("Sealed execution remained writable."); }
        catch (InvalidOperationException) { }
        var rejected = runtime.BeginExecution(TimeSpan.Zero);
        Require(rejected.ApplyBatch([new(120675, Player, Monster, 1, 1, 50)]).Accepted
            && !rejected.ApplyBatch([new(uint.MaxValue, Player, Monster, 1, 1, 50)]).Accepted,
            "Unknown later root was accepted.");
        var invalid = rejected.Seal();
        Require(!invalid.CanCommit && !invalid.TryCommit(() => throw new Exception("Rejected graph called HP."))
            && runtime.Snapshot(Monster).Count == 1, "A failed graph published earlier staged roots.");
        var stale = runtime.BeginExecution(TimeSpan.Zero);
        runtime.UpdateKnownExternal(Player, SceneKnownEnchantState.KnownEmpty);
        Require(!stale.Seal().CanCommit, "An external owner update did not invalidate execution.");
        var broken = runtime.BeginExecution(TimeSpan.Zero);
        IEnumerable<CandidateCombatEffectApplication> Broken()
        {
            yield return new(120675, Player, Monster, 1, 1, 50);
            throw new InvalidOperationException("fixture enumerator failed");
        }
        try { broken.ApplyBatch(Broken()); throw new Exception("Broken enumeration succeeded."); }
        catch (InvalidOperationException) { }
        Require(!broken.Seal().CanCommit && runtime.KnownState(Monster).Stacks.ContainsKey(120678)
            && !runtime.KnownState(Monster).Stacks.ContainsKey(120675), "A throwing enumerator left a committable partial graph.");
        var reentrant = runtime.BeginExecution(TimeSpan.Zero);
        IEnumerable<CandidateCombatEffectApplication> Reentrant()
        {
            yield return new(120675, Player, Monster, 1, 1, 50);
            reentrant.Seal();
        }
        try { reentrant.ApplyBatch(Reentrant()); throw new Exception("A command sealed a mutable graph."); }
        catch (InvalidOperationException) { }
        Require(!reentrant.Seal().CanCommit && !runtime.KnownState(Monster).Stacks.ContainsKey(120675),
            "Reentrant sealing captured a partially executing command graph.");
    }
    private static readonly CombatEffectEntity Monster = new(0xC0000001, Guid.NewGuid());
    private static CandidateCombatEffectRuntime Runtime(ClientCombatEffectProgramCatalog catalog, SceneKnownEnchantState playerState,
        List<int>? draws = null, Func<CurrentCombatEffectDefinition, CombatEffectEntity, CombatEffectEntity, string?>? qualification = null)
    {
        var runtime = new CandidateCombatEffectRuntime(catalog.Get, qualification ?? ((definition, caster, target) => null),
            bound => { draws?.Add(bound); return 0; }, (definition, caster, target) => null);
        runtime.RegisterOwner(Player, playerState);
        runtime.RegisterOwner(Monster, SceneKnownEnchantState.KnownEmpty);
        return runtime;
    }

    private static void CannonWithoutPassive(ClientCombatEffectProgramCatalog programs)
    {
        var draws = new List<int>();
        var runtime = Runtime(programs, SceneKnownEnchantState.KnownEmpty, draws);
        var result = runtime.Apply(120675, Player, Monster, 1, 1, 50, TimeSpan.Zero);
        Require(result.Accepted && !result.Suppressed && runtime.Snapshot(Monster).Select(e => e.Definition.EffectId).SequenceEqual(new uint[] { 120675 })
            && runtime.ElementState(Monster).Get(CandidateEffectElementField.ReceivedSpellRate, 4) == 3
            && draws.SequenceEqual(new[] { 1 }), "Cannon's basic received-ice contribution or single-choice RNG was lost.");
        var refreshed = runtime.Apply(120675, Player, Monster, 1, 1, 50, TimeSpan.FromSeconds(1));
        Require(refreshed.Accepted && runtime.ElementState(Monster).Get(CandidateEffectElementField.ReceivedSpellRate, 4) == 3,
            "A max-one refresh must execute Once without duplicating Start contribution.");
        Require(runtime.Advance(TimeSpan.FromSeconds(6)).Accepted && runtime.Snapshot(Monster).Count == 0
            && runtime.ElementState(Monster).Get(CandidateEffectElementField.ReceivedSpellRate, 4) == 0,
            "Expiry must withdraw the captured contribution.");
        var arrow = runtime.Apply(120678, Player, Monster, 1, 1, 1, TimeSpan.FromSeconds(6));
        var buff = runtime.Snapshot(Player).Single();
        Require(arrow.Accepted && buff.Definition.EffectId == 120679 && buff.Caster == Monster
            && runtime.ElementState(Player).Get(CandidateEffectElementField.SelfSpellRate, 4) == 3
            && runtime.ElementState(Monster).Get(CandidateEffectElementField.SelfSpellRate, 4) == 0,
            "1082 selector1 must swap both participants, and2142 must modify its true target.");
        Require(runtime.RemoveIds(Player, new uint[] { 120679 }).Accepted
            && runtime.ElementState(Player).Get(CandidateEffectElementField.SelfSpellRate, 4) == 0,
            "Explicit removal must reverse the actual owner contribution.");
    }

    private static void CannonWithPassive(ClientCombatEffectProgramCatalog programs)
    {
        var runtime = Runtime(programs, new(true, new Dictionary<uint, ushort> { [52360] = 1 }));
        Require(runtime.Apply(120675, Player, Monster, 1, 1, 50, TimeSpan.Zero).Accepted,
            "Qualified passive branch failed.");
        Require(runtime.ElementState(Monster).Get(CandidateEffectElementField.ReceivedSpellRate, 4) == 6
            && runtime.KnownState(Monster).Stacks[120834] == 1,
            "Passive child must add its actual contribution and register freeze marker1.");
        var arrow = runtime.Apply(120678, Player, Monster, 1, 1, 1, TimeSpan.Zero);
        Require(arrow.Accepted && runtime.ElementState(Player).Get(CandidateEffectElementField.SelfSpellRate, 4) == 6
            && !runtime.KnownState(Monster).Stacks.ContainsKey(120834) && runtime.KnownState(Monster).Stacks[120702] == 1,
            "Arrow must add both qualified self rates and upgrade marker1 via actual1823 removal.");
        var marker = runtime.Snapshot(Monster).Single(e => e.Definition.EffectId == 120702);
        Require(arrow.Transitions.Any(t => t.Change.Kind == CandidateEffectChangeKind.Removed && t.Change.Before.Definition.EffectId == 120834)
            && marker.Caster == Player, "The upgrade must retain the correct origin and cleanup transition.");
        runtime.Advance(TimeSpan.FromSeconds(5));
        Require(runtime.Snapshot(Player).Count == 0 && runtime.Snapshot(Monster).Count == 0
            && runtime.ElementState(Player).Get(CandidateEffectElementField.SelfSpellRate, 4) == 0
            && runtime.ElementState(Monster).Get(CandidateEffectElementField.ReceivedSpellRate, 4) == 0,
            "The whole graph must expire without attribute drift.");
    }

    private static void RejectedDescendantIsAtomic(ClientCombatEffectProgramCatalog programs)
    {
        var runtime = Runtime(programs, new(true, new Dictionary<uint, ushort> { [52360] = 1 }),
            qualification: (definition, caster, target) => definition.EffectId == 120834 ? "fixture-marker-owner-unavailable" : null);
        var result = runtime.Apply(120675, Player, Monster, 1, 1, 50, TimeSpan.Zero);
        Require(!result.Accepted && result.Transitions.Count == 0 && runtime.Snapshot(Monster).Count == 0
            && runtime.ElementState(Monster).Get(CandidateEffectElementField.ReceivedSpellRate, 4) == 0,
            "An unqualified descendant must not leave parent effects, attributes or notifications committed.");
        var unknown = Runtime(programs, new(false, new Dictionary<uint, ushort>()));
        Require(!unknown.Apply(120675, Player, Monster, 1, 1, 50, TimeSpan.Zero).Accepted
            && unknown.Snapshot(Monster).Count == 0, "Unknown caster passive state must not become known absence.");
    }

    private static void NativePhaseAndCapturedContribution(ClientCombatEffectProgramCatalog programs)
    {
        // Controlled native phase fixtures, not alternative game definitions:
        // force the child's gate to ask whether its unregistered parent exists.
        var child = programs.Get(120676).Program! with
        {
            Conditions = new[] { new CandidateEnchantStackCondition(120675, 1, 1, true, false) }
        };
        var runtime = new CandidateCombatEffectRuntime(id => id == 120676 ? new(child, null) : programs.Get(id),
            (definition, caster, target) => null, bound => 0, (definition, caster, target) => null);
        runtime.RegisterOwner(Player, SceneKnownEnchantState.KnownEmpty);
        runtime.RegisterOwner(Monster, SceneKnownEnchantState.KnownEmpty);
        Require(runtime.Apply(120675, Player, Monster, 1, 1, 50, TimeSpan.Zero).Accepted
            && runtime.Snapshot(Monster).Count == 1
            && runtime.ElementState(Monster).Get(CandidateEffectElementField.ReceivedSpellRate, 4) == 3,
            "Once must not see its new parent registered in target indices.");

        // Exercise the proven2142 Execute/rollback asymmetry with a synthetic
        // max3 cap. Execute adds once per Start, not value*delta; cleanup must
        // withdraw the actual saved additions rather than value*final stack.
        var original = programs.Get(120679).Program!;
        var raw = original.Definition.RawFields.ToArray(); raw[40] = "3";
        var layered = original with
        {
            Definition = original.Definition with { RawMaximumStack = 3, RawFields = raw },
            Once = Array.Empty<CandidateEffectOnceCommand>()
        };
        runtime = new(id => id == 120679 ? new(layered, null) : programs.Get(id),
            (definition, caster, target) => null, bound => 0, (definition, caster, target) => null);
        runtime.RegisterOwner(Player, SceneKnownEnchantState.KnownEmpty);
        runtime.RegisterOwner(Monster, SceneKnownEnchantState.KnownEmpty);
        Require(runtime.Apply(120679, Monster, Player, 1, 2, 50, TimeSpan.Zero).Accepted
            && runtime.ElementState(Player).Get(CandidateEffectElementField.SelfSpellRate, 4) == 3,
            "2142 Execute must not multiply its value by the initial stack delta.");
        Require(runtime.Apply(120679, Monster, Player, 1, 1, 50, TimeSpan.Zero).Accepted
            && runtime.ElementState(Player).Get(CandidateEffectElementField.SelfSpellRate, 4) == 6,
            "Positive Reset must capture exactly its actual Start contribution.");
        Require(runtime.RemoveIds(Player, new uint[] { 120679 }).Accepted
            && runtime.ElementState(Player).Get(CandidateEffectElementField.SelfSpellRate, 4) == 0,
            "Captured contribution cleanup must not subtract9 from an actual addition6.");
    }

    private static CandidateCombatEffectApplication Application(uint id, int duration = 50) =>
        new(id, Player, Monster, 1, 1, duration);

    private static void WholeSpellVectorIsAtomic(ClientCombatEffectProgramCatalog programs)
    {
        var runtime = Runtime(programs, SceneKnownEnchantState.KnownEmpty);
        var failed = runtime.ApplyBatch(new[] { Application(120675), Application(120683) }, TimeSpan.Zero);
        Require(!failed.Accepted && failed.Outcomes.Count == 0 && failed.Transitions.Count == 0
            && runtime.Snapshot(Monster).Count == 0 && runtime.Snapshot(Player).Count == 0
            && runtime.ElementState(Monster).Get(CandidateEffectElementField.ReceivedSpellRate, 4) == 0,
            "An unknown later root must roll back the entire spell effect vector.");

        var batch = runtime.ApplyBatch(new[] { Application(120675), Application(120678, 1) }, TimeSpan.Zero);
        Require(batch.Accepted && batch.Outcomes.Count == 2 && batch.Outcomes.All(o => o.Accepted)
            && batch.Outcomes.Select(o => o.Application.EffectId).SequenceEqual(new uint[] { 120675, 120678 })
            && runtime.ElementState(Monster).Get(CandidateEffectElementField.ReceivedSpellRate, 4) == 3
            && runtime.ElementState(Player).Get(CandidateEffectElementField.SelfSpellRate, 4) == 3,
            "Known roots must publish one ordered graph, including participant-swapped descendants.");

        // Preserve duplicates: the second occurrence really runs Reset/Once.
        var draws = new List<int>();
        runtime = Runtime(programs, SceneKnownEnchantState.KnownEmpty, draws);
        var repeated = runtime.ApplyBatch(new[] { Application(120675), Application(120675) }, TimeSpan.Zero);
        Require(repeated.Accepted && repeated.Outcomes.Count == 2 && draws.Count == 2
            && runtime.Snapshot(Monster).Count == 1
            && runtime.ElementState(Monster).Get(CandidateEffectElementField.ReceivedSpellRate, 4) == 3,
            "Effect vectors must not deduplicate root IDs or duplicate a capped Start contribution.");
        var expiredProposal = runtime.ApplyBatch(new[] { Application(120683) }, TimeSpan.FromSeconds(6));
        Require(!expiredProposal.Accepted && expiredProposal.Transitions.Count == 0
            && runtime.Snapshot(Monster).Count == 1
            && runtime.ElementState(Monster).Get(CandidateEffectElementField.ReceivedSpellRate, 4) == 3,
            "An aborted proposal must not publish clock cleanup staged before its unknown root.");
        Require(runtime.Advance(TimeSpan.FromSeconds(6)).Accepted && runtime.Snapshot(Monster).Count == 0,
            "An independent scene tick must still settle effects after an aborted proposal.");

        var original = programs.Get(120675).Program!;
        var noRepeat = original with { Definition = original.Definition with { Flags = original.Definition.Flags | 0x200 } };
        runtime = new(id => id == 120675 ? new(noRepeat, null) : programs.Get(id),
            (definition, caster, target) => null, bound => 0, (definition, caster, target) => null);
        runtime.RegisterOwner(Player, SceneKnownEnchantState.KnownEmpty);
        runtime.RegisterOwner(Monster, SceneKnownEnchantState.KnownEmpty);
        Require(runtime.Apply(120675, Player, Monster, 1, 1, 50, TimeSpan.Zero).Accepted,
            "The no-repeat fixture failed to establish its original instance.");
        var refused = runtime.ApplyBatch(new[] { Application(120675), Application(120678, 1) }, TimeSpan.Zero);
        Require(refused.Accepted && !refused.Outcomes[0].Accepted
            && refused.Outcomes[0].Reason == "effect-definition-rejects-repeat" && refused.Outcomes[1].Accepted
            && runtime.ElementState(Player).Get(CandidateEffectElementField.SelfSpellRate, 4) == 3,
            "An ordinary native root admission refusal must not skip a subsequent qualified root.");
    }

    private static void LiveExternalStateIsExplicit(ClientCombatEffectProgramCatalog programs)
    {
        var runtime = Runtime(programs, SceneKnownEnchantState.KnownEmpty);
        var external = new Dictionary<uint, ushort> { [52360] = 1 };
        Require(runtime.UpdateKnownExternal(Player, new(true, external)), "A live owner external snapshot could not be updated.");
        external.Clear();
        Require(runtime.Apply(120675, Player, Monster, 1, 1, 50, TimeSpan.Zero).Accepted
            && runtime.ElementState(Monster).Get(CandidateEffectElementField.ReceivedSpellRate, 4) == 6,
            "External snapshots must be copied, and a newly qualified passive must control the actual child graph.");
        Require(!runtime.UpdateKnownExternal(new(Player.ActorId, Guid.NewGuid()), SceneKnownEnchantState.KnownEmpty)
            && runtime.KnownState(Player).Stacks[52360] == 1,
            "A stale or reused actor ID must not change another incarnation's passive state.");
        runtime.UpdateKnownExternal(Player, new(false, new Dictionary<uint, ushort>()));
        var unknown = runtime.ApplyBatch(new[] { Application(120675) }, TimeSpan.FromSeconds(1));
        Require(!unknown.Accepted && unknown.Transitions.Count == 0
            && runtime.ElementState(Monster).Get(CandidateEffectElementField.ReceivedSpellRate, 4) == 6,
            "A partial updated external snapshot must not silently become a known missing passive or mutate an active graph.");
        runtime.UpdateKnownExternal(Player, SceneKnownEnchantState.KnownEmpty);
        Require(runtime.Advance(TimeSpan.FromSeconds(5)).Accepted && runtime.Snapshot(Monster).Count == 0,
            "A rejected refresh must not extend the old graph's lifetime.");
    }

    private static void PreparedBatchCommitsAfterHp(ClientCombatEffectProgramCatalog programs)
    {
        var draws = new List<int>();
        var runtime = Runtime(programs, SceneKnownEnchantState.KnownEmpty, draws);
        var proposal = runtime.PrepareBatch(new[] { Application(120675), Application(120678, 1) }, TimeSpan.Zero);
        var drawsAtPreparation = draws.Count;
        Require(proposal.CanCommit && proposal.CommittedKnownStates is null && drawsAtPreparation > 0
            && runtime.Snapshot(Player).Count == 0 && runtime.Snapshot(Monster).Count == 0,
            "Preparing a graph published effects before the HP phase or skipped its random decisions.");
        var hpCalls = 0;
        Require(proposal.TryCommit(() =>
        {
            hpCalls++;
            Require(runtime.Snapshot(Monster).Count == 0
                && runtime.ElementState(Player).Get(CandidateEffectElementField.SelfSpellRate, 4) == 0,
                "The HP callback observed effects which must publish after damage.");
            try { runtime.Advance(TimeSpan.Zero); throw new Exception("Runtime reentry was allowed."); }
            catch (InvalidOperationException) { }
        }) && hpCalls == 1 && draws.Count == drawsAtPreparation
            && runtime.ElementState(Monster).Get(CandidateEffectElementField.ReceivedSpellRate, 4) == 3
            && runtime.ElementState(Player).Get(CandidateEffectElementField.SelfSpellRate, 4) == 3,
            "Commit repeated command evaluation/RNG or failed to publish its captured graph after HP.");
        Require(!proposal.CanCommit && !proposal.TryCommit(() => hpCalls++) && hpCalls == 1
            && proposal.CommittedKnownStates![Monster].Stacks.ContainsKey(120675),
            "A used proposal repeated HP or lost its committed complete owner state.");
        var stale = runtime.PrepareBatch(new[] { Application(120675) }, TimeSpan.FromSeconds(1));
        runtime.UpdateKnownExternal(Player, SceneKnownEnchantState.KnownEmpty);
        Require(!stale.CanCommit && !stale.TryCommit(() => hpCalls++) && hpCalls == 1,
            "External-owner changes did not invalidate a pre-damage proposal.");
        var expiry = runtime.PrepareBatch([], TimeSpan.FromSeconds(6));
        var beforeExpiry = runtime.Snapshot(Monster).Count;
        Require(beforeExpiry > 0 && expiry.TryCommit(() =>
            Require(runtime.Snapshot(Monster).Count == beforeExpiry, "Clock cleanup published before the commit phase."))
            && runtime.Snapshot(Monster).Count == 0 && expiry.CommittedKnownStates![Monster].Stacks.Count == 0,
            "Prepared clock expiry was not isolated or was omitted from its committed state.");
        var rejected = runtime.PrepareBatch(new[] { Application(120675), Application(120683) }, TimeSpan.FromSeconds(6));
        Require(!rejected.CanCommit && !rejected.TryCommit(() => hpCalls++) && hpCalls == 1
            && rejected.Result.Transitions.Count == 0 && runtime.Snapshot(Monster).Count == 0,
            "An unknown later root exposed an earlier graph or called the HP commit.");
        var failedCallback = runtime.PrepareBatch(new[] { Application(120675) }, TimeSpan.FromSeconds(6));
        try { failedCallback.TryCommit(() => throw new InvalidDataException("fixture rejection before HP")); }
        catch (InvalidDataException) { }
        Require(!failedCallback.CanCommit && failedCallback.CommittedKnownStates is null
            && runtime.Snapshot(Monster).Count == 0,
            "A failed HP callback published effects or left a replayable proposal.");
        var replacedOwner = runtime.PrepareBatch(new[] { Application(120675) }, TimeSpan.FromSeconds(6));
        runtime.RemoveOwner(Monster);
        runtime.RegisterOwner(new(Monster.ActorId, Guid.NewGuid()), SceneKnownEnchantState.KnownEmpty);
        Require(!replacedOwner.CanCommit && !replacedOwner.TryCommit(() => hpCalls++) && hpCalls == 1,
            "A reused actor ID committed effects from its previous incarnation.");
    }

    private static void Require(bool condition, string message)
    { if (!condition) throw new InvalidOperationException(message); }
}
