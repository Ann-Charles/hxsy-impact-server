using System.Net.Sockets;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;
using Impact.Server.Runtime;

namespace Impact.Server.Hosting;

public sealed partial class ZoneSession
{
    private long commandConnectionGeneration;
    private long commandReceiveSequence;

    internal void BindCommandConnection(long generation)
    {
        if (generation <= 0 || Interlocked.CompareExchange(ref commandConnectionGeneration, generation, 0) != 0)
            throw new InvalidOperationException("A Zone command source must bind its actual connection once.");
    }

    private async Task<T> RunRoleOperationAsync<T>(string kind, Func<Task<T>> execute, CancellationToken token,
        bool storageLane = false, long retainedBytes = 4096, CommandSourceIdentity? source = null,
        CharacterCommandAccess? access = null, object? requestValue = null,
        CommandPersistencePolicy? persistence = null)
    {
        var lifecycle = kind is "zone-exit-capture" or "zone-exit-memory";
        bool AllowsRetiringRole() => lifecycle || kind == "zone-lifecycle" && !disposed;
        if ((closing || disposed) && !AllowsRetiringRole())
            throw new InvalidDataException("The Zone role no longer admits new operations.");
        CommandSceneIdentity? sceneIdentity = null;
        if (access?.SceneOwned == true)
        {
            if (!sharedScene.TryReadPlayerCommandIncarnation(sceneLease, out var incarnation))
                throw new InvalidDataException("The scene command lease no longer owns its actor.");
            sceneIdentity = new(sharedScene.Key, sceneLease.ActorId, sceneLease.Token, incarnation);
        }
        if (progress.DatabasePath.Assets is not { } assets) return await execute();
        var operation = CharacterRoleOperation.Capture(character.AccountId, character.Id, kind,
            requestValue ?? new { Kind = kind }, source, retainedBytes, storageLane, access, sceneIdentity,
            persistence, assets.TryRead(character.AccountId, character.Id, out var state) ? state!.OwnerEpoch : 0);
        if (assets.Commands.CurrentExecution is not null)
            return await assets.SubmitRoleOperationAsync(operation, execute, token, IsExpectedRoleFailure);
        try
        {
            return await assets.SubmitRoleOperationAsync(operation, execute, token, IsExpectedRoleFailure);
        }
        catch (RoleDependencyPendingException) when (kind.StartsWith("gm-", StringComparison.Ordinal))
        {
            throw new LocalGmException("角色还有未完成的前置操作，本次命令未执行，请稍后再试。");
        }
    }

    private static bool IsExpectedRoleFailure(Exception error) => error is
        InvalidDataException or IOException or SocketException or OperationCanceledException or ObjectDisposedException
        or InventoryOperationException or ItemUseOperationException or LocalGmException or CharacterAssetUnavailableException
        or RoleDependencyPendingException;

    private sealed class RoleDependencyPendingException(Task[] dependencies)
        : InvalidOperationException("Strict operation has an unconfirmed role prerequisite before acceptance.")
    {
        internal Task[] Dependencies { get; } = dependencies;
    }

    private Task RunRoleOperationAsync(string kind, Func<Task> execute, CancellationToken token,
        bool storageLane = false)
        => RunRoleOperationAsync(kind, async () => { await execute(); return true; }, token, storageLane);

    private CommandSourceIdentity InputCommandSource(IGameConnection connection)
    {
        var generation = Volatile.Read(ref commandConnectionGeneration);
        var sequence = connection.InputSnapshot?.DeliveredSequence ?? Interlocked.Increment(ref commandReceiveSequence);
        return generation == 0 ? new("zone-input")
            : new("zone-input", connectionGeneration: generation, receiveSequence: sequence);
    }

    // Classify from request families, never read/consume stateful menu contents
    // before this role's turn. Remaining synchronous storage stays on the bounded
    // legacy lane so it cannot occupy every real-time CPU worker.
    private bool NeedsLegacyStorageLane(ushort message, PacketReader reader)
    {
        if (progress.DatabasePath.Assets is null || IsCombatInput(message)
            || UsesMemoryAssetRequest(message) || IsMemoryHealthRequest(message, reader)
            || ReadMemoryGmCommand(message, reader) is "exp" or "level"
            || IsMemoryRecoveryRequest(message, reader)
            || message is NpcInteractionPackets.BuyMessage or GroundTreasurePackets.PickUpMessage
            || SessionExitRequests.IsLifecycleMessage(message)
            || message == 43672) return false;
        return true;
    }

    internal Task<ItemMallPurchaseResult> PurchaseMallAsync(ItemMallStore mall, long account,
        ItemMallPurchaseRequest request, CancellationToken token)
        => RunRoleOperationAsync("mall-purchase", () =>
        {
            if (disposed || closing || account != character.AccountId)
                throw new InvalidDataException("Mall purchase no longer belongs to the active role.");
            return Task.FromResult(mall.Purchase(account, character.Id, request));
        }, token, storageLane: true, access: CharacterCommandAccess.AccountPurchase,
            requestValue: request, persistence: CommandPersistencePolicy.DurableBeforeSuccess);

