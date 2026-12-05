using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Impact.Persistence.Contracts;
using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class FiveServiceLiveProtocolTests
{
    private sealed record ExpertXpFrame(int Sequence, long At, DateTimeOffset Utc, ushort Opcode, string Hex);
    private sealed record ExpertXpInput(long At, DateTimeOffset Utc, ushort Opcode, string Hex, string Text);
    private sealed record ExpertXpCurrency(long Kind, long Key, long Low, long High);
    private sealed record ExpertXpSnapshot(DateTimeOffset Utc, CharacterInitialProfile Profile,
        InventorySnapshot Inventory, ExpertXpCurrency[] Currencies);
    private sealed record ExpertXpBatch(string Id, long First, long Last, long Version, string PayloadSha256, ArchiveRequestIdentity Identity);

    // One retained real session grants only exact expert XP. It never casts a
    // skill or reuses the ordinary batch's pre-Connect tier projection.
    internal static async Task RetainedExpertExperience()
    {
        string Required(string key) => Environment.GetEnvironmentVariable("HXSY_EXPERT_XP_" + key)
            ?? throw new InvalidDataException("Explicit expert XP option is missing: " + key);
        var selector = Required("PROFESSION");
        Require(short.TryParse(Required("BRANCH"), NumberStyles.None, CultureInfo.InvariantCulture, out var branch)
            && branch is 0 or 1, "Select the retained actual branch0/1.");
        Require(long.TryParse(Required("AMOUNT"), NumberStyles.None, CultureInfo.InvariantCulture, out var signedAmount)
            && signedAmount > 0, "Expert XP increment must be a positive signed64 integer.");
        Require(ushort.TryParse(Required("EXPECTED_LEVEL"), NumberStyles.None, CultureInfo.InvariantCulture, out var expectedLevel)
            && expectedLevel is > 0 and <= 255, "Expected expert level must be an explicit integer1..255.");
        Require(long.TryParse(Required("EXPECTED_EXPERIENCE"), NumberStyles.None, CultureInfo.InvariantCulture, out var signedExpectedExperience)
            && signedExpectedExperience >= 0, "Expected expert remainder must be an explicit integer0..signed64 maximum.");
        var amount = checked((ulong)signedAmount);
        var expectedExperience = checked((ulong)signedExpectedExperience);
        var evidence = Path.GetFullPath(Required("EVIDENCE"));
        Require(!Directory.Exists(evidence), "Preserve prior expert XP evidence; choose a fresh run.");
        Directory.CreateDirectory(evidence);
        var resources = Resources(); var skills = new ClientSkillCatalog(resources);
        var route = RetainedSkillAcceptanceRosterCatalog.Resolve(resources, selector);
        await using var roster = new PersistentCombatRoster(Directory.GetCurrentDirectory(), 1,
            route.Professions, route.JournalName, readExistingOnly: true);
        var member = roster.LoadExisting().Single(value => value.Character.ClassId == route.ClassMask);
        var character = member.Character;
        var beforeOwner = roster.ReadOwner(character);
        Require(!beforeOwner.OwnerPresent && beforeOwner.LeaseUntilUtcMs == 0 && HasConfirmedArchiveRelease(roster.Target, character),
            "The retained exact old owner must have completed its actual Confirmed release.");
        var before = ReadExpertXpSnapshot(roster.Target, character);
        var experts = new ClientWeaponExpertCatalog(resources);
        before.Profile.WeaponExpert.Validate();
        Require(before.Profile.ClassMask == route.ClassMask && before.Profile.Level >= experts.OpeningLevel
            && before.Profile.WeaponExpert.SelectedBranch == branch,
            "The persisted main profession/selected branch must match; this runner never switches or prepares branches.");
        if (!before.Profile.WeaponExpert.Weapons.TryGetValue(route.ClassMask, out var actualBranches))
            throw new InvalidDataException("The actual current profession has no retained expert branches.");
        var actualBefore = actualBranches[branch];
        var expectedBeforeMatches = actualBefore.Level == expectedLevel && actualBefore.Experience == expectedExperience;
        await Write("expected-before.json", new { route.Filter, route.ClassMask, character.Id, Branch = branch,
            ExpectedLevel = expectedLevel, ExpectedExperience = expectedExperience,
            ActualLevel = actualBefore.Level, ActualExperience = actualBefore.Experience,
            ExpectedBeforeMatched = expectedBeforeMatches, BeforeOwner = beforeOwner, ReadUtc = before.Utc,
            NativeAdmissionAttempted = false, NativeCommandSent = false,
            Boundary = "Actual read-only PG snapshot before Connect. A mismatch refuses this exact requested increment without a native login or command." });
        Require(expectedBeforeMatches, FormattableString.Invariant(
            $"Expert XP expected-before mismatch: expected={expectedLevel}/{expectedExperience}; actual={actualBefore.Level}/{actualBefore.Experience}. No native command was sent; recompute the increment from the actual source."));
        var expectedState = experts.Advance(before.Profile.Level, route.ClassMask, before.Profile.WeaponExpert, amount, out var credited);
        Require(credited > 0 && expectedState != before.Profile.WeaponExpert,
            "The exact increment has no effect (including the current terminal); no native command was sent.");
        var items = new ClientItemCatalog(new(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256), resources);
        var strengthening = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new(resources));
        var beforeSkills = ProjectExpertXpSkills(before.Profile, before.Inventory, character, resources, skills, strengthening);
        var expectedSkills = ProjectExpertXpSkills(before.Profile with { WeaponExpert = expectedState }, before.Inventory,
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
                    if (sequence > 65536) { observationErrors.Enqueue("Complete native capture exceeded65536 frames."); return false; }
                    wire.Enqueue(new(sequence, Stopwatch.GetTimestamp(), DateTimeOffset.UtcNow, Id(packet), Convert.ToHexString(packet)));
                    role.ObservePartyRegistration(packet, resources);
                    if (Id(packet) == RequestFailurePackets.FailureMessage) native.AcknowledgeExpectedFailure(packet);
                }
                catch (Exception error) when (error is not OutOfMemoryException) { observationErrors.Enqueue(error.ToString()); }
                return false;
            }, 1);
        };
        PersistentCombatRoster.OwnerObservation? admitted = null, released = null;
        ExpertXpInput? input = null;
        Dictionary<ushort, ushort>? actualBeforeSkills = null, actualAfterSkills = null;
        Exception? primary = null, cleanup = null;
        await Write("configuration.json", new { route.Filter, route.ClassMask, route.JournalName,
            character.Id, character.AccountId, Branch = branch, RequestedDelta = amount, ExpectedCredited = credited,
            ExpectedLevel = expectedLevel, ExpectedExperience = expectedExperience,
            ActualBeforeLevel = actualBefore.Level, ActualBeforeExperience = actualBefore.Experience, ExpectedBeforeMatched = expectedBeforeMatches,
            ExpectedDiscarded = checked(amount - credited), BeforeOwner = beforeOwner, ExpectedState = expectedState,
            Before = before, BeforeSkills = beforeSkills, ExpectedSkills = expectedSkills,
            resources.GameSha256, resources.PackageIndexSha256, QpcFrequency = Stopwatch.Frequency,
            Boundary = "One explicit native GM increment; static expected values are predictions only. No cast, fixture, branch preparation, Road/gear/ordinary XP or drop producer." });
        try
        {
            await ExpertXpHealthy();
            await role.Connect(initializeGm: false);
            admitted = roster.ReadOwner(character);
            Require(admitted.OwnerPresent && admitted.OwnerEpoch == beforeOwner.OwnerEpoch + 1,
                "Native admission must acquire the next exact retained owner epoch.");
            await WaitPublished(before.Profile.WeaponExpert, beforeSkills, 0);
            actualBeforeSkills = role.partyLearned.ToDictionary();
            var command = "gm expert-exp " + amount.ToString(CultureInfo.InvariantCulture);
            await role.Gm(command, (at, packet) =>
            {
                Require(input is null, "One and only one expert XP request is allowed.");
                input = new(at, DateTimeOffset.UtcNow, Id(packet), Convert.ToHexString(packet), command);
            });
            var actualInput = input ?? throw new InvalidDataException("The actual native expert XP send was not recorded.");
            await WaitPublished(expectedState, expectedSkills, actualInput.At);
            actualAfterSkills = role.partyLearned.ToDictionary();
            await Task.Delay(1500);
            Require(observationErrors.IsEmpty, "Native expert XP capture contains errors or omitted frames.");
            Require(!wire.Any(frame => frame.At >= actualInput.At && frame.Opcode == RequestFailurePackets.FailureMessage),
                "The native expert XP request published a failure.");
            Require(!wire.Any(frame => frame.At >= actualInput.At
                && frame.Opcode is CharacterExperiencePackets.ExperienceMessage or CharacterExperiencePackets.LevelUpMessage),
                "An expert-only increment emitted ordinary XP/level progress.");
            var replies = wire.Where(frame => frame.At >= actualInput.At && frame.Opcode == GmChatPackets.ReplyMessage
                && Encoding.UTF8.GetString(Convert.FromHexString(frame.Hex)).Contains("[GM] 专精经验已接受：", StringComparison.Ordinal)).ToArray();
            Require(replies.Length == 1 && Encoding.UTF8.GetString(Convert.FromHexString(replies[0].Hex)).Contains(
                FormattableString.Invariant($"请求 {amount}，实际 {credited}，舍弃 {checked(amount - credited)}"), StringComparison.Ordinal),
                "The exact native receipt differs from the expected increment/credit/discard.");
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
        if (primary is not null) throw new InvalidDataException("Retained expert XP request was not established; inspect retained evidence.", primary);
        if (cleanup is not null) throw new InvalidDataException("Retained expert XP normal release was not established.", cleanup);
        var actualAdmitted = admitted ?? throw new InvalidDataException("No actual retained owner was admitted.");
        var actualReleased = released ?? throw new InvalidDataException("No actual retained owner release was observed.");
        Require(actualReleased is { OwnerPresent: false, LeaseUntilUtcMs: 0 }
            && actualReleased.OwnerEpoch == actualAdmitted.OwnerEpoch && actualReleased.AssetVersion > beforeOwner.AssetVersion,
            "The admitted owner must reach a newer, exact Confirmed offline version.");
        Require(observationErrors.IsEmpty, "The complete native session contains observer errors or omitted frames.");
        // Only now read actual PG results and project again. These are the
        // durable source for the next independent skill-runner epoch.
        var after = ReadExpertXpSnapshot(roster.Target, character);
        var actualSkills = ProjectExpertXpSkills(after.Profile, after.Inventory, character, resources, skills, strengthening);
        var batches = ReadExpertXpBatches(roster.Target, character, actualAdmitted.OwnerEpoch, beforeOwner.AssetVersion);
        var releaseReceipt = ReadExpertXpRelease(roster.Target, character, actualAdmitted.OwnerEpoch);
        var preserved = before.Profile.Level == after.Profile.Level && before.Profile.Experience == after.Profile.Experience
            && before.Profile.ClassMask == after.Profile.ClassMask && before.Profile.SecondaryClassMask == after.Profile.SecondaryClassMask
            && before.Profile.AdventureRoadNodes.SequenceEqual(after.Profile.AdventureRoadNodes)
            && ExpertXpEqualJson(before.Profile.StatPoints, after.Profile.StatPoints)
            && before.Currencies.SequenceEqual(after.Currencies)
            && ExpertXpEqualJson(new { Containers = before.Inventory.Containers.OrderBy(row => row.Id), Items = before.Inventory.Items.OrderBy(row => row.InstanceId) },
                new { Containers = after.Inventory.Containers.OrderBy(row => row.Id), Items = after.Inventory.Items.OrderBy(row => row.InstanceId) });
        var exact = after.Profile.WeaponExpert == expectedState;
        Require(preserved && exact, "Confirmed PG growth or preservation differs; retain the actual data and inspect evidence.");
        Require(batches.Length > 0 && batches[^1].Version == actualReleased.AssetVersion
            && batches.All(row => row.PayloadSha256.Length == 64 && row.First > 0 && row.Last >= row.First),
            "The exact epoch lacks genuine immutable Archive saved-prefix receipts.");
        Require(actualAfterSkills is not null && ExpertXpSkillsEqual(actualAfterSkills, actualSkills),
            "The post-Confirmed actual PG projection does not equal native learned values.");
        await Write("result.json", new { Status = "proven-expert-xp-only", Records = Array.Empty<object>(), Retained = true,
            route.Filter, route.ClassMask, Branch = branch, RequestedDelta = amount, ActualCredited = credited,
            ExpectedLevel = expectedLevel, ExpectedExperience = expectedExperience,
            ActualBeforeLevel = actualBefore.Level, ActualBeforeExperience = actualBefore.Experience, ExpectedBeforeMatched = expectedBeforeMatches,
            Discarded = checked(amount - credited), BeforeOwner = beforeOwner, Admitted = admitted, Released = released,
            Before = before, After = after, ArchiveBatches = batches, ReleaseOperation = releaseReceipt, Preserved = preserved, ExactExpertState = exact,
            ActualPostConfirmedSkills = actualSkills, NextSkillRunnerMustReconnectAndReread = true,
            Boundary = "Expert XP growth, exact native State/selection/budget/learned, retained business invariants and real Confirmed release only. No skill-release pass. Start the existing skill runner separately so it reloads actual PG sources before projecting or casting." });
        Console.WriteLine("Retained native expert XP accepted and Confirmed; next skill run must reconnect with fresh actual sources.");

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
                Require(observationErrors.IsEmpty, "Expert XP observer could not decode a complete native source.");
                var frames = wire.Where(frame => frame.At >= afterAt).ToArray();
                var state = frames.Any(frame => frame.Opcode == WeaponExpertPackets.StateMessage
                    && ExpertXpReadState(Convert.FromHexString(frame.Hex)) == expected with { SelectedBranch = -1, ChangeReadyUtcMs = 0 });
                bool Property(ushort key, float value) => frames.Any(frame => frame.Opcode == ActorStatePackets.PropertyAbsoluteMessage
                    && ExpertXpProperty(Convert.FromHexString(frame.Hex), checked((uint)character.Id), key, value));
                if (state && Property(1049, branch) && Property(23, expected.Budget(route.ClassMask))
                    && ExpertXpSkillsEqual(role.partyLearned, learned)) return;
                await Task.Delay(25, timeout.Token);
            }
        }
    }

    private static bool ExpertXpSkillsEqual(IReadOnlyDictionary<ushort, ushort> left, IReadOnlyDictionary<ushort, ushort> right)
        => left.Count == right.Count && left.All(pair => right.TryGetValue(pair.Key, out var value) && pair.Value == value);
    private static bool ExpertXpEqualJson<T>(T left, T right)
        => ArchiveJson.Canonicalize(ArchiveJson.ToElement(left)).AsSpan().SequenceEqual(ArchiveJson.Canonicalize(ArchiveJson.ToElement(right)));
    private static async Task ExpertXpHealthy()
    {
        using var response = await http.GetAsync("/health");
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Require(response.IsSuccessStatusCode && body.RootElement.GetProperty("status").GetString() == "ready",
            "The actual shared fleet is not Ready; stop this dependent expert XP session.");
    }
    private static Dictionary<ushort, ushort> ProjectExpertXpSkills(CharacterInitialProfile actual, InventorySnapshot inventory,
        Character character, ClientResourceCatalog resources, ClientSkillCatalog skills, ClientStrengtheningAttributeCatalog strengthening)
    {
        var profile = strengthening.Rebuild(actual, inventory).Profile;
        var attributes = profile.AttributeBuildPlan!.CreateFactory(checked((uint)character.Id)).ReadSnapshot(DateTimeOffset.UtcNow);
        Require(attributes.CanCalculateCombat, "The actual current expert source has no complete attribute projection.");
        var ordinary = skills.GetLevelAbilities(profile).ToDictionary(value => value.SkillId, value => (ushort)value.RawValue);
        var registered = GameWeaponExpertBusiness.PrepareSkills(skills, new(resources), profile, profile, ordinary,
            CharacterQuestAssetState.Empty.Hotbars).Skills;
        return PlayerSkillLevelPackets.Values(attributes, registered,
            key => skills.GetByClientId(key)?.ClassMask ?? 0, key => skills.GetByClientId(key)?.SpellGroup).ToDictionary();
    }
    private static bool ExpertXpProperty(byte[] packet, uint actor, ushort key, float value)
        => packet.Length == 13 && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)) == actor
            && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(6)) == key && packet[12] == 0
            && BitConverter.UInt32BitsToSingle(BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(8))) == value;
    private static WeaponExpertState ExpertXpReadState(byte[] packet)
    {
        var reader = new PacketReader(packet);
        Require(reader.U16() == WeaponExpertPackets.StateMessage, "Expected complete current expert State.");
        var count = reader.U16(); Require(count is > 0 and <= 21, "Expert State profession cardinality is invalid.");
        var weapons = new Dictionary<uint, IReadOnlyList<WeaponExpertBranch>>();
        for (var i = 0; i < count; i++)
        {
            var mask = reader.U32(); Require(reader.U16() == 2, "Expert State must contain exactly both branches.");
            var branches = new WeaponExpertBranch[2];
            for (ushort branch = 0; branch < 2; branch++)
            {
                Require(reader.U16() == branch, "Expert State branch order or uniqueness changed.");
                var level = reader.U16(); var low = reader.U32(); var high = reader.U32();
                var allocation = new Dictionary<uint, ushort>(); var nodes = reader.U16();
                for (var j = 0; j < nodes; j++) Require(allocation.TryAdd(reader.U32(), reader.U16()), "Duplicate expert allocation.");
                branches[branch] = new(level, low | ((ulong)high << 32), allocation);
            }
            Require(weapons.TryAdd(mask, branches), "Duplicate expert profession State.");
        }
        reader.End(); var state = new WeaponExpertState(-1, weapons, 0); state.Validate(); return state;
    }
    private static ExpertXpSnapshot ReadExpertXpSnapshot(BusinessDatabaseTarget target, Character character)
    {
        using var db = BusinessDatabase.Open(target, readOnly: true); using var tx = db.BeginTransaction(readOnly: true);
        var profile = CharacterProfilePersistence.Read(db, tx, character.Id)
            ?? throw new InvalidDataException("Actual retained profile is missing; never initialize it in this entry.");
        profile = CharacterCurrencyStore.Hydrate(db, tx, character.Id, profile);
        var inventory = InventoryStore.ReadSnapshot(db, tx, character.Id);
        using var command = db.CreateCommand(); command.Transaction = tx;
        command.CommandText = "SELECT ledger_kind,currency_key,balance,balance_high FROM character_currency_balances WHERE character_id=@character ORDER BY ledger_kind,currency_key;";
        command.Parameters.AddWithValue("@character", character.Id); var currencies = new List<ExpertXpCurrency>();
        using var reader = command.ExecuteReader();
        while (reader.Read()) currencies.Add(new(Convert.ToInt64(reader.GetValue(0)), Convert.ToInt64(reader.GetValue(1)), reader.GetInt64(2), reader.GetInt64(3)));
        return new(DateTimeOffset.UtcNow, profile, inventory, currencies.ToArray());
    }
    private static ExpertXpBatch[] ReadExpertXpBatches(BusinessDatabaseTarget target, Character character, long epoch, long beforeVersion)
    {
        using var db = BusinessDatabase.Open(target, readOnly: true); using var command = db.CreateCommand();
        command.CommandText = "SELECT batch_id,first_sequence,last_sequence,asset_version,payload_sha256,request_identity_json::text FROM character_asset_batches WHERE character_id=@character AND owner_epoch=@epoch AND asset_version>@version ORDER BY asset_version;";
        command.Parameters.AddWithValue("@character", character.Id); command.Parameters.AddWithValue("@epoch", epoch); command.Parameters.AddWithValue("@version", beforeVersion);
        using var reader = command.ExecuteReader(); var result = new List<ExpertXpBatch>();
        while (reader.Read())
        {
            var identity = ArchiveJson.DeserializeValue<ArchiveRequestIdentity>(JsonSerializer.Deserialize<JsonElement>(reader.GetString(5)));
            ArchiveValidation.ValidateIdentity(identity);
            var row = new ExpertXpBatch(reader.GetString(0), reader.GetInt64(1), reader.GetInt64(2), reader.GetInt64(3), reader.GetString(4), identity);
            Require(identity.OperationKind == ArchiveOperationKind.SnapshotBatch && identity.Owner.AccountId == character.AccountId
                && identity.Owner.CharacterId == character.Id && identity.Owner.OwnerEpoch == epoch && identity.BatchId == row.Id
                && identity.FirstSequence == row.First && identity.LastSequence == row.Last && identity.ExpectedAssetVersion < row.Version,
                "Actual Archive identity differs from its retained exact epoch/prefix/version receipt.");
            ArchiveValidation.RequireSha256(row.PayloadSha256);
            if (result.Count == 0) Require(identity.ExpectedAssetVersion == beforeVersion, "The first actual epoch batch lost its prior exact version.");
            else Require(row.First == result[^1].Last + 1 && identity.ExpectedAssetVersion == result[^1].Version,
                "Actual Archive batches must form one contiguous saved prefix/version chain.");
            result.Add(row);
        }
        return result.ToArray();
    }
    private static JsonElement ReadExpertXpRelease(BusinessDatabaseTarget target, Character character, long epoch)
    {
        using var db = BusinessDatabase.Open(target, readOnly: true); using var command = db.CreateCommand();
        command.CommandText = """
            SELECT request_json::text,result_json::text,confirmed_utc_ms FROM archive_business_operations
            WHERE operation_kind='cold/ReleaseOwner' AND confirmed_utc_ms IS NOT NULL AND result_json->>'status'='Confirmed'
              AND request_json->>'accountId'=@account AND request_json->>'characterId'=@character
              AND (request_json->'arguments'->'owner'->>'ownerEpoch')::bigint=@epoch
            ORDER BY confirmed_utc_ms DESC LIMIT 2;
            """;
        command.Parameters.AddWithValue("@account", character.AccountId.ToString(CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("@character", character.Id.ToString(CultureInfo.InvariantCulture)); command.Parameters.AddWithValue("@epoch", epoch);
        using var reader = command.ExecuteReader(); var rows = new List<object>();
        while (reader.Read()) rows.Add(new { Request = JsonSerializer.Deserialize<JsonElement>(reader.GetString(0)),
            Result = JsonSerializer.Deserialize<JsonElement>(reader.GetString(1)), ConfirmedUtcMs = reader.GetInt64(2) });
        Require(rows.Count == 1, "The actual epoch must have one precise retained Confirmed release receipt.");
        return JsonSerializer.SerializeToElement(rows[0]);
    }
}
