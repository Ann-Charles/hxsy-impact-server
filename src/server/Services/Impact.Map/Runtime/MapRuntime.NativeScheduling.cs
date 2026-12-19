using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;
using Impact.Server.Runtime;
using Impact.Service.Contracts;
using Impact.Service.Transport;

namespace Impact.Map.Runtime;

public sealed partial class MapRuntime
{
    private readonly CharacterCommandScheduler nativeCommands = new(new(MaximumOwners: 4096,
        MaximumCommandsPerOwner: 256, MaximumCommands: 16384, MaximumBytesPerOwner: 2 * 1024 * 1024));

    public bool CanPipelineNativeInput(SceneActorIdentity identity)
        => RequireActor(identity) is { Ready: true, Active: true, Retiring: false, Transfer: null };

    // This scheduler reserves dependency domains, not the world monitor. The
    // operation body keeps the original actor command gate and source evidence.
    public Task ScheduleNativeInputAsync(MapRouteBinding binding, long inputPrefix, byte[] plaintext, Func<Task> execute)
    {
        var actor = RequireActive(binding.Actor);
        if (actor.BusinessBinding != binding || inputPrefix < 2)
            throw new InvalidDataException("Native scheduling changed its exact live route or receive prefix.");
        var access = DescribeNativeAccess(actor, plaintext);
        var descriptor = new CommandDescriptor("map-native", access.SceneOwned ? CommandOwnerKind.CharacterAndScene : CommandOwnerKind.Character,
            access.Reads, access.Writes, access.Qualifications, CommandPersistencePolicy.MemoryOnly,
            CommandCancellationBoundary.NotCancelable);
        var now = Environment.TickCount64;
        var enqueuedAt = ServicePerformanceDiagnostics.Timestamp();
        var command = Guid.NewGuid();
        var envelope = new CommandEnvelope(descriptor, new(binding.Owner.Key.AccountId, binding.Owner.Key.CharacterId),
            binding.Owner.Epoch, command, command,
            new("map-native", connectionGeneration: binding.RouteGeneration, receiveSequence: inputPrefix),
            checked(plaintext.LongLength + 4096), now, long.MaxValue,
            access.SceneOwned ? new CommandSceneIdentity(new(binding.Actor.Scene.MapKey, binding.Actor.Scene.InstanceId),
                binding.Actor.ActorId, binding.Actor.LeaseToken, binding.Actor.Incarnation) : null);
        CharacterLegacyOperation<bool>? operation;
        CommandAdmissionFailure failure;
        async Task<bool> Run()
        {
            var queueWait = ServicePerformanceDiagnostics.ElapsedMilliseconds(enqueuedAt);
            var started = ServicePerformanceDiagnostics.Timestamp();
            try { await execute().ConfigureAwait(false); return true; }
            finally
            {
                if (ServicePerformanceDiagnostics.Enabled)
                    ServicePerformanceDiagnostics.Record("map-native", "NativeInput", command, plaintext.Length,
                        [("queueWaitMs", queueWait), ("executeMs", ServicePerformanceDiagnostics.ElapsedMilliseconds(started))],
                        access.SceneOwned ? "scene" : "role");
            }
        }
        var accepted = access.SceneOwned
            ? nativeCommands.TrySubmitSceneAsync(envelope, Run, out operation, out failure)
            : nativeCommands.TrySubmitLegacyAsync(envelope, Run, out operation, out failure);
        if (!accepted) throw new IOException($"Native role dependency admission refused: {failure}.");
        return operation!.Result;
    }

    private CharacterCommandAccess DescribeNativeAccess(ActorEntry actor, byte[] plaintext)
    {
        if (MapBusinessSourcePolicy.IsAssetObservation(plaintext)) return CharacterCommandAccess.AssetOnly;
        var reader = new PacketReader(plaintext); var message = reader.U16();
        if (message is MountPackets.RequestMessage or MountPackets.CancelBuffMessage)
            return new(CommandDomain.Assets | CommandDomain.PermanentAttributes | CommandDomain.Lifecycle,
                CommandDomain.SceneState | CommandDomain.RuntimeHealth | CommandDomain.Movement,
                CommandDomain.PermanentAttributes, SceneOwned: true);
        if (message == MovementRequests.MoveMessage || message == JumpRequests.RelativeHeightMessage
            || message == TargetSelectionRequests.SelectionMessage || message == CombatRequests.StopKeepingMessage)
            return CharacterCommandAccess.Movement;
        if (message == CombatRequests.OrdinaryAttackMessage)
        {
            var value = CombatRequests.ParseOrdinary(reader);
            return CharacterCommandAccess.Combat(value.Mode != 2 && actor.Seed.DurabilityDecrementPercent > 0);
        }
        if (message == CombatRequests.TargetedSkillMessage)
            return SkillAccess(actor, CombatRequests.ParseTargeted(reader).SkillId, centered: false);
        if (message == EidolonRequests.StanceMessage)
        {
            EidolonRequests.ParseStance(reader);
            return CharacterCommandAccess.Combat(false);
        }
        if (message == EidolonRequests.CommandMessage)
        {
            EidolonRequests.ParseCommand(reader);
            return CharacterCommandAccess.Combat(false);
        }
        if (message == CombatRequests.CenteredSkillMessage)
            return SkillAccess(actor, CombatRequests.ParseCentered(reader).SkillId, centered: true);
        if (message == JumpRequests.ActionMessage)
        {
            var value = JumpRequests.ParseAction(reader);
            return JumpRequests.IsBuiltInMovement(value.SkillId) ? CharacterCommandAccess.Movement
                : SkillAccess(actor, value.SkillId, centered: true);
        }
        // Unknown algorithms, profile changes, actual asset costs and lifecycle
        // keep their conservative whole-role dependency until typed evidence narrows it.
        return CharacterCommandAccess.Legacy;
    }

    private CharacterCommandAccess SkillAccess(ActorEntry actor, ushort skillId, bool centered)
    {
        if (gameplay!.Skills.Gathering.Get(skillId) is not null) return CharacterCommandAccess.Combat(false);
        var skill = gameplay.Skills.GetByClientId(skillId);
        var fields = skill?.Source?.RawFields;
        if (fields is not { Count: 87 }) return CharacterCommandAccess.Legacy;
        var cost = fields[ClientSpellFieldEvidence.RequiredCastItemIndex] is not ("" or "0");
        var noWear = centered && short.TryParse(fields[ClientSpellFieldEvidence.ElementIndex], out var element) && element == 7;
        cost |= !noWear && actor.Seed.DurabilityDecrementPercent > 0;
        // Current expert/passive substitutions can replace the actual master.
        // Keep their asset dependency rather than infer a free cast from the alias.
        cost |= actor.AssetView.Profile.WeaponExpert.Weapons.Values.SelectMany(value => value)
            .Any(value => value.Allocation.Count != 0);
        cost |= gameplay.TargetSkills.Variables.GetByClientId(skillId)?.DefinitionSelectorRaw == 8;
        return CharacterCommandAccess.Combat(cost);
    }
}
