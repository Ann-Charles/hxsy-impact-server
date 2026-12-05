using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Protocol;
using Impact.Server.Persistence.ClientData;

namespace Impact.Server.Hosting;

public sealed partial class ZoneSession
{
    private void RegisterWeaponClassResources()
    {
        if (targetSkills is not null && weaponResources is not null && profile.ClassMask == 4 && PlayerOffensiveCacheSnapshot.TryCreate(profile, out _)
            && targetSkills.Fury.TryGetDefinition(out var fury, out _))
        {
            var policy = new CandidateFuryPolicy(6, fury!.Tiers.Select(tier => tier.EffectId).ToArray(),
                "V15 P384=6 candidate; current own S8034 tick observations", fury.Provenance);
            sharedScene.RegisterPlayerFury(sceneLease, new(fury, policy,
                () => Volatile.Read(ref knownSelfEffects), percent =>
                {
                    var sameEquipment = CombatEquipmentIsCurrent();
                    var receipt = sameEquipment
                        ? PlayerWeaponResourceStore.ProjectSnapshotHealth(ReadCombatEquipment(percent), ProjectRuntimeHp)
                        : new PlayerWeaponResourceReceipt(snapshot, snapshot, profile, null, false, false);
                    if (sameEquipment) RememberCombatEquipment(receipt);
                    var p = receipt.Profile;
                    var effectAttacker = receipt.Capability is { CanResolveOutgoingCombat: true } equipped
                        ? ClientMainWeaponCatalog.ComposeSkillAttacker(equipped)
                        : new CandidatePlayerSkillAttacker(checked((byte)p.Level), checked((short)p.Level),
                            checked((int)p.DerivedField72), checked((int)p.DerivedField32),
                            checked((int)p.DerivedField48), checked((int)p.DerivedField52), 0);
                    return new(p, effectAttacker, sameEquipment);
                }, sceneDefinition.FuryTargets,
                request =>
                {
                    if (!sharedScene.TrySnapshot(sceneLease, out var current)
                        || !targetSkills.Fury.TryGetDamageInputs(request.Definition.Damage, current.Player.Level,
                            out var inputs, out _)) return false;
                    return sharedScene.ExecutePlayerFuryArea(sceneLease, request, inputs!, CombatEquipmentIsCurrent);
                }));
        }
    }

    private async Task HandleWeaponClassAsync(WeaponClassRequest request, IGameConnection connection, CancellationToken token)
    {
        if (!CanChangeWeaponClass())
        {
            await connection.SendAsync(RequestFailurePackets.Failure(WeaponClassRequests.Message), token);
            Log("native class selection rejected: initialization/life/combat/casting state");
            return;
        }
        WeaponClassCommit result;
        try
        {
            if (progress.DatabasePath.Assets is { } assets)
            {
                WeaponClassCommit? proposal = null;
                if (!sharedScene.TryCommitPlayerMemoryEquipment(sceneLease, (actor, fury, scope) =>
                {
                    if (!CanChangeWeaponClass()) throw new InvalidDataException("class-selection-player-busy");
                    var saved = assets.Mutate(character.AccountId, character.Id, source =>
                    {
                        var mutation = progress.PlanWeaponClassMemory(source, character, request, inventory, skillCatalog!,
                            ServerNow(), weaponResources, FuryPercentages(0), scope.ProjectCurrentHp, adventureRoad?.Effects,
                            PlayerRuntimeHealth.FromActor(actor));
                        proposal = mutation.Result;
                        _ = skillCatalog!.GetLevelAbilities(proposal.Profile, registeredSkills);
                        return mutation;
                    }, commitMemory: accept => scope.Commit(proposal!.Profile, accept));
                    return new ScenePersistedHealth<WeaponClassCommit>(saved, saved.Profile.CurrentHp,
                        saved.Profile.MaxHp, saved.Profile);
                }, out var accepted, resetFury: true)) throw new InvalidDataException("Class selection scene lease expired.");
                result = accepted!.Result with { Profile = accepted.AppliedProfile ?? accepted.Result.Profile };
            }
            else
            {
            if (!sharedScene.TryCommitPlayerWeaponAttributes(sceneLease, (_, fury) =>
            {
                var saved = progress.SelectWeaponClass(character, request, inventory, skillCatalog!, ServerNow(),
                    weaponResources, FuryPercentages(0), adventureRoad?.Effects);
                return new ScenePersistedHealth<WeaponClassCommit>(saved, saved.Profile.CurrentHp, saved.Profile.MaxHp, saved.Profile);
            }, out var committed)) throw new InvalidDataException("Class selection scene lease expired.");
            if (!committed!.ScenePublished) return;
            result = committed.Result with { Profile = committed.AppliedProfile ?? committed.Result.Profile };
            }
        }
        catch (Exception error) when (error is InvalidDataException or InventoryOperationException)
        {
            Log($"native class selection rejected: {error.Message}");
            await connection.SendAsync(RequestFailurePackets.Failure(WeaponClassRequests.Message), token);
            return;
        }
        await PublishWeaponClassCommitAsync(result, request, connection, token, scenePrepared: progress.DatabasePath.Assets is not null);
        Log($"native class selection committed: mode={request.Mode}, main={profile.ClassMask}, sub={profile.SecondaryClassMask}");
    }

