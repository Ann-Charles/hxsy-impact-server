using System.Diagnostics;
using System.Net.Sockets;
using System.Text.Json;
using System.Threading.Channels;
using System.Collections.Concurrent;
using Impact.Persistence.Contracts;

namespace Impact.PersistenceHost;

/// <summary>One bounded reader, sequential admission worker and asynchronous writer per transport.</summary>
internal sealed class ArchiveConnection
{
    private readonly TcpClient client;
    private readonly ArchiveChannel channel;
    private readonly ArchiveHostOptions options;
    private readonly ArchiveProcessIdentity identity;
    private readonly byte[] authenticationKey;
    private readonly ArchiveProtocolLimits limits;
    private readonly Channel<ArchiveEnvelope> inbound;
    private readonly ArchiveTransportOutbox outbound;
    private readonly IArchiveRequestDispatcher? dispatcher;
    private readonly ArchivePayloadReassembler assembly = new();
    private readonly CancellationTokenSource abort = new();
    private readonly CancellationTokenSource stopReading;
    private readonly CancellationToken hostStopping;
    private readonly ConcurrentDictionary<Guid, Guid> sessions;
    private readonly long handshakeStarted = Stopwatch.GetTimestamp();
    private ArchiveEnvelope? helloEnvelope;
    private ArchiveHello? hello;
    private ArchiveHelloChallenge? challenge;
    private Guid gameInstanceId;
    private Guid transportSessionId;
    private int authenticated;
    private int started;
    private int aborted;
    private bool stopAfterResponse;
    private bool proofConsumed;

    public ArchiveConnection(TcpClient client, ArchiveChannel channel, ArchiveHostOptions options,
        ArchiveProcessIdentity identity, byte[] authenticationKey, CancellationToken readShutdown,
        ConcurrentDictionary<Guid, Guid> sessions, IArchiveRequestDispatcher? dispatcher = null)
    {
        this.client = client;
        this.channel = channel;
        this.options = options;
        this.identity = identity;
        this.authenticationKey = authenticationKey;
        this.sessions = sessions;
        this.dispatcher = dispatcher;
        hostStopping = readShutdown;
        limits = new ArchiveProtocolLimits(MaximumFrameBytes: channel == ArchiveChannel.Control
            ? options.MaxControlFrameBytes : options.MaxDataFrameBytes);
        inbound = CreateQueue(channel == ArchiveChannel.Control ? options.ControlInboundCapacity : options.DataInboundCapacity);
        outbound = new(limits, (envelope, token) => ArchiveFrameCodec.WriteAsync(client.GetStream(), envelope, limits, token).AsTask(),
            _ => Abort(), 256, 64L * 1024 * 1024, options.WriteTimeoutMilliseconds);
        stopReading = CancellationTokenSource.CreateLinkedTokenSource(readShutdown, abort.Token);
        client.NoDelay = true;
    }

    public Task Completion { get; private set; } = Task.CompletedTask;

    internal Task FlushAcceptedPrefixAsync(CancellationToken cancellationToken)
        => outbound.FlushAcceptedPrefixAsync(cancellationToken);

    public void Start(Action finished)
    {
        if (Interlocked.Exchange(ref started, 1) != 0)
            throw new InvalidOperationException("An Archive transport can be started only once.");
        // Detach bounded per-connection work before any buffered frame can decode inline
        // in the listener continuation. Connection quotas bound the number of these tasks.
        Completion = Task.Run(() => RunAsync(finished));
    }

    private async Task RunAsync(Action finished)
    {
        try
        {
            using var stream = client.GetStream();
            await Task.WhenAll(ReadAsync(stream), ProcessAsync());
            if (dispatcher is not null && hostStopping.IsCancellationRequested && !abort.IsCancellationRequested)
                await dispatcher.DrainAsync();
            if (!abort.IsCancellationRequested) await outbound.DrainAsync(options.DrainTimeoutMilliseconds);
        }
        catch (Exception error)
        {
            // Diagnostics never echo arbitrary frame values or authentication material.
            Console.Error.WriteLine($"Archive transport closed ({error.GetType().Name}) channel={channel}.");
        }
        finally
        {
            Abort();
            await outbound.DisposeAsync();
            assembly.Dispose();
            if (Volatile.Read(ref authenticated) != 0)
                sessions.TryRemove(transportSessionId, out _);
            stopReading.Dispose();
            abort.Dispose();
            client.Dispose();
            finished();
        }
    }

