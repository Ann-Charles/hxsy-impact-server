using System.Security.Cryptography;
using System.Text.Json;
using Impact.Persistence.Contracts;
using Impact.Server.Persistence;
using Impact.Server.Persistence.Archive;
using Impact.Service.Contracts;
using Impact.Service.Hosting;
using Impact.Service.Transport;
using Microsoft.AspNetCore.Http;

namespace Impact.Gm.Services;

// Operator authentication, never service impersonation or legacy HTTP fallback.
public sealed class FiveServiceManagement(string workspace, BusinessDatabaseTarget database)
{
    private sealed record PresentationRoot(ServiceInstanceIdentity Target, string Hash);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    { UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow };

    private async Task<ServiceManagementResult> CallAsync(ServiceKind role, ServiceManagementRequest request, CancellationToken token)
    {
        var options = ServiceHostConfiguration.Load(Path.Combine(workspace, "work", "runtime", "services",
            role.ToString().ToLowerInvariant(), "host.local.json"), role);
        var key = options.LoadManagementKey();
        try
        {
            Guid? expectedInstance = null;
            if (request.Operation == ServiceManagementOperation.Presentation)
            {
                var root = RetainPresentation(options, request);
                var state = JsonSerializer.Deserialize<ServiceProcessState>(File.ReadAllText(options.StateFile), Json)
                    ?? throw new InvalidDataException("Missing original Game state.");
                if (state.Identity != root.Target)
                    return new(409, ArchiveJson.ToElement(new { message = "原 Game 实例已更换，表现结果无法跨实例确认；请观察客户端，不会向新角色实例补发。" }));
                expectedInstance = root.Target.InstanceId;
            }
            await using var client = new ServiceControlClient(new()
            {
                Host = options.ManagementAddress,
                Port = options.ManagementPort,
                ManagementPrincipalId = options.ManagementPrincipalId,
                AuthenticationKey = key,
                ExpectedKind = role,
                ExpectedDeploymentId = options.DeploymentId,
                ExpectedInstanceId = expectedInstance,
                MaximumFrameBytes = options.MaximumControlFrameBytes,
                RequestTimeoutMilliseconds = 20000
            });
            return await client.ManageAsync(request, token).ConfigureAwait(false);
        }
        finally { CryptographicOperations.ZeroMemory(key); }
    }
    private PresentationRoot RetainPresentation(ServiceHostConfiguration options, ServiceManagementRequest request)
    {
        var directory = Path.Combine(workspace, "work", "runtime", "gm-management", "presentations");
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, request.RequestId.ToString("N") + ".json");
        var hash = Convert.ToHexString(SHA256.HashData(ArchiveJson.Canonicalize(request.Arguments)));
        if (!File.Exists(path))
        {
            if (Directory.EnumerateFiles(directory, "*.json").Take(4096).Count() >= 4096)
                throw new InvalidDataException("Presentation receipt capacity is full.");
            var state = JsonSerializer.Deserialize<ServiceProcessState>(File.ReadAllText(options.StateFile), Json)
                ?? throw new InvalidDataException("Missing original Game state.");
            var temporary = path + "." + Guid.NewGuid().ToString("N") + ".pending";
            File.WriteAllText(temporary, JsonSerializer.Serialize(new PresentationRoot(state.Identity, hash), Json));
            try { File.Move(temporary, path, overwrite: false); }
            catch (IOException) when (File.Exists(path)) { }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }
        var root = JsonSerializer.Deserialize<PresentationRoot>(File.ReadAllText(path), Json)
            ?? throw new InvalidDataException("Missing presentation root.");
        if (root.Hash != hash || root.Target.Kind != options.Kind || root.Target.DeploymentId != options.DeploymentId)
            throw new ArgumentException("Original presentation target or body changed.");
        return root;
    }
    public async Task<bool> ConnectedAsync(CancellationToken token)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(2));
        try
        {
            return (await CallAsync(ServiceKind.Game, new(Guid.NewGuid(), ServiceManagementOperation.Online,
            ArchiveJson.ToElement(new { })), timeout.Token).ConfigureAwait(false)).StatusCode == 200;
        }
        catch (Exception error) when (Unavailable(error)) { return false; }
    }
    public async Task<IResult> ForwardAsync(HttpContext context, ServiceManagementOperation operation)
    {
        try
        {
            var mutation = operation is ServiceManagementOperation.GrantItems or ServiceManagementOperation.Presentation
                or ServiceManagementOperation.QuestRetestPreview or ServiceManagementOperation.QuestRetestApply
                or ServiceManagementOperation.OfflineMapMovePreview or ServiceManagementOperation.OfflineMapMoveApply;
            if (mutation && !context.Request.HasJsonContentType()) return Results.StatusCode(415);
            var arguments = mutation ? await JsonSerializer.DeserializeAsync<JsonElement>(context.Request.Body, Json, context.RequestAborted)
                : ArchiveJson.ToElement(new { });
            var id = operation is ServiceManagementOperation.GrantItems or ServiceManagementOperation.QuestRetestApply
                or ServiceManagementOperation.OfflineMapMoveApply
                ? Guid.Parse(arguments.GetProperty("requestId").GetString()!) : mutation
                    && operation is not (ServiceManagementOperation.QuestRetestPreview or ServiceManagementOperation.OfflineMapMovePreview)
                    ? Guid.Parse(context.Request.Headers["X-GM-Request-Id"].ToString()) : Guid.NewGuid();
            if (id == Guid.Empty || arguments.ValueKind != JsonValueKind.Object) throw new ArgumentException("Invalid management request.");
            var response = await CallAsync(ServiceKind.Game, new(id, operation, arguments), context.RequestAborted).ConfigureAwait(false);
            return Results.Json(response.Body, statusCode: response.StatusCode);
        }
        catch (Exception error) when (error is ArgumentException or FormatException or JsonException or InvalidOperationException or KeyNotFoundException)
        { return Results.BadRequest(new { message = "管理请求无效；表现请求需携带稳定的 X-GM-Request-Id。" }); }
        catch (Exception error) when (Unavailable(error))
        { return Results.Json(new { message = "五服务管理请求尚未确认。请保留原请求编号；检查服务状态后确认结果，避免重复提交。" }, statusCode: 503); }
    }
    public async Task<IResult> ConfigurationAsync(HttpContext context, bool save = false, bool reload = false)
    {
        try
        {
            if ((save || reload) && !context.Request.HasJsonContentType()) return Results.StatusCode(415);
            ServerConfigurationSnapshot persisted;
            if (save)
            {
                var edit = await JsonSerializer.DeserializeAsync<ServerConfigurationEdit>(context.Request.Body, Json, context.RequestAborted)
                    ?? throw new ArgumentException("Configuration edit required.");
                await using var configuration = new ServerRuntimeConfiguration(database, startPolling: false);
                persisted = configuration.Update(edit);
            }
            else persisted = ServerRuntimeConfiguration.Read(database);
            var configurationHash = ServerRuntimeConfiguration.ContentHash(persisted);
            var publication = await ServiceSnapshotPublisher.PublishAsync(workspace, ServiceSnapshotKind.Runtime,
                reload ? null : persisted.Revision, reload ? null : configurationHash,
                reloadSource: reload, reloadConsumers: save || reload, cancellationToken: context.RequestAborted).ConfigureAwait(false);
            // Explicit source reload may discover an operator change made by
            // another tool. Read only after that source publication completes.
            if(reload && publication.ExpectedRevision is not null)
            { persisted = ServerRuntimeConfiguration.Read(database); configurationHash = ServerRuntimeConfiguration.ContentHash(persisted); }
            return Results.Json(new { persisted.Revision, persisted.Runtime, persisted.Strengthening, configurationHash,
                committed = save, publication = publication.Observations });
        }
        catch (Exception error) when (error is ArgumentException or JsonException)
        { return Results.BadRequest(new { message = "配置格式或参数无效。" }); }
        catch (InvalidDataException) { return Results.Conflict(new { message = "配置版本已变化或校验失败，请重新读取。" }); }
        catch (Exception error) when (Unavailable(error) || StorageFailure.IsDatabase(error))
        { return Results.Json(new { message = "配置存储结果未确认，请重新读取保存版本后再决定是否重试。" }, statusCode: 503); }
    }
    private static bool Unavailable(Exception error) => error is IOException or OperationCanceledException or UnauthorizedAccessException
        or System.Net.Sockets.SocketException;
}
