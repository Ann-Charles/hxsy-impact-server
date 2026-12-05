using Impact.Server.Runtime;

namespace Impact.Server.Persistence;

public sealed partial class CharacterAssetCoordinator
{
    // One transitional route for all in-process role producers. The async
    // adapter resumes each captured continuation in a fresh, thread-bound turn.
    // Its Executed receipt is not a storage acknowledgement or business success.
    internal Task<T> RunCommandAsync<T>(long account, long character, string kind,
        Func<Task<T>> execute, CancellationToken cancellationToken = default,
        CommandSourceIdentity? source = null, long retainedBytes = 4096,
        bool storageLane = false, Func<Exception, bool>? expectedFailure = null,
        CharacterCommandAccess? access = null, CommandSceneIdentity? scene = null)
        => SubmitRoleOperationAsync(CharacterRoleOperation.Capture(account, character, kind,
            new { Kind = kind }, source, retainedBytes, storageLane, access, scene),
            execute, cancellationToken, expectedFailure);

    // All Game producers enter here with a bounded, frozen source value. The
    // executor is application-local; the role epoch and existing scheduler are
    // still the only authority, and Executed is never a durable success receipt.
    internal async Task<T> SubmitRoleOperationAsync<T>(CharacterRoleOperation operation,
        Func<Task<T>> execute, CancellationToken cancellationToken = default,
        Func<Exception, bool>? expectedFailure = null)
    {
        ArgumentNullException.ThrowIfNull(operation); ArgumentNullException.ThrowIfNull(execute);
        var owner = operation.Owner;
        var account = owner.AccountId; var character = owner.CharacterId;
        var access = operation.Access;
        if (commands.CurrentExecution is { } current)
        {
            if (current.Owner != owner)
                throw new InvalidOperationException("A role turn cannot await another role operation.");
            if (operation.ExpectedOwnerEpoch > 0 && current.OwnerEpoch != operation.ExpectedOwnerEpoch)
                throw new CharacterAssetUnavailableException("The role ingress belongs to a retired asset owner epoch.");
            if (current.Mode is not (CommandExecutionMode.LegacyCoroutine or CommandExecutionMode.SceneCoroutine))
                throw new InvalidOperationException("Prepared command steps cannot start an async legacy handler.");
            if (commands.CurrentDescriptor is { } declared
                && access is { } child
                && (((child.Reads | child.Qualifications) & ~(declared.Reads | declared.Writes | declared.Qualifications)) != 0
                    || (child.Writes & ~declared.Writes) != 0))
                throw new InvalidOperationException("A child operation cannot expand its parent's reserved state dependencies.");
            return await execute();
        }
        var entry = Get(account, character);
        long epoch;
        lock (Gate(entry)) epoch = entry.Epoch;
        if (epoch <= 0)
        {
            // Cold ownership is established before queue admission. Live pauses
            // retain their epoch and are rechecked by the actual mutation entrance.
            await PrepareAsync(account, character, cancellationToken);
            entry = Get(account, character);
            lock (Gate(entry)) epoch = entry.Epoch;
        }
        if (operation.ExpectedOwnerEpoch > 0 && epoch != operation.ExpectedOwnerEpoch)
            throw new CharacterAssetUnavailableException("The role ingress belongs to a retired asset owner epoch.");
        var now = Environment.TickCount64;
        var envelope = new CommandEnvelope(operation.Descriptor, owner, epoch, operation.CommandId, operation.TraceId,
            operation.Source, operation.RetainedBytes, now,
            checked(now + options.ShutdownTimeoutMilliseconds), operation.Scene, operation.RequestHash);
        CharacterLegacyOperation<T>? scheduled;
        CommandAdmissionFailure failure;
        var submitted = access.SceneOwned
            ? commands.TrySubmitSceneAsync(envelope, execute, out scheduled, out failure, cancellationToken, expectedFailure)
            : commands.TrySubmitLegacyAsync(envelope, execute, out scheduled, out failure, cancellationToken, expectedFailure);
        if (!submitted)
            throw new CharacterAssetUnavailableException($"Character command was not admitted: kind={operation.Descriptor.Kind}, reason={failure}.");
        // Do not cancel this wait after admission: the source owns its actual
        // completion even if a socket closes. Unstarted cancellation is the
        // scheduler's responsibility; accepted results must never be re-run.
        return await scheduled!.Result;
    }

    // Transitional entry for the existing synchronous algorithms. In particular,
    // a scene callback must not wait for a role queue while holding its scene gate.
    private CharacterMutationLease RequireCommandMutation(long account, long character)
        => commands.TryEnterLegacyMutation(account, character)
            ?? throw new CharacterAssetUnavailableException("Character command authority is busy, closed or awaiting recovery.");

    private void RequireCommandAuthority(Entry owner, CharacterMutationLease command)
    {
        command.AssertCurrent();
        if (command.Owner.AccountId != owner.Account || command.Owner.CharacterId != owner.Character)
            throw new InvalidOperationException("Character command authority differs from the loaded asset owner.");
        if (commands.CurrentExecution?.OwnerEpoch is { } epoch && epoch != owner.Epoch)
            throw new CharacterAssetUnavailableException("Character command belongs to a retired asset owner epoch.");
        commands.RequireMemoryAcceptanceAvailable(owner.Account, owner.Character);
    }
}
