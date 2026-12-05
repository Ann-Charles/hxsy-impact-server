using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class FiveServiceLiveProtocolTests
{
    // GM supplies server-owned social membership; all gameplay below uses the
    // current native input. This does not assert native invitation/window support.
    internal static async Task FourProfessionParty()
    {
        var evidence = Path.GetFullPath(Environment.GetEnvironmentVariable("HXSY_PARTY_EVIDENCE")
            ?? "work/logs/20261017/four-profession-party-" + DateTimeOffset.UtcNow.ToString("HHmmss"));
        Directory.CreateDirectory(evidence);
        using (var health = await http.GetAsync("/health"))
        {
            var body = await health.Content.ReadAsStringAsync();
            await File.WriteAllTextAsync(Path.Combine(evidence, "health-before.json"), body);
            using var document = JsonDocument.Parse(body);
            Require(health.IsSuccessStatusCode && document.RootElement.GetProperty("status").GetString() == "ready",
                "Four-profession party requires the selected five-service fleet to be ready.");
        }
        var branch = short.TryParse(Environment.GetEnvironmentVariable("HXSY_PARTY_BRANCH"), out var configured) ? configured : (short)1;
        var recoveryOnly = Environment.GetEnvironmentVariable("HXSY_PARTY_RECOVERY_ONLY") == "1";
        await using var roster = new PersistentCombatRoster(Directory.GetCurrentDirectory(), branch, readExistingOnly: recoveryOnly);
        var resources = new ClientResourceCatalog(ClientResourceIdentity.DatabasePath(Directory.GetCurrentDirectory()),
            ClientResourceIdentity.GameSha256, ClientResourceIdentity.PackageIndexSha256);
        var items = new ClientItemCatalog(new(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256), resources);
        var skills = new ClientSkillCatalog(resources);
        var programs = new ClientCombatEffectProgramCatalog(new(resources), new(resources));
        var weapons = new ClientMainWeaponCatalog(resources);
        var strengthening = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new(resources));
        var roles = new List<Role>();
        var receipts = new List<PartyCastReceipt>();
        var watches = new List<NativePacketObservation>();
        var frames = new ConcurrentQueue<object>();
        var recoveryOwners = new Dictionary<long, PersistentCombatRoster.OwnerObservation>();
        var clean = false;
        Exception? primaryFailure = null;
        try
        {
            var members = recoveryOnly ? roster.LoadExisting()
                : await roster.PrepareAsync(resources, items, skills, weapons, strengthening,
                    character => WaitReleased(roster.Target, character));
            foreach (var member in members)
            {
                var character = member.Character;
                var role = new Role(character, member.Account, member.Password);
                if (!recoveryOnly)
                {
                    var progress = new CharacterProgressStore(roster.Target);
                    var expectedProfile = strengthening.InitializeAdventureRoad(progress.GetOrCreate(character));
                    if (branch >= 0) expectedProfile = expectedProfile with { WeaponExpert = expectedProfile.WeaponExpert with { SelectedBranch = branch } };
                    expectedProfile = strengthening.Rebuild(expectedProfile,
                        new InventoryStore(roster.Target, items.GetItem).Get(character.AccountId, character.Id)).Profile;
                    var expectedFrame = expectedProfile.AttributeBuildPlan!.CreateFactory(checked((uint)character.Id)).ReadSnapshot(DateTimeOffset.UtcNow);
                    Require(expectedFrame.CanCalculateCombat, "Party expected source projection was not qualified.");
                    var expectedExpert = new ClientWeaponExpertEffectCatalog(resources).Project(expectedProfile,
                        new PlayerAttributeFactory(checked((uint)character.Id), PlayerAttributeMacroFactory.QualifiedDefinitions));
                    role.partyExpectedGrants = expectedExpert.GrantedSkills;
                    role.partyExpectedSwaps = expectedExpert.SwappedSkills;
                    foreach (var group in expectedFrame.Skills.HitEffects.GroupBy(hit => hit.SpellGroup))
                        role.partyHitEffects[group.Key] = group.Select(hit => hit.EffectId).Distinct().ToArray();
                    foreach (var replacement in expectedFrame.Skills.EffectReplacements) role.partyEffectReplacements[replacement.Key] = replacement.Value;
                }
                role.onZoneOpened = wire =>
                {
                    role.ResetPartyView();
                    watches.Add(wire.Observe(packet =>
                    {
                        role.ObservePartyRegistration(packet, resources);
                        role.ObservePartyActor(packet);
                        role.ObserveWhipResource(packet);
                        if (IsWhipFrame(Id(packet)) || Id(packet) is SceneEntityPackets.SpawnMessage or SceneEntityPackets.RemoveMessage or SceneEntityPackets.MoveMessage or 52641 or RequestFailurePackets.FailureMessage or SkillCooldownPackets.UpdateMessage)
                            frames.Enqueue(new { Character = character.Id, Utc = DateTimeOffset.UtcNow, Id = Id(packet), Hex = Convert.ToHexString(packet) });
                        if (Id(packet) == RequestFailurePackets.FailureMessage) wire.AcknowledgeExpectedFailure(packet);
                        return false;
                    }, 1));
                };
                roles.Add(role);
            }
            await File.WriteAllTextAsync(Path.Combine(evidence, "setup.json"), JsonSerializer.Serialize(new
            {
                RosterPath = roster.Path, Persistent = true, RecoveryOnly = recoveryOnly, Branch = branch,
                Dummy = recoveryOnly ? (int?)null : 47941, Map = recoveryOnly ? (int?)null : 3,
                Preparation = roster.Preparation,
                Members = members.Select(member => new { member.Account, member.Character.AccountId, member.Character.Id,
                    member.Character.Name, member.Character.ClassId }),
                ExpectedSources = roles.Select(r => new { r.Character.Id, r.Character.ClassId,
                    ProjectionPrepared = !recoveryOnly, ExpertLevel = !recoveryOnly && branch >= 0 ? (int?)60 : null,
                    r.partyExpectedGrants, r.partyExpectedSwaps }),
                resources.GameSha256, resources.PackageIndexSha256
            }, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine($"PARTY persistent roster loaded; recoveryOnly={recoveryOnly}; path={roster.Path}; members={string.Join(',', members.Select(m => $"{m.Account}/{m.Character.Id}/{m.Character.ClassId}"))}; evidence={evidence}");
            if (recoveryOnly)
            {
                // Operators stop the crashed fleet first. Identity loading does
                // not authorize/touch the old lease: actual Game/Archive Acquire
                // still decides whether its natural expiry permits a new epoch.
                foreach (var role in roles)
                {
                    var before = roster.ReadOwner(role.Character);
                    await role.Connect(initializeGm: false);
                    var after = roster.ReadOwner(role.Character);
                    recoveryOwners[role.Character.Id] = after;
                    await File.WriteAllTextAsync(Path.Combine(evidence, $"recovery-admission-{role.Character.Id}.json"),
                        JsonSerializer.Serialize(new { Character = role.Character.Id, role.Character.AccountId,
                            Before = before, After = after, ObservedUtc = DateTimeOffset.UtcNow },
                            new JsonSerializerOptions { WriteIndented = true }));
                    Require(after.OwnerPresent && after.OwnerEpoch == checked(before.OwnerEpoch + 1),
                        "Recovery native admission did not acquire its actual next owner epoch: " + role.Character.Id);
                }
                clean = true;
                return;
            }
            if (Environment.GetEnvironmentVariable("HXSY_PARTY_SETUP_ONLY") == "1")
            {
                clean = true;
                return;
            }
            foreach (var role in roles) await role.Connect();
            var team = roles[0].Character.Id;
            foreach (var role in roles) await role.Gm("gm team " + team);
            await VerifyPartyChat(roles);
            await roles[2].SelectScytheSummons();
            if (branch >= 0)
                foreach (var role in roles)
                {
                    await role.SelectWhipExpert(branch);
                    await WaitWhipNativeGrants(role.partyLearned, role.partyExpectedGrants, role.partyExpectedSwaps);
                }
            Console.WriteLine($"PARTY ready persistent=true; members={string.Join(',', roles.Select(r => r.Character.Id))}; team={team}; branch={branch}; evidence={evidence}");
            var selected = Environment.GetEnvironmentVariable("HXSY_PARTY_SKILLS")?.Split(',').Select(ushort.Parse).ToHashSet();
            var targets = await roles[0].SpawnWhipDummies(3);
            await AwaitPartyVisibility(roles, targets);
            foreach (var role in roles)
            {
                var available = SelectPartyRotation(role, skills, selected);
                Require(available.Length > 0, "No native learned active skills for party member " + role.Character.Id);
                if (branch == 1 && selected is null)
                    Require(PartyRightAdvancedSkills(role.Character.ClassId).All(id => available.Any(skill => skill.SkillId == id)),
                        "Right60 party rotation omitted an actually granted advanced skill: " + role.Character.ClassId);
                await File.WriteAllTextAsync(Path.Combine(evidence, $"rotation-{role.Character.Id}.json"), JsonSerializer.Serialize(new
                { Character = role.Character.Id, Branch = branch, Native = role.partyLearned.OrderBy(pair => pair.Key),
                    Skills = available.Select(skill => new { skill.SkillId, Group = PartySkillGroup(skill), skill.Targeting }) },
                    new JsonSerializerOptions { WriteIndented = true }));
                foreach (var skill in available)
                {
                    Require(roles.All(r => targets.All(r.PartyTargetAlive)), "The original shared dummy is no longer alive/visible.");
                    if (role.Character.ClassId == 131072 && skill.SkillId == 52885)
                    {
                        await CastPartyWhipBrands(role, skill, targets, skills, programs, receipts, frames, evidence);
                        continue;
                    }
                    if (role.Character.ClassId == 2048 && skill.SkillId == 52511)
                    {
                        if (role.PartyOwnedScytheSummons().Length != 3)
                        {
                            var summon = SelectPartyRotation(role, skills, null).Single(value => PartySkillGroup(value) == 52503);
                            var preparation = await role.PartyCast(summon, targets, "scythe-three-pet-preparation", 7000);
                            receipts.Add(preparation);
                            Require(PartyCastCompleted(preparation), "The actual current summon prerequisite did not complete.");
                        }
                        await role.WaitPartyScytheSummons();
                    }
                    if (skill.SkillId == 51807)
                    {
                        for (var attempt = 1; attempt <= 3 && !role.HasNativeProbeBuff(51850); attempt++)
                        {
                            var preparation = await role.PartyCast(skills.GetByClientId(51802)!, targets, "dual-breath-preparation-" + attempt, 4500);
                            receipts.Add(preparation);
                            Require(preparation.Accepted && preparation.Failures == 0, "The dual-blade breath prerequisite was refused.");
                        }
                        Require(role.HasNativeProbeBuff(51850), "Party butterfly requires a real live51850 resource grant.");
                    }
                    Role? healingObserver = null;
                    if (role.Character.ClassId == 2048 && skill.SkillId == 52513)
                        healingObserver = await PreparePartyScytheHealing(role, roles, targets, skills, programs, receipts, evidence,
                            peer => WaitReleased(roster.Target, peer.Character));
                    var receipt = await role.PartyCast(skill, targets, "party-rotation", 7000,
                        beforeSend: healingObserver is null ? null : () => healingObserver.CapturePartyScytheHealing(
                            checked((uint)role.Character.Id), "actual52513-send-fence") with
                            { CasterPets = role.CapturePartyScytheHealing(checked((uint)role.Character.Id), "caster52513-send-fence").Pets });
                    receipts.Add(receipt);
                    await SavePartyEvidence(evidence, receipts, frames);
                    Require(receipt.Accepted && !receipt.Rejected && receipt.Failures == 0 && receipt.Cancellations == 0,
                        $"Qualified party skill did not complete: character={receipt.Character}; skill={receipt.Skill}; evidence={evidence}");
                    if (branch == 1 && role.Character.ClassId == 1 && skill.SkillId == 51804)
                    {
                        var arm = receipt.BuffFrames.LastOrDefault(frame => frame.Opcode == BuffPackets.AddMessage
                            && frame.Actor == role.Character.Id && frame.Effect == 51845);
                        Require(arm is { SourceKey: not 0, RemainingTenths: > 0 }
                            && new uint[] { 51804, 120512, 51127 }.All(root => receipt.BuffFrames.Any(frame =>
                                frame.Opcode == BuffPackets.AddMessage && frame.Actor == role.Character.Id
                                && frame.Effect == root && frame.SourceKey == arm!.SourceKey)),
                            "Right60 purple lightning did not publish its exact own parent graph and bound51845 event source.");
                        var boundEvent = arm!;
                        Require(receipt.WireDamage.All(frame => frame.Source != role.Character.Id || frame.Skill != 51812),
                            "A fresh self event preparation unexpectedly already had51812 damage.");
                        // This is the first actual attack after the newly added
                        // event source, so an old field/DOT cannot satisfy it.
                        var followup = await role.PartyCast(skills.GetByClientId(51802)!, targets, "dual-self-event-first-attack", 4500);
                        receipts.Add(followup);
                        await SavePartyEvidence(evidence, receipts, frames);
                        var outcome = VerifyPartyDualSelfEvent(receipt, boundEvent, followup, targets[0]);
                        await File.WriteAllTextAsync(Path.Combine(evidence, "dual-self-event-chain.json"), JsonSerializer.Serialize(new
                        { Character = role.Character.Id, Parent = 51804, Event = 51845, boundEvent.SourceKey, boundEvent.RemainingTenths,
                            Preparation = receipt, FirstAttack = followup, Child = 51812, Outcome = outcome }, new JsonSerializerOptions { WriteIndented = true }));
                        Console.WriteLine($"PARTY dual event source: char={role.Character.Id}; self51804/source={boundEvent.SourceKey}; first51802->51812 outcome={outcome}; same live preparation.");
                    }
                    var directAttack = skill.Targeting?.TargetMode is 0 or 4 && NativeProbeHasDirectDamage(skill);
                    if (directAttack)
                        Require(receipt.DamageResults > 0 && receipt.TargetHpDelta < 0,
                            "Party attack lacked its own damage and target HP change: " + skill.SkillId);
                    if (role.Character.ClassId == 1 && skill.SkillId == 51807)
                        Require(receipt.HpFrames.Any(frame => frame.Actor == role.Character.Id && frame.Value > 0)
                            && (receipt.ResultFrames.Any(frame => frame.Skill == 51813 && targets.Contains(frame.Target)
                                    && frame.Value > 0 && (frame.Flags & (SkillResultPackets.MissPresentation | SkillResultPackets.HealingPresentation)) == 0)
                                || receipt.EffectResults.Any(frame => frame.Field40 == 51813 && frame.Source == role.Character.Id
                                    && targets.Contains(frame.Target) && frame.Property == ActorStatePackets.CurrentHpProperty
                                    && frame.RawValues.Any(value => value < 0))),
                            "Party butterfly with real breath and HP preparation lacked recovery or its linked cast.");
                    if (role.Character.ClassId == 1 && skill.SkillId is 51802 or 51806)
                        VerifyExactPartyCastRoot(role, skill, receipt, targets[0]);
                    if (role.Character.ClassId == 2048 && skill.SkillId == 52511)
                    {
                        VerifyExactPartyCastRoot(role, skill, receipt, checked((uint)role.Character.Id));
                        var pets = role.PartyOwnedScytheSummons();
                        Require(pets.Length == 3 && pets.All(pet => receipt.BuffFrames.Any(frame => frame.Opcode == BuffPackets.AddMessage
                            && frame.Actor == pet.Key && frame.Effect == 120625 && frame.SourceKey != 0)),
                            "Scythe advanced protection did not reach each of its three exact live owned summons.");
                    }
                    else if (role.Character.ClassId == 2048 && skill.SkillId is 52505 or 52513)
                    {
                        VerifyExactPartyCastRoot(role, skill, receipt, checked((uint)role.Character.Id));
                        if (skill.SkillId == 52513)
                            await VerifyPartyScytheHealing(role, healingObserver!, skill, receipt, programs, evidence);
                    }
                    else if (skill.Targeting?.TargetMode == 3)
                        VerifyPartyBuff(roles, role, skill, receipt, roles.Select(r => checked((uint)r.Character.Id)).ToHashSet());
                    else if (skill.Targeting?.TargetMode != 4 && !directAttack)
                    {
                        if (skill.SkillId is 52503 or 52512)
                            Require(role.partyOwnedSummons.Count >= 3, "The three selected scythe summons were not actually born.");
                        else if (role.Character.ClassId == 1) VerifyExactPartyCastRoot(role, skill, receipt, checked((uint)role.Character.Id));
                        else Require(receipt.Buffs > 0, "The self-effect skill produced no actual self Buff: " + skill.SkillId);
                    }
                    if (skill.SkillId is 51506 or 51511)
                        Require(receipt.EffectResults.Any(f => f.Field40 == (skill.SkillId == 51506 ? 51107 : 51520)
                            && f.Source == role.Character.Id && targets.Contains(f.Target)
                            && f.Property == ActorStatePackets.CurrentHpProperty && f.RawValues.Any(value => value < 0))
                            && receipt.TargetHpDelta < 0, "Whirlwind root produced no exact periodic child HP damage.");
                }
            }
            // Focused reproduction uses the same persistent native party and
            // natural observer cadence. It does not repeat the completed matrix.
            if (Environment.GetEnvironmentVariable("HXSY_PARTY_BUFF_COLLISION_PROBE") == "1")
            {
                await RunPartyBuffCollisionProbe(roles, targets, skills, receipts, evidence);
                await SavePartyEvidence(evidence, receipts, frames);
                clean = true;
                return;
            }
            // Four independent native requests share the same live boss and Map
            // participant reservations. No serial test adapter applies damage.
            var generators = roles.Select(role => role.partyLearned.Where(pair => pair.Value > 0).Select(pair => pair.Key).Order()
                .Select(skills.GetByClientId).OfType<PlayerSkillDefinition>()
                .First(s => s.ClassMask == role.Character.ClassId && s.Targeting?.TargetMode == 4)).ToArray();
            await Task.WhenAll(roles.Select(r => r.SelectPartyTarget(targets[0])));
            Require(roles.All(r => targets.All(r.PartyTargetAlive)), "Shared boss was lost before concurrent requests.");
            var concurrent = await Task.WhenAll(roles.Select((role, i) => role.PartyCast(generators[i], targets, "simultaneous-boss", 7000)));
            receipts.AddRange(concurrent);
            Require(concurrent.All(r => r.Accepted && !r.Rejected && r.Failures == 0 && r.Cancellations == 0 && r.DamageResults > 0), "Simultaneous party boss damage did not complete for all four professions.");
            if (Environment.GetEnvironmentVariable("HXSY_PARTY_ACTIVE_PET_REENTRY") == "1")
            {
                await VerifyPartyActivePetReentry(roles, targets, skills, programs, roster, receipts, evidence);
                await SavePartyEvidence(evidence, receipts, frames);
            }
            // A missing actor and a dead owner must reject without new damage;
            // subsequent valid input must still complete after ordinary revival.
            foreach (var (role, index) in roles.Select((role, index) => (role, index)))
            {
                var rejected = await role.PartyCast(generators[index], [uint.MaxValue], "invalid-target", 1500, preparePositivePosition: false);
                receipts.Add(rejected);
                Require(rejected.Rejected && !rejected.Accepted && rejected.DamageResults == 0, "Invalid target was not explicitly rejected.");
                await role.PrepareNativeProbeHealth("gm kill", hp => hp == 0, "party-dead-caster");
                var dead = await role.PartyCast(generators[index], targets, "dead-caster", 1500, preparePositivePosition: false);
                receipts.Add(dead);
                Require(dead.Rejected && !dead.Accepted && dead.DamageResults == 0, "Dead caster was not explicitly rejected.");
                await role.PrepareNativeProbeHealth("gm revive", hp => hp == 1, "party-revive");
                await role.HealNativeProbeOwner("party-after-revive-heal");
                await role.ReturnToPartyBoss(roles[0].whipSpawnPositionForParty);
                await AwaitPartyVisibility([role], targets);
                await Task.Delay(7000);
                var recovered = await role.PartyCast(generators[index], targets, "after-revive", 7000);
                receipts.Add(recovered);
                Require(recovered.Accepted && !recovered.Rejected && recovered.Failures == 0 && recovered.Cancellations == 0 && recovered.DamageResults > 0, "Revived profession could not resume combat.");
            }
            // The same nearby actor becomes an outsider. A fresh team Buff must
            // include the three members and exclude this exact fourth actor.
            await roles[3].Gm("gm team 0");
            var teamSkill = skills.GetByClientId(52559)!;
            var outsider = await roles[0].PartyCast(teamSkill, targets, "nearby-outsider-excluded", 7000);
            receipts.Add(outsider);
            Require(outsider.Accepted && !outsider.Rejected && outsider.Failures == 0 && outsider.Cancellations == 0, "Qualified party buff was refused in the outsider control.");
            VerifyPartyBuff(roles, roles[0], teamSkill, outsider, roles.Take(3).Select(r => checked((uint)r.Character.Id)).ToHashSet());
            await roles[3].Gm("gm team " + team);
            await roles[3].ReturnToSelection(); await WaitReleased(roster.Target, roles[3].Character); await roles[3].EnterZone();
            await AwaitPartyVisibility([roles[3]], targets);
            await VerifyPartyChat(roles);
            var reentry = await roles[3].PartyCast(generators[3], targets, "after-selection-reentry", 7000);
            receipts.Add(reentry);
            Require(reentry.Accepted && !reentry.Rejected && reentry.Failures == 0 && reentry.Cancellations == 0 && reentry.DamageResults > 0, "Reentered party member could not resume native combat.");
            foreach (var role in roles) await role.Gm("gm team 0");
            clean = true;
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            primaryFailure = error;
            await PreserveFailure("failure.json", "main", error);
            throw;
        }
        finally
        {
            try
            {
                try
                {
                    foreach (var role in roles)
                        await File.WriteAllTextAsync(Path.Combine(evidence, $"positions-{role.Character.Id}.json"),
                            JsonSerializer.Serialize(role.partyPositionEvidence.ToArray(), new JsonSerializerOptions { WriteIndented = true }));
                    await SavePartyEvidence(evidence, receipts, frames);
                    await File.WriteAllTextAsync(Path.Combine(evidence, "preparation.json"), JsonSerializer.Serialize(new
                        { RosterPath = roster.Path, roster.Preparation }, new JsonSerializerOptions { WriteIndented = true }));
                    if (!recoveryOnly)
                    {
                        foreach (var role in roles)
                            try { if (role.AdmissionAttempted) await role.Gm("gm team 0"); }
                            catch (Exception error) when (error is not OutOfMemoryException)
                            { await PreserveFailure($"membership-failure-{role.Character.Id}.json", "membership-cleanup", error); }
                        if (roles.Count > 0 && roles[0].AdmissionAttempted) await roles[0].ClearWhipDummies();
                    }
                }
                finally
                {
                    var closed = true;
                    foreach (var role in roles)
                        try { await role.Close(); }
                        catch (Exception error) when (error is not OutOfMemoryException)
                        {
                            closed = false;
                            await PreserveFailure($"close-failure-{role.Character.Id}.json", "connection-close", error);
                        }
                    foreach (var watch in watches) watch.Dispose();
                    var released = true;
                    foreach (var role in roles)
                        try
                        {
                            await WaitReleased(roster.Target, role.Character);
                            var owner = roster.ReadOwner(role.Character);
                            Require(!owner.OwnerPresent && (!recoveryOwners.TryGetValue(role.Character.Id, out var admitted)
                                || owner.OwnerEpoch == admitted.OwnerEpoch), "Confirmed release differs from the admitted recovery epoch.");
                            await File.WriteAllTextAsync(Path.Combine(evidence, $"release-{role.Character.Id}.json"),
                                JsonSerializer.Serialize(new { Character = role.Character.Id, role.Character.AccountId,
                                    RecoveryOnly = recoveryOnly, Confirmed = true, Owner = owner, ObservedUtc = DateTimeOffset.UtcNow },
                                    new JsonSerializerOptions { WriteIndented = true }));
                        }
                        catch (Exception error) when (error is not OutOfMemoryException)
                        {
                            released = false;
                            await PreserveFailure($"release-failure-{role.Character.Id}.json", "confirmed-release", error);
                        }
                    await File.WriteAllTextAsync(Path.Combine(evidence, "retained-roster.json"), JsonSerializer.Serialize(new
                    { RosterPath = roster.Path, RecoveryOnly = recoveryOnly, Closed = closed, Released = released, Retained = true,
                        Characters = roles.Select(role => new { role.Character.Id, role.Character.AccountId, role.Character.ClassId }) },
                        new JsonSerializerOptions { WriteIndented = true }));
                    Console.WriteLine($"PARTY finished complete={clean}; released={released}; retained=true; casts={receipts.Count}; roster={roster.Path}; evidence={evidence}");
                    Require(closed && released, "Persistent party connections did not reach their real confirmed release; all account/character data was retained.");
                }
            }
            catch (Exception error) when (error is not OutOfMemoryException)
            {
                await PreserveFailure("cleanup-failure.json", "cleanup", error);
                // A successful combat run still fails on an unconfirmed release.
                // An existing main exception keeps its original stack/identity.
                if (primaryFailure is null) throw;
            }
        }

        async Task PreserveFailure(string file, string stage, Exception error)
        {
            Console.Error.WriteLine($"PARTY {stage} failure: {error}");
            try
            {
                await File.WriteAllTextAsync(Path.Combine(evidence, file), JsonSerializer.Serialize(new
                {
                    Utc = DateTimeOffset.UtcNow, Stage = stage, ExceptionType = error.GetType().FullName,
                    error.Message, error.StackTrace, Detail = error.ToString(),
                    PrimaryFailure = primaryFailure?.ToString(), Casts = receipts.Count, RosterPath = roster.Path,
                    Characters = roles.Select(role => new { role.Character.Id, role.Character.AccountId, role.Character.ClassId })
                }, new JsonSerializerOptions { WriteIndented = true }));
            }
            catch (Exception writeError) when (writeError is not OutOfMemoryException)
            { Console.Error.WriteLine($"PARTY failure evidence write failed: file={file}; {writeError}"); }
        }
    }

    private static string VerifyPartyDualSelfEvent(PartyCastReceipt preparation, PartyBuffFrame arm,
        PartyCastReceipt attack, uint target)
    {
        Require(attack.Accepted && !attack.Rejected && attack.Failures == 0 && attack.Cancellations == 0
            && attack.DamageResults > 0 && attack.TargetHpDelta < 0,
            "The first attack after a real self event grant did not complete its own actual damage.");
        // A true primary Miss retry has no positive triggering parent. Inspect
        // only the final positive attempt, without pooling earlier child rows.
        var hasParentHit = attack.WireDamage.Any(frame => frame.Channel == SkillResultPackets.Message
            && frame.Source == attack.Character && frame.Skill == attack.Skill && frame.Target == target && frame.Value > 0
            && (frame.Flags & (SkillResultPackets.MissPresentation | SkillResultPackets.HealingPresentation)) == 0);
        Require(hasParentHit, "The fresh event attack lacks its exact positive parent result.");
        var offset = Stopwatch.GetElapsedTime(preparation.RequestSentTimestamp, attack.RequestSentTimestamp).TotalMilliseconds;
        var expires = arm.Ms + arm.RemainingTenths!.Value * 100d;
        var exact = attack.WireDamage.Where(frame => frame.Source == attack.Character && frame.Skill == 51812
            && frame.Target == target && offset + frame.Ms >= arm.Ms && offset + frame.Ms < expires
            && (frame.Channel == SkillResultPackets.Message || frame.AttributeKey == ActorStatePackets.CurrentHpProperty)
            && !attack.BuffFrames.Any(change => change.Opcode == BuffPackets.RemoveMessage
                && change.Actor == preparation.Character && change.Effect == 51845 && change.SourceKey == arm.SourceKey
                && change.Ms <= frame.Ms)).ToArray();
        var outcome = WhipChildOutcome(51812, checked((uint)attack.Character), target, exact,
            new Dictionary<uint, long> { [target] = attack.TargetHpDelta });
        Require(outcome is "hit" or "miss", "A live self event source lacked its exact fresh51812 execution evidence; outcome=" + outcome);
        return outcome; // A proven native child Miss is execution, not positive HP.
    }

    private static void VerifyExactPartyCastRoot(Role caster, PlayerSkillDefinition skill, PartyCastReceipt receipt, uint owner)
    {
        var roots = PartyRootIds(caster, skill);
        Require(roots.Length > 0 && roots.All(root => receipt.BuffFrames.Any(frame => frame.Opcode == BuffPackets.AddMessage
            && frame.Effect == root && frame.Actor == owner)), "The party cast did not publish its accurate current effective root: " + skill.SkillId);
    }

    private static ushort PartySkillGroup(PlayerSkillDefinition skill)
        => ushort.TryParse(skill.Source!.RawFields[74], out var group) && group != 0 ? group : skill.SkillId;

    private static uint[] PartyRootIds(Role caster, PlayerSkillDefinition skill)
        => caster.partyEffectReplacements.TryGetValue(PartySkillGroup(skill), out var replacement) ? [replacement]
            : skill.Source!.RawFields[62].Split(';', StringSplitOptions.RemoveEmptyEntries).Select(uint.Parse).ToArray();

    private static PlayerSkillDefinition[] SelectPartyRotation(Role role, ClientSkillCatalog skills, IReadOnlySet<ushort>? selected)
    {
        var seeds = PartyRotation(role.Character.ClassId).Select(skills.GetByClientId).OfType<PlayerSkillDefinition>()
            .Where(skill => skill.ClassMask == role.Character.ClassId).ToArray();
        var groups = seeds.Select(PartySkillGroup).ToHashSet();
        var ids = seeds.Select(skill => role.partyExpectedSwaps.GetValueOrDefault(skill.SkillId, skill.SkillId)).ToHashSet();
        return role.partyLearned.Where(pair => pair.Value > 0).Select(pair => skills.GetByClientId(pair.Key))
            .OfType<PlayerSkillDefinition>().Where(skill => skill.ClassMask == role.Character.ClassId && skill.Kind is 2 or 18
                && (selected is not null ? selected.Contains(skill.SkillId)
                    : ids.Contains(skill.SkillId) || groups.Contains(PartySkillGroup(skill))
                        || role.partyExpectedGrants.Contains(skill.SkillId) || role.partyExpectedSwaps.Values.Contains(skill.SkillId)))
            .OrderBy(skill => skill.SkillId).ToArray();
    }

    private static ushort[] PartyRightAdvancedSkills(int mask) => mask switch
    {
        131072 => [52885], 1 => [51811], 2048 => [52511, 52513], 4 => [51509, 51511], _ => []
    };

    private static bool PartyCastCompleted(PartyCastReceipt receipt)
        => receipt.Accepted && !receipt.Rejected && receipt.Failures == 0 && receipt.Cancellations == 0;

    private static IReadOnlyDictionary<uint, long> PartyHpByActor(PartyCastReceipt receipt)
        => receipt.HpFrames.Where(frame => !frame.Absolute && frame.Property == ActorStatePackets.CurrentHpProperty)
            .GroupBy(frame => frame.Actor).ToDictionary(group => group.Key, group => group.Sum(frame => frame.Value));

    private static async Task CastPartyWhipBrands(Role role, PlayerSkillDefinition terminal, uint[] targets,
        ClientSkillCatalog skills, ClientCombatEffectProgramCatalog programs, List<PartyCastReceipt> receipts,
        ConcurrentQueue<object> frames, string evidence)
    {
        var boss = targets[0];
        var source = checked((uint)role.Character.Id);
        var roots = PartyRootIds(role, terminal).Concat(role.partyHitEffects.GetValueOrDefault(PartySkillGroup(terminal)) ?? []);
        var policy = WhipResolveChildEvidencePolicy(roots, role.CurrentWhipBlood, programs, role.partyLearned[terminal.SkillId]);
        Require(policy.SinglePreparationOnly && new ushort[] { 52997, 52998 }.All(policy.TriggeredSkills.Contains),
            "The actual right60 Whip graph did not expose both consuming child skills.");
        for (var preparation = 1; preparation <= 3; preparation++)
        {
            var clearingStarted = DateTimeOffset.UtcNow;
            var cleared = await role.WaitPartyWhipBrandsClear(boss);
            await File.WriteAllTextAsync(Path.Combine(evidence, $"whip-brand-clear-{preparation}.json"), JsonSerializer.Serialize(new
            { Boss = boss, PreparationAttempt = preparation, Started = clearingStarted, Finished = DateTimeOffset.UtcNow, Cleared = cleared },
                new JsonSerializerOptions { WriteIndented = true }));
            var marks = new List<PartyBuffFrame>();
            var restart = false;
            foreach (var (skillId, effect) in new (ushort, uint)[] { (52552, 121078), (52557, 121079) })
            {
                Require(role.partyLearned.TryGetValue(skillId, out var learned) && learned > 0, "A Whip brand prerequisite is not natively granted.");
                var cast = await role.PartyCast(skills.GetByClientId(skillId)!, [boss], $"whip-brand-preparation-{preparation}/{skillId}", 4000,
                    allowPrimaryMissRetry: false);
                cast = cast with { PreparationAttempt = preparation };
                receipts.Add(cast);
                await SavePartyEvidence(evidence, receipts, frames);
                Require(PartyCastCompleted(cast), "Whip brand preparation was refused, cancelled or failed.");
                if (WhipPrimaryMissCanRetry(skillId, source, [boss], cast.WireDamage, cast.Accepted, cast.Rejected, cast.Failures, cast.Cancellations))
                { restart = true; break; }
                Require(WhipHasPrimaryHit(skillId, source, [boss], cast.WireDamage, PartyHpByActor(cast)),
                    "Whip brand preparation lacked exact own primary damage and HP.");
                var mark = cast.BuffFrames.LastOrDefault(frame => frame.Opcode == BuffPackets.AddMessage
                    && frame.Actor == boss && frame.Effect == effect && frame.SourceKey != 0);
                Require(mark is not null, "Whip prerequisite lacked its accurate same-boss brand: " + effect);
                marks.Add(mark!);
            }
            if (restart)
            {
                Require(preparation < 3, "Three complete Whip brand preparations ended in genuine primary Miss.");
                continue;
            }
            Require(marks.Count == 2 && marks.All(mark => role.HasLivePartyBuff(boss, mark.Effect, mark.SourceKey, 1800)),
                "The exact Whip brands expired or disappeared before the same-preparation terminal request.");
            var terminalReceipt = await role.PartyCast(terminal, [boss], $"whip-brand-terminal-{preparation}", 7000,
                allowPrimaryMissRetry: false, childEvidencePolicy: policy);
            var outcomes = new ushort[] { 52997, 52998 }.ToDictionary(child => child,
                child => WhipChildOutcome(child, source, boss, terminalReceipt.WireDamage, PartyHpByActor(terminalReceipt)));
            terminalReceipt = terminalReceipt with { PreparationAttempt = preparation, ChildOutcomes = outcomes };
            receipts.Add(terminalReceipt);
            await SavePartyEvidence(evidence, receipts, frames);
            Require(PartyCastCompleted(terminalReceipt), "Whip advanced terminal was refused, cancelled or failed.");
            var bodyHit = WhipHasPrimaryHit(terminal.SkillId, source, [boss], terminalReceipt.WireDamage, PartyHpByActor(terminalReceipt));
            var removed = marks.All(mark => terminalReceipt.BuffFrames.Any(frame => frame.Opcode == BuffPackets.RemoveMessage
                && frame.Actor == boss && frame.Effect == mark.Effect && frame.SourceKey == mark.SourceKey));
            if (bodyHit && outcomes.Values.All(outcome => outcome == "hit") && removed) return;
            var bodyMiss = WhipPrimaryMissCanRetry(terminal.SkillId, source, [boss], terminalReceipt.WireDamage,
                terminalReceipt.Accepted, terminalReceipt.Rejected, terminalReceipt.Failures, terminalReceipt.Cancellations);
            var childMiss = bodyHit && outcomes.Values.Any(outcome => outcome == "miss")
                && outcomes.Values.All(outcome => outcome is "hit" or "miss");
            Require(preparation < 3 && (bodyMiss || childMiss),
                "One complete Whip preparation lacked exact terminal damage, both child hits or both real brand removals; no cross-preparation evidence is allowed.");
            Console.WriteLine($"PARTY Whip genuine Miss: repeat entire brand preparation {preparation + 1}; no terminal-only replay.");
        }
        throw new InvalidOperationException("Whip advanced combo did not complete within three full preparations.");
    }

    private static void VerifyPartyBuff(IReadOnlyList<Role> roles, Role caster, PlayerSkillDefinition skill,
        PartyCastReceipt receipt, IReadOnlySet<uint> expected)
    {
        var raw = skill.Source!.RawFields;
        var roots = ushort.TryParse(raw[74], out var group) && caster.partyEffectReplacements.TryGetValue(group, out var replacement)
            ? new[] { replacement } : raw[62].Split(';', StringSplitOptions.RemoveEmptyEntries).Select(uint.Parse).ToArray();
        Require(roots.Length > 0, "The selected party skill has no exact root effects.");
        foreach (var root in roots)
        {
            var self = receipt.BuffFrames.LastOrDefault(f => f.Opcode == BuffPackets.AddMessage && f.Effect == root && f.Actor == caster.Character.Id);
            Require(self is not null && self.SourceKey != 0, "Party root has no actual caster/source binding: " + root);
            foreach (var role in roles)
            {
                var present = role.partyBuffAdds.TryGetValue((checked((uint)role.Character.Id), root, self!.SourceKey), out var at)
                    && at >= receipt.RequestSentTimestamp;
                Require(present == expected.Contains(checked((uint)role.Character.Id)), "Party root member/outsider selection differed: " + root + "/" + role.Character.Id);
                if (!expected.Contains(checked((uint)role.Character.Id)))
                    Require(!role.partyActiveBuffs.Keys.Any(k => k.Actor == role.Character.Id && k.Effect == root),
                        "The excluded old recipient retained the previous exclusive party root: " + root);
            }
        }
    }

    private static HashSet<ushort> PartyRotation(int mask) => mask switch
    {
        131072 => [52551, 52555, 52552, 52556, 52559, 52987, 52988, 52989, 52990],
        1 => [51801, 51802, 51803, 51804, 51807, 51808, 51809],
        2048 => [52501, 52502, 52503, 52504, 52506, 52508, 52512],
        4 => [51501, 51502, 51503, 51504, 51505, 51506, 51507, 51508, 51509, 51511, 52875],
        _ => throw new InvalidDataException("Unexpected party profession.")
    };

    private static async Task AwaitPartyVisibility(IReadOnlyList<Role> roles, uint[] targets)
    {
        var started = Stopwatch.GetTimestamp();
        while (!roles.All(r => targets.All(r.PartyTargetAlive)))
        {
            if (Stopwatch.GetElapsedTime(started) > TimeSpan.FromSeconds(15))
                throw new TimeoutException("Not every party member observed the exact live shared dummy incarnations.");
            await Task.Delay(25);
        }
    }

    private static Task SavePartyEvidence(string evidence, List<PartyCastReceipt> receipts, ConcurrentQueue<object> frames) => Task.WhenAll(
        File.WriteAllTextAsync(Path.Combine(evidence, "receipts.json"), JsonSerializer.Serialize(receipts, new JsonSerializerOptions { WriteIndented = true })),
        File.WriteAllTextAsync(Path.Combine(evidence, "frames.json"), JsonSerializer.Serialize(frames)));

    private static async Task VerifyPartyChat(IReadOnlyList<Role> roles)
    {
        var text = "party-" + Guid.NewGuid().ToString("N");
        var observers = roles.Select(r => r.PartyWire.Observe(p => Id(p) == 52641 && p.Length > 3 && p[2] == 2
            && Encoding.UTF8.GetString(p).Contains(text, StringComparison.Ordinal), 2)).ToArray();
        try
        {
            await roles[0].PartyWire.Send(new PacketWriter(PlayerChatPackets.TextRequest).Byte(2).String("").String(text)
                .U16(ushort.MaxValue).U16(ushort.MaxValue).U16(0).Build());
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            await Task.WhenAll(observers.Select(async o => { _ = await o.ReadAsync(deadline.Token); }));
        }
        finally { foreach (var observer in observers) observer.Dispose(); }
    }

    private sealed record PartyCastReceipt(long Character, ushort Skill, string Name, string Phase, bool Accepted,
        int Actions, int DamageResults, int Buffs, int Failures, int Cancellations, long TargetHpDelta, int BloodBefore, int BloodAfter)
    {
        public bool Rejected { get; init; }
        public ushort RequestOpcode { get; init; }
        public string RequestHex { get; init; } = "";
        // Additive diagnostic identities. ExpectedExecutionSkillId is the parser
        // definition, not proof that an action/result was actually observed.
        public ushort? RequestedSkillId { get; init; }
        public ushort? ExpectedExecutionSkillId { get; init; }
        public uint? NativeRequestTargetActorId { get; init; }
        public uint? ObservationTargetActorId { get; init; }
        public string? ObservationTargetKind { get; init; }
        public DateTimeOffset RequestSentUtc { get; init; }
        public long RequestSentTimestamp { get; init; }
        public long ObservationEndTimestamp { get; init; }
        public int ObservationMilliseconds { get; init; }
        public bool ObservationInterrupted { get; init; }
        public IReadOnlyList<PartyActionFrame> ActionFrames { get; init; } = [];
        // Source is always this role. Keep the skill identity: linked children
        // and an old periodic effect must never count as this request's damage.
        public IReadOnlyList<PartyResultFrame> ResultFrames { get; init; } = [];
        public IReadOnlyList<PartyEffectResultFrame> EffectResults { get; init; } = [];
        public IReadOnlyList<PartyBuffFrame> BuffFrames { get; init; } = [];
        // Shared HP transport has no source/cast field. Retain it as shared
        // target evidence, independently from the source-qualified results.
        public IReadOnlyList<PartyHpFrame> HpFrames { get; init; } = [];
        public IReadOnlyDictionary<uint, long> BiologyMaximumBefore { get; init; } = new Dictionary<uint, long>();
        public IReadOnlyDictionary<uint, long> BiologyMaximumAfter { get; init; } = new Dictionary<uint, long>();
        public IReadOnlyList<PartyFailureFrame> FailureFrames { get; init; } = [];
        public IReadOnlyList<PartyStopFrame> StopFrames { get; init; } = [];
        public IReadOnlyList<PartyCastReceipt> PriorMisses { get; init; } = [];
        public int Attempts => PriorMisses.Count + 1;
        public int PreparationAttempt { get; init; }
        public WhipChildEvidencePolicy? ChildEvidencePolicy { get; init; }
        public IReadOnlyDictionary<ushort, string> ChildOutcomes { get; init; } = new Dictionary<ushort, string>();
        public IReadOnlyList<WhipWireResult> WireDamage { get; init; } = [];
        public PartyPositionPreparation? PositionPreparation { get; init; }
        public PartyScytheHealingSnapshot? ScytheHealingBefore { get; init; }
    }
    private sealed record PartyActionFrame(ushort Opcode, uint Cast, ushort Skill, long AtTimestamp, double Ms);
    private sealed record PartyResultFrame(ushort Skill, uint Source, uint Target, int Value, uint Flags, double Ms);
    private sealed record PartyEffectResultFrame(uint Source, uint Target, int Field40, ushort Property,
        IReadOnlyList<int> RawValues, uint Flags, double Ms);
    private sealed record PartyBuffFrame(ushort Opcode, uint Actor, uint Effect, uint SourceKey, int? RemainingTenths,
        ushort? Stacks, double Ms);
    private sealed record PartyHpFrame(uint Actor, ushort Property, bool Absolute, long Value, double Ms);
    private sealed record PartyFailureFrame(uint Request, uint Context, double Ms);
    private sealed record PartyStopFrame(ushort Skill, byte Reason, double Ms);
    private sealed record PartyBrandExpiry(uint Actor, uint Effect, uint SourceKey, long ExpiresUnixMilliseconds);
    private sealed record PartyPositionPreparation(uint Boss, ScenePoint BossPosition, ScenePoint Actual, int Attempts);

    private sealed partial class Role
    {
        internal Native PartyWire => zone ?? throw new InvalidOperationException("Party Zone is unavailable.");
        internal readonly ConcurrentDictionary<uint, long> partyTargetHp = new();
        internal readonly ConcurrentDictionary<uint, long> partyTargetMaxHp = new();
        internal readonly ConcurrentDictionary<uint, ushort> partyActorBiology = new();
        private readonly ConcurrentDictionary<uint, ScenePoint> partyTargetPositions = new();
        internal readonly ConcurrentQueue<object> partyPositionEvidence = new();
        internal readonly ConcurrentDictionary<(uint Actor, uint Effect, uint SourceKey), long> partyBuffAdds = new();
        internal readonly ConcurrentDictionary<(uint Actor, uint Effect, uint SourceKey), byte> partyActiveBuffs = new();
        private readonly ConcurrentDictionary<(uint Actor, uint Effect, uint SourceKey), long> partyBuffExpires = new();
        internal readonly ConcurrentDictionary<uint, ushort> partyOwnedSummons = new();
        internal readonly Dictionary<ushort, uint> partyEffectReplacements = new();
        internal readonly Dictionary<ushort, uint[]> partyHitEffects = new();
        internal IReadOnlySet<ushort> partyExpectedGrants = new HashSet<ushort>();
        internal IReadOnlyDictionary<ushort, ushort> partyExpectedSwaps = new Dictionary<ushort, ushort>();
        internal void ResetPartyView()
        {
            ResetNativeProbeState();
            ResetPartyPetView();
            partyTargetHp.Clear(); partyTargetMaxHp.Clear(); partyActorBiology.Clear(); partyTargetPositions.Clear(); partyOwnedSummons.Clear(); partyBuffAdds.Clear(); partyActiveBuffs.Clear(); partyBuffExpires.Clear(); partyLearned.Clear();
        }
        internal KeyValuePair<uint, ushort>[] PartyOwnedScytheSummons()
            => partyOwnedSummons.Where(pair => pair.Value is >= 38807 and <= 38812).ToArray();
        internal async Task WaitPartyScytheSummons()
        {
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            while (PartyOwnedScytheSummons().Length != 3) await Task.Delay(25, deadline.Token);
            Require(PartyOwnedScytheSummons().Select(pair => pair.Value).Distinct().Count() == 3,
                "The actual party summons do not represent three distinct selected templates.");
        }
        internal bool HasLivePartyBuff(uint actor, uint effect, uint source, int minimumRemainingMilliseconds)
            => partyActiveBuffs.ContainsKey((actor, effect, source)) && partyBuffExpires.TryGetValue((actor, effect, source), out var until)
                && until - DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() > minimumRemainingMilliseconds;
        internal async Task<PartyBrandExpiry[]> WaitPartyWhipBrandsClear(uint boss)
        {
            var observed = new Dictionary<(uint Actor, uint Effect, uint SourceKey), PartyBrandExpiry>();
            var started = Stopwatch.GetTimestamp();
            while (true)
            {
                var current = partyActiveBuffs.Keys.Where(key => key.Actor == boss && key.Effect is 121078 or 121079).ToArray();
                foreach (var key in current)
                {
                    Require(key.SourceKey != 0, "The prior exact Whip brand has no native source evidence.");
                    if (partyBuffExpires.TryGetValue(key, out var until))
                        observed.TryAdd(key, new(key.Actor, key.Effect, key.SourceKey, until));
                }
                // A local clock reaching the advertised TTL is not proof that
                // the Map published removal. Only the observed exact S28356
                // lifecycle clears partyActiveBuffs for a fresh preparation.
                if (current.Length == 0) return observed.Values.ToArray();
                if (Stopwatch.GetElapsedTime(started) > TimeSpan.FromSeconds(20))
                    throw new TimeoutException("The exact previous Whip brand sources did not naturally publish removal before fresh preparation.");
                await Task.Delay(25);
            }
        }
        internal long partyLastCastAt;
        internal ScenePoint whipSpawnPositionForParty => whipSpawnPosition;
        internal bool PartyTargetAlive(uint id) => partyTargetHp.TryGetValue(id, out var hp) && hp > 0;
        internal Task ReturnToPartyBoss(ScenePoint point) => MoveCombatPoint(point, "party-after-revive", 0, requireArrival: true);
        internal Task SelectPartyTarget(uint target) => PartyWire.Send(new PacketWriter(TargetSelectionRequests.SelectionMessage).U32(target).Build());
        private async Task<PartyPositionPreparation> PreparePartyPosition(PlayerSkillDefinition skill, uint boss, string phase,
            CancellationToken cancellationToken = default)
        {
            // Every member observes the same exact boss birth, including after
            // reentry. Do not use this role's Whip-only spawn helper/default XY
            // or a cached own position to infer that a previous dash has ended.
            Require(PartyTargetAlive(boss) && partyTargetPositions.TryGetValue(boss, out _),
                "Positive party cast has no live authoritative shared boss position.");
            using var positionLimit = new CancellationTokenSource(TimeSpan.FromSeconds(45));
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(positionLimit.Token, cancellationToken);
            await combatMovementInput.WaitAsync(deadline.Token);
            try
            {
                for (var attempt = 1; ; attempt++)
                {
                    Require(partyTargetPositions.TryGetValue(boss, out var point) && PartyTargetAlive(boss),
                        "Shared boss disappeared during positive geometry preparation.");
                    Require(float.IsFinite(point.X) && float.IsFinite(point.Y),
                        "Shared boss published non-finite authoritative coordinates.");
                    using var observed = zone!.Observe(packet => Id(packet) == MovementPackets.PositionAcknowledgementMessage
                        && packet.Length == 14 && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)) == Character.Id, 8);
                    var before = new ScenePoint(x, y);
                    // Same current native movement input/arrival contract as
                    // MoveCombatPoint, with each actual send and ack retained.
                    var request = new PacketWriter(MovementRequests.MoveMessage).U32(BitConverter.SingleToUInt32Bits(point.X))
                        .U32(BitConverter.SingleToUInt32Bits(point.Y)).U32(BitConverter.SingleToUInt32Bits(point.X))
                        .U32(BitConverter.SingleToUInt32Bits(point.Y)).U16(0).U16(0).U16(0).U32(0).Build();
                    var sentUtc = DateTimeOffset.UtcNow; var sent = Stopwatch.GetTimestamp();
                    partyPositionEvidence.Enqueue(new { Kind = "movement-input", Phase = phase, Character = Character.Id,
                        Skill = skill.SkillId, Boss = boss, Attempt = attempt, Before = before, Requested = point,
                        SentUtc = sentUtc, SentTimestamp = sent, Hex = Convert.ToHexString(request) });
                    await zone.Send(request);
                    var reply = await observed.ReadAsync(deadline.Token);
                    var actual = new ScenePoint(BitConverter.ToSingle(reply.Payload, 6), BitConverter.ToSingle(reply.Payload, 10));
                    Require(float.IsFinite(actual.X) && float.IsFinite(actual.Y), "Party movement returned invalid authoritative XY.");
                    x = actual.X; y = actual.Y;
                    var arrived = Math.Abs(actual.X - point.X) < .01f && Math.Abs(actual.Y - point.Y) < .01f;
                    partyPositionEvidence.Enqueue(new { Kind = arrived ? "movement-arrived" : "movement-refused", Phase = phase,
                        Character = Character.Id, Skill = skill.SkillId, Boss = boss, Attempt = attempt, Requested = point,
                        Actual = actual, ReceivedTimestamp = reply.ReceivedAt,
                        Milliseconds = Stopwatch.GetElapsedTime(sent, reply.ReceivedAt).TotalMilliseconds,
                        Hex = Convert.ToHexString(reply.Payload) });
                    if (arrived)
                    {
                        Require(partyTargetPositions.TryGetValue(boss, out var current) && current == point && PartyTargetAlive(boss),
                            "Shared boss moved or disappeared before the actual arrival fence.");
                        return new(boss, point, actual, attempt);
                    }
                    // A control/collision refusal stays visible and bounded,
                    // just as requireArrival in MoveCombatPoint. No cast has
                    // been sent, and no refused skill is retried here.
                    await Task.Delay(200, deadline.Token);
                }
            }
            finally { combatMovementInput.Release(); }
        }
        internal void ObservePartyActor(byte[] packet)
        {
            ObserveActivePetReentryPacket(packet);
            ObserveNativeProbeState(packet);
            ObservePartyPetPacket(packet);
            var id = Id(packet);
            if (id == SceneEntityPackets.SpawnMessage && packet.Length >= 17)
            {
                var reader = new PacketReader(packet); reader.U16(); var actor = reader.U32(); var biology = reader.U16(); reader.Byte();
                // SceneEntityPackets.Spawn writes XY immediately after the
                // actor/template/zero byte, then height/heading/speed.
                var position = new ScenePoint(BitConverter.UInt32BitsToSingle(reader.U32()), BitConverter.UInt32BitsToSingle(reader.U32()));
                reader.Raw(12); reader.Byte(); reader.U32(); reader.String(); reader.U16(); reader.Raw(12); reader.Raw(8); reader.Raw(12); reader.U16();
                var mask = reader.Raw(3); var hp = (mask[0] & 1) != 0 ? reader.U32() : 0;
                uint? maximum = (mask[0] & 2) != 0 ? reader.U32() : null;
                if (biology == 47941) Require((mask[0] & 3) == 3, "Party dummy birth omitted HP.");
                if ((mask[0] & 3) == 3)
                {
                    partyTargetHp[actor] = hp; partyTargetMaxHp[actor] = maximum!.Value; partyActorBiology[actor] = biology;
                    Require(float.IsFinite(position.X) && float.IsFinite(position.Y), "Party biology birth published invalid authoritative XY.");
                    partyTargetPositions[actor] = position;
                }
                if ((mask[0] & 0x10) != 0) reader.U32();
                var owner = (mask[0] & 0x20) != 0 ? reader.U32() : 0;
                if ((mask[0] & 0x80) != 0) reader.U32();
                if ((mask[1] & 1) != 0) reader.U32(); // C_Biology template reference, not an actor owner.
                if (owner == Character.Id) partyOwnedSummons[actor] = biology;
                ObservePartyPetBirth(actor, biology, owner, (mask[0] & 1) != 0 ? hp : null, maximum, packet);
            }
            else if (id == SceneEntityPackets.RemoveMessage && packet.Length == 6)
            {
                var actor = BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2));
                partyTargetHp.TryRemove(actor, out _); partyTargetMaxHp.TryRemove(actor, out _); partyActorBiology.TryRemove(actor, out _); partyTargetPositions.TryRemove(actor, out _); partyOwnedSummons.TryRemove(actor, out _);
            }
            else if (id == MovementPackets.PositionAcknowledgementMessage && packet.Length == 14
                && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)) == Character.Id)
            {
                x = BitConverter.ToSingle(packet, 6); y = BitConverter.ToSingle(packet, 10);
            }
            else if (id == SceneEntityPackets.MoveMessage && packet.Length >= 34)
            {
                var actor = BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2));
                var point = new ScenePoint(BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(6)) / 16f,
                    BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(8)) / 16f);
                // Source XY is actual, while optional target XY is only a
                // movement goal. Forced modes>=100 publish their applied XY.
                if (actor == Character.Id) { x = point.X; y = point.Y; }
                if (partyTargetPositions.ContainsKey(actor)) partyTargetPositions[actor] = point;
            }
            else if (id == ActorStatePackets.PropertyDeltaMessage && packet.Length == 12)
            {
                var actor = BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2));
                var property = BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(6));
                var delta = BinaryPrimitives.ReadInt32LittleEndian(packet.AsSpan(8));
                if (property == ActorStatePackets.CurrentHpProperty && partyTargetHp.ContainsKey(actor))
                    partyTargetHp.AddOrUpdate(actor, 0, (_, hp) => Math.Max(0, hp + delta));
                else if (property == ActorStatePackets.MaximumHpProperty && partyTargetMaxHp.ContainsKey(actor))
                    partyTargetMaxHp.AddOrUpdate(actor, 0, (_, maximum) => checked(maximum + delta));
            }
            else if (id == MeleeAttributeResultPackets.Message)
            {
                var result = MeleeAttributeResultPackets.Parse(packet[2..]);
                if (result.AttributeKey == ActorStatePackets.CurrentHpProperty && partyTargetHp.ContainsKey(result.TargetActorId))
                    partyTargetHp.AddOrUpdate(result.TargetActorId, 0, (_, hp) => Math.Max(0, hp + result.RawValues.Sum(value => (long)value)));
            }
            else if (id == BuffPackets.AddMessage && packet.Length >= 29)
            {
                var key = (BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)), BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(6)),
                    BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(25)));
                var remaining = BinaryPrimitives.ReadInt32LittleEndian(packet.AsSpan(10));
                partyBuffExpires[key] = remaining < 0 ? long.MaxValue : DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + remaining * 100L;
                partyBuffAdds[key] = Stopwatch.GetTimestamp(); partyActiveBuffs[key] = 0;
            }
            else if (id == BuffPackets.RemoveMessage && packet.Length >= 19)
            {
                var key = (BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)), BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(6)),
                    BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(15)));
                partyActiveBuffs.TryRemove(key, out _); partyBuffExpires.TryRemove(key, out _);
            }
        }
        internal readonly ConcurrentDictionary<ushort, ushort> partyLearned = new();
        internal void ObservePartyRegistration(byte[] packet, ClientResourceCatalog resources)
        {
            var id = Id(packet);
            if (id == InventoryPackets.EquipmentStateMessage)
            {
                var candidates = new List<Dictionary<ushort, ushort>>();
                for (var count = 1; count <= 256; count++)
                {
                    var offset = packet.Length - 16 - count * 3 - 2;
                    if (offset < 3) break;
                    if (BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(offset)) != count) continue;
                    var values = new Dictionary<ushort, ushort>();
                    for (var i = 0; i < count; i++)
                    {
                        var key = BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(offset + 2 + i * 3));
                        var value = packet[offset + 4 + i * 3];
                        if (key == 0 || value == 0 || resources.GetByClientId("C_Spell.ini", key).Count != 1 || !values.TryAdd(key, value)) break;
                    }
                    if (values.Count == count) candidates.Add(values);
                }
                Require(candidates.Count == 1, "Party native initial learned vector is ambiguous.");
                partyLearned.Clear(); foreach (var value in candidates[0]) partyLearned[value.Key] = value.Value;
            }
            else if (id == PlayerSkillRegistrationPackets.Message && packet.Length == 12)
            {
                var key = BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(2));
                var value = BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(6));
                if (value == 0) partyLearned.TryRemove(key, out _); else partyLearned[key] = value;
            }
            else if (id == PlayerSkillRegistrationPackets.ReplacementMessage && packet.Length == 12)
            {
                partyLearned.TryRemove(BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(2)), out _);
                var key = BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(4));
                var value = BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(10));
                if (value == 0) partyLearned.TryRemove(key, out _); else partyLearned[key] = value;
            }
            else if (id == PlayerSkillRegistrationPackets.ValuesMessage)
            {
                var reader = new PacketReader(packet); reader.U16(); var count = reader.U16();
                for (var i = 0; i < count; i++) { var key = reader.U16(); var value = reader.U16(); if (value == 0) partyLearned.TryRemove(key, out _); else partyLearned[key] = value; }
                reader.End();
            }
            else if (id == PlayerSkillRegistrationPackets.LearnedSetMessage)
            {
                var reader = new PacketReader(packet); reader.U16(); reader.U32(); var count = reader.U16();
                var keys = new HashSet<ushort>();
                for (var i = 0; i < count; i++) { var key = reader.U16(); reader.U16(); reader.U16(); keys.Add(key); partyLearned.TryAdd(key, 1); }
                foreach (var key in partyLearned.Keys.Where(k => !keys.Contains(k))) partyLearned.TryRemove(key, out _);
            }
        }

        internal async Task<PartyCastReceipt> PartyCast(PlayerSkillDefinition skill, uint[] targets, string phase, int milliseconds, int attempt = 1,
            bool allowPrimaryMissRetry = true, WhipChildEvidencePolicy? childEvidencePolicy = null, bool preparePositivePosition = true,
            Func<PartyScytheHealingSnapshot>? beforeSend = null, bool prepareHealingRoom = true,
            CancellationToken cancellationToken = default)
        {
            Require(targets.Length != 0 && milliseconds > 0, "Party cast needs a target and a bounded observation window.");
            cancellationToken.ThrowIfCancellationRequested();
            await WaitNativeProbeCooldown(skill).WaitAsync(cancellationToken);
            var positionPreparation = preparePositivePosition ? await PreparePartyPosition(skill, targets[0], phase, cancellationToken) : null;
            if (Character.ClassId == 1 && skill.SkillId == 51807)
            {
                Require(HasNativeProbeBuff(51850), "Party butterfly breath expired during the actual cooldown wait.");
                if (prepareHealingRoom) await PrepareNativeProbeHealth("gm hp 1", hp => hp == 1, "party-butterfly-heal-room/" + phase);
                Require(HasNativeProbeBuff(51850), "Party butterfly breath expired during its actual HP fence.");
            }
            var frames = new ConcurrentQueue<(long At, byte[] Packet)>();
            using var watch = zone!.Observe(p =>
            {
                if (IsWhipFrame(Id(p)) || Id(p) == RequestFailurePackets.FailureMessage)
                    frames.Enqueue((Stopwatch.GetTimestamp(), p));
                return false;
            }, 1);
            cancellationToken.ThrowIfCancellationRequested();
            await zone.Send(new PacketWriter(TargetSelectionRequests.SelectionMessage).U32(targets[0]).Build());
            var blood = Volatile.Read(ref whipBloodEnergy);
            var mode = skill.Targeting?.TargetMode ?? throw new InvalidDataException("Party skill has no targeting.");
            var opcode = mode == 4 ? CombatRequests.TargetedSkillMessage : CombatRequests.CenteredSkillMessage;
            var request = new PacketWriter(opcode).U16(skill.SkillId).U32(mode == 4 ? targets[0] : 0).U16(0).Build();
            var healingBefore = beforeSend?.Invoke();
            var biologyMaximumBefore = targets.Distinct().Where(partyTargetMaxHp.ContainsKey)
                .ToDictionary(target => target, target => partyTargetMaxHp[target]);
            var sentUtc = DateTimeOffset.UtcNow;
            var sent = Stopwatch.GetTimestamp();
            Volatile.Write(ref partyLastCastAt, sent);
            await zone.Send(request);
            var observationInterrupted = false;
            try { await Task.Delay(milliseconds, cancellationToken); }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                // Once native input was sent, retain the actual partial window
                // even when a natural Boss death ends the encounter. Dropping
                // the final request would erase its acceptance/damage evidence.
                observationInterrupted = true;
            }
            var ended = Stopwatch.GetTimestamp();
            var observed = frames.ToArray().Where(frame => frame.At >= sent).ToArray();
            double Ms(long at) => Stopwatch.GetElapsedTime(sent, at).TotalMilliseconds;
            var starts = observed.Where(frame => Id(frame.Packet) == SkillCastPackets.StartMessage && frame.Packet.Length == 14
                && BinaryPrimitives.ReadUInt16LittleEndian(frame.Packet.AsSpan(2)) == skill.SkillId).ToArray();
            var actions = observed.Select(frame => PartyAction(frame.Packet) is { } action
                ? new PartyActionFrame(Id(frame.Packet), action.Cast, action.Skill, frame.At, Ms(frame.At)) : null)
                .OfType<PartyActionFrame>().Where(frame => frame.Skill == skill.SkillId).ToArray();
            var results = observed.Where(frame => Id(frame.Packet) == SkillResultPackets.Message && frame.Packet.Length >= 20
                && BinaryPrimitives.ReadUInt32LittleEndian(frame.Packet.AsSpan(8)) == Character.Id)
                .Select(frame => new PartyResultFrame(BinaryPrimitives.ReadUInt16LittleEndian(frame.Packet.AsSpan(2)),
                    BinaryPrimitives.ReadUInt32LittleEndian(frame.Packet.AsSpan(8)), BinaryPrimitives.ReadUInt32LittleEndian(frame.Packet.AsSpan(4)),
                    BinaryPrimitives.ReadInt32LittleEndian(frame.Packet.AsSpan(12)), BinaryPrimitives.ReadUInt32LittleEndian(frame.Packet.AsSpan(16)), Ms(frame.At))).ToArray();
            var buffs = observed.Select(frame => PartyBuff(frame.Packet, Ms(frame.At))).OfType<PartyBuffFrame>().ToArray();
            var effectResults = observed.Where(frame => Id(frame.Packet) == MeleeAttributeResultPackets.Message).Select(frame =>
            {
                var result = MeleeAttributeResultPackets.Parse(frame.Packet[2..]);
                return new PartyEffectResultFrame(result.SourceActorId, result.TargetActorId, result.Field40,
                    result.AttributeKey, result.RawValues, result.Flags, Ms(frame.At));
            }).Where(result => result.Source == Character.Id).ToArray();
            var health = observed.Where(frame => Id(frame.Packet) == ActorStatePackets.PropertyDeltaMessage
                    && frame.Packet.Length == 12 && (BinaryPrimitives.ReadUInt32LittleEndian(frame.Packet.AsSpan(2)) == Character.Id
                        || targets.Contains(BinaryPrimitives.ReadUInt32LittleEndian(frame.Packet.AsSpan(2))))
                    && BinaryPrimitives.ReadUInt16LittleEndian(frame.Packet.AsSpan(6)) == ActorStatePackets.CurrentHpProperty)
                .Select(frame => new PartyHpFrame(BinaryPrimitives.ReadUInt32LittleEndian(frame.Packet.AsSpan(2)),
                    BinaryPrimitives.ReadUInt16LittleEndian(frame.Packet.AsSpan(6)), false,
                    BinaryPrimitives.ReadInt32LittleEndian(frame.Packet.AsSpan(8)), Ms(frame.At)))
                .Concat(observed.Where(frame => Id(frame.Packet) == MeleeAttributeResultPackets.Message).SelectMany(frame =>
                {
                    var result = MeleeAttributeResultPackets.Parse(frame.Packet[2..]);
                    return result.AttributeKey == ActorStatePackets.CurrentHpProperty && (result.TargetActorId == Character.Id || targets.Contains(result.TargetActorId))
                        ? result.RawValues.Select(value => new PartyHpFrame(result.TargetActorId, result.AttributeKey, false, value, Ms(frame.At))) : [];
                })).ToArray();
            var failures = observed.Where(frame => Id(frame.Packet) == RequestFailurePackets.FailureMessage && frame.Packet.Length == 10
                && BinaryPrimitives.ReadUInt32LittleEndian(frame.Packet.AsSpan(2)) == opcode)
                .Select(frame => new PartyFailureFrame(BinaryPrimitives.ReadUInt32LittleEndian(frame.Packet.AsSpan(2)),
                    BinaryPrimitives.ReadUInt32LittleEndian(frame.Packet.AsSpan(6)), Ms(frame.At))).ToArray();
            var stops = observed.Where(frame => Id(frame.Packet) == SkillCastPackets.CancellationMessage && frame.Packet.Length == 9
                && BinaryPrimitives.ReadUInt32LittleEndian(frame.Packet.AsSpan(2)) == Character.Id)
                .Select(frame => new PartyStopFrame(BinaryPrimitives.ReadUInt16LittleEndian(frame.Packet.AsSpan(6)), frame.Packet[8], Ms(frame.At))).ToArray();
            var receipt = new PartyCastReceipt(Character.Id, skill.SkillId, skill.Name, phase, starts.Any(frame => frame.Packet[12] != 0),
                actions.Length, results.Count(frame => frame.Skill == skill.SkillId && targets.Contains(frame.Target)
                    && frame.Value > 0 && (frame.Flags & (SkillResultPackets.MissPresentation | SkillResultPackets.HealingPresentation)) == 0),
                buffs.Count(frame => frame.Opcode == BuffPackets.AddMessage && frame.Actor == Character.Id), failures.Length,
                stops.Count(frame => frame.Skill == skill.SkillId && frame.Reason != 10),
                health.Where(frame => !frame.Absolute && frame.Property == ActorStatePackets.CurrentHpProperty && targets.Contains(frame.Actor))
                    .Sum(frame => frame.Value), blood, Volatile.Read(ref whipBloodEnergy))
            {
                Rejected = starts.Any(frame => frame.Packet[12] == 0) || failures.Length > 0,
                RequestOpcode = opcode, RequestHex = Convert.ToHexString(request), RequestSentUtc = sentUtc,
                RequestSentTimestamp = sent, ObservationEndTimestamp = ended, ObservationMilliseconds = milliseconds,
                ObservationInterrupted = observationInterrupted,
                BiologyMaximumBefore = biologyMaximumBefore,
                BiologyMaximumAfter = targets.Distinct().Where(partyTargetMaxHp.ContainsKey)
                    .ToDictionary(target => target, target => partyTargetMaxHp[target]),
                ActionFrames = actions, ResultFrames = results, EffectResults = effectResults, BuffFrames = buffs, HpFrames = health,
                FailureFrames = failures, StopFrames = stops, ChildEvidencePolicy = childEvidencePolicy, PositionPreparation = positionPreparation,
                WireDamage = observed.Select(frame => WhipReadDamage(frame.Packet, Ms(frame.At))).OfType<WhipWireResult>().ToArray(),
                ScytheHealingBefore = healingBefore
            };
            Console.WriteLine($"PARTY phase={phase}; char={Character.Id}; skill={skill.SkillId}/{skill.Name}; accepted={receipt.Accepted}; rejected={receipt.Rejected}; damage={receipt.DamageResults}; selfBuffs={receipt.Buffs}; sharedHp={receipt.TargetHpDelta}; failures={receipt.Failures}; cancelled={receipt.Cancellations}");
            if (allowPrimaryMissRetry && childEvidencePolicy?.SinglePreparationOnly != true
                && attempt < 3 && mode is 0 or 4 && NativeProbeHasDirectDamage(skill)
                && WhipPrimaryMissCanRetry(skill.SkillId, checked((uint)Character.Id), targets,
                    observed.Select(frame => WhipReadDamage(frame.Packet)).OfType<WhipWireResult>(),
                    receipt.Accepted, receipt.Rejected, receipt.Failures, receipt.Cancellations))
            {
                Console.WriteLine($"PARTY genuine primary Miss: char={Character.Id}; skill={skill.SkillId}; attempt={attempt}; retry after the current cooldown.");
                var retried = await PartyCast(skill, targets, phase, milliseconds, attempt + 1, allowPrimaryMissRetry, childEvidencePolicy, preparePositivePosition, beforeSend, prepareHealingRoom, cancellationToken);
                return retried with { PriorMisses = new[] { receipt }.Concat(retried.PriorMisses).ToArray() };
            }
            return receipt;
        }

        private static (uint Cast, ushort Skill)? PartyAction(byte[] packet)
        {
            if (Id(packet) == SkillCastPackets.ActionMessage && packet.Length >= 12)
                return (BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)), BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(10)));
            if (Id(packet) != SkillCastPackets.ChainTargetsMessage || packet.Length < 8) return null;
            var count = BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(6));
            var offset = 8 + count * 4;
            return packet.Length >= offset + 2
                ? (BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)), BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(offset))) : null;
        }

        private static PartyBuffFrame? PartyBuff(byte[] packet, double ms)
        {
            if (Id(packet) == BuffPackets.AddMessage && packet.Length >= 29)
                return new(Id(packet), BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)),
                    BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(6)), BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(25)),
                    BinaryPrimitives.ReadInt32LittleEndian(packet.AsSpan(10)), BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(15)), ms);
            if (Id(packet) == BuffPackets.RemoveMessage && packet.Length >= 19)
                return new(Id(packet), BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)),
                    BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(6)), BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(15)), null, null, ms);
            return null;
        }
    }
}
