using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class FiveServiceLiveProtocolTests
{
    private sealed record ExpertSelectionInput(long At, DateTimeOffset Utc, ushort Opcode, string Hex, short TargetBranch);

    // Independent retained session: one public C64683, no casts, grants or XP.
    // Reuse the existing real-XP reader/projection/receipt helpers, not its producer.
    internal static async Task RetainedExpertSelection()
    {
        string Required(string key) => Environment.GetEnvironmentVariable("HXSY_EXPERT_SELECT_" + key)
            ?? throw new InvalidDataException("Explicit expert selection option is missing: " + key);
        ushort Level(string key)
        {
            Require(ushort.TryParse(Required(key), NumberStyles.None, CultureInfo.InvariantCulture, out var value)
                && value is > 0 and <= 255, "Expected branch level must be an exact integer1..255.");
            return value;
        }
        ulong Experience(string key)
        {
            Require(long.TryParse(Required(key), NumberStyles.None, CultureInfo.InvariantCulture, out var value)
                && value >= 0, "Expected branch XP must be an exact integer0..signed64 maximum.");
            return checked((ulong)value);
        }
        var selector = Required("PROFESSION");
        Require(short.TryParse(Required("TARGET_BRANCH"), NumberStyles.None, CultureInfo.InvariantCulture, out var targetBranch)
            && targetBranch is 0 or 1, "Target expert branch must be0/1.");
        Require(short.TryParse(Required("EXPECTED_SELECTED"), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var expectedSelected)
            && expectedSelected is >= -1 and <= 1 && expectedSelected != targetBranch,
            "Expected selected branch must be-1/0/1 and differ from the requested target; no same-branch substitute.");
        var expectedLevels = new[] { Level("EXPECTED_LEFT_LEVEL"), Level("EXPECTED_RIGHT_LEVEL") };
        var expectedExperience = new[] { Experience("EXPECTED_LEFT_EXPERIENCE"), Experience("EXPECTED_RIGHT_EXPERIENCE") };
        var evidence = Path.GetFullPath(Required("EVIDENCE"));
        Require(!Directory.Exists(evidence), "Preserve prior expert-selection evidence; choose a fresh run.");
        Directory.CreateDirectory(evidence);
        var resources = Resources(); var skills = new ClientSkillCatalog(resources);
        var route = RetainedSkillAcceptanceRosterCatalog.Resolve(resources, selector);
        await using var roster = new PersistentCombatRoster(Directory.GetCurrentDirectory(), 1,
            route.Professions, route.JournalName, readExistingOnly: true);
        var member = roster.LoadExisting().Single(value => value.Character.ClassId == route.ClassMask);
        var character = member.Character;
        var beforeOwner = roster.ReadOwner(character);
        Require(!beforeOwner.OwnerPresent && beforeOwner.LeaseUntilUtcMs == 0 && HasConfirmedArchiveRelease(roster.Target, character),
            "The retained exact old owner must have its real Confirmed release.");
        var before = ReadExpertXpSnapshot(roster.Target, character);
        var experts = new ClientWeaponExpertCatalog(resources);
        before.Profile.WeaponExpert.Validate();
        Require(before.Profile.ClassMask == route.ClassMask && before.Profile.Level >= experts.OpeningLevel,
            "The retained profile must have the actual main profession and opened expert feature.");
        if (!before.Profile.WeaponExpert.Weapons.TryGetValue(route.ClassMask, out var branches) || branches.Count != 2)
            throw new InvalidDataException("The retained main profession must already contain both actual expert branches; this runner never creates them.");
        var expectedBeforeMatched = before.Profile.WeaponExpert.SelectedBranch == expectedSelected
            && Enumerable.Range(0, 2).All(side => branches[side].Level == expectedLevels[side]
                && branches[side].Experience == expectedExperience[side]);
        var preflightUtc = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        await Write("expected-before.json", new { route.Filter, route.ClassMask, character.Id, TargetBranch = targetBranch,
            ExpectedSelected = expectedSelected, ExpectedLevels = expectedLevels, ExpectedExperience = expectedExperience,
            ActualExpertState = before.Profile.WeaponExpert, ExpectedBeforeMatched = expectedBeforeMatched,
            BeforeOwner = beforeOwner, ReadUtc = before.Utc, PreflightUtcMs = preflightUtc,
            NativeAdmissionAttempted = false, NativeSelectionSent = false,
            Boundary = "Actual read-only PG snapshot before Connect. A branch/level/XP mismatch refuses without login or C64683." });
        Require(expectedBeforeMatched, "Actual retained selected branch or either branch level/XP changed; no native selection was sent.");
        // Current public CharacterWeaponExpertStore.PlanState passes10000 to Select.
        // This is a bound local policy. The actual Map capture time is checked after Confirmed.
        const long cooldownMilliseconds = 10000;
        var predicted = experts.Select(before.Profile.Level, route.ClassMask, before.Profile.WeaponExpert,
            targetBranch, preflightUtc, cooldownMilliseconds, inCombat: false, producing: false);
        var items = new ClientItemCatalog(new(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256), resources);
        var strengthening = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new(resources));
        var beforeSkills = ProjectExpertXpSkills(before.Profile, before.Inventory, character, resources, skills, strengthening);
        var predictedSkills = ProjectExpertXpSkills(before.Profile with { WeaponExpert = predicted }, before.Inventory,
            character, resources, skills, strengthening);
        var wire = new ConcurrentQueue<ExpertXpFrame>(); var observationErrors = new ConcurrentQueue<string>();
        var role = new Role(character, member.Account, member.Password);
        NativePacketObservation? tap = null; var frameSequence = 0;
        role.onZoneOpened = native =>
        {
            role.ResetPartyView();
            tap = native.Observe(packet =>
            {
                try
                {
                    var sequence = Interlocked.Increment(ref frameSequence);
                    if (sequence > 65536) { observationErrors.Enqueue("Complete native selection capture exceeded65536 frames."); return false; }
                    wire.Enqueue(new(sequence, Stopwatch.GetTimestamp(), DateTimeOffset.UtcNow, Id(packet), Convert.ToHexString(packet)));
                    role.ObservePartyRegistration(packet, resources);
                    if (Id(packet) == RequestFailurePackets.FailureMessage) native.AcknowledgeExpectedFailure(packet);
                }
                catch (Exception error) when (error is not OutOfMemoryException) { observationErrors.Enqueue(error.ToString()); }
                return false;
            }, 1);
        };
        PersistentCombatRoster.OwnerObservation? admitted = null, released = null;
        ExpertSelectionInput? input = null;
        Dictionary<ushort, ushort>? actualBeforeSkills = null, actualAfterSkills = null;
        Exception? primary = null, cleanup = null, verification = null;
        await Write("configuration.json", new { route.Filter, route.ClassMask, route.JournalName,
            character.Id, character.AccountId, TargetBranch = targetBranch, ExpectedSelected = expectedSelected,
            ExpectedLevels = expectedLevels, ExpectedExperience = expectedExperience, BeforeOwner = beforeOwner,
            Before = before, BeforeSkills = beforeSkills, PredictedSkills = predictedSkills,
            PredictedExpertState = predicted, PredictedAtUtcMs = preflightUtc, SelectionCooldownMilliseconds = cooldownMilliseconds,
            resources.GameSha256, resources.PackageIndexSha256, QpcFrequency = Stopwatch.Frequency,
            Boundary = "Single public C64683 with no GM, XP, cast, branch preparation, fixture or drop. Predicted cooldown is not an observed Map timestamp." });
        try
        {
            await ExpertXpHealthy();
            await role.Connect(initializeGm: false);
            admitted = roster.ReadOwner(character);
            Require(admitted.OwnerPresent && admitted.OwnerEpoch == beforeOwner.OwnerEpoch + 1,
                "Native admission must acquire the next exact retained epoch.");
            await WaitPublished(before.Profile.WeaponExpert, beforeSkills, 0);
            actualBeforeSkills = role.partyLearned.ToDictionary();
            await role.SelectWhipExpert(targetBranch, (at, packet) =>
            {
                Require(input is null, "One and only one actual expert-selection request is allowed.");
                Require(packet.SequenceEqual(new PacketWriter(WeaponExpertPackets.ChangeRequest).U16(checked((ushort)targetBranch)).Build()),
                    "Selection callback did not receive the exact C64683 target branch.");
                input = new(at, DateTimeOffset.UtcNow, Id(packet), Convert.ToHexString(packet), targetBranch);
            });
            var actualInput = input ?? throw new InvalidDataException("Actual C64683 send was not recorded.");
            await WaitPublished(predicted, predictedSkills, actualInput.At);
            actualAfterSkills = role.partyLearned.ToDictionary();
            await Task.Delay(1500);
            Require(observationErrors.IsEmpty, "Selection capture has errors or omitted frames.");
            Require(!wire.Any(frame => frame.At >= actualInput.At && frame.Opcode == RequestFailurePackets.FailureMessage),
                "The actual selection published a request failure.");
            Require(!wire.Any(frame => frame.At >= actualInput.At
                && frame.Opcode is CharacterExperiencePackets.ExperienceMessage or CharacterExperiencePackets.LevelUpMessage),
                "A selection-only session emitted ordinary XP or level progress.");
        }
        catch (Exception error) when (error is not OutOfMemoryException) { primary = error; }
        finally
        {
            if (role.AdmissionAttempted)
            {
                try { await role.ReturnToSelection(); }
                catch (Exception error) when (error is not OutOfMemoryException) { cleanup = error; }
            }
            try { await role.Close(); if (role.AdmissionAttempted) await WaitReleased(roster.Target, character); released = roster.ReadOwner(character); }
            catch (Exception error) when (error is not OutOfMemoryException) { cleanup ??= error; }
            tap?.Dispose();
            await Write("native-whole.json", new { QpcFrequency = Stopwatch.Frequency, Input = input,
                Frames = wire.OrderBy(frame => frame.Sequence).ToArray(), Errors = observationErrors.ToArray(),
                ActualBeforeSkills = actualBeforeSkills, ActualAfterSkills = actualAfterSkills });
            await Write("release.json", new { Before = beforeOwner, Admitted = admitted, Released = released,
                Confirmed = released is not null && HasConfirmedArchiveRelease(roster.Target, character),
                Retained = true, PrimaryError = primary?.ToString(), CleanupError = cleanup?.ToString() });
        }
        ExpertXpSnapshot? after = null; CharacterInitialProfile? expectedAfter = null;
        Dictionary<ushort, ushort>? actualSkills = null;
        ExpertXpBatch[] batches = []; JsonElement? releaseReceipt = null;
        long? actualCapturedUtcMs = null;
        var checks = new Dictionary<string, bool>();
        try
        {
            var actualAdmitted = admitted ?? throw new InvalidDataException("No exact actual admitted owner.");
            var actualReleased = released ?? throw new InvalidDataException("No actual released owner.");
            Require(actualReleased is { OwnerPresent: false, LeaseUntilUtcMs: 0 }
                && actualReleased.OwnerEpoch == actualAdmitted.OwnerEpoch && actualReleased.AssetVersion > beforeOwner.AssetVersion
                && HasConfirmedArchiveRelease(roster.Target, character), "The admitted exact epoch must reach a newer normal Confirmed version.");
            // Preserve actual post-release snapshots even when a later comparison fails.
            after = ReadExpertXpSnapshot(roster.Target, character);
            batches = ReadExpertXpBatches(roster.Target, character, actualAdmitted.OwnerEpoch, beforeOwner.AssetVersion);
            releaseReceipt = ReadExpertXpRelease(roster.Target, character, actualAdmitted.OwnerEpoch);
            var actualInput = input ?? throw new InvalidDataException("There was no actual selection input.");
            var actualExpert = after.Profile.WeaponExpert;
            var firstState = wire.Where(frame => frame.At >= actualInput.At && frame.Opcode == WeaponExpertPackets.StateMessage
                && ExpertXpReadState(Convert.FromHexString(frame.Hex)) == predicted with { SelectedBranch = -1, ChangeReadyUtcMs = 0 })
                .OrderBy(frame => frame.Sequence).FirstOrDefault() ?? throw new InvalidDataException("No complete fresh target State publication.");
            // The protocol has no cooldown field: derive the captured time from the real durable value,
            // bound it by actual send/publication, then replay exactly the public Catalog.Select.
            actualCapturedUtcMs = checked(actualExpert.ChangeReadyUtcMs - cooldownMilliseconds);
            checks["ActualCooldownInsideSendPublication"] = actualCapturedUtcMs >= actualInput.Utc.ToUnixTimeMilliseconds()
                && actualCapturedUtcMs <= firstState.Utc.ToUnixTimeMilliseconds()
                && actualCapturedUtcMs >= before.Profile.WeaponExpert.ChangeReadyUtcMs;
            var exactExpected = experts.Select(before.Profile.Level, route.ClassMask, before.Profile.WeaponExpert,
                targetBranch, actualCapturedUtcMs.Value, cooldownMilliseconds, inCombat: false, producing: false);
            checks["ExactCompleteExpertState"] = actualExpert == exactExpected;
            checks["AllProfessionBranchLevelsXpAllocationsPreserved"] = ExpertXpEqualJson(before.Profile.WeaponExpert.Weapons, actualExpert.Weapons);
            expectedAfter = strengthening.Rebuild(before.Profile with { WeaponExpert = exactExpected }, before.Inventory).Profile;
            expectedAfter = expectedAfter with { CurrentHp = Math.Min(before.Profile.CurrentHp, expectedAfter.MaxHp) };
            checks["ExactPublicDerivedProfileAndAllOtherProfileFields"] = ExpertXpEqualJson(expectedAfter, after.Profile);
            checks["OrdinaryProgressAndRoadStatPointsPreserved"] = before.Profile.Level == after.Profile.Level
                && before.Profile.Experience == after.Profile.Experience && before.Profile.ClassMask == after.Profile.ClassMask
                && before.Profile.SecondaryClassMask == after.Profile.SecondaryClassMask
                && before.Profile.AdventureRoadNodes.SequenceEqual(after.Profile.AdventureRoadNodes)
                && ExpertXpEqualJson(before.Profile.StatPoints, after.Profile.StatPoints);
            checks["CompleteInventoryAndAllCurrencyRowsPreserved"] = before.Currencies.SequenceEqual(after.Currencies)
                && ExpertXpEqualJson(new { Containers = before.Inventory.Containers.OrderBy(row => row.Id), Items = before.Inventory.Items.OrderBy(row => row.InstanceId) },
                    new { Containers = after.Inventory.Containers.OrderBy(row => row.Id), Items = after.Inventory.Items.OrderBy(row => row.InstanceId) });
            checks["CurrentHpColdBaselinePreservedOrClippedNoHeal"] = after.Profile.CurrentHp == Math.Min(before.Profile.CurrentHp, after.Profile.MaxHp);
            actualSkills = ProjectExpertXpSkills(after.Profile, after.Inventory, character, resources, skills, strengthening);
            checks["ActualConfirmedProjectionMatchesNativeLearned"] = actualAfterSkills is not null && ExpertXpSkillsEqual(actualAfterSkills, actualSkills);
            checks["ExactFinalArchiveVersion"] = batches.Length > 0 && batches[^1].Version == actualReleased.AssetVersion;
            var request = releaseReceipt.Value.GetProperty("Request");
            checks["ExactReleaseSavedPrefix"] = request.GetProperty("arguments").GetProperty("expectedAssetVersion").GetInt64() == actualReleased.AssetVersion
                && request.GetProperty("arguments").GetProperty("lastCommittedSequence").GetInt64() == batches[^1].Last;
        }
        catch (Exception error) when (error is not OutOfMemoryException) { verification = error; }
        var proven = primary is null && cleanup is null && verification is null && observationErrors.IsEmpty
            && checks.Count > 0 && checks.Values.All(value => value);
        await Write("result.json", new { Status = proven ? "proven-expert-selection-only" : "unproven", Records = Array.Empty<object>(),
            Retained = true, route.Filter, route.ClassMask, TargetBranch = targetBranch, ExpectedSelected = expectedSelected,
            ExpectedLevels = expectedLevels, ExpectedExperience = expectedExperience, BeforeOwner = beforeOwner,
            Admitted = admitted, Released = released, Before = before, After = after, ExpectedAfter = expectedAfter,
            ActualMapCapturedUtcMsInferred = actualCapturedUtcMs, SelectionCooldownMilliseconds = cooldownMilliseconds,
            Checks = checks, ActualPostConfirmedSkills = actualSkills, ArchiveBatches = batches, ReleaseOperation = releaseReceipt,
            PrimaryError = primary?.ToString(), CleanupError = cleanup?.ToString(), VerificationError = verification?.ToString(),
            NextRunnerMustReconnectAndReread = true,
            Boundary = "Public selection only. Full snapshots retained even on post-release mismatch. Only SelectedBranch/cooldown and exact public branch-derived projection may change; metadata differences from login/quest/day refresh fail closed for separate review. Map capture time is inferred from the durable cooldown and actual send/State bounds, not directly carried on wire. No expert/ordinary XP, cast, preparation or skill pass." });
        Require(proven, "Retained expert selection was not fully established; preserve and inspect actual result/native/release originals.");
        Console.WriteLine("Retained native expert selection accepted and Confirmed; next XP/skill runner must reconnect with actual sources.");

        async Task Write(string file, object value)
        {
            await using var stream = new FileStream(Path.Combine(evidence, file), FileMode.CreateNew, FileAccess.Write, FileShare.Read);
            await JsonSerializer.SerializeAsync(stream, value, new JsonSerializerOptions { WriteIndented = true });
        }
        async Task WaitPublished(WeaponExpertState expected, IReadOnlyDictionary<ushort, ushort> learned, long afterAt)
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            while (true)
            {
                Require(observationErrors.IsEmpty, "Selection observer could not decode complete native source.");
                var frames = wire.Where(frame => frame.At >= afterAt).ToArray();
                var state = frames.Any(frame => frame.Opcode == WeaponExpertPackets.StateMessage
                    && ExpertXpReadState(Convert.FromHexString(frame.Hex)) == expected with { SelectedBranch = -1, ChangeReadyUtcMs = 0 });
                bool Property(ushort key, float value) => frames.Any(frame => frame.Opcode == ActorStatePackets.PropertyAbsoluteMessage
                    && ExpertXpProperty(Convert.FromHexString(frame.Hex), checked((uint)character.Id), key, value));
                if (state && Property(1049, expected.SelectedBranch) && Property(23, expected.Budget(route.ClassMask))
                    && ExpertXpSkillsEqual(role.partyLearned, learned)) return;
                await Task.Delay(25, timeout.Token);
            }
        }
    }
}
