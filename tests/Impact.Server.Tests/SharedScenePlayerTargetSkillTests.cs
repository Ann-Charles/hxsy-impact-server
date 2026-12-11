using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class SharedScenePlayerTargetSkillTests
{
    internal static void VerifyTwoHitLifetime()
    {
        VerifyFullImpactCutsAndEarlyDeath();
        foreach (var hp in new uint[] { 1000, 25 })
        {
            var f = new Fixture(targetHp: hp);
            var runtime = new CandidateCombatEffectRuntime(_ => new(null, "No effect"), (_, _, _) => null,
                _ => 0, (_, _, _) => null);
            runtime.RegisterOwner(new(f.Player.ActorId, f.Player.Token), SceneKnownEnchantState.KnownEmpty);
            runtime.RegisterOwner(new(f.Target.Actor.ActorId, f.Target.Incarnation), SceneKnownEnchantState.KnownEmpty);
            f.Profile = f.Profile with
            {
                EffectKeys = [false, true],
                OrderedEffects = new(runtime, (context, _) => new(context.Profile.Attacker, TargetAttributes, EmptyElements),
                    (_, _) => [], "Two-hit ordered damage lifetime")
            };
            Require(f.Begin(() => new(true), out _) is null, "Ordered two-hit cast was rejected.");
            f.Clock.Advance(TimeSpan.FromMilliseconds(200));
            Require(f.World.DispatchPlayerTargetSkills() == 1, "First auxiliary hit did not commit damage.");
            f.Clock.Advance(TimeSpan.FromMilliseconds(200));
            Require(f.World.DispatchPlayerTargetSkills() == (hp == 25 ? 0 : 1), "Second cut did not follow target lifetime.");
            var cuts = f.World.Snapshot().PlayerSkillEvents!.Where(e => e.Kind == SceneOrdinaryCombatEventKind.CutCommitted).ToArray();
            Require(cuts.Length == (hp == 25 ? 1 : 2) && cuts.Select(e => e.SliceIndex).SequenceEqual(Enumerable.Range(0, cuts.Length)),
                "Ordered damage slices were omitted or duplicated.");
            Require(cuts.All(e => TargetedSkillEventPackets.FromEvent(e).Any(p => Id(p) == SkillResultPackets.Message)),
                "A committed hit lost its native damage result.");
        }
        Console.WriteLine("PASS two-hit damage and native results while alive; no extra hit after lethal first cut.");
    }

    public static async Task Run()
    {
        VerifyDelayedCutsAndCooldown();
        VerifyFullImpactCutsAndEarlyDeath();
        VerifyResourceQualificationAndCancellation();
        VerifyFormulaSourceSnapshot();
        await VerifyReservedQualification();
        VerifyCurrentResultMetadata();
        VerifyBackAttackNativeResults();
        VerifyCurrentSweepTiming();
        VerifyTargetGeometryIndependentFromAi();
        VerifyTargetAreaAndPrimaryDeath();
        VerifyAreaFamilies();
        VerifyCurrentRuntimeElementsAtImpact();
        VerifyPerVictimElementsAndUnknownBranch();
        VerifyBaseDamageAtImpact();
        VerifyPerVictimBaseDamageQualification();
        VerifyEffectsAtExactHitAfterDamage();
        VerifyEffectAreaProposalRejectsWholeCut();
        VerifyOrderedEffectsBetweenVictims();
        VerifyCombatControlPublication();
        VerifySceneOwnedEffectRuntimeSelection();
        VerifyActiveAirSkillAdmission();
        await VerifyNativeTransport();
        await VerifyBuffNativeTransport(ordered: false);
        await VerifyBuffNativeTransport(ordered: true);
        await VerifyBuffPanelPublication();
        await VerifyAttributeNativeTransport();
        await VerifyUnspawnedTargetHistory();
        await VerifyTerminalAndLateObserver();
    }

    private static void VerifyDelayedCutsAndCooldown()
    {
        var f = new Fixture();
        var calls = 0;
        ScenePlayerSkillResourceCommit Commit() { calls++; return new(true); }
        Require(f.Begin(Commit, out var plan) is null && plan is not null && calls == 1,
            "A qualified skill failed to reserve exactly once.");
        Require(f.Begin(Commit, out _) == ScenePlayerTargetSkillError.SkillPending && calls == 1,
            "A repeated pending cast committed resources twice.");
        Require(f.World.DispatchPlayerTargetSkills() == 0, "A skill cut committed before its hit key.");
        f.Clock.Advance(TimeSpan.FromSeconds(1));
        Require(f.World.DispatchPlayerTargetSkills() == 1 && f.Hp == 950
            && f.World.DispatchPlayerTargetSkills() == 0,
            "Late dispatch caught up both hit keys or committed a cut twice.");
        f.Clock.Advance(TimeSpan.FromMilliseconds(199));
        Require(f.World.DispatchPlayerTargetSkills() == 0, "The next hit was not relative to actual execution.");
        f.Clock.Advance(TimeSpan.FromMilliseconds(1));
        Require(f.World.DispatchPlayerTargetSkills() == 1 && f.Hp == 900
            && f.World.DispatchPlayerTargetSkills() == 0,
            "The rescheduled second hit was omitted or repeated.");
        Require(f.Begin(Commit, out _) is null && calls == 2, "A completed skill could not be cast again.");

        var equality = new Fixture();
        equality.Profile = equality.Profile with { HitOffsets = [TimeSpan.Zero] };
        Require(equality.Begin(() => new(true), out _) is null
            && equality.World.DispatchPlayerTargetSkills() == 1, "The cooldown fixture failed.");
        equality.Clock.Advance(TimeSpan.FromMilliseconds(999));
        Require(equality.Begin(() => new(true), out _) == ScenePlayerTargetSkillError.Cooldown,
            "Skill cooldown expired early.");
        equality.Clock.Advance(TimeSpan.FromMilliseconds(1));
        Require(equality.Begin(() => new(true), out _) is null, "Cooldown equality did not permit a cast.");

        var gate = new Fixture();
        gate.Profile = gate.Profile with { HitOffsets = [TimeSpan.Zero], CastGateTenths = 10 };
        Require(gate.Begin(() => new(true), out _) is null && gate.World.DispatchPlayerTargetSkills() == 1,
            "The actor gate fixture failed.");
        gate.Clock.Advance(TimeSpan.FromSeconds(1));
        Require(gate.Begin(() => new(true), out _) == ScenePlayerTargetSkillError.CastGate,
            "Actor cast gate incorrectly permitted equality.");
        gate.Clock.Advance(TimeSpan.FromTicks(1));
        Require(gate.Begin(() => new(true), out _) is null, "Actor gate did not permit strictly later time.");
    }

    private static void VerifyFullImpactCutsAndEarlyDeath()
    {
        foreach (var hp in new uint[] { 1000, 75 })
        {
            var f = new Fixture(targetHp: hp);
            f.Profile = f.Profile with { DamageAllocation = PlayerSkillDamageAllocation.PerImpact };
            Require(f.Begin(() => new(true), out _) is null, "Full-impact cast was rejected.");
            f.Clock.Advance(TimeSpan.FromMilliseconds(200));
            Require(f.World.DispatchPlayerTargetSkills() == 1 && f.Hp == (hp == 75 ? 0u : 900u)
                && f.World.Snapshot().PlayerSkillEvents!.Last(item => item.Kind == SceneOrdinaryCombatEventKind.CutCommitted)
                    .Plan.Result!.ResolvedDamage == 100, "First full impact did not commit its complete damage.");
            f.Clock.Advance(TimeSpan.FromMilliseconds(200));
            Require(f.World.DispatchPlayerTargetSkills() == (hp == 75 ? 0 : 1)
                && f.Hp == (hp == 75 ? 0u : 800u) && f.World.DispatchPlayerTargetSkills() == 0,
                "Full-impact follow-up was divided, repeated or committed after target death.");
        }
    }

    private static void VerifyFormulaSourceSnapshot()
    {
        var f = new Fixture();
        var mutable = new Dictionary<uint, ushort>();
        f.Profile = f.Profile with { FormulaSourceState = new(true, mutable) };
        var calls = 0;
        Require(f.Begin(() => { calls++; return new(true); }, out var plan) is null && calls == 1,
            "Matching Formula source baseline refused a cast.");
        mutable[120834] = 0;
        Require(plan!.Profile.FormulaSourceState!.Stacks.Count == 0,
            "Caller changed the reserved Formula source snapshot.");
        var changed = new Fixture();
        changed.Profile = changed.Profile with { FormulaSourceState = new(true, new Dictionary<uint, ushort> { [120834] = 0 }) };
        calls = 0;
        Require(changed.Begin(() => { calls++; return new(true); }, out _) == ScenePlayerTargetSkillError.SourceProfileChanged
            && calls == 0 && changed.World.Snapshot().PlayerSkillEvents!.Count == 0,
            "Changed source marker baseline consumed resources or published a cast.");
        changed.Profile = changed.Profile with { FormulaSourceState = new(false, new Dictionary<uint, ushort>()) };
        try { changed.Begin(() => new(true), out _); }
        catch (ArgumentException) { return; }
        throw new InvalidOperationException("Incomplete Formula baseline was accepted.");
    }

    private static void VerifyResourceQualificationAndCancellation()
    {
        var f = new Fixture();
        var calls = 0;
        ScenePlayerSkillResourceCommit Commit() { calls++; return new(true); }
        f.World.MovePlayer(f.Player, new(100, 0));
        Require(f.Begin(Commit, out _) == ScenePlayerTargetSkillError.OutOfRange && calls == 0,
            "Out-of-range skill committed resources.");
        f.World.MovePlayer(f.Player, new(0, 0));
        var wrong = f.Target with { Incarnation = Guid.NewGuid() };
        Require(f.World.TryBeginPlayerTargetSkill(f.Player, wrong, TargetAttributes, f.Profile, Commit, out _)
            == ScenePlayerTargetSkillError.TargetProfileChanged && calls == 0,
            "A stale target incarnation committed resources.");
        Require(f.Begin(() => new(false), out _) == ScenePlayerTargetSkillError.ResourceRejected
            && f.World.Snapshot().PlayerSkillEvents!.Count == 0
            && f.Begin(Commit, out _) is null && calls == 1,
            "A rejected resource transaction published a start or consumed cooldown/gate.");
        var updated = CharacterInitialProfile.Create(4) with { CurrentHp = 351, MaxHp = 351, DerivedField72 = 200 };
        Require(f.World.TryCommitPlayerHealth(f.Player,
            a => new ScenePersistedHealth<int>(0, a.CurrentHp, a.MaxHp, updated), out _),
            "The cache-change fixture failed.");
        f.Clock.Advance(TimeSpan.FromSeconds(1));
        Require(f.World.DispatchPlayerTargetSkills() == 0 && f.Hp == 1000,
            "A skill survived a changed offensive cache revision.");

        var stale = new Fixture();
        Require(stale.Begin(() => new(true), out _) is null, "The stale lease fixture failed.");
        var replacement = stale.World.RegisterPlayer(stale.Player.ActorId, 1, new(0, 0), 351, 351,
            offensiveCache: stale.Profile.SourceCache);
        Require(replacement != stale.Player && stale.Begin(Commit, out _) == ScenePlayerTargetSkillError.SourceLeaseInvalid,
            "A replaced source lease reserved another cast.");
        stale.Clock.Advance(TimeSpan.FromSeconds(1));
        Require(stale.World.DispatchPlayerTargetSkills() == 0 && stale.Hp == 1000,
            "A replaced source lease still committed delayed skill HP.");

        var atomic = new Fixture();
        Require(atomic.Begin(() =>
        {
            try { atomic.World.MovePlayer(atomic.Player, new(100, 0)); }
            catch (InvalidOperationException) { return new(true); }
            throw new Exception("Resource callback mutated shared scene under its reservation.");
        }, out _) is null, "The resource atomicity guard rejected a qualified commit.");
    }

    private static void VerifyCurrentResultMetadata()
    {
        var permanent = BuffPackets.AddPermanent(1, 51241, 1, new(1, 0, 1, 10, 0), revision: 20);
        var packet = new PacketReader(permanent);
        Require(permanent.Length == 34 && packet.U16() == BuffPackets.AddMessage
            && packet.U32() == 1 && packet.U32() == 51241 && unchecked((int)packet.U32()) == -2
            && packet.Byte() == 20 && packet.U16() == 1 && packet.U32() == 0
            && packet.U16() == 1 && packet.U16() == 10 && packet.U32() == 1
            && packet.U32() == 0 && packet.Byte() == 0,
            "Permanent Fury native metadata was replaced by a finite potion default."); packet.End();
        var path = Path.Combine("work", "runtime", "sqlite", "impact_client_18_0_1_58.db");
        if (!File.Exists(path)) return;
        var resources = new ClientResourceCatalog(path,
            "21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2",
            "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388");
        var variables = new ClientSpellVariableCatalog(resources);
        Require(variables.GetByClientId(51501) is { DefinitionSelectorRaw: 1, TargetModeRaw: 4, WeaponClassMask: 4 }
            && variables.GetByClientId(51501)!.First(0) == 20
            && variables.GetByClientId(51502)!.First(0) == 25,
            "Current Fury selector was confused with the target mode or raw key0.");
        var skills = new ClientTargetedSkillCatalog(resources);
        Require(skills.Get(52333, 1)!.RootEffects is { ProbabilityByte: 100, DurationBits: 50 }
            && skills.Get(52334, 1)!.RootEffects is { ProbabilityByte: 100, DurationBits: 1 },
            "Current cannon root probability/duration did not retain original64/65 widths.");
        Require(skills.Get(51501, 1)?.Presentation == new CurrentSkillResultPresentation(0, 0, 1)
            && skills.Get(51502, 1)?.Presentation == new CurrentSkillResultPresentation(0, 0, 1),
            "Current first-notification metadata for the observed axe skills differs.");
        Require(skills.Get(52333, 1) is
        { WeaponMask: 1048576, AnimationSelector: 2364, Damage.Attribute: 4, ReactionFromMotion: true }
            && skills.Get(52333, 2)!.Damage.OnceDamage != skills.Get(52333, 1)!.Damage.OnceDamage
            && skills.Get(52334, 1) is { AnimationSelector: 2365, EffectIds.Count: 1 }
            && skills.Get(51801, 1) is { WeaponMask: 1, AnimationSelector: 2012 },
            "Canonical profession skills must not depend on an axe ID/class whitelist or a fixed Formula row.");
        Require(skills.Get(51172, 1, out var diagnostic) is null && diagnostic == "invalid-current-skill-action",
            "An internal no-action variant must remain diagnostic rather than acquire a fabricated action.");
        var effects = new CurrentSkillEffectCatalog(resources);
        Require(effects.TryQualifyNoAppliedTargetEffect(0, SceneKnownEnchantState.KnownEmpty, out _, out _)
            && !effects.TryQualifyNoAppliedTargetEffect(0, new(false, new Dictionary<uint, ushort>()), out _, out _),
            "A source with no effect references is empty only with a complete target effect owner.");
        Require(!effects.TryQualifyNoAppliedTargetEffects(skills.Get(52333, 1)! with
        { EffectIds = [0, uint.MaxValue] }, SceneKnownEnchantState.KnownEmpty, out var secondEffectReason)
            && secondEffectReason!.StartsWith("effect4294967295:", StringComparison.Ordinal),
            "An unsupported second effect was discarded after the first explicit empty reference.");
        Require(effects.TryMapStackCondition(new(3103, [51545, 0, 0, 0, 0, 0]), out var targetGate, out _)
            && targetGate is { MinimumStack: 1, MaximumStack: 1, RequirePresent: true, SubjectCaster: false }
            && effects.TryMapStackCondition(new(3104, [51545, 1, 2, 0, 0, 0]), out var absentGate, out _)
            && absentGate is { MinimumStack: 1, MaximumStack: 2, RequirePresent: false, SubjectCaster: false }
            && effects.TryMapStackCondition(new(3107, [51545, 1, 1, 0, 0, 0]), out var casterGate, out _)
            && casterGate is { RequirePresent: true, SubjectCaster: true },
            "Current condition inputs lost native zero normalization, negative target or positive caster semantics.");
        Require(!effects.TryMapStackCondition(new(3103, [51545, 2, 1, 0, 0, 0]), out _, out _)
            && !effects.TryMapStackCondition(new(3107, [51545, 1, 1, 1, 0, 0]), out _, out _),
            "Unmapped condition controls or reversed bounds were treated as qualified predicates.");
    }

    private static void VerifyCurrentSweepTiming()
    {
        var path = Path.Combine("work", "runtime", "sqlite", "impact_client_18_0_1_58.db");
        if (!File.Exists(path)) return;
        var resources = new ClientResourceCatalog(path,
            "21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2",
            "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388");
        var definition = new ClientTargetedSkillCatalog(resources).Get(51502, 1)!;
        var timing = new ClientPlayerSkillTimingCatalog(resources);
        var profile = CharacterInitialProfile.Create(4);
        Require(PlayerOffensiveCacheSnapshot.TryCreate(profile, out var cache), "The current timing cache failed.");
        foreach (var body in new[] { 0, 1, 2, 3 })
        {
            var appearance = new byte[32];
            BinaryPrimitives.WriteUInt64LittleEndian(appearance.AsSpan(24), (ulong)body << 36);
            Require(timing.TryCreateQualified(profile, appearance, definition, new(1, 1, 100, 0, 100, 0, 0),
                cache!, 1.5f, .5f, new(0, 0, 12, "explicit zero cooldown modifiers"), out var result, out var reason),
                $"Current body{body} sweep timing refused: {reason}");
            Require(result!.Definition.AnimationSelector == 2030 && result.CastGateTenths == 12
                && result.HitOffsets.SequenceEqual(new[] { TimeSpan.FromMilliseconds(400),
                    TimeSpan.FromMilliseconds(900), TimeSpan.FromMilliseconds(1500) })
                && result.CutPresentations!.Select(p => p.ReactionSelector)
                    .SequenceEqual(body == 3 ? new uint[] { 0, 0, 0 } : new uint[] { 1012, 201, 1012 })
                && result.CutPresentations!.Select(p => p.Field57).SequenceEqual(new byte[] { 1, 0, 0 }),
                "Sweep used another skill's action/timing or lost the auxiliary keys' current metadata.");
            Require(result.EffectKeys!.SequenceEqual(new[] { false, false, true }),
                "Auxiliary hit keys or the first-cut flag were confused with the exact-hit effect phase.");
            Require(result.DamageAllocation == PlayerSkillDamageAllocation.WholeCastTotal,
                "An ordinary animation's damage budget was multiplied by its motion cuts.");
        }
        var catalog = new ClientTargetedSkillCatalog(resources);
        var pursuit = catalog.Get(52555, 1)!;
        var gateTenths = checked((int)MathF.Round(float.Parse(pursuit.ClientCastIntervalTenthsRaw,
            System.Globalization.CultureInfo.InvariantCulture), MidpointRounding.AwayFromZero));
        foreach (var body in new[] { 0, 1, 2, 3 })
        {
            var appearance = new byte[32];
            BinaryPrimitives.WriteUInt64LittleEndian(appearance.AsSpan(24), (ulong)body << 36);
            Require(timing.TryCreateQualified(profile, appearance, pursuit, new(1, 1, 100, 0, 100, 0, 0),
                cache!, 1.5f, .5f, new(0, 0, gateTenths, "current1813 family") { ContinuousPursuitQualified = true },
                out var continuous, out var pursuitReason)
                && continuous!.KeepingMaximumDuration == TimeSpan.FromSeconds(5)
                && continuous.KeepingInterval > continuous.HitOffsets[^1] && continuous.CooldownTenths > 0,
                $"Current body{body} pursuit lost its lifetime/timeline/cooldown: {pursuitReason}");
        }
        var multi = catalog.Get(52333, 1)!;
        var fields = multi.RawFields.ToArray();
        fields[41] = "5"; fields[45] = "10";
        var synthetic = multi with { SkillId = 60001, RawFields = Array.AsReadOnly(fields) };
        var sourceKey = new MotionTextKeyDefinition(.306f, "hit_r", "synthetic", 1,
            Array.AsReadOnly(Enumerable.Repeat("0", 19).ToArray()));
        Require(CandidatePlayerSkillHitExpansion.TryCreate(synthetic, [sourceKey], out var expanded, out _)
            && expanded.Select(key => key.Tenths).SequenceEqual(new[] { 3, 5, 7, 9, 11 })
            && expanded.Select(key => key.Name).SequenceEqual(new[] { "fhit", "_fhit", "_fhit", "_fhit", "_fhit" })
            && expanded.All(key => ReferenceEquals(key.Source, sourceKey)
                && key.DamageAllocation == PlayerSkillDamageAllocation.PerImpact),
            "Multi-hit preprocessing used a skill ID, lost metadata or ignored source count/spread.");
        Require(CandidatePlayerSkillHitExpansion.TryCreate(synthetic with { AreaShapeMode = 4 }, [sourceKey], out expanded, out _)
            && expanded is [{ Tenths: 3, Name: "hit_r", DamageAllocation: PlayerSkillDamageAllocation.WholeCastTotal }],
            "Non-multi mode was expanded or its damage unit changed.");
        fields[41] = "3"; fields[45] = "2";
        Require(CandidatePlayerSkillHitExpansion.TryCreate(synthetic, [sourceKey with { Name = "_hit1" }], out expanded, out _)
            && expanded.Select(key => key.Tenths).SequenceEqual(new[] { 3, 4, 5 })
            && expanded.All(key => !CandidatePlayerSkillEffectTiming.IsEffectKey(key.Name)),
            "Auxiliary-key multi-effect timing changed its collision/effect policy.");
        fields[41] = "0";
        Require(CandidatePlayerSkillHitExpansion.TryCreate(synthetic, [sourceKey], out expanded, out _)
            && expanded.Count == 1, "Native zero-count mode fabricated cuts.");
        fields[41] = "unknown";
        Require(!CandidatePlayerSkillHitExpansion.TryCreate(synthetic, [sourceKey], out _, out var invalid)
            && invalid!.Contains("col42", StringComparison.Ordinal), "Invalid multi-hit data silently qualified.");
        foreach (var id in new ushort[] { 52333, 52334, 51601, 51801, 51901 })
        {
            var current = catalog.Get(id, 1)!;
            var castGate = (int)MathF.Round(float.Parse(current.RawFields[9], System.Globalization.CultureInfo.InvariantCulture),
                MidpointRounding.AwayFromZero);
            foreach (var body in new[] { 0, 1, 2, 3 })
            {
                var appearance = new byte[32];
                BinaryPrimitives.WriteUInt64LittleEndian(appearance.AsSpan(24), (ulong)body << 36);
                // Timing-only mapped fixtures grant no profession or effect eligibility.
                Require(timing.TryCreateQualified(profile, appearance, current, new(1, 1, 100, 0, 100, 0, 0),
                    cache!, .4f, .4f, new(0, 0, castGate, "mapped timing-only fixture"), out var result, out var reason),
                    $"Canonical skill{id}/body{body} did not qualify its own Motion: {reason}");
                var expected = id switch
                {
                    52333 or 52334 => new[] { 300d, 300d, 400d, 400d },
                    51601 => new[] { 600d },
                    51801 => new[] { 100d, 300d, 500d, 700d },
                    _ => new[] { body == 2 ? 500d : 600d }
                };
                Require(result!.Definition == current
                    && result.HitOffsets.Select(t => t.TotalMilliseconds).SequenceEqual(expected)
                    && result.CutPresentations!.Select(p => p.Field57)
                        .SequenceEqual(expected.Select((_, i) => i == 0 ? (byte)1 : (byte)0)),
                    "Generic profession timing lost source identity, body-specific or multiple cuts.");
                if (id is 52333 or 52334)
                    Require(result.DamageAllocation == PlayerSkillDamageAllocation.PerImpact
                        && result.EffectKeys!.SequenceEqual(new[] { true, false, false, false }),
                        "Synthetic multi-effect cuts reapplied the root Buff.");
                else Require(result.DamageAllocation == PlayerSkillDamageAllocation.WholeCastTotal,
                    "An unrelated profession's original motion cuts gained full-impact multiplication.");
            }
        }
    }

    private static void VerifyTargetGeometryIndependentFromAi()
    {
        var catalog = new ClientSceneCatalog(Path.Combine("work", "runtime", "sqlite", "impact_client_18_0_1_58.db"),
            "21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2",
            "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388");
        var map = catalog.GetMap(2)!;
        var original = map.Biology.First(placement => ScenePlacementPolicy.Evaluate(placement).SpawnEligible
            && placement.Patrol is not null
            && SceneBiologyPlayerCombatProfile.TryCreate(placement.Definition, out var candidate, out _)
            && candidate.BodyRadius is not null);
        // All seven canonical patrol modes are now supported. Keep an explicit
        // unsupported-mode fixture to prove combat geometry remains independent.
        var routeFields = original.Patrol!.RawFields.ToArray(); routeFields[113] = "7";
        var source = original with { Patrol = original.Patrol with { RawFields = routeFields } };
        map = map with { Biology = map.Biology.Select(row => row == original ? source : row).ToArray() };
        Require(SceneBiologyPlayerCombatProfile.TryCreate(source.Definition, out var profile, out _)
            && profile.BodyRadius == source.Definition.CandidateModelBounds!.CandidateRadius,
            "An ordinary static combat target lost its independently mapped model radius.");
        Require(SceneBiologyPlayerCombatProfile.TryCreate(source.Definition with { CandidateModelBounds = null },
            out var withoutBounds, out _) && withoutBounds.BodyRadius is null
            && withoutBounds.Attributes == profile!.Attributes,
            "A missing geometry definition invalidated the independently qualified combat attributes.");
        var bounds = source.Definition.CandidateModelBounds!;
        foreach (var invalid in new[] { -1f, float.NaN, float.PositiveInfinity })
            Require(SceneBiologyPlayerCombatProfile.GetBodyRadius(source.Definition with
            { CandidateModelBounds = bounds with { CandidateRadius = invalid } }) is null,
                "An invalid model radius became a range input.");
        Require(SceneBiologyPlayerCombatProfile.GetBodyRadius(source.Definition with
        { CandidateModelBounds = bounds with { Kind = ModelBoundsKind.Ride } }) is null,
            "A ride radius qualified as biology geometry.");
        var scene = ZoneSceneRuntime.CreateSharedScene(map, new Clock());
        var player = scene.World.RegisterPlayer(1, 1, new(source.X, source.Y), 351, 351);
        var actor = scene.World.Snapshot().Actors.Single(actor => actor.PlacementId == source.ClientId);
        Require(scene.World.TryGetBiologyCombatTarget(player, actor.ActorId, out var target)
            && target!.Placement is { AiProfile: null } && target.Placement.BodyRadius == profile!.BodyRadius,
            "Scene compilation coupled a static target's range geometry to executable AI.");
    }

    private static void VerifyTargetAreaAndPrimaryDeath()
    {
        var clock = new Clock();
        var ai = new SceneOrdinaryAiProfile(2, 4, 2, .5f, 45,
            SceneOrdinaryAiGuardDefault.V15Ordinary45, SceneOrdinaryAiReturnPolicy.GroupNoneBirth,
            new(false, true, false, false, false));
        var world = new SharedSceneInstance(new("sweep-fixture"),
        [
            new(1, 1, new(4, 0), IsOffensiveTarget: true, InitialMaxHp: 25, InitialLevel: 1, AiProfile: ai, BodyRadius: .5f),
            new(2, 2, new(5, 0), IsOffensiveTarget: true, InitialMaxHp: 1000, InitialLevel: 1, BodyRadius: .5f),
            new(3, 3, new(9.5f, 0), IsOffensiveTarget: true, InitialMaxHp: 1000, InitialLevel: 1, AiProfile: ai, BodyRadius: .5f),
            new(4, 4, new(5, 1), InitialMaxHp: 1000, InitialLevel: 1, AiProfile: ai, BodyRadius: .5f),
            new(5, 5, new(5, 2), IsOffensiveTarget: true, InitialMaxHp: 1000, InitialLevel: 1, BodyRadius: .5f),
            new(6, 6, new(5, 3), IsOffensiveTarget: true, InitialMaxHp: 1000, InitialLevel: 1)
        ], clock, combatRandom: new HitRandom());
        var initial = CharacterInitialProfile.Create(4);
        Require(PlayerOffensiveCacheSnapshot.TryCreate(initial, out var cache), "Area source cache failed.");
        var player = world.RegisterPlayer(1, 1, new(0, 0), 351, 351, offensiveCache: cache);
        var actors = world.Snapshot().Actors.Where(a => a.Kind == SceneActorKind.Biology)
            .ToDictionary(a => a.PlacementId, a => a.ActorId);
        Require(world.TryGetBiologyCombatTarget(player, actors[1], out var target), "Area target capability failed.");
        var definition = new CurrentTargetedSkillDefinition(51502, 4, 2030, 51502, 35, 0, 2, 5, 0, 1,
            new(100, 0, 0, 0, 0, 0, 0, 0, 0), "synthetic-spell", "synthetic-formula", [])
        { Presentation = new(0, 0, 1) };
        var profile = new ScenePlayerTargetSkillProfile(definition, new(1, 1, 100, 0, 100, 0, 0), cache!,
            [TimeSpan.FromMilliseconds(400), TimeSpan.FromMilliseconds(900), TimeSpan.FromMilliseconds(1500)],
            35, 12, 6.5f, "explicit synthetic timing")
        {
            CutPresentations = [new(1012, 0, 1), new(201, 0, 0), new(1012, 0, 0)],
            Area = new(5, new Dictionary<uint, CandidatePlayerMeleeTarget>
            { [1] = TargetAttributes, [2] = TargetAttributes, [3] = TargetAttributes, [6] = TargetAttributes },
                state => state.IsComplete && state.Stacks.Count == 0, "V15 target-centered circle candidate")
        };
        var starts = 0; var wears = 0;
        Require(world.TryBeginPlayerTargetSkill(player, target!, TargetAttributes, profile,
            () => { starts++; return new(true); }, out _, impactCommit: (_, _) =>
            { wears++; return new(true, initial, profile.Attacker, cache); }) is null,
            "Qualified area cast failed.");
        clock.Advance(TimeSpan.FromMilliseconds(400));
        Require(world.DispatchPlayerTargetSkills() == 2 && Hp(1) == 0 && Hp(2) == 967
            && Hp(3) == 1000 && Hp(4) == 1000 && Hp(5) == 1000 && Hp(6) == 1000 && starts == 1 && wears == 1,
            "First area cut missed its circle/relationship boundary or consumed resources per victim.");
        clock.Advance(TimeSpan.FromMilliseconds(500));
        Require(world.DispatchPlayerTargetSkills() == 1 && Hp(2) == 934 && wears == 1,
            "Primary death canceled its surviving area victim or wore the weapon twice.");
        clock.Advance(TimeSpan.FromMilliseconds(600));
        Require(world.DispatchPlayerTargetSkills() == 1 && Hp(2) == 900 && wears == 1,
            "Final area cut or exact total/remainder differs.");
        var cuts = world.Snapshot().PlayerSkillEvents!.Where(e => e.Kind == SceneOrdinaryCombatEventKind.CutCommitted).ToArray();
        Require(cuts.Length == 4 && cuts.Select(e => e.HealthChange!.ActualDamage).Sum(d => (long)d) == 125
            && cuts[2].Plan.TargetActorId == actors[2]
            && BinaryPrimitives.ReadUInt32LittleEndian(TargetedSkillEventPackets.FromEvent(cuts[2])[0].AsSpan(20)) == 201,
            "Per-victim results lost their metadata or repeated damage.");
        Require(!ScenePlayerTargetSkillAreaPolicy.Contains(new(4, 0), new(9.5f, 0), 5, .5f)
            && ScenePlayerTargetSkillAreaPolicy.Contains(new(4, 0), new(9.49f, 0), 5, .5f),
            "V15 target-size circle equality changed.");
        uint Hp(uint placement) => world.Snapshot().Actors.Single(a => a.ActorId == actors[placement]).CurrentHp;
    }

    private static void VerifyAreaFamilies()
    {
        foreach (var shape in new uint[] { 1, 9, 16 })
        {
            var clock = new Clock();
            ScenePoint[] positions = shape == 9
                ? [new(4, 0), new(6, 0), new(8, 0), new(10, 0), new(6, 1), new(5, 0)]
                : [new(4, 0), new(7, 0), new(4, 4), new(-4, 0), new(12, 0), new(5, 0)];
            var placements = positions.Select((position, i) => new LocalScenePlacement((uint)i + 1, (uint)i + 1,
                position, IsOffensiveTarget: i != 5, InitialMaxHp: 1000, InitialLevel: 1, BodyRadius: .1f)).ToArray();
            var world = new SharedSceneInstance(new("area-family-fixture"), placements, clock, combatRandom: new HitRandom());
            Require(PlayerOffensiveCacheSnapshot.TryCreate(CharacterInitialProfile.Create(4), out var cache), "Area family source failed.");
            var player = world.RegisterPlayer(1, 1, new(0, 0), 351, 351, offensiveCache: cache);
            var actors = world.Snapshot().Actors.Where(a => a.Kind == SceneActorKind.Biology)
                .ToDictionary(a => a.PlacementId, a => a.ActorId);
            Require(world.TryGetBiologyCombatTarget(player, actors[1], out var target), "Area family designated target failed.");
            var definition = new CurrentTargetedSkillDefinition(51502, 4, 2030, 51502, 35, 0, 2, 5, 0, 1,
                new(100, 0, 0, 0, 0, 0, 0, 0, 0), "synthetic-spell", "synthetic-formula", [])
            { Presentation = new(0, 0, 1) };
            var profile = new ScenePlayerTargetSkillProfile(definition, new(1, 1, 100, 0, 100, 0, 0), cache!,
                [TimeSpan.FromMilliseconds(100)], 35, 12, 20, "explicit synthetic geometry")
            {
                Area = new(shape == 16 ? 90 : shape == 9 ? 2.1f : 2,
                    Enumerable.Range(1, positions.Length).ToDictionary(i => (uint)i, _ => TargetAttributes),
                    state => state.IsComplete && state.Stacks.Count == 0, "bounded synthetic recipients")
                { ShapeMode = shape, ForwardRange = 10, ChainLinks = 3, ChainSpeed = 30 }
            };
            Require(world.TryBeginPlayerTargetSkill(player, target!, TargetAttributes, profile, () => new(true), out _) is null,
                "Area family cast failed.");
            clock.Advance(TimeSpan.FromMilliseconds(100)); world.DispatchPlayerTargetSkills();
            if (shape == 9)
                for (var tick = 0; tick < 8; tick++)
                { clock.Advance(TimeSpan.FromMilliseconds(100)); world.DispatchPlayerTargetSkills(); }
            var hits = world.Snapshot().PlayerSkillEvents!.Where(e => e.Kind == SceneOrdinaryCombatEventKind.CutCommitted)
                .Select(e => e.Plan.TargetActorId).ToArray();
            uint[] expected = shape == 9 ? [actors[1], actors[2], actors[5]]
                : shape == 16 ? [actors[1], actors[2], actors[3]] : [actors[1], actors[2]];
            Require(hits.SequenceEqual(expected) && hits.Distinct().Count() == hits.Length,
                $"Shape {shape} selected wrong recipients, exceeded its links, or struck an ally: " + string.Join(',', hits));
        }
    }

    private static CandidatePlayerSkillElementModifiers EmptyElements => new(false, 0, 0, 0, short.MaxValue,
        0, 0, 0, false, 0, 0, 0, "explicit synthetic ordinary element baseline");

    private static void VerifyCurrentRuntimeElementsAtImpact()
    {
        var path = Path.Combine("work", "runtime", "sqlite", "impact_client_18_0_1_58.db");
        if (!File.Exists(path)) return;
        var resources = new ClientResourceCatalog(path,
            "21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2",
            "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388");
        var programs = new ClientCombatEffectProgramCatalog(new(resources), new(resources));
        var f = new Fixture();
        var source = new CombatEffectEntity(f.Player.ActorId, f.Player.Token);
        var target = new CombatEffectEntity(f.Target.Actor.ActorId, f.Target.Incarnation);
        var effects = new CandidateCombatEffectRuntime(programs.Get, (definition, caster, victim) => null,
            bound => 0, (definition, caster, victim) => null);
        effects.RegisterOwner(source, SceneKnownEnchantState.KnownEmpty);
        effects.RegisterOwner(target, SceneKnownEnchantState.KnownEmpty);
        var reads = 0;
        f.Profile = f.Profile with
        {
            // Controlled damage/timing fixture; actual canonical effect graph.
            Definition = f.Profile.Definition with { Damage = f.Profile.Definition.Damage with { Attribute = 4 } },
            Elements = new(context =>
            {
                reads++;
                Require(context.Source == f.Player && context.Target.Incarnation == f.Target.Incarnation
                    && context.At == TimeSpan.FromMilliseconds(200), "Element resolution lost first-impact identity/time.");
                return CandidateCombatEffectElementComposition.Compose(context.SpellElement, 0, EmptyElements,
                    effects.ElementState(source), effects.ElementState(target), true, "canonical current cannon effects, qualified fixture");
            }, "explicit scene fixture effect owner")
        };
        Require(f.Begin(() => new(true), out _) is null && reads == 0,
            "The cast cached its element owner at start instead of first impact.");
        f.Clock.Advance(TimeSpan.FromMilliseconds(100));
        Require(effects.ApplyBatch(new[]
        {
            new CandidateCombatEffectApplication(120675, source, target, 1, 1, 50),
            new CandidateCombatEffectApplication(120678, source, target, 1, 1, 1)
        }, TimeSpan.FromMilliseconds(100)).Accepted, "Canonical pre-impact effect graph failed.");
        f.Clock.Advance(TimeSpan.FromMilliseconds(100));
        effects.Advance(TimeSpan.FromMilliseconds(200));
        Require(f.World.DispatchPlayerTargetSkills() == 1 && reads == 1 && f.Hp == 947,
            "The first hit did not consume the current source+3 and target+3 ice rates.");
        effects.RemoveIds(source, new uint[] { 120679 });
        effects.RemoveIds(target, new uint[] { 120675 });
        f.Clock.Advance(TimeSpan.FromMilliseconds(200));
        Require(f.World.DispatchPlayerTargetSkills() == 1 && reads == 1 && f.Hp == 894,
            "A later cut recomputed the already resolved action or discarded its captured total/remainder.");
    }

    private static void VerifyPerVictimElementsAndUnknownBranch()
    {
        foreach (var unknownSecond in new[] { false, true })
        {
            var clock = new Clock();
            var random = new HitRandom();
            var world = new SharedSceneInstance(new("element-area-fixture"),
            [
                new(1, 1, new(4, 0), IsOffensiveTarget: true, InitialMaxHp: 1000, InitialLevel: 1, BodyRadius: .5f),
                new(2, 2, new(5, 0), IsOffensiveTarget: true, InitialMaxHp: 1000, InitialLevel: 1, BodyRadius: .5f)
            ], clock, combatRandom: random);
            Require(PlayerOffensiveCacheSnapshot.TryCreate(CharacterInitialProfile.Create(4), out var cache), "Element area cache failed.");
            var player = world.RegisterPlayer(1, 1, new(0, 0), 351, 351, offensiveCache: cache);
            var actors = world.Snapshot().Actors.Where(a => a.Kind == SceneActorKind.Biology)
                .ToDictionary(a => a.PlacementId, a => a.ActorId);
            Require(world.TryGetBiologyCombatTarget(player, actors[1], out var target), "Element area target failed.");
            var definition = new CurrentTargetedSkillDefinition(51502, 4, 2030, 51502, 35, 0, 2, 5, 0, 1,
                new(100, 0, 0, 0, 4, 0, 0, 0, 0), "synthetic-spell", "synthetic-formula", [])
            { Presentation = new(0, 0, 1) };
            var reads = new List<uint>();
            var profile = new ScenePlayerTargetSkillProfile(definition, new(1, 1, 100, 0, 100, 0, 0), cache!,
                [TimeSpan.FromMilliseconds(200)], 35, 12, 6.5f, "explicit per-victim fixture")
            {
                Area = new(5, new Dictionary<uint, CandidatePlayerMeleeTarget> { [1] = TargetAttributes, [2] = TargetAttributes },
                    state => state.IsComplete, "explicit target-circle fixture"),
                Elements = new(context =>
                {
                    reads.Add(context.Target.Actor.ActorId);
                    if (context.Target.Actor.ActorId == actors[2] && unknownSecond) return null;
                    return EmptyElements with { TargetSpellElementRate = context.Target.Actor.ActorId == actors[2] ? (short)100 : (short)0 };
                }, "qualified per-victim received-rate fixture")
            };
            Require(world.TryBeginPlayerTargetSkill(player, target!, TargetAttributes, profile, () => new(true), out _) is null,
                "A qualified live element source could not reserve a skill.");
            clock.Advance(TimeSpan.FromMilliseconds(200));
            var committed = world.DispatchPlayerTargetSkills();
            var hp = world.Snapshot().Actors.Where(a => a.Kind == SceneActorKind.Biology).ToDictionary(a => a.PlacementId, a => a.CurrentHp);
            Require(reads.SequenceEqual(new[] { actors[1], actors[2] }), "Area targets shared or skipped an element source read.");
            Require(unknownSecond ? committed == 0 && hp[1] == 1000 && hp[2] == 1000
                : committed == 2 && hp[1] == 900 && hp[2] == 800,
                "Per-victim received rates were shared, or an unknown later owner left a partial area HP commit.");
            Require(unknownSecond ? random.Calls == 0 : random.Calls == 4,
                "An unavailable later owner consumed random damage state before the complete target set was qualified.");
            Require(world.DispatchPlayerTargetSkills() == 0, "A completed or unqualified element action was repeated.");
        }
    }

    private static void VerifyEffectsAtExactHitAfterDamage()
    {
        Require(new[] { "hit", "hit_l", "hit_r", "fhit" }.All(CandidatePlayerSkillEffectTiming.IsEffectKey)
            && new[] { "_hit1", "_hit2", "_fhit", "hit_l1", "HIT", "" }.All(name => !CandidatePlayerSkillEffectTiming.IsEffectKey(name)),
            "The exact-name native effect flag became substring matching or lost hit_l/hit_r/fhit.");
        var resources = new ClientResourceCatalog("work/runtime/sqlite/impact_client_18_0_1_58.db",
            "21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2",
            "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388");
        var programs = new ClientCombatEffectProgramCatalog(new(resources), new(resources));
        var f = new Fixture();
        var source = new CombatEffectEntity(f.Player.ActorId, f.Player.Token);
        var target = new CombatEffectEntity(f.Target.Actor.ActorId, f.Target.Incarnation);
        var runtime = new CandidateCombatEffectRuntime(programs.Get, (_, _, _) => null, _ => 0, (_, _, _) => null);
        runtime.RegisterOwner(source, SceneKnownEnchantState.KnownEmpty);
        runtime.RegisterOwner(target, SceneKnownEnchantState.KnownEmpty);
        var calls = 0;
        var keys = new[] { false, true };
        f.Profile = f.Profile with
        {
            Definition = f.Profile.Definition with { EnchantId = 120675, EffectIds = [120675] },
            EffectKeys = keys,
            Effects = new(contexts =>
            {
                calls++;
                var context = contexts.Single();
                Require(context.SliceIndex == 1 && context.At == TimeSpan.FromMilliseconds(400)
                    && context.HpBefore == 950 && context.HpAfter == 900
                    && context.Plan.TargetIncarnation == target.Incarnation
                    && runtime.Snapshot(target).Count == 0,
                    "The effect phase borrowed first-cut timing, stale target identity or post-effect HP.");
                return runtime.PrepareBatch([new(120675, source, target, 1, 1, 50)], context.At);
            }, "qualified exact-hit effect graph fixture"),
            BuffNotifications = new((result, _) => result.Transitions.Select(t =>
            {
                var instance = t.Change.After ?? t.Change.Before;
                return new CurrentEffectBuffBinding(instance.InstanceId, t.Owner,
                    new(instance.Stack, 0, 3, 77, 0), 941, "explicit current wire metadata fixture");
            }).ToArray(), "qualified current notification fixture")
        };
        Require(f.Begin(() => new(true), out _) is null, "Effect-phase fixture failed to start.");
        keys[0] = true; keys[1] = false;
        f.Clock.Advance(TimeSpan.FromMilliseconds(200));
        Require(f.World.DispatchPlayerTargetSkills() == 1 && f.Hp == 950 && calls == 0,
            "The first auxiliary key applied effects or the caller mutated a reserved key mask.");
        f.Clock.Advance(TimeSpan.FromMilliseconds(200));
        Require(f.World.DispatchPlayerTargetSkills() == 1 && f.Hp == 900 && calls == 1
            && runtime.Snapshot(target).Single().Definition.EffectId == 120675,
            "The exact-hit damage and captured effect graph did not both commit.");
        var cut = f.World.Snapshot().PlayerSkillEvents!.Last();
        Require(cut.BuffNotifications.Count == 1 && cut.BuffNotifications[0].Owner == target
            && cut.BuffNotifications[0].Binding.Presentation is { Field58: 3, Field60: 77 }
            && BinaryPrimitives.ReadUInt16LittleEndian(cut.BuffNotifications[0].Render(cut.At, 1)) == BuffPackets.AddMessage,
            "Committed native effect notifications lost explicit metadata or their actual receiver.");
        Require(cut.Effects is { Accepted: true } && cut.Effects.Transitions.Count == 1
            && f.World.TryGetBiologyEnchantState(f.Player, f.Target, out var known)
            && known!.Stacks[120675] == 1 && f.World.DispatchPlayerTargetSkills() == 0 && calls == 1,
            "The effect receipt/scene state was lost or a completed cut replayed its effects.");
        var invalid = new Fixture();
        invalid.Profile = invalid.Profile with { Effects = f.Profile.Effects };
        var resourceCalls = 0;
        try { invalid.Begin(() => { resourceCalls++; return new(true); }, out _); throw new Exception("Unmapped mask accepted."); }
        catch (ArgumentException) { }
        Require(resourceCalls == 0, "An unmapped effect phase consumed cast resources before qualification.");
        var miss = new Fixture(combatRandom: new MissRandom());
        var missCalls = 0;
        miss.Profile = miss.Profile with
        {
            Attacker = miss.Profile.Attacker with { FinalHitRatePercent = -50 },
            EffectKeys = [true, true],
            Effects = new(_ => { missCalls++; throw new InvalidOperationException("Miss must not execute effects."); },
                "mapped miss fixture")
        };
        Require(miss.Begin(() => new(true), out _) is null, "Miss-effect fixture failed to start.");
        miss.Clock.Advance(TimeSpan.FromMilliseconds(200));
        Require(miss.World.DispatchPlayerTargetSkills() == 1 && miss.Hp == 1000 && missCalls == 0,
            "A miss applied its exact-hit effect or changed HP.");
        foreach (var wrongRoot in new[] { true, false })
        {
            var mismatch = new Fixture();
            var own = new CombatEffectEntity(mismatch.Player.ActorId, mismatch.Player.Token);
            var victim = new CombatEffectEntity(mismatch.Target.Actor.ActorId, mismatch.Target.Incarnation);
            var graph = new CandidateCombatEffectRuntime(programs.Get, (_, _, _) => null, _ => 0, (_, _, _) => null);
            graph.RegisterOwner(own, SceneKnownEnchantState.KnownEmpty);
            graph.RegisterOwner(victim, SceneKnownEnchantState.KnownEmpty);
            var rootIds = new uint[] { 120675 };
            mismatch.Profile = mismatch.Profile with
            {
                Definition = mismatch.Profile.Definition with { EnchantId = 120675, EffectIds = rootIds },
                EffectKeys = [true, false],
                Effects = new(contexts => graph.PrepareBatch([new(wrongRoot ? 120678u : 120675u,
                    wrongRoot ? own : victim, wrongRoot ? victim : own, 1, 1, 50)], contexts[0].At),
                    "deliberately mismatched spell root fixture")
            };
            Require(mismatch.Begin(() => new(true), out _) is null, "Root-mismatch fixture failed to start.");
            rootIds[0] = 120678;
            mismatch.Clock.Advance(TimeSpan.FromMilliseconds(200));
            Require(mismatch.World.DispatchPlayerTargetSkills() == 0 && mismatch.Hp == 1000
                && graph.Snapshot(own).Count == 0 && graph.Snapshot(victim).Count == 0,
                "An injected root ID, swapped root owner or mutated reserved vector committed HP/effects.");
            var fault = mismatch.World.ReadPlayerTargetSkillFaults().Single();
            Require(fault.Reason == "skill-effect-spell-root-mismatch" && fault.Source == mismatch.Player
                && fault.SkillId == mismatch.Profile.Definition.SkillId && fault.TargetActorId == victim.ActorId
                && mismatch.World.ReadPlayerTargetSkillFaults(fault.Sequence).Count == 0,
                "A post-start effect rejection became silent or lost its source/cast diagnostic cursor.");
        }
        foreach (var reentry in new[] { false, true })
        {
            var rejected = new Fixture();
            var own = new CombatEffectEntity(rejected.Player.ActorId, rejected.Player.Token);
            var victim = new CombatEffectEntity(rejected.Target.Actor.ActorId, rejected.Target.Incarnation);
            var graph = new CandidateCombatEffectRuntime(programs.Get, (_, _, _) => null, _ => 0, (_, _, _) => null);
            graph.RegisterOwner(own, SceneKnownEnchantState.KnownEmpty);
            graph.RegisterOwner(victim, SceneKnownEnchantState.KnownEmpty);
            rejected.Profile = rejected.Profile with
            {
                Definition = rejected.Profile.Definition with { EnchantId = 120675, EffectIds = [120675] },
                EffectKeys = [true, false],
                Effects = new(contexts => graph.PrepareBatch([new(120675, own, victim, 1, 1, 50)], contexts[0].At),
                    "qualified notification rollback fixture"),
                BuffNotifications = new((_, _) =>
                {
                    if (reentry) rejected.World.Snapshot();
                    return Array.Empty<CurrentEffectBuffBinding>();
                }, "deliberate missing metadata or scene reentry")
            };
            Require(rejected.Begin(() => new(true), out _) is null, "Notification failure fixture could not start.");
            rejected.Clock.Advance(TimeSpan.FromMilliseconds(200));
            Require(rejected.World.DispatchPlayerTargetSkills() == 0 && rejected.Hp == 1000
                && graph.Snapshot(victim).Count == 0
                && rejected.World.Snapshot().PlayerSkillEvents!.All(e => e.Kind == SceneOrdinaryCombatEventKind.Started)
                && rejected.World.ReadPlayerTargetSkillFaults().Single().Reason.StartsWith("skill-buff-notification-adapter-error:"),
                "Unknown buff metadata or a reentrant adapter committed HP/effects or published a partial cut.");
        }
    }

    private static void VerifyEffectAreaProposalRejectsWholeCut()
    {
        var resources = new ClientResourceCatalog("work/runtime/sqlite/impact_client_18_0_1_58.db",
            "21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2",
            "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388");
        var programs = new ClientCombatEffectProgramCatalog(new(resources), new(resources));
        foreach (var unknownSecond in new[] { false, true })
        {
            var clock = new Clock();
            var world = new SharedSceneInstance(new("effect-area-fixture"),
            [new(1, 1, new(4, 0), IsOffensiveTarget: true, InitialMaxHp: 1000, InitialLevel: 1, BodyRadius: .5f),
             new(2, 2, new(5, 0), IsOffensiveTarget: true, InitialMaxHp: 1000, InitialLevel: 1, BodyRadius: .5f)], clock, combatRandom: new HitRandom());
            PlayerOffensiveCacheSnapshot.TryCreate(CharacterInitialProfile.Create(4), out var cache);
            var player = world.RegisterPlayer(1, 1, new(0, 0), 351, 351, offensiveCache: cache);
            var actors = world.Snapshot().Actors.Where(a => a.Kind == SceneActorKind.Biology).OrderBy(a => a.PlacementId).ToArray();
            world.TryGetBiologyCombatTarget(player, actors[0].ActorId, out var primary);
            var source = new CombatEffectEntity(player.ActorId, player.Token);
            var targets = actors.Select(a => { world.TryGetBiologyCombatTarget(player, a.ActorId, out var t); return t!; }).ToArray();
            var runtime = new CandidateCombatEffectRuntime(programs.Get,
                (_, _, target) => unknownSecond && target.ActorId == actors[1].ActorId ? "fixture-second-victim-admission-unknown" : null,
                _ => 0, (_, _, _) => null);
            runtime.RegisterOwner(source, SceneKnownEnchantState.KnownEmpty);
            foreach (var target in targets) runtime.RegisterOwner(new(target.Actor.ActorId, target.Incarnation), SceneKnownEnchantState.KnownEmpty);
            var definition = new CurrentTargetedSkillDefinition(51502, 4, 2030, 51502, 35, 0, 2, 5, 0, 1,
                new(100, 0, 0, 0, 0, 0, 0, 0, 0), "synthetic-spell", "synthetic-formula", [])
                { Presentation = new(0, 0, 1), EnchantId = 120675, EffectIds = [120675] };
            var calls = 0;
            var profile = new ScenePlayerTargetSkillProfile(definition, new(1, 1, 100, 0, 100, 0, 0), cache!,
                [TimeSpan.FromMilliseconds(200)], 35, 12, 6.5f, "explicit area effect fixture")
            {
                EffectKeys = [true],
                Area = new(5, new Dictionary<uint, CandidatePlayerMeleeTarget> { [1] = TargetAttributes, [2] = TargetAttributes },
                    state => state.IsComplete, "qualified target-circle fixture"),
                Effects = new(contexts =>
                {
                    calls++;
                    Require(contexts.Count == 2 && contexts.All(c => c.HpBefore == 1000 && c.HpAfter == 900),
                        "The complete area graph did not qualify every victim before HP.");
                    return runtime.PrepareBatch(contexts.Select(context => new CandidateCombatEffectApplication(
                        120675, source,
                        new(context.Plan.TargetActorId, context.Plan.TargetIncarnation), 1, 1, 50)), contexts[0].At);
                }, "mapped canonical target-only area effects fixture; independent captured damage and fixed RNG", AreaBatchQualified: true)
            };
            var resourceCalls = 0;
            var unqualified = profile with { Effects = profile.Effects! with { AreaBatchQualified = false } };
            try
            {
                world.TryBeginPlayerTargetSkill(player, primary!, TargetAttributes, unqualified,
                    () => { resourceCalls++; return new(true); }, out _);
                throw new Exception("Unqualified area effect ordering was accepted.");
            }
            catch (ArgumentException) { }
            Require(resourceCalls == 0, "Unqualified area effect ordering consumed cast resources.");
            Require(world.TryBeginPlayerTargetSkill(player, primary!, TargetAttributes, profile, () => new(true), out _) is null,
                "Area effect fixture failed to start.");
            clock.Advance(TimeSpan.FromMilliseconds(200));
            var committed = world.DispatchPlayerTargetSkills();
            var hp = world.Snapshot().Actors.Where(a => a.Kind == SceneActorKind.Biology).Select(a => a.CurrentHp).ToArray();
            Require(calls == 1 && (unknownSecond ? committed == 0 && hp.All(h => h == 1000)
                    : committed == 2 && hp.All(h => h == 900))
                && targets.All(t => runtime.Snapshot(new(t.Actor.ActorId, t.Incarnation)).Count == (unknownSecond ? 0 : 1)),
                "An unknown later effect owner left a partial HP/effect commit across area victims.");
            Require(world.Snapshot().PlayerSkillEvents!.Count(e => e.Effects is not null) == (unknownSecond ? 0 : 1),
                "An area graph receipt was duplicated per target or an aborted graph was published.");
            Require(unknownSecond ? world.ReadPlayerTargetSkillFaults().Single().Reason == "fixture-second-victim-admission-unknown"
                : world.ReadPlayerTargetSkillFaults().Count == 0,
                "A failed area graph discarded its exact gap or a successful cast produced a false fault.");
        }
    }

    private static async Task VerifyNativeTransport()
    {
        var f = new Fixture();
        var otherLease = f.World.RegisterPlayer(2, 2, new(0, 0), 351, 351);
        await using var owner = await Transport.Open(f.Scene, f.Player);
        await using var other = await Transport.Open(f.Scene, otherLease);
        Require(await owner.Refresh() && await other.Refresh(), "Initial skill observers were rejected.");
        await owner.Drain(); await other.Drain();
        Require(f.Begin(() => new(true), out var plan) is null && plan is not null, "The transport cast fixture failed.");
        Require(await owner.Refresh() && await other.Refresh(), "Skill observers expired on start.");
        var started = await owner.Drain();
        Require(started.Count == 2 && Id(started[0]) == SkillCastPackets.StartMessage
            && started[0].Length == 14 && Id(started[1]) == SkillCastPackets.ActionMessage
            && started[1].Length == 39
            && BinaryPrimitives.ReadUInt32LittleEndian(started[1].AsSpan(2)) == plan!.CastId
            && BinaryPrimitives.ReadUInt32LittleEndian(started[1].AsSpan(6)) == f.Target.Actor.ActorId,
            "Native start/action ordering, width or cast/target identity differs.");
        Require((await other.Drain()).Count == 0, "Another observer received an own-player skill start.");
        f.Clock.Advance(TimeSpan.FromMilliseconds(200));
        Require(f.World.DispatchPlayerTargetSkills() == 1, "The first transport cut was not committed.");
        Require(await owner.Refresh() && await other.Refresh(), "Skill observers expired at cut.");
        var cut = await owner.Drain();
        Require(cut.Count == 2 && Id(cut[0]) == ActorStatePackets.PropertyDeltaMessage
            && Id(cut[1]) == SkillResultPackets.Message, "A skill cut duplicated HP or lost result order.");
        Hp(cut[0], f.Target.Actor.ActorId, -50);
        Result(cut[1], f, 50);
        var visibleHp = await other.Drain();
        Require(visibleHp.Count == 1, "Another own-player bridge consumed this skill result.");
        Hp(visibleHp[0], f.Target.Actor.ActorId, -50);
        Require(await owner.Refresh() && (await owner.Drain()).Count == 0,
            "An unchanged snapshot replayed a skill cut or HP.");
        // A cut's metadata remains an explicit current mapping, not a global tail default.
        var item = f.World.Snapshot().PlayerSkillEvents!.Last();
        var unsupported = item with
        {
            Plan = item.Plan with
            { Profile = item.Plan.Profile with { Definition = item.Plan.Profile.Definition with { Presentation = null } } }
        };
        try { TargetedSkillEventPackets.FromEvent(unsupported); throw new Exception("Missing metadata encoded successfully."); }
        catch (ArgumentException) { }
    }

    private static async Task VerifyBuffNativeTransport(bool ordered)
    {
        var resources = new ClientResourceCatalog("work/runtime/sqlite/impact_client_18_0_1_58.db",
            "21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2",
            "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388");
        var programs = new ClientCombatEffectProgramCatalog(new(resources), new(resources));
        var f = new Fixture();
        var caster = new CombatEffectEntity(f.Player.ActorId, f.Player.Token);
        var target = new CombatEffectEntity(f.Target.Actor.ActorId, f.Target.Incarnation);
        var graph = new CandidateCombatEffectRuntime(programs.Get, (_, _, _) => null, _ => 0, (_, _, _) => null);
        graph.RegisterOwner(caster, SceneKnownEnchantState.KnownEmpty);
        graph.RegisterOwner(target, SceneKnownEnchantState.KnownEmpty);
        f.Profile = f.Profile with
        {
            Definition = f.Profile.Definition with { EnchantId = 120675, EffectIds = [120675] },
            EffectKeys = [true, false],
            Effects = ordered ? null : new(contexts => graph.PrepareBatch([new(120675, caster, target, 1, 1, 50)], contexts[0].At),
                "native buff transport fixture"),
            OrderedEffects = ordered ? new(graph,
                (context, _) => new(context.Profile.Attacker, TargetAttributes, EmptyElements),
                (_, _) => [new(120675, caster, target, 1, 1, 50)],
                "ordered native buff transport fixture") : null,
            BuffNotifications = new((result, _) => result.Transitions.Select(t =>
            {
                var instance = t.Change.After ?? t.Change.Before;
                return new CurrentEffectBuffBinding(instance.InstanceId, t.Owner,
                    new(instance.Stack, 0, 3, 77, 0), 941, "explicit native wire metadata fixture");
            }).ToArray(), "native notification fixture")
        };
        var otherLease = f.World.RegisterPlayer(2, 2, new(0, 1), 100, 100);
        await using var owner = await Transport.Open(f.Scene, f.Player);
        await using var other = await Transport.Open(f.Scene, otherLease);
        Require(await owner.Refresh() && await other.Refresh(), "Buff observers failed to enter.");
        await owner.Drain(); await other.Drain();
        Require(f.Begin(() => new(true), out _) is null, "Native buff cast failed to start.");
        await owner.Refresh(); await other.Refresh(); await owner.Drain(); await other.Drain();
        f.Clock.Advance(TimeSpan.FromMilliseconds(200));
        Require(f.World.DispatchPlayerTargetSkills() == 1 && await owner.Refresh() && await other.Refresh(),
            "Native buff cut or refresh failed.");
        var ownPackets = await owner.Drain(); var otherPackets = await other.Drain();
        var expected = BuffPackets.AddFinite(target.ActorId, 120675, 5000, 941, new(1, 0, 3, 77, 0), 1);
        Require(ownPackets.Count(p => Id(p) == BuffPackets.AddMessage) == 1
            && otherPackets.Count(p => Id(p) == BuffPackets.AddMessage) == 1
            && ownPackets.Any(p => p.SequenceEqual(expected)) && otherPackets.Any(p => p.SequenceEqual(expected))
            && ownPackets.Any(p => Id(p) == SkillResultPackets.Message)
            && otherPackets.All(p => Id(p) != SkillResultPackets.Message),
            "Committed buff did not reach each known observer once, or leaked foreign skill results.");
        Require(await owner.Refresh() && await other.Refresh()
            && (await owner.Drain()).Count == 0 && (await other.Drain()).Count == 0,
            "Repeated scene refresh replayed a committed buff notification.");

        IReadOnlyList<CurrentEffectBuffBinding> Bind(CandidateEffectBatchProposal proposal, uint sourceKey, ushort field60 = 77)
            => proposal.Result.Transitions.Select(t =>
            {
                var instance = t.Change.After ?? t.Change.Before;
                return new CurrentEffectBuffBinding(instance.InstanceId, t.Owner,
                    new(instance.Stack, 0, 3, field60, 0), sourceKey, "explicit standalone current metadata fixture");
            }).ToArray();
        f.Clock.Advance(TimeSpan.FromMilliseconds(900));
        await using var late = await Transport.Open(f.Scene, otherLease);
        Require(await late.Refresh(), "Late buff observer failed.");
        var birth = await late.Drain();
        Require(birth.Count == 2 && Id(birth[0]) == SceneEntityPackets.SpawnMessage
            && birth[1].SequenceEqual(BuffPackets.AddFinite(target.ActorId, 120675, 4100, 941, new(1, 0, 3, 77, 0), 1)),
            "Late observer replayed history or restored a buff before birth/with renewed TTL.");
        f.World.MovePlayer(f.Player, new(100, 0));
        Require(await owner.Refresh(), "Leaving buff target visibility failed.");
        var leave = await owner.Drain();
        Require(leave.Count == 1 && Id(leave[0]) == SceneEntityPackets.RemoveMessage,
            "Visibility removal leaked a new buff or kept its entity registered.");
        f.Clock.Advance(TimeSpan.FromMilliseconds(2000));
        f.World.MovePlayer(f.Player, new(0, 0));
        Require(await owner.Refresh(), "Buff target reentry failed.");
        var returnPackets = await owner.Drain();
        Require(returnPackets.Count == 2 && Id(returnPackets[0]) == SceneEntityPackets.SpawnMessage
            && returnPackets[1].SequenceEqual(BuffPackets.AddFinite(target.ActorId, 120675, 2100, 941, new(1, 0, 3, 77, 0), 2)),
            "Reentered target did not restore exactly its remaining qualified buff after birth.");

        var before = graph.Snapshot(target).Single();
        var wrongRemoval = graph.PrepareRemoval(target, [120675]);
        Require(!f.World.TryCommitCombatEffectState(wrongRemoval, Bind(wrongRemoval, 942))
            && graph.Snapshot(target).Single() == before,
            "A live instance removed the wrong wire source discriminator or partially committed its removal.");
        var unqualified = graph.PrepareBatch([new(120675, caster, target, 1, 1, 20)], f.World.Snapshot().Elapsed);
        Require(!f.World.TryCommitCombatEffectState(unqualified) && graph.Snapshot(target).Single() == before,
            "An unqualified refresh silently retained stale native metadata.");
        var refreshed = graph.PrepareBatch([new(120675, caster, target, 1, 1, 20)], f.World.Snapshot().Elapsed);
        Require(f.World.TryCommitCombatEffectState(refreshed, Bind(refreshed, 941, 78)), "Qualified buff refresh failed.");
        Require(await owner.Refresh() && await other.Refresh() && await late.Refresh(), "Refreshed buff observers failed.");
        var ownerRefresh = await owner.Drain(); var otherRefresh = await other.Drain(); var lateRefresh = await late.Drain();
        Require(ownerRefresh.Count == 1 && otherRefresh.Count == 1 && lateRefresh.Count == 1
            && ownerRefresh[0].SequenceEqual(BuffPackets.AddFinite(target.ActorId, 120675, 2000, 941, new(1, 0, 3, 78, 0), 3))
            && otherRefresh[0].SequenceEqual(BuffPackets.AddFinite(target.ActorId, 120675, 2000, 941, new(1, 0, 3, 78, 0), 2))
            && lateRefresh[0].SequenceEqual(otherRefresh[0]), "Qualified refresh lost its new metadata or replayed the initial duration.");
        var migrated = graph.PrepareBatch([new(120675, caster, target, 1, 1, 20)], f.World.Snapshot().Elapsed);
        Require(f.World.TryCommitCombatEffectState(migrated, Bind(migrated, 943, 78))
            && await owner.Refresh() && await other.Refresh() && await late.Refresh(), "Qualified source migration failed.");
        var ownMigration = await owner.Drain(); var otherMigration = await other.Drain(); var lateMigration = await late.Drain();
        Require(ownMigration.Count == 2 && otherMigration.Count == 2 && lateMigration.Count == 2
            && ownMigration[0].SequenceEqual(BuffPackets.Remove(target.ActorId, 120675, 941, 4))
            && ownMigration[1].SequenceEqual(BuffPackets.AddFinite(target.ActorId, 120675, 2000, 943, new(1, 0, 3, 78, 0), 5))
            && otherMigration[0].SequenceEqual(BuffPackets.Remove(target.ActorId, 120675, 941, 3))
            && otherMigration[1].SequenceEqual(BuffPackets.AddFinite(target.ActorId, 120675, 2000, 943, new(1, 0, 3, 78, 0), 4))
            && lateMigration.Zip(otherMigration).All(pair => pair.First.SequenceEqual(pair.Second)),
            "Source migration must remove-before-add and suppress effect-wide cleanup of the renewed source.");
        f.Clock.Advance(TimeSpan.FromMilliseconds(2000));
        Require(f.World.Snapshot().CombatBuffs!.Active.Count == 0 && graph.Snapshot(target).Count == 0,
            "Natural expiry did not remove the committed instance and its native binding.");
        Require(await owner.Refresh() && await other.Refresh() && await late.Refresh(), "Expired buff observers failed.");
        var ownExpired = await owner.Drain(); var otherExpired = await other.Drain(); var lateExpired = await late.Drain();
        Require(ownExpired.Count == 2 && otherExpired.Count == 2 && lateExpired.Count == 2
            && ownExpired.Zip(BuffPackets.RemoveWithPresentationRefresh(target.ActorId, 120675, 943, 6))
                .All(pair => pair.First.SequenceEqual(pair.Second))
            && otherExpired.Zip(BuffPackets.RemoveWithPresentationRefresh(target.ActorId, 120675, 943, 5))
                .All(pair => pair.First.SequenceEqual(pair.Second))
            && lateExpired.Zip(otherExpired).All(pair => pair.First.SequenceEqual(pair.Second)),
            "Natural expiry lacked ordered removal/presentation refresh per observer: "
                + string.Join(" / ", new[] { ownExpired, otherExpired, lateExpired }
                    .Select(frames => string.Join(',', frames.Select(Convert.ToHexString)))));
        await using var expiredLate = await Transport.Open(f.Scene, otherLease);
        Require(await expiredLate.Refresh(), "Expired late observer failed.");
        var expiredBirth = await expiredLate.Drain();
        Require(expiredBirth.Count == 1 && Id(expiredBirth[0]) == SceneEntityPackets.SpawnMessage,
            "A new observer resurrected an expired buff.");

        var permanent = graph.PrepareBatch([new(120675, caster, caster, 1, 1, -2)], f.World.Snapshot().Elapsed);
        Require(f.World.TryCommitCombatEffectState(permanent, Bind(permanent, 941)), "Permanent own buff grant failed.");
        Require(await owner.Refresh() && await other.Refresh(), "Permanent buff observers failed.");
        var ownPermanent = await owner.Drain();
        Require(ownPermanent.Count == 2 && ownPermanent[0].SequenceEqual(BuffPackets.AddPermanent(caster.ActorId, 120675,
            941, new(1, 0, 3, 77, 0), 7)) && Panel(ownPermanent, 1266) == 3 && (await other.Drain()).Count == 0,
            "Permanent own buff lost its sentinel or leaked to an unregistered other-player appearance.");
        await using var ownReconnected = await Transport.Open(f.Scene, f.Player);
        Require(await ownReconnected.Refresh(), "Own buff restore failed.");
        var restore = await ownReconnected.Drain();
        Require(restore.Count == 3 && restore.Single(p => Id(p) == BuffPackets.AddMessage).SequenceEqual(
            BuffPackets.AddPermanent(caster.ActorId, 120675, 941, new(1, 0, 3, 77, 0), 1)) && Panel(restore, 1266) == 3,
            "A new own connection failed to restore its active permanent instance.");
        Require(f.World.TryCommitCombatEffectState(graph.PrepareRemoval(caster, [120675]))
            && await owner.Refresh() && await ownReconnected.Refresh(), "Standalone tracked buff removal failed.");
        var removed = await owner.Drain(); var restoredRemoved = await ownReconnected.Drain();
        Require(removed.Count == 3 && restoredRemoved.Count == 3 && Panel(removed, 1266) == 0 && Panel(restoredRemoved, 1266) == 0
            && removed.Where(p => !IsPanel(p, 1266)).Zip(BuffPackets.RemoveWithPresentationRefresh(caster.ActorId, 120675, 941, 8))
                .All(pair => pair.First.SequenceEqual(pair.Second))
            && restoredRemoved.Where(p => !IsPanel(p, 1266)).Zip(BuffPackets.RemoveWithPresentationRefresh(caster.ActorId, 120675, 941, 2))
                .All(pair => pair.First.SequenceEqual(pair.Second)),
            "Explicit standalone removal did not use its captured source on each own view.");
        Require(await owner.Refresh() && (await owner.Drain()).Count == 0,
            "Repeated refresh replayed the final buff removal.");
        var reviveGrant = graph.PrepareBatch([new(120675, caster, caster, 1, 1, -2)], f.World.Snapshot().Elapsed);
        Require(f.World.TryCommitCombatEffectState(reviveGrant, Bind(reviveGrant, 941)) && await owner.Refresh(),
            "Revive cleanup buff setup failed.");
        await owner.Drain();
        Require(f.World.TryCommitPlayerHealth(f.Player,
            actor => new ScenePersistedHealth<bool>(true, 0, actor.MaxHp), out _) && await owner.Refresh(),
            "Revive cleanup death setup failed.");
        var deathCleanupPackets = await owner.Drain();
        Require(f.World.TryRevivePlayer(f.Player, new(0, 0),
            actor => new ScenePersistedHealth<bool>(true, 1, actor.MaxHp), out _) && await owner.Refresh(),
            "Revive cleanup commit failed.");
        var revivePackets = await owner.Drain();
        var reviveBuffs = deathCleanupPackets.Concat(revivePackets)
            .Where(packet => Id(packet) is BuffPackets.RemoveMessage or BuffPackets.RemovalRefreshMessage).ToArray();
        Require(reviveBuffs.Length == 2
            && reviveBuffs.Zip(BuffPackets.RemoveWithPresentationRefresh(caster.ActorId, 120675, 941, 10))
                .All(pair => pair.First.SequenceEqual(pair.Second))
            && revivePackets.Any(packet => Id(packet) == PlayerRevivePackets.RevivedMessage),
            "Revival cleared the effect graph without closing its last native buff icon.");
        Require(await owner.Refresh() && (await owner.Drain()).Count == 0,
            "Revival replayed its final buff cleanup.");
        var oldLeaseGrant = graph.PrepareBatch([new(120675, caster, caster, 1, 1, -2)], f.World.Snapshot().Elapsed);
        Require(f.World.TryCommitCombatEffectState(oldLeaseGrant, Bind(oldLeaseGrant, 941)), "Old lease grant failed.");
        var replacement = f.World.RegisterPlayer(f.Player.ActorId, 1, new(0, 0), 351, 351);
        Require(f.World.Snapshot().CombatBuffs!.Active.Count == 0 && !await owner.Refresh(),
            "A replacement lease retained the previous owner's buff binding or accepted its old connection.");
        await using var replacementView = await Transport.Open(f.Scene, replacement);
        Require(await replacementView.Refresh(), "Replacement buff view failed.");
        var replacementPackets = await replacementView.Drain();
        Require(replacementPackets.Count == 1 && Id(replacementPackets[0]) == SceneEntityPackets.SpawnMessage,
            "The replacement lease restored a previous incarnation's buff.");
    }

    private static async Task VerifyUnspawnedTargetHistory()
    {
        var f = new Fixture();
        await using var attached = await Transport.Open(f.Scene, f.Player);
        // The view is attached before the start but has not sent target birth.
        Require(f.Begin(() => new(true), out _) is null && await attached.Refresh(),
            "The unspawned target history fixture failed.");
        var birth = await attached.Drain();
        Require(birth.Count == 1 && Id(birth[0]) == SceneEntityPackets.SpawnMessage,
            "A start referenced a target that this connection had not registered yet.");
        Require(await attached.Refresh() && (await attached.Drain()).Count == 0,
            "Skipped unspawned history replayed after birth.");
        f.Clock.Advance(TimeSpan.FromMilliseconds(200));
        Require(f.World.DispatchPlayerTargetSkills() == 1 && await attached.Refresh(),
            "A known target's later cut failed.");
        var cut = await attached.Drain();
        Require(cut.Count == 2 && Id(cut[0]) == ActorStatePackets.PropertyDeltaMessage
            && Id(cut[1]) == SkillResultPackets.Message,
            "A known target's new result was suppressed with its old unspawned start.");
    }

    private static async Task VerifyTerminalAndLateObserver()
    {
        var f = new Fixture(60);
        f.Profile = f.Profile with { HitOffsets = [TimeSpan.Zero] };
        await using var owner = await Transport.Open(f.Scene, f.Player);
        Require(await owner.Refresh(), "Terminal observer was rejected."); await owner.Drain();
        Require(f.Begin(() => new(true), out _) is null && f.World.DispatchPlayerTargetSkills() == 1,
            "The terminal skill failed to commit.");
        var cut = f.World.Snapshot().PlayerSkillEvents!.Last();
        f.Clock.Advance(TimeSpan.FromMilliseconds(600));
        Require(f.World.Snapshot().RetiredBiology!.Any(a => a.ActorId == f.Target.Actor.ActorId)
            && f.World.OwnsPlayerTargetSkillTarget(cut)
            && !f.World.OwnsPlayerTargetSkillTarget(cut with
            { Plan = cut.Plan with { TargetIncarnation = Guid.NewGuid() } }),
            "Retired skill target lost its incarnation or admitted a wrong target.");
        Require(await owner.Refresh(), "Terminal observer expired.");
        var packets = await owner.Drain();
        Require(packets.Count == 5 && Id(packets[0]) == ActorStatePackets.PropertyDeltaMessage
            && Id(packets[1]) == SkillCastPackets.StartMessage && Id(packets[2]) == SkillCastPackets.ActionMessage
            && Id(packets[3]) == SkillResultPackets.Message && Id(packets[4]) == ActorStatePackets.ControlFlagsMessage,
            "The terminal result did not precede native death flags from the same HP snapshot.");
        Hp(packets[0], f.Target.Actor.ActorId, -60); Result(packets[3], f, 100);
        Require(await owner.Refresh() && (await owner.Drain()).Count == 0,
            "Terminal skill notification repeated.");
        // Runtime cursor starts at the current journal boundary, even for the same live lease.
        await using var late = await Transport.Open(f.Scene, f.Player);
        Require(await late.Refresh() && (await late.Drain()).Count == 0,
            "A late observer replayed terminal skill history.");
        f.Clock.Advance(TimeSpan.FromSeconds(2));
        Require(await owner.Refresh(), "The terminal fade observer expired.");
        var removal = await owner.Drain();
        Require(removal.Count == 1 && Id(removal[0]) == SceneEntityPackets.RemoveMessage,
            "Terminal target removal did not follow the death presentation delay exactly once.");
    }

    private static CandidatePlayerMeleeTarget TargetAttributes { get; } = new(1, 1, 0, 0);
    private sealed class Fixture
    {
        public Clock Clock { get; } = new();
        public ZoneSceneDefinition Scene { get; }
        public SharedSceneInstance World => Scene.World;
        public ScenePlayerLease Player { get; }
        public SceneBiologyCombatTarget Target { get; }
        public ScenePlayerTargetSkillProfile Profile { get; set; }
        public uint Hp => World.Snapshot().Actors.Single(a => a.ActorId == Target.Actor.ActorId).CurrentHp;
        public Fixture(uint targetHp = 1000, ICandidateOrdinaryMeleeRandom? combatRandom = null,
            ScenePlayerCombatAuthority? combatAuthority = null, uint? periodicDefence = null,
            SceneCollisionMap? collision = null, ScenePoint? sourcePosition = null, ScenePoint? targetPosition = null)
        {
            Require(PlayerOffensiveCacheSnapshot.TryCreate(CharacterInitialProfile.Create(4), out var cache),
                "The explicit offensive cache fixture failed.");
            var policy = new LocalScenePolicy(SpawnRadius: 10, DespawnRadius: 15);
            var fields = Enumerable.Repeat("", 71).ToArray();
            fields[0] = "1"; fields[1] = "M1"; fields[10] = "5";
            var definitionRow = new SceneBiologyDefinition(1, "Synthetic", null, "1", fields,
                TemplateMaxHp: targetHp, TemplateLevel: 1, TemplateCategory: 1,
                CandidateCombat: periodicDefence is { } defence ? new(1, 10, false, 0, false, defence, false,
                    "1", 0, "synthetic", "synthetic", "synthetic", "synthetic", fields) : null);
            var targetPoint = targetPosition ?? new(0, 0);
            var map = new SceneMapData(2, "Synthetic", "S002",
                [SceneTestData.Placement(1, definitionRow, targetPoint.X, targetPoint.Y)], [], []) { Collision = collision };
            Scene = ZoneSceneRuntime.CreateSharedScene(map, Clock, policy, combatRandom ?? new HitRandom());
            var world = World;
            Player = world.RegisterPlayer(1, 1, sourcePosition ?? new(0, 0), 351, 351, offensiveCache: cache, combatAuthority: combatAuthority);
            var id = world.Snapshot().Actors.Single(a => a.Kind == SceneActorKind.Biology).ActorId;
            Require(world.TryGetBiologyCombatTarget(Player, id, out var target), "The target capability fixture failed.");
            Target = target!;
            var definition = new CurrentTargetedSkillDefinition(51501, 4, 2010, 11241, 10, 0, 10, 0, 0, 1,
                new(100, 0, 0, 0, 0, 0, 0, 0, 0), "synthetic-spell", "synthetic-formula", [])
            { Presentation = new(0, 0, 1) };
            Profile = new(definition, new(1, 1, 100, 0, 100, 0, 0), cache!,
                [TimeSpan.FromMilliseconds(200), TimeSpan.FromMilliseconds(400)], 10, 2, 10, "synthetic-qualified");
        }
        public ScenePlayerTargetSkillError? Begin(Func<ScenePlayerSkillResourceCommit> commit,
            out ScenePlayerTargetSkillPlan? plan) => World.TryBeginPlayerTargetSkill(Player, Target,
                TargetAttributes, Profile, commit, out plan);
    }
    private static ushort Id(byte[] packet) => BinaryPrimitives.ReadUInt16LittleEndian(packet);
    private static void Hp(byte[] packet, uint actor, int amount)
    {
        var r = new PacketReader(packet);
        Require(r.U16() == ActorStatePackets.PropertyDeltaMessage && r.U32() == actor
            && r.U16() == ActorStatePackets.CurrentHpProperty && unchecked((int)r.U32()) == amount,
            "Skill HP differs from final-minus-sent state."); r.End();
    }
    private static void Result(byte[] packet, Fixture fixture, int amount)
    {
        var r = new PacketReader(packet);
        Require(packet.Length == 26 && r.U16() == SkillResultPackets.Message && r.U16() == 51501
            && r.U32() == fixture.Target.Actor.ActorId && r.U32() == fixture.Player.ActorId
            && unchecked((int)r.U32()) == amount && r.U32() == 1 && r.U32() == 0
            && r.Byte() == 0 && r.Byte() == 1, "S8941 target/source, flags or metadata differs."); r.End();
    }
    private sealed class Clock : TimeProvider
    {
        private long ticks;
        private readonly DateTimeOffset origin = DateTimeOffset.UtcNow;
        public override DateTimeOffset GetUtcNow() => origin.AddTicks(ticks);
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => ticks;
        public void Advance(TimeSpan duration) => ticks += duration.Ticks;
    }
    private sealed class HitRandom : ICandidateOrdinaryMeleeRandom
    {
        public int Calls { get; private set; }
        public int Next(int upperBound) { Calls++; return 0; }
    }
    private sealed class MissRandom : ICandidateOrdinaryMeleeRandom
    {
        public int Next(int upperBound) => upperBound - 1;
    }
    private sealed class Transport(TcpClient client, TcpClient accepted, GameConnection connection,
        Peer peer, ZoneSceneRuntime runtime, CancellationTokenSource timeout, Clock publicationClock) : IAsyncDisposable
    {
        public static async Task<Transport> Open(ZoneSceneDefinition scene, ScenePlayerLease lease)
        {
            var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            var listener = new TcpListener(IPAddress.Loopback, 0); listener.Start();
            try
            {
                var accept = listener.AcceptTcpClientAsync(timeout.Token); var client = new TcpClient();
                await client.ConnectAsync(IPAddress.Loopback, ((IPEndPoint)listener.LocalEndpoint).Port, timeout.Token);
                var accepted = await accept; var connection = new GameConnection(accepted.GetStream());
                var handshake = connection.HandshakeAsync(timeout.Token);
                var peer = await Peer.OpenAsync(client.GetStream(), timeout.Token); await handshake;
                var publicationClock = new Clock();
                return new(client, accepted, connection, peer,
                    new(scene, lease, buffPublisher: new(timeProvider: publicationClock)), timeout, publicationClock);
            }
            finally { listener.Stop(); }
        }
        public Task<bool> Refresh() => runtime.RefreshAsync(connection, timeout.Token);
        public async Task<IReadOnlyList<byte[]>> Drain()
        {
            var packets = new List<byte[]>();
            async Task ReadBoundary()
            {
                await connection.SendAsync(new PacketWriter(65535).Build(), timeout.Token);
                while (true)
                {
                    var packet = await peer.ReadAsync(timeout.Token, includeBuffRemovalRefresh: true);
                    if (Id(packet) == 65535) return;
                    packets.Add(packet);
                }
            }
            await ReadBoundary();
            if (packets.Any(packet => Id(packet) == BuffPackets.RemoveMessage))
            {
                Require(packets.All(packet => Id(packet) != BuffPackets.RemovalRefreshMessage),
                    "Skill buff presentation refresh ran in the immediate removal turn.");
                publicationClock.Advance(BuffDisplayLifecycle.RemovalRefreshDelay);
                Require(await runtime.RefreshAsync(connection, timeout.Token), "Deferred buff observer lost its lease.");
                await ReadBoundary();
            }
            return packets;
        }
        public async ValueTask DisposeAsync()
        {
            await timeout.CancelAsync(); await runtime.DisposeAsync(); await connection.DisposeAsync();
            accepted.Dispose(); client.Dispose(); timeout.Dispose();
        }
    }
    private static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }
}
