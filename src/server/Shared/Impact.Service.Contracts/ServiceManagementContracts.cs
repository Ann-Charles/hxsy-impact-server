using System.Text.Json;

namespace Impact.Service.Contracts;

// Closed operator vocabulary. No SQL, filesystem path, callback or native input.
public enum ServiceManagementOperation
{
    Online = 1, GrantHistory = 2, GrantItems = 3, Presentation = 4,
    ConfigurationRead = 5, ConfigurationReload = 7, QuestRetestPreview = 8, QuestRetestApply = 9,
    MallSnapshotRead = 10, MallSnapshotReload = 11,
    OfflineMapMovePreview = 12, OfflineMapMoveApply = 13
}
public sealed record ServiceManagementRequest(Guid RequestId, ServiceManagementOperation Operation, JsonElement Arguments);
public sealed record ServiceManagementResult(int StatusCode, JsonElement Body);