    private async Task ReadAsync(NetworkStream stream)
    {
        try
        {
            while (!stopReading.IsCancellationRequested)
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stopReading.Token);
                var remaining = options.ReadTimeoutMilliseconds;
                if (Volatile.Read(ref authenticated) == 0)
                    remaining = Math.Min(remaining, Math.Max(1, options.HandshakeTimeoutMilliseconds -
                        (int)Stopwatch.GetElapsedTime(handshakeStarted).TotalMilliseconds));
                timeout.CancelAfter(remaining);
                var envelope = await ArchiveFrameCodec.ReadAsync(stream, limits, timeout.Token);
                if (envelope is null)
                    break;
                await inbound.Writer.WriteAsync(envelope, timeout.Token);
            }
        }
        catch (OperationCanceledException) when (stopReading.IsCancellationRequested) { }
        catch (OperationCanceledException)
        {
            // A frame/handshake deadline closes this transport only; queued work remains bounded.
            stopReading.Cancel();
        }
        catch (Exception error) when (error is IOException or SocketException or JsonException or ArgumentException)
        {
            Abort();
        }
        catch
        {
            Abort();
            throw;
        }
        finally { inbound.Writer.TryComplete(); }
    }

    private async Task ProcessAsync()
    {
        try
        {
            await foreach (var envelope in inbound.Reader.ReadAllAsync(abort.Token))
            {
                try { await RouteAsync(envelope); }
                catch (ArchiveProtocolException error) when (error.Code == ArchiveFailureCode.Busy)
                {
                    await FailureAsync(envelope, error.Code, "Archive complete-payload admission is full.");
                }
                catch (Exception error) when (error is JsonException or ArchiveProtocolException or ArgumentException)
                {
                    await FailureAsync(envelope, ArchiveFailureCode.InvalidRequest, "Invalid typed request.", close: true);
                }
                if (stopAfterResponse)
                    break;
            }
        }
        catch (OperationCanceledException) when (abort.IsCancellationRequested) { }
        catch
        {
            Abort();
            throw;
        }
    }

    private async ValueTask RouteAsync(ArchiveEnvelope envelope)
    {
        if (envelope.ContractVersion != ArchiveProtocol.CurrentVersion)
        {
            await FailureAsync(envelope, ArchiveFailureCode.Incompatible, "Unsupported contract or caller identity.", close: true);
            return;
        }
        if (Volatile.Read(ref authenticated) == 0)
        {
            await AuthenticateAsync(envelope);
            return;
        }
        if (envelope.GameInstanceId != gameInstanceId || envelope.TransportSessionId != transportSessionId ||
            envelope.ArchiveInstanceId != identity.InstanceId)
        {
            await FailureAsync(envelope, ArchiveFailureCode.Unauthorized, "Transport identity does not match its authenticated session.", close: true);
            return;
        }
        var requestedKind = envelope.Kind == ArchiveMessageKind.PayloadChunk
            ? ArchiveJson.Deserialize<ArchivePayloadChunk>(envelope.Payload, limits).MessageKind : envelope.Kind;
        if (!options.AllowedRequestKinds.Contains(requestedKind))
        {
            await FailureAsync(envelope, ArchiveFailureCode.Unsupported, "Request category is outside this service permission scope.");
            return;
        }
        var complete = assembly.Accept(envelope, limits);
        if (complete is null) return;
        envelope = complete;
        var state = ServiceState;
        switch (envelope.Kind)
        {
            case ArchiveMessageKind.HealthRequest when channel == ArchiveChannel.Control:
                _ = ArchiveJson.Deserialize<ArchiveHealthRequest>(envelope.Payload, limits);
                await RespondAsync(envelope, ArchiveMessageKind.HealthResponse,
                    new ArchiveHealthResponse(identity.InstanceId, state.PersistenceReady && state.AdmitsNewWork, state.ReadinessReason,
                        state.Capabilities, state.SchemaRevision));
                break;
            case ArchiveMessageKind.SubmitBatch when channel == ArchiveChannel.Data:
            case ArchiveMessageKind.ResolveReceipt when channel == ArchiveChannel.Control:
            case ArchiveMessageKind.OwnerRequest when channel == ArchiveChannel.Control:
            case ArchiveMessageKind.ConfirmReceipt when channel == ArchiveChannel.Control:
            case ArchiveMessageKind.ColdRead when channel == ArchiveChannel.Data
                || ArchivePersistenceCallIdentity.UsesCompletionReserve(ArchiveJson.Deserialize<ArchivePersistenceCall>(envelope.Payload, limits)):
            case ArchiveMessageKind.TypedOperation when channel == ArchiveChannel.Data
                || ArchiveJson.Deserialize<ArchiveBusinessCall>(envelope.Payload, limits).Mode is ArchiveBusinessCallMode.Resolve or ArchiveBusinessCallMode.Confirm:
                if (dispatcher is null || !state.PersistenceReady)
                    await FailureAsync(envelope, ArchiveFailureCode.NotReady, state.ReadinessReason);
                else if (!dispatcher.TryDispatch(envelope, response => EnqueueResponse(envelope, response), out var failure))
                    await FailureAsync(envelope, failure?.Code ?? ArchiveFailureCode.Busy,
                        failure?.Diagnostic ?? "Archive execution admission is full.");
                break;
            default:
                await FailureAsync(envelope, ArchiveFailureCode.Unsupported, "Request category is unsupported on this transport channel.");
                break;
        }
    }

    private async ValueTask AuthenticateAsync(ArchiveEnvelope envelope)
    {
        if (Stopwatch.GetElapsedTime(handshakeStarted).TotalMilliseconds >= options.HandshakeTimeoutMilliseconds)
        {
            await FailureAsync(envelope, ArchiveFailureCode.Unauthorized, "Service handshake expired.", close: true);
            return;
        }
        if (hello is null)
        {
            if (envelope.Kind != ArchiveMessageKind.Hello || envelope.ArchiveInstanceId is not null)
            {
                await FailureAsync(envelope, ArchiveFailureCode.Unauthorized, "Service Hello is required.", close: true);
                return;
            }
            hello = ArchiveJson.Deserialize<ArchiveHello>(envelope.Payload, limits);
            ArchiveValidation.ValidateHello(hello, limits);
            if (hello.Channel != channel || hello.DeploymentId == Guid.Empty || !options.AllowedGameInstanceIds.Contains(hello.DeploymentId) ||
                !options.AllowedGameBuilds.Contains(hello.GameBuild, StringComparer.Ordinal) ||
                !hello.SupportedContractVersions.Contains(ArchiveProtocol.CurrentVersion))
            {
                await FailureAsync(envelope, ArchiveFailureCode.Unauthorized, "Service identity or channel is not authorized.", close: true);
                return;
            }
            var state = ServiceState;
            if (hello.RequiredSchemaRevision != 0 && hello.RequiredSchemaRevision != state.SchemaRevision
                || hello.CatalogSha256 is not null && hello.CatalogSha256 != state.CatalogSha256
                || hello.ResourceIndexSha256 is not null && hello.ResourceIndexSha256 != state.ResourceIndexSha256
                || hello.PolicyVersion is not null && hello.PolicyVersion != state.PolicyVersion)
            {
                await FailureAsync(envelope, ArchiveFailureCode.NotReady,
                    "Archive cannot verify the required schema, Catalog or policy compatibility.", close: true);
                return;
            }
            helloEnvelope = envelope;
            gameInstanceId = envelope.GameInstanceId;
            transportSessionId = envelope.TransportSessionId;
            challenge = new ArchiveHelloChallenge(identity.InstanceId, identity.Build, ArchiveProtocol.CurrentVersion,
                ArchiveAuthentication.CreateChallengeNonce(),
                DateTimeOffset.UtcNow.AddMilliseconds(Math.Max(1, options.HandshakeTimeoutMilliseconds -
                    Stopwatch.GetElapsedTime(handshakeStarted).TotalMilliseconds)).ToUnixTimeMilliseconds());
            await RespondAsync(envelope, ArchiveMessageKind.HelloChallenge, challenge);
            return;
        }
        if (envelope.Kind != ArchiveMessageKind.HelloProof || proofConsumed || challenge is null ||
            helloEnvelope is null || envelope.GameInstanceId != gameInstanceId ||
            envelope.TransportSessionId != transportSessionId || envelope.ArchiveInstanceId != identity.InstanceId)
        {
            await FailureAsync(envelope, ArchiveFailureCode.Unauthorized, "Service proof does not match its challenge.", close: true);
            return;
        }
        proofConsumed = true;
        var proof = ArchiveJson.Deserialize<ArchiveHelloProof>(envelope.Payload, limits);
        if (!ArchiveAuthentication.VerifyProof(hello, challenge, gameInstanceId, transportSessionId, authenticationKey, proof.Proof) ||
            !sessions.TryAdd(transportSessionId, gameInstanceId))
        {
            await FailureAsync(envelope, ArchiveFailureCode.Unauthorized, "Service authentication failed or session is already active.", close: true);
            return;
        }
        Volatile.Write(ref authenticated, 1);
        var ready = ServiceState;
        var accepted = new ArchiveHelloAccepted(identity.Build, identity.InstanceId, ArchiveProtocol.CurrentVersion,
            ready.Capabilities, ready.PersistenceReady, ready.ReadinessReason, ready.SchemaRevision);
        accepted = accepted with { AuthenticationProof = ArchiveAuthentication.CreateServiceProof(hello, challenge,
            accepted, gameInstanceId, transportSessionId, authenticationKey) };
        await RespondAsync(envelope, ArchiveMessageKind.HelloAccepted, accepted);
    }

    private ArchiveServiceState ServiceState => dispatcher?.State ?? new(false, ArchiveFoundationHost.ReadinessReason,
        ArchiveFoundationHost.Capabilities);

    private ValueTask RespondAsync<T>(ArchiveEnvelope request, ArchiveMessageKind kind, T payload)
        => EnqueueResponse(request, ArchiveEnvelope.Create(kind, request.CorrelationId, request.GameInstanceId,
            request.TransportSessionId, payload, identity.InstanceId, request.RecoveryGameInstanceId, limits));

    private ValueTask EnqueueResponse(ArchiveEnvelope request, ArchiveEnvelope response)
    {
        var value = response with { CorrelationId = request.CorrelationId, GameInstanceId = request.GameInstanceId,
            TransportSessionId = request.TransportSessionId, ArchiveInstanceId = identity.InstanceId,
            RecoveryGameInstanceId = request.RecoveryGameInstanceId };
        if (outbound.TryEnqueue(new(value, limits), request.CorrelationId.ToString("N"))) return ValueTask.CompletedTask;
        Abort();
        return ValueTask.FromException(new IOException("Archive completion output is full; original receipt remains authoritative."));
    }

    private async ValueTask FailureAsync(ArchiveEnvelope request, ArchiveFailureCode code, string diagnostic, bool close = false)
    {
        await RespondAsync(request, ArchiveMessageKind.Failure, new ArchiveFailure(code, diagnostic));
        if (close)
        {
            stopAfterResponse = true;
            stopReading.Cancel();
        }
    }

    public void Abort()
    {
        if (Interlocked.Exchange(ref aborted, 1) == 0)
        {
            abort.Cancel();
            outbound.Abort(new IOException("Archive connection closed."));
            client.Dispose();
        }
    }

    private static Channel<ArchiveEnvelope> CreateQueue(int capacity) =>
        Channel.CreateBounded<ArchiveEnvelope>(new BoundedChannelOptions(capacity)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true,
            SingleWriter = true,
            AllowSynchronousContinuations = false
        });
}