    private bool CanChangeWeaponClass() => migrationSent && skillCatalog is not null && pendingSelfItem is null
        && pendingMenuExitAt is null && sharedScene.TryGetPlayerMenuExitState(sceneLease, out var state)
        && state.IsAlive && !state.InCombat;

    private async Task HandleWeaponClassResetAsync(ItemUseRequest request, long now, IGameConnection connection, CancellationToken token)
    {
        if (!CanChangeWeaponClass())
            throw new ItemUseOperationException(ItemUseError.RequirementNotMet, "class-reset-initialization/life/combat/casting-state");
        WeaponClassResetResult result;
        try
        {
            if (progress.DatabasePath.Assets is { } assets)
            {
                if (weaponResources is null) throw new InvalidDataException("class-reset-attributes-unavailable");
                result = ExecuteCombatEquipmentMutation(() =>
                {
                    WeaponClassResetResult? proposal = null;
                    if (!sharedScene.TryCommitPlayerMemoryEquipment(sceneLease, (actor, _, scope) =>
                    {
                        if (!CanChangeWeaponClass()) throw new InvalidDataException("class-reset-player-busy");
                        var quests = questServices is null ? null : QuestObservedStore();
                        var saved = assets.Mutate(character.AccountId, character.Id, source =>
                        {
                            var mutation = itemUse!.PlanWeaponClassResetMemory(source, character, Map(request.Source), request.TemplateId,
                                now, progress, skillCatalog!, weaponResources, FuryPercentages(0), scope.ProjectCurrentHp,
                                PlayerRuntimeHealth.FromActor(actor), adventureRoad?.Effects,
                                quests);
                            proposal = mutation.Result;
                            ValidatePlayerProgressProfile(proposal.ClassChange.Profile);
                            skillCatalog!.GetLevelAbilities(proposal.ClassChange.Profile, registeredSkills);
                            return mutation;
                        }, commitMemory: accept => scope.Commit(proposal!.ClassChange.Profile, accept));
                        var p = saved.ClassChange.Profile;
                        return new ScenePersistedHealth<WeaponClassResetResult>(saved, p.CurrentHp, p.MaxHp, p);
                    }, out var committed, resetFury: true)) throw new InvalidDataException("Class reset scene lease expired.");
                    var applied = committed!.AppliedProfile ?? committed.Result.ClassChange.Profile;
                    var receipt = committed.Result.ClassChange.Attributes! with { Profile = applied };
                    RememberCombatEquipment(receipt);
                    return committed.Result with { ClassChange = committed.Result.ClassChange with { Profile = applied, Attributes = receipt } };
                });
            }
            else
            {
                if (!sharedScene.TryCommitPlayerWeaponAttributes(sceneLease, (_, _) =>
                {
                    var saved = itemUse!.UseWeaponClassReset(character, Map(request.Source), request.TemplateId,
                        now, progress, skillCatalog!, weaponResources, FuryPercentages(0), adventureRoad?.Effects);
                    var p = saved.ClassChange.Profile;
                    return new ScenePersistedHealth<WeaponClassResetResult>(saved, p.CurrentHp, p.MaxHp, p);
                }, out var committed)) throw new InvalidDataException("Class reset scene lease expired.");
                if (!committed!.ScenePublished) return;
                result = committed.Result with { ClassChange = committed.Result.ClassChange with
                    { Profile = committed.AppliedProfile ?? committed.Result.ClassChange.Profile } };
            }
        }
        catch (InvalidDataException error)
        { throw new ItemUseOperationException(ItemUseError.InvalidProfile, error.Message); }
        // Only persistence rejection is translated above. Publication failures
        // escape and cannot rerun an already consumed voucher.
        snapshot = result.After;
        await InventoryStatePublisher.PublishAsync(connection, result.Before, result.After, inventory.GetDefinition, token);
        await PublishWeaponClassCommitAsync(result.ClassChange, new(0, 1, 0), connection, token,
            scenePrepared: progress.DatabasePath.Assets is not null);
        if (result.QuestCredit is { } credit)
        {
            var quests = await SendQuestChangesAsync(credit.Progress, credit.ClientSnapshot, connection, token);
            if (quests is not null) await SendQuestSnapshotAsync(connection, token, quests);
        }
        await connection.SendAsync(WeaponClassPackets.OpenSecondarySelection(), token);
        Log($"weapon class reset committed: item={request.TemplateId}, main={profile.ClassMask}, sub={profile.SecondaryClassMask}");
    }