    internal bool CanPipelineGameplay(ushort message) => migrationSent && !closing && !disposed
        && progress.DatabasePath.Assets is not null && !SessionExitRequests.IsLifecycleMessage(message)
        && !ZoneInitializationPackets.RequestSequence.Contains(message) && message is not (43672 or 15433);

    private CharacterCommandAccess DescribeRequestAccess(ushort message, PacketReader reader)
    {
        // Protocol decoders select a business algorithm. Its capability and
        // actual resource policy supply the domains; IDs never authorize a
        // bypass of the legacy handler or an undeclared asset mutation.
        if (IsCombatInput(message))
        {
            if (message == CombatRequests.OrdinaryAttackMessage)
                return CharacterCommandAccess.Combat(CombatRequests.ParseOrdinary(reader.Fork()).Mode != 2
                    && weaponResources?.MayCommitDurability == true);
            if (message == CombatRequests.TargetedSkillMessage)
                return DescribeSkillAccess(CombatRequests.ParseTargeted(reader.Fork()).SkillId, centered: false);
            if (message == JumpRequests.ActionMessage)
            {
                var request = JumpRequests.ParseAction(reader.Fork());
                return JumpRequests.IsBuiltInMovement(request.SkillId) ? CharacterCommandAccess.Movement
                    : DescribeSkillAccess(request.SkillId, centered: true);
            }
            if (message == CombatRequests.ReleasePreparationMessage)
                return CharacterCommandAccess.Combat(requiresAssets: true); // Requalifies the actual prepared master.
            if (message == SummonFormRequests.Message) return CharacterCommandAccess.Combat(requiresAssets: false);
            return CharacterCommandAccess.Movement;
        }
        if (ReadMemoryGmCommand(message, reader) is { } gm && gm != "revive")
            return gm is "exp" or "level" ? CharacterCommandAccess.AssetAndProfile
                : CharacterCommandAccess.Combat(requiresAssets: false);
        if (ZoneInitializationPackets.RequestSequence.Contains(message) || message is 43672 or 15433
            || SessionExitRequests.IsLifecycleMessage(message)) return CharacterCommandAccess.Legacy;
        if (message is InventoryRequests.SplitMessage or InventoryRequests.DiscardMessage or InventoryRequests.OrganizeMessage
            or HotbarPackets.UpdateMessage or NpcInteractionPackets.BuyMessage)
            return CharacterCommandAccess.AssetOnly;
        if (message == InventoryRequests.MoveMessage)
        {
            var move = InventoryRequests.ParseMove(reader.Fork());
            var access = move.Source.Kind == (ushort)InventoryContainerKind.Equipment
                || move.Target.Kind == (ushort)InventoryContainerKind.Equipment
                ? CharacterCommandAccess.AssetAndProfile : CharacterCommandAccess.AssetOnly;
            return access with { Writes = access.Writes | CommandDomain.SceneState };
        }
        if (message is PlayerStatPointPackets.AllocateRequest or PlayerStatPointPackets.ResetRequest
            or AdventureRoadPackets.LearnRequest or AdventureRoadPackets.ResetRequest
            or WeaponExpertPackets.ChangeRequest or WeaponExpertPackets.LearnRequest or WeaponExpertPackets.ResetRequest
            or WeaponClassRequests.Message or StrengtheningPackets.RequestMessage or FashionAbilityPackets.Request)
            return CharacterCommandAccess.AssetAndProfile;
        // Items, quests, menu/scene actions and unconverted administrative
        // algorithms still own complete dependencies until their plans declare
        // a narrower capability. They cannot silently race scene commands.
        return CharacterCommandAccess.Legacy;
    }

    private CharacterCommandAccess DescribeSkillAccess(ushort skillId, bool centered)
    {
        if (skillCatalog?.Gathering.Get(skillId) is not null) return CharacterCommandAccess.Combat(false);
        var learned = skillCatalog?.GetByClientId(skillId);
        if (learned is null) return CharacterCommandAccess.Combat(false); // Original refusal still qualifies the request.
        var source = learned.Source?.RawFields;
        var requiresAssets = source is not { Count: 87 }
            || source[ClientSpellFieldEvidence.RequiredCastItemIndex] is not ("" or "0");
        // Master substitutions may carry another current resource definition;
        // reserve the conservative asset domain rather than guessing its cost.
        requiresAssets |= expertSwaps.ContainsKey(skillId)
            || targetSkills?.Variables.GetByClientId(skillId)?.DefinitionSelectorRaw == 8;
        var skipsImpactWear = centered && source is { Count: 87 }
            && short.TryParse(source[ClientSpellFieldEvidence.ElementIndex], out var attribute) && attribute == 7;
        requiresAssets |= !skipsImpactWear && weaponResources?.MayCommitDurability == true;
        return CharacterCommandAccess.Combat(requiresAssets);
    }
}
