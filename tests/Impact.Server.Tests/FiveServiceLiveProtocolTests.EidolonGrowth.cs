using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using System.Text;
using System.Text.RegularExpressions;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class FiveServiceLiveProtocolTests
{
    private sealed record EidolonGrowthFrame(long At, ushort Opcode, string Hex);
    private sealed record EidolonGrowthDamage(uint Target, long HpBefore, long HpAfter, long PetDirectDamage,
        long AllDirectDamage, long PropertyHpDelta, long EffectHpDelta, bool ExclusivePetDirectDamage,
        bool ExactDirectDamageAndHp, EidolonGrowthFrame[] Frames);

    // A narrow retained-account probe. The native birth contains HP/level/model/owner,
    // not the other five growth attributes or the persisted star/Partner ID.
    internal static async Task EidolonGrowth()
    {
        var workspace = Directory.GetCurrentDirectory();
        var resources = Resources();
        var skills = new ClientSkillCatalog(resources);
        var catalog = new ClientEidolonCatalog(resources);
        var mapText = Environment.GetEnvironmentVariable("HXSY_EIDOLON_GROWTH_MAP");
        ushort? combatMap = null;
        if (!string.IsNullOrWhiteSpace(mapText))
        {
            Require(ushort.TryParse(mapText, out var selectedMap) && selectedMap > 0,
                "Growth combat map must be a positive native map ID; normal GM transfer validates its definition.");
            combatMap = selectedMap;
        }
        var advanceText = Environment.GetEnvironmentVariable("HXSY_EIDOLON_GROWTH_ADVANCE");
        var advances = new Dictionary<long, (ushort Level, byte Star)>();
        foreach (var entry in (advanceText ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var parts = entry.Split(':');
            Require(parts.Length == 3, "Growth advance uses character:level:star.");
            advances.Add(long.Parse(parts[0]), (ushort.Parse(parts[1]), byte.Parse(parts[2])));
        }
        var items = new ClientItemCatalog(new(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256), resources);
        (string Name, string Key)[] names = [("剑盾", "shield"), ("小竖琴", "harp"), ("双手杖", "staff"),
            ("法书", "book"), ("魔枪", "lance"), ("圣剑", "holy")];
        var six = names.Select(n => (Mask: skills.Classes.Single(c => c.Name == n.Name).ClassMask,
            n.Key, Name: "组测" + n.Name)).ToArray();
        await using var oldRoster = new PersistentCombatRoster(workspace, 1, readExistingOnly: advances.Count == 0);
        await using var newRoster = new PersistentCombatRoster(workspace, 1, six,
            "six-profession-party-experts60", readExistingOnly: advances.Count == 0);
        var oldMembers = oldRoster.LoadExisting();
        var members = oldMembers.Concat(newRoster.LoadExisting()).ToArray();
        var filter = Environment.GetEnvironmentVariable("HXSY_EIDOLON_GROWTH_CHARACTERS");
        if (!string.IsNullOrWhiteSpace(filter))
        {
            var selected = filter.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(long.Parse).ToHashSet();
            Require(selected.Count is >= 1 and <= 10 && selected.All(id => members.Any(m => m.Character.Id == id)),
                "Growth character filter must name existing retained character IDs only.");
            members = members.Where(m => selected.Contains(m.Character.Id)).ToArray();
        }
        Require(advances.Keys.All(id => members.Any(m => m.Character.Id == id)),
            "Growth advances must name only selected retained identities.");
        var evidence = Path.GetFullPath(Environment.GetEnvironmentVariable("HXSY_EIDOLON_GROWTH_EVIDENCE")
            ?? Path.Combine("work", "logs", DateTimeOffset.Now.ToString("yyyyMMdd"),
                "eidolon-growth-" + DateTimeOffset.UtcNow.ToString("HHmmss")));
        Directory.CreateDirectory(evidence);
        var complete = new List<object>();
        await Write("sources.json", new { resources.GameSha256, resources.PackageIndexSha256,
            Characters = members.Select(m => m.Character.Id), CombatMap = combatMap,
            Boundary = "Current retained Owned/Team and Catalog projection, actual native birth HP and autonomous pet damage. "
                + "Optional offline growth advances use existing Confirmed owner guards and remain persisted; no natural progression claim. "
                + "No acquisition, formation edits, player attacks, owner HP/god commands or lifecycle matrix. "
                + "Eight S2962 values are checked separately from S36124 birth and actual damage; GUI and complete official final formulas are outside this probe." });
        foreach (var member in members)
        {
            var roster = oldMembers.Any(m => m.Character.Id == member.Character.Id) ? oldRoster : newRoster;
            await WaitReleased(roster.Target, member.Character);
            var beforeOwner = roster.ReadOwner(member.Character);
            Require(!beforeOwner.OwnerPresent, "Growth validation cannot replace an existing live owner.");
            var store = new EidolonStore(roster.Target, new(roster.Target, items.GetItem),
                catalog.GetEidolon, catalog.GetKey, catalog.GetWash);
            var before = store.Get(member.Character.AccountId, member.Character.Id, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            Require(before.Active.Count == 0 && before.Pending.Count == 0,
                "Retained account has an active Eidolon lease or pending wash; preserve it and stop.");
            var team = before.Team.SingleOrDefault(value => value.Slot == 0)
                ?? throw new InvalidDataException("Retained growth character has no actual persistent slot0.");
            if (advances.TryGetValue(member.Character.Id, out var advance))
            {
                var progressionBefore = before;
                // Qualify the complete static/combat plan before changing retained development progress.
                _ = catalog.GetCombatAppearance(team.PartnerClientId, advance.Level, advance.Star);
                roster.AdvanceOwnedEidolonGrowth(member.Character, team.PartnerClientId, advance.Level, advance.Star);
                before = store.Get(member.Character.AccountId, member.Character.Id, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
                await Write("progression-setup-" + member.Character.Id + ".json", new { Character = member.Character.Id,
                    Before = progressionBefore, After = before, Retained = true, NaturalGrowth = false });
            }
            var owned = before.Owned.Single(value => value.PartnerClientId == team.PartnerClientId);
            var growth = catalog.GetGrowth(owned.PartnerClientId, owned.Level, owned.Star);
            var appearance = catalog.GetCombatAppearance(owned.PartnerClientId, owned.Level, owned.Star);
            var combat = appearance.Combat ?? throw new InvalidDataException("Retained Eidolon has no canonical combat plan.");
            var baseline = combat.Attributes.TemplateAttributes
                ?? throw new InvalidDataException("Retained Eidolon combat plan has no attribute baseline.");
            Require(appearance.TemplateHp == growth.MaxHp.Value && baseline.FinalAttack == growth.Attack.Value
                && baseline.FinalCritical == growth.Critical.Value && baseline.FinalRecover == growth.Speed.Value
                && baseline.FinalDefence == growth.Defence.Value && combat.Attributes.DodgeRaw == growth.Evasion.Value,
                "The public combat plan changed one of the six confirmed growth baseline mappings.");
            var expectedAttributes = new Dictionary<ushort, uint> { [0] = owned.Level,
                [EidolonPackets.StarAttribute] = owned.Star, [5] = checked((uint)growth.Attack.Value),
                [6] = checked((uint)growth.Critical.Value), [7] = checked((uint)growth.Speed.Value),
                [4] = checked((uint)growth.MaxHp.Value), [8] = checked((uint)growth.Defence.Value),
                [9] = checked((uint)growth.Evasion.Value) };
            var projection = new { appearance.TemplateHp, baseline.FinalAttack, baseline.FinalCritical,
                baseline.FinalRecover, baseline.FinalDefence, combat.Attributes.DodgeRaw,
                baseline.FinalCriticalDamagePercent, baseline.FinalHitRatePercent,
                Skills = combat.Skills.Actions.Keys.Order().ToArray() };
            var role = new Role(member.Character, member.Account, member.Password);
            var frames = new ConcurrentQueue<EidolonGrowthFrame>();
            var nativeAttributes = new ConcurrentDictionary<ushort, uint>();
            var taps = new List<NativePacketObservation>();
            var phase = "entry";
            object? mapTransfer = null;
            EidolonNativeActor? birth = null;
            EidolonGrowthDamage? damage = null;
            PersistentCombatRoster.OwnerObservation? admittedOwner = null;
            EidolonSnapshot? after = null;
            var targets = Array.Empty<uint>();
            Exception? primary = null;
            Exception? cleanup = null;
            role.onZoneOpened = wire =>
            {
                role.ResetPartyView(); role.eidolonNativeActors.Clear(); role.eidolonNativeSlots.Clear();
                role.eidolonNativeChangedAt = 0;
                nativeAttributes.Clear();
                taps.Add(wire.Observe(packet =>
                {
                    role.ObservePartyRegistration(packet, resources); role.ObservePartyActor(packet);
                    role.ObserveWhipResource(packet); role.ObserveEidolonNative(packet);
                    frames.Enqueue(new(Stopwatch.GetTimestamp(), Id(packet), Convert.ToHexString(packet)));
                    if (Id(packet) == EidolonPackets.AttributeMessage)
                    {
                        var reader = new PacketReader(packet); _ = reader.U16();
                        var slot = reader.U16(); var key = reader.U16(); var value = reader.U32();
                        _ = reader.String(); reader.End();
                        if (slot == team.Slot && expectedAttributes.ContainsKey(key)) nativeAttributes[key] = value;
                    }
                    if (Id(packet) == RequestFailurePackets.FailureMessage) wire.AcknowledgeExpectedFailure(packet);
                    return false;
                }, 1));
            };
            try
            {
                using var health = await http.GetAsync("/health");
                using var body = JsonDocument.Parse(await health.Content.ReadAsStringAsync());
                Require(health.IsSuccessStatusCode && body.RootElement.GetProperty("status").GetString() == "ready",
                    "Growth validation requires the selected fleet Ready.");
                await role.Connect(initializeGm: false);
                admittedOwner = roster.ReadOwner(member.Character);
                Require(admittedOwner.OwnerPresent && admittedOwner.OwnerEpoch == beforeOwner.OwnerEpoch + 1,
                    "Growth admission did not acquire the exact next retained owner generation.");
                await Await(() => role.eidolonNativeSlots.GetValueOrDefault(team.Slot) == owned.PartnerClientId,
                    "S62569 did not bind the actual persistent Partner to slot0.");
                await Await(() => expectedAttributes.All(pair => nativeAttributes.TryGetValue(pair.Key, out var value) && value == pair.Value),
                    "S2962 level/star/six attributes differ from the exact persisted growth plan.");
                if (combatMap is { } destination && role.NativeMap != destination)
                {
                    phase = "normal-map-transfer";
                    var previousMap = role.NativeMap;
                    var previousOwner = admittedOwner;
                    await role.Transfer(destination);
                    admittedOwner = roster.ReadOwner(member.Character);
                    Require(admittedOwner.OwnerPresent && admittedOwner.OwnerEpoch == previousOwner.OwnerEpoch + 1,
                        "Normal growth map transfer did not acquire the exact next real owner generation.");
                    await Await(() => role.eidolonNativeSlots.GetValueOrDefault(team.Slot) == owned.PartnerClientId
                        && expectedAttributes.All(pair => nativeAttributes.TryGetValue(pair.Key, out var value) && value == pair.Value),
                        "Transferred growth owner lacks its own complete native Partner and attribute snapshot.");
                    mapTransfer = new { From = previousMap, To = role.NativeMap, PreviousOwner = previousOwner,
                        CurrentOwner = admittedOwner, NormalNativeTransfer = true, LocationProgressRetained = true };
                }
                Require(role.eidolonNativeActors.Count == 0, "Growth entry unexpectedly auto-summoned a source.");
                var recoveryPath = Environment.GetEnvironmentVariable("HXSY_EIDOLON_GROWTH_RECOVER_EVIDENCE");
                if (!string.IsNullOrWhiteSpace(recoveryPath))
                {
                    var exactPath = Path.GetFullPath(recoveryPath);
                    var relativePath = Path.GetRelativePath(Path.GetFullPath("work/logs"), exactPath);
                    Require(!Path.IsPathRooted(relativePath) && relativePath != ".."
                        && !relativePath.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal),
                        "Growth recovery must use an existing local raw evidence file.");
                    using var previous = JsonDocument.Parse(await File.ReadAllTextAsync(exactPath));
                    var old = previous.RootElement;
                    Require(old.GetProperty("Character").GetInt64() == member.Character.Id
                        && old.GetProperty("Owned").GetProperty("PartnerClientId").GetUInt32() == owned.PartnerClientId
                        && old.GetProperty("AdmittedOwner").GetProperty("OwnerEpoch").GetInt64() < admittedOwner.OwnerEpoch,
                        "Growth recovery changed the retained character, partner or retired owner generation.");
                    var oldTargets = old.GetProperty("Frames").EnumerateArray()
                        .Where(frame => frame.GetProperty("Opcode").GetUInt16() == GmChatPackets.ReplyMessage)
                        .Select(frame => Encoding.UTF8.GetString(Convert.FromHexString(frame.GetProperty("Hex").GetString()!)))
                        .Where(text => text.Contains("[GM] 场景目标ID：", StringComparison.Ordinal))
                        .SelectMany(text => Regex.Matches(text, "0x([0-9A-Fa-f]{8})")
                            .Select(match => Convert.ToUInt32(match.Groups[1].Value, 16))).Distinct().ToArray();
                    Require(oldTargets.Length is >= 1 and <= 20, "Growth recovery has no bounded exact committed GM target receipt.");
                    foreach (var oldTarget in oldTargets) await role.Gm("gm killtarget " + oldTarget);
                    await Write("recovered-targets-" + member.Character.Id + ".json", new { Evidence = recoveryPath,
                        Character = member.Character.Id, Targets = oldTargets, BusinessDataRetained = true });
                }
                phase = "actual-summon-and-birth-hp";
                await role.ChangeEidolonNative(team.Slot, true, catalog.GetSummonCooldownTenths());
                await Await(() => role.eidolonNativeActors.Count == 1, "Growth summon has no exact owned actor birth.");
                var actualBirth = role.eidolonNativeActors.Values.Single();
                birth = actualBirth;
                Require(actualBirth.Owner == member.Character.Id && actualBirth.Level == owned.Level && actualBirth.Picture == appearance.PictureId
                    && actualBirth.Hp == appearance.TemplateHp && actualBirth.MaxHp == appearance.TemplateHp,
                    "Actual birth owner/level/model/HP differs from the retained Catalog plan.");
                await Save();
                phase = "autonomous-damage-and-exact-hp";
                targets = await role.SpawnWhipDummies(1);
                await AwaitPartyVisibility([role], targets);
                var target = targets.Single();
                var hpBefore = role.partyTargetHp[target];
                var attackAt = Stopwatch.GetTimestamp();
                await role.SelectPartyTarget(target);
                await Await(() =>
                {
                    damage = ReadGrowthDamage(frames.Where(f => f.At >= attackAt).ToArray(), actualBirth.Actor,
                        target, hpBefore, role.partyTargetHp.GetValueOrDefault(target), combat.Skills.Actions.Keys.ToHashSet());
                    return damage.ExactDirectDamageAndHp;
                }, "Retained Eidolon has no exclusive positive direct result reconciled with actual target HP.", 45000);
                // The exact passing publication snapshot above is immutable;
                // later cast slices remain in the full raw evidence separately.
                await role.SelectPartyTarget(0);
                await Save();
                phase = "recall-and-normal-release";
                await role.ChangeEidolonNative(team.Slot, false, catalog.GetSummonCooldownTenths());
                await Await(() => role.eidolonNativeActors.Count == 0, "Growth recall left its exact actor alive.");
                await role.ClearWhipDummies(); targets = [];
                await role.Close();
                await WaitReleased(roster.Target, member.Character);
                after = store.Get(member.Character.AccountId, member.Character.Id, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
                Require(SameGrowthOwnership(before, after),
                    "Retained Owned/Level/Star/Guardians/Team changed during the read-only growth probe.");
                phase = "complete";
            }
            catch (Exception error) when (error is not OutOfMemoryException)
            {
                primary = error;
                await Write("failure-" + member.Character.Id + ".json", new { Character = member.Character.Id, Phase = phase,
                    Error = error.ToString(), Retained = true });
                throw;
            }
            finally
            {
                // SpawnWhipDummies retains committed IDs before waiting for AOI.
                // Its local receipt must also be cleaned after a visibility timeout.
                try { if (role.AdmissionAttempted) await role.ClearWhipDummies(); }
                catch (Exception error) when (error is not OutOfMemoryException) { cleanup = error; }
                try { await role.Close(); }
                catch (Exception error) when (error is not OutOfMemoryException) { cleanup ??= error; }
                foreach (var tap in taps) tap.Dispose();
                try { await WaitReleased(roster.Target, member.Character); }
                catch (Exception error) when (error is not OutOfMemoryException) { cleanup ??= error; }
                await Save();
                await Write("release-" + member.Character.Id + ".json", new { Character = member.Character.Id,
                    Owner = roster.ReadOwner(member.Character), Retained = true,
                    PrimaryFailure = primary?.ToString(), CleanupFailure = cleanup?.ToString() });
                if (primary is null && cleanup is not null) throw cleanup;
            }
            complete.Add(new { Character = member.Character.Id, owned.PartnerClientId, owned.Level, owned.Star,
                Growth = growth, NativeAttributes = nativeAttributes, Birth = birth, Damage = damage, OwnershipAndProgressRetained = true });
            await Write("complete.json", new { Passed = complete.Count == members.Length, Retained = true,
                Members = complete, SixAttributeSynchronization = true, GraphicalClientAcceptance = false,
                Boundary = "Exact S2962 level/star/six baselines, S36124 HP/level/model/owner and autonomous direct damage. "
                    + "Graphical UI, all final modifiers and natural progression are outside this probe." });
            Task Save() => Write("evidence-" + member.Character.Id + ".json", new { Character = member.Character.Id,
                member.Character.AccountId, Phase = phase, Before = before, Owned = owned, Team = team,
                Growth = growth, ExpectedAttributes = expectedAttributes, NativeAttributes = nativeAttributes, MapTransfer = mapTransfer,
                CatalogProjection = projection, BeforeOwner = beforeOwner, AdmittedOwner = admittedOwner,
                Birth = birth, Damage = damage, After = after, Frames = frames.ToArray(), Retained = true,
                GraphicalClientAcceptance = false });
        }
        Task Write(string name, object value) => File.WriteAllTextAsync(Path.Combine(evidence, name),
            JsonSerializer.Serialize(value, new JsonSerializerOptions { WriteIndented = true }));
        static async Task Await(Func<bool> predicate, string failure, int timeoutMs = 15000)
        {
            var started = Stopwatch.GetTimestamp();
            while (!predicate())
            {
                if (Stopwatch.GetElapsedTime(started).TotalMilliseconds >= timeoutMs) throw new TimeoutException(failure);
                await Task.Delay(25);
            }
        }
    }

    private static bool SameGrowthOwnership(EidolonSnapshot before, EidolonSnapshot after)
        => before.Owned.Count == after.Owned.Count
            && before.Owned.All(left => after.Owned.SingleOrDefault(right => right.PartnerClientId == left.PartnerClientId) is { } right
                && left.Level == right.Level && left.Star == right.Star
                && left.Guardians.OrderBy(pair => pair.Key).SequenceEqual(right.Guardians.OrderBy(pair => pair.Key)))
            && before.Team.OrderBy(slot => slot.Slot).SequenceEqual(after.Team.OrderBy(slot => slot.Slot));

    private static EidolonGrowthDamage ReadGrowthDamage(EidolonGrowthFrame[] frames, uint source, uint target,
        long hpBefore, long hpAfter, IReadOnlySet<ushort> skills)
    {
        var direct = frames.Where(frame => frame.Opcode == SkillResultPackets.Message)
            .Select(frame => WhipReadDamage(Convert.FromHexString(frame.Hex))).OfType<WhipWireResult>()
            .Where(hit => hit.Target == target && hit.Value > 0
                && (hit.Flags & (SkillResultPackets.MissPresentation | SkillResultPackets.HealingPresentation)) == 0).ToArray();
        var own = direct.Where(hit => hit.Source == source && hit.Skill <= ushort.MaxValue && skills.Contains((ushort)hit.Skill)).ToArray();
        var propertyDelta = frames.Where(frame => frame.Opcode == ActorStatePackets.PropertyDeltaMessage)
            .Sum(frame => NativeProbeHpDelta([Convert.FromHexString(frame.Hex)], target));
        var effects = frames.Where(frame => frame.Opcode == MeleeAttributeResultPackets.Message)
            .Select(frame => MeleeAttributeResultPackets.Parse(Convert.FromHexString(frame.Hex)[2..]))
            .Where(effect => effect.TargetActorId == target && effect.AttributeKey == ActorStatePackets.CurrentHpProperty).ToArray();
        var effectDelta = effects.Sum(effect => effect.RawValues.Sum(value => (long)value));
        var ownDamage = own.Sum(hit => hit.Value);
        var allDamage = direct.Sum(hit => hit.Value);
        var exclusive = own.Length > 0 && own.Length == direct.Length;
        return new(target, hpBefore, hpAfter, ownDamage, allDamage, propertyDelta, effectDelta, exclusive,
            exclusive && ownDamage == -propertyDelta && effects.All(effect => effect.SourceActorId == source)
                && hpBefore > hpAfter && hpAfter == hpBefore + propertyDelta + effectDelta, frames);
    }
}