    private async Task PublishWeaponClassCommitAsync(WeaponClassCommit result, WeaponClassRequest request,
        IGameConnection connection, CancellationToken token, bool scenePrepared = false)
    {
        // Commit precedes publication. A send failure must never retry the transaction.
        character = result.Character; profile = result.Profile;
        if (!scenePrepared) sharedScene.ResetPlayerFury(sceneLease);
        RegisterWeaponClassResources();
        if (!scenePrepared) SynchronizeAdventureRoadAttributes();
        await connection.SendAsync(request.Mode == 1
            ? WeaponClassPackets.Swapped(sceneLease.ActorId, profile.ClassMask, profile.SecondaryClassMask)
            : WeaponClassPackets.Changed(sceneLease.ActorId, request.Index, profile.ClassMask, profile.SecondaryClassMask), token);
        if (result.Attributes is { } attributes) await PublishWeaponReceiptAsync(attributes, connection, token);
        if (adventureRoad is not null) await SendAdventureRoadAsync(connection, token);
        await SynchronizeWeaponClassSkillsAsync(connection, token);
        if (weaponExpert is not null) await SendWeaponExpertAsync(connection, token);
        await PublishPassiveAttributeSnapshotAsync(connection, token);
    }

    private async Task SynchronizeWeaponClassSkillsAsync(IGameConnection connection, CancellationToken token)
    {
        if (skillCatalog is null) return;
        var abilities = skillCatalog.GetLevelAbilities(profile);
        var values = registeredSkills.ToDictionary(p => p.Key, p => p.Value);
        var updated = new List<InitialPlayerAbility>();
        foreach (var ability in abilities)
        {
            if (!registeredSkills.TryGetValue(ability.SkillId, out var old) || old == 0)
                await connection.SendAsync(PlayerSkillRegistrationPackets.Register(ability.SkillId, ability.RawValue), token);
            else if (old != ability.RawValue) updated.Add(ability);
            values[ability.SkillId] = ability.RawValue;
        }
        registeredSkills = values;
        if (updated.Count != 0) await connection.SendAsync(PlayerSkillRegistrationPackets.UpdateValues(updated), token);
        // Old professions remain learned; existing targeting/learning assessment
        // independently checks current main/sub masks before using them.
    }
}
