using Impact.Persistence.Contracts;
using Impact.Server.Domain;
using Impact.Service.Contracts;
using Impact.Service.Hosting;
using Impact.Service.Transport;

namespace Impact.Login;

public sealed class LoginAccountUnavailableException(string message) : IOException(message);

// Reuses the Archive account business operation and its actual Committed
// receipt. Login contains no PG connection or password derivation algorithm.
public sealed class ArchiveLoginAccountStorage(ServiceRpcClient client, ServiceHostContext context,
    LoginAccountJournal journal, Guid archiveDeploymentId) : ILoginAccountStorage
{
    private sealed record Outcome<T>(T Value, long CreatedUtcMilliseconds);
    public async Task<AccountRegistrationResult> RegisterAsync(Guid requestId, LoginCredentialsRequest credentials, CancellationToken cancellationToken)
        => (await ExecuteAsync<AccountRegistrationResult>(ArchiveBusinessOperation.AccountRegister, requestId, credentials, cancellationToken).ConfigureAwait(false)).Value;
    public async Task<LoginAccountVerification> AuthenticateAsync(Guid requestId, LoginCredentialsRequest credentials, CancellationToken cancellationToken)
    {
        var result = await ExecuteAsync<AccountLoginResult>(ArchiveBusinessOperation.AccountAuthenticate, requestId, credentials, cancellationToken).ConfigureAwait(false);
        return new(result.Value, DateTimeOffset.FromUnixTimeMilliseconds(result.CreatedUtcMilliseconds).AddMinutes(10));
    }

    private async Task<Outcome<T>> ExecuteAsync<T>(ArchiveBusinessOperation operation, Guid requestId, LoginCredentialsRequest credentials,
        CancellationToken cancellationToken)
    {
        if (requestId == Guid.Empty) throw new InvalidDataException("Account operations require their actual frontend request identity.");
        var scope = ArchiveServiceAccountHash.ComputeScope(credentials.Account);
        using var held = await journal.EnterScopeAsync(scope, cancellationToken).ConfigureAwait(false);
        var root = journal.Read(operation, scope);
        if (root is not null)
        {
            var resolution = await SendAsync(root.Observation(ArchiveBusinessCallMode.Resolve), cancellationToken).ConfigureAwait(false);
            var qualified = WithCredentials(root, credentials);
            var sameCredentials = ArchiveServiceAccountHash.Compute(qualified) == root.CanonicalPayloadHash;
            if (resolution.Status == ArchiveBusinessStatus.Committed)
            {
                // An old authentication proof cannot authenticate a new request
                // after a password change, or outlive the launch ticket TTL.
                var reuse = sameCredentials && !root.OutcomeConsumed && (operation == ArchiveBusinessOperation.AccountRegister
                    || root.FrontendRequestId == requestId && DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - root.CreatedUtcMilliseconds < 600000);
                var value = reuse ? Decode<T>(resolution, root) : default;
                journal.Save(root = root with { OutcomeConsumed = true });
                if (!await ConfirmAsync(root).ConfigureAwait(false) && !reuse)
                    throw new LoginAccountUnavailableException("The prior account result still awaits its original confirmation.");
                if (reuse) return new(value!, root.CreatedUtcMilliseconds);
                root = null;
            }
            else if (resolution.Status == ArchiveBusinessStatus.Read && sameCredentials)
            {
                // Actual absence is not success. Only the freshly supplied,
                // exactly matching fixed credentials may re-enter this root.
                root = root with { OutcomeConsumed = false };
            }
            else throw new LoginAccountUnavailableException("The prior account operation is unresolved or requires its original fixed credentials.");
        }
        var createdHere = root is null;
        root ??= CreateRoot(operation, requestId, scope, credentials);
        var call = WithCredentials(root, credentials);
        if (ArchiveServiceAccountHash.Compute(call) != root.CanonicalPayloadHash)
            throw new InvalidDataException("Account recovery changed its original fixed credential hash.");
        // A connection/handshake failure before any account call is definitive
        // non-admission and must not manufacture a persistent unknown root.
        await client.ConnectAsync(cancellationToken).ConfigureAwait(false);
        journal.Save(root); // Metadata before the first possible accepted account send.
        ArchiveBusinessResult result;
        try { result = await SendAsync(call, cancellationToken).ConfigureAwait(false); }
        catch (ServiceRpcException error) when (!error.MayHaveExecuted)
        {
            // An explicit before-admission transport rejection cannot have run
            // this newly sent operation. A recovered unresolved root is never
            // removed merely because a later observation failed.
            if (createdHere) journal.Remove(root);
            throw;
        }
        if (result.Status == ArchiveBusinessStatus.Rejected)
        {
            if (createdHere) journal.Remove(root);
            throw new LoginAccountUnavailableException("This account attempt was rejected; an older uncertain root remains retained for actual resolution.");
        }
        if (result.Status != ArchiveBusinessStatus.Committed)
            throw new LoginAccountUnavailableException("The original account operation has no actual committed result yet.");
        var decoded = Decode<T>(result, root);
        journal.Save(root = root with { OutcomeConsumed = true });
        await ConfirmAsync(root).ConfigureAwait(false);
        return new(decoded, root.CreatedUtcMilliseconds);
    }

    private LoginAccountRoot CreateRoot(ArchiveBusinessOperation operation, Guid frontend, string scope, LoginCredentialsRequest credentials)
    {
        var call = new ArchiveServiceAccountCall(operation, context.Identity, context.BuildHash, scope,
            Guid.NewGuid(), "", ArchiveJson.ToElement(credentials));
        return new(operation, context.Identity, context.BuildHash, archiveDeploymentId, scope, call.OperationId,
            ArchiveServiceAccountHash.Compute(call), frontend, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
    }
    private static ArchiveServiceAccountCall WithCredentials(LoginAccountRoot root, LoginCredentialsRequest credentials)
        => root.Observation(ArchiveBusinessCallMode.Execute) with { Arguments = ArchiveJson.ToElement(credentials) };
    private async Task<ArchiveBusinessResult> SendAsync(ArchiveServiceAccountCall call, CancellationToken cancellationToken)
    {
        call.Validate(call.Mode == ArchiveBusinessCallMode.Execute);
        var result = await client.InvokeAsync<ArchiveServiceAccountCall, ArchiveBusinessResult>(
            ServiceRpcOperation.ArchiveAccountOperation, Guid.NewGuid(), call, cancellationToken).ConfigureAwait(false);
        if (result.Operation != call.Operation || result.OperationId != call.OperationId || result.CanonicalPayloadHash != call.CanonicalPayloadHash)
            throw new InvalidDataException("Archive account completion changed its original operation, producer or fixed hash.");
        return result;
    }
    private static T Decode<T>(ArchiveBusinessResult result, LoginAccountRoot root)
    {
        if (result.Operation != root.Operation || result.OperationId != root.OperationId
            || result.CanonicalPayloadHash != root.CanonicalPayloadHash || result.Status != ArchiveBusinessStatus.Committed)
            throw new InvalidDataException("Only the exact committed account result may be applied.");
        var value = ArchiveJson.DeserializeValue<T>(result.Value);
        if (value is AccountLoginResult login && (!Enum.IsDefined(login.Status)
            || login.Status == AccountLoginStatus.Success && login.AccountId is not > 0)
            || value is AccountRegistrationResult registration && (!Enum.IsDefined(registration.Status)
                || registration.Status == AccountRegistrationStatus.Success && registration.AccountId is not > 0))
            throw new InvalidDataException("A successful account result requires its actual positive persisted account identity.");
        return value;
    }
    private async Task<bool> ConfirmAsync(LoginAccountRoot root)
    {
        try
        {
            var result = await SendAsync(root.Observation(ArchiveBusinessCallMode.Confirm), CancellationToken.None).ConfigureAwait(false);
            if (result.Status != ArchiveBusinessStatus.Committed) return false;
            journal.Remove(root); return true;
        }
        catch (Exception error) when (error is IOException or OperationCanceledException)
        { return false; } // Original metadata survives a lost confirmation.
    }
    public async Task<int> ResolvePendingAsync(CancellationToken cancellationToken)
    {
        foreach (var snapshot in journal.Snapshot())
        {
            using var held = await journal.EnterScopeAsync(snapshot.ScopeHash, cancellationToken).ConfigureAwait(false);
            var root = journal.Read(snapshot.Operation, snapshot.ScopeHash);
            if (root is null) continue;
            try
            {
                var result = await SendAsync(root.Observation(ArchiveBusinessCallMode.Resolve), cancellationToken).ConfigureAwait(false);
                if (result.Status != ArchiveBusinessStatus.Committed) continue;
                journal.Save(root = root with { OutcomeConsumed = true });
                await ConfirmAsync(root).ConfigureAwait(false);
            }
            catch (Exception error) when (error is IOException or OperationCanceledException) { }
        }
        return journal.PendingRoots;
    }
}
