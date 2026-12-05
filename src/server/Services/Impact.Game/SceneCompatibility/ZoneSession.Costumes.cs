using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Protocol;

namespace Impact.Server.Hosting;

public sealed partial class ZoneSession
{
    private async Task HandleCostumeEnchantmentAsync(ItemUseRequest request, IGameConnection connection, CancellationToken ct)
    {
        bool committed = false;
        try
        {
            if (costumes is null || !CanChangeWeaponClass()) throw new InvalidDataException("costume-enchant-player-busy");
            if (progress.DatabasePath.Assets is { } assets)
            {
                var result = ExecuteCombatEquipmentMutation(() =>
                {
                    CostumeEnchantmentCommit? proposal = null;
                    if (!sharedScene.TryCommitPlayerMemoryEquipment(sceneLease, (actor, fury, scope) =>
                    {
                        if (!CanChangeWeaponClass()) throw new InvalidDataException("costume-enchant-player-busy");
                        var quests = questServices is null ? null : QuestObservedStore();
                        var accepted = assets.Mutate(character.AccountId, character.Id, source =>
                        {
                            var mutation = costumes.Enchantments.PlanMemory(source, character, request, FuryPercentages(fury),
                                scope.ProjectCurrentHp, PlayerRuntimeHealth.FromActor(actor),
                                quests);
                            proposal = mutation.Result;
                            ValidatePlayerProgressProfile(proposal.Profile);
                            return mutation;
                        }, commitMemory: accept => scope.Commit(proposal!.Profile, () => { accept(); committed = true; }));
                        return new ScenePersistedHealth<CostumeEnchantmentCommit>(accepted,
                            accepted.Profile.CurrentHp, accepted.Profile.MaxHp, accepted.Profile);
                    }, out var memoryTransition)) throw new InvalidDataException("costume-enchant-scene-unavailable");
                    var applied = memoryTransition!.AppliedProfile ?? memoryTransition.Result.Profile;
                    var equipment = memoryTransition.Result.Equipment with { Profile = applied };
                    profile = applied; snapshot = memoryTransition.Result.After;
                    RememberCombatEquipment(equipment);
                    return memoryTransition.Result with { Profile = applied, Equipment = equipment };
                });
                // The complete attribute plan was already published by the
                // memory owner. Never rebuild it or refresh goals in a second
                // mutation after consuming this card.
                await PublishWeaponReceiptAsync(result.Equipment, connection, ct);
                await PublishPassiveAttributeSnapshotAsync(connection, ct);
                if (result.QuestCredit is { } credit)
                {
                    var quests = await SendQuestChangesAsync(credit.Progress, credit.ClientSnapshot, connection, ct);
                    if (quests is not null) await SendQuestSnapshotAsync(connection, ct, quests);
                }
                Log($"costume enchantment admitted: source={request.TemplateId}, target={request.Field56}/{request.Field60}/{request.Field58}");
                return;
            }
            var transition = await CommitPlayerProgressCoreAsync((actor, fury) =>
            {
                if (!CanChangeWeaponClass()) throw new InvalidDataException("costume-enchant-player-busy");
                var result = costumes.Enchantments.Execute(character, request, FuryPercentages(fury),
                    (proposed, save) => { ValidatePlayerProgressProfile(proposed.Profile); save(); committed = true; });
                return new ScenePersistedHealth<CostumeEnchantmentCommit>(result, Math.Min(actor.CurrentHp, result.Profile.MaxHp), result.Profile.MaxHp,
                    result.Profile with { CurrentHp = Math.Min(actor.CurrentHp, result.Profile.MaxHp) });
            }, async (transition, token) =>
            {
                var result = transition.Result; snapshot = result.After;
                await InventoryStatePublisher.PublishAsync(connection, result.Before, result.After, inventory.GetDefinition, token);
                await RefreshWeaponAttributesAsync(connection, token, result.Equipment);
                await PublishPassiveAttributeSnapshotAsync(connection, token);
                await RefreshQuestGoalsAsync(connection, token);
                Log($"costume enchantment committed: source={request.TemplateId}, target={request.Field56}/{request.Field60}/{request.Field58}");
            }, ct);
            if (transition is null) throw new InvalidDataException("costume-enchant-scene-unavailable");
        }
        catch (Exception error) when (!committed && error is InvalidDataException or OverflowException or FormatException or CharacterAssetUnavailableException)
        {
            Log($"costume enchantment rejected: {error.Message}");
            await connection.SendAsync(RequestFailurePackets.Failure(ItemUseRequests.NormalMessage), ct);
        }
    }
    private async Task SendFashionAbilitiesAsync(IGameConnection connection, CancellationToken ct)
    {
        if (costumes is not null) await connection.SendAsync(FashionAbilityPackets.State(profile.FashionAbilities, costumes.Catalog.Effect), ct);
    }
    private async Task HandleFashionAbilityAsync(PacketReader reader, IGameConnection connection, CancellationToken ct)
    {
        bool committed = false;
        try
        {
            var (operation, wash, choice, preset) = FashionAbilityPackets.ReadCommand(reader);
            if (costumes is null || !CanChangeWeaponClass()) throw new InvalidDataException("fashion-player-busy-or-unavailable");
            var transition = await CommitPlayerProgressCoreAsync((actor, fury) =>
            {
                if (!CanChangeWeaponClass()) throw new InvalidDataException("fashion-player-busy");
                var result = costumes.Fashion.Execute(character, operation, wash, choice, preset, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                    FuryPercentages(fury), (proposed, save) => { ValidatePlayerProgressProfile(proposed.Profile); save(); committed = true; });
                return new ScenePersistedHealth<FashionAbilityCommit>(result, Math.Min(actor.CurrentHp, result.Profile.MaxHp), result.Profile.MaxHp,
                    result.Profile with { CurrentHp = Math.Min(actor.CurrentHp, result.Profile.MaxHp) });
            }, async (transition, token) =>
            {
                committed = true;
                var result = transition.Result;
                snapshot = result.After;
                await InventoryStatePublisher.PublishAsync(connection, result.Before, result.After, inventory.GetDefinition, token);
                if (result.GoldAfter is { } gold) await CurrencyStatePublisher.PublishBalanceAsync(connection, 1, gold, token);
                if (result.Ability is { } ability)
                {
                    if (operation == 17) await connection.SendAsync(FashionAbilityPackets.Active(ability.Part, ability.Tier, ability.ComboId), token);
                    await connection.SendAsync(FashionAbilityPackets.Pending(ability.Part, ability.Tier, ability.PendingComboId), token);
                }
                else await SendFashionAbilitiesAsync(connection, token);
                if (progress.DatabasePath.Assets is not null)
                {
                    var equipment = result.Equipment with { Profile = transition.Profile, Before = result.After, After = result.After };
                    RememberCombatEquipment(equipment);
                    await PublishWeaponReceiptAsync(equipment, connection, token);
                }
                else await RefreshWeaponAttributesAsync(connection, token, result.Equipment);
                await PublishPassiveAttributeSnapshotAsync(connection, token);
                await RefreshQuestGoalsAsync(connection, token);
                Log($"fashion ability committed: operation={operation}, preset={profile.FashionAbilities.SelectedPreset}, part={result.Ability?.Part}, tier={result.Ability?.Tier}");
            }, ct, memoryPlan: (source, fury, scope) =>
            {
                if (!CanChangeWeaponClass()) throw new InvalidDataException("fashion-player-busy");
                var proposed = costumes.Fashion.PlanMemory(source, character, operation, wash, choice, preset,
                    DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), FuryPercentages(fury));
                var live = proposed.Result.Profile;
                live = live with { CurrentHp = scope.ProjectCurrentHp(live) };
                return proposed.Project(result => new ScenePersistedHealth<FashionAbilityCommit>(
                    result with { Profile = live, Equipment = result.Equipment with { Profile = live } },
                    live.CurrentHp, live.MaxHp, live));
            });
            if (transition is null) throw new InvalidDataException("fashion-scene-unavailable");
        }
        catch (Exception error) when (!committed && error is InvalidDataException or OverflowException or FormatException)
        {
            Log($"fashion ability rejected: {error.Message}");
            await connection.SendAsync(RequestFailurePackets.Failure(FashionAbilityPackets.Request), ct);
            await SendFashionAbilitiesAsync(connection, ct);
        }
    }
}
