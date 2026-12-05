using Impact.Server.Persistence;
using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Impact.Service.Hosting;

namespace Impact.Gm.Services;

public sealed record MallSaveRequest(ManagedMallProduct Row, ushort? OriginalCategory, ushort? OriginalPosition, long ExpectedRevision, string Reason, bool ClearPurchaseLimit = false);
public sealed record MallDeleteRequest(ushort Category, ushort Position, long ExpectedRevision, string Reason);
public sealed record MallImportRequest(string PayloadBase64, string Source, long ExpectedRevision, string Reason);
public sealed record MallTreeSaveRequest(MallTreeConfiguration Tree, long ExpectedRevision, string Reason);
public sealed record MallActivitiesSaveRequest(MallActivityConfiguration Activities, long ExpectedRevision, string Reason);
public sealed record MallActivityImportRequest(long ExpectedRevision, string Reason);

public static class MallManagementEndpoints
{
    public static void MapMallManagement(this WebApplication app)
    {
        app.MapGet("/api/gm/mall", (string? keyword, int? category, int? child, int? currency, int? page, int? pageSize, bool? enabled,
            ItemMallManagementStore store, ClientItemCatalog items) => Respond(() =>
        {
            var snapshot = store.Snapshot();
            var currentPage = Math.Max(1, page ?? 1);
            var size = Math.Clamp(pageSize ?? 50, 6, 100);
            var names = new Dictionary<uint, string>();
            string Name(ManagedMallProduct row)
            {
                if (row.Label.Length != 0) return row.Label;
                if (!names.TryGetValue(row.Product.TemplateId, out var name))
                    names[row.Product.TemplateId] = name = items.GetItem(row.Product.TemplateId)?.Name ?? "未找到物品定义";
                return name;
            }
            var rows = snapshot.Products.Where(row => (!category.HasValue || row.Product.Category == category) &&
                (!child.HasValue || row.Product.Page == child) && (!currency.HasValue || row.Product.Category / 100 == currency) &&
                (!enabled.HasValue || row.Enabled == enabled) && (string.IsNullOrWhiteSpace(keyword) ||
                row.Product.TemplateId.ToString().Contains(keyword, StringComparison.OrdinalIgnoreCase) ||
                Name(row).Contains(keyword, StringComparison.OrdinalIgnoreCase))).ToArray();
            return Results.Ok(new
            {
                snapshot.Revision,
                snapshot.Version,
                total = rows.Length,
                enabledCount = snapshot.Products.Count(r => r.Enabled),
                allCount = snapshot.Products.Count,
                page = currentPage,
                pageSize = size,
                categories = snapshot.Products.Select(r => r.Product.Category).Distinct().Order(),
                rows = rows.Skip((currentPage - 1L) * size > int.MaxValue ? int.MaxValue : (currentPage - 1) * size).Take(size)
                    .Select(row => new { row, name = Name(row), effectiveEnabled = row.Enabled && snapshot.Tree.Allows(row.Product) })
            });
        }));
        app.MapGet("/api/gm/mall/export", (ItemMallManagementStore store) => Respond(() =>
            Results.Json(new { catalog = store.Snapshot(), configuration = store.Configuration() })));
        app.MapGet("/api/gm/mall/configuration", (ItemMallManagementStore store, ClientItemCatalog items) => Respond(() =>
        {
            var configuration = store.Configuration();
            var ids = configuration.Activities.Alchemy.Select(r => r.TemplateId).Concat(configuration.Activities.Wish.Select(r => r.TemplateId))
                .Concat(configuration.Activities.Hero.Select(r => r.TemplateId)).Distinct();
            return Results.Ok(new { configuration, limitRules = store.PurchaseLimitRules(), names = ids.ToDictionary(id => id.ToString(), id => items.GetItem(id)?.Name ?? $"未找到物品 {id}") });
        }));
        app.MapPost("/api/gm/mall/tree", (MallTreeSaveRequest request, ItemMallManagementStore store, HttpContext context) => RespondCommitted(() =>
            request.Tree is null ? throw new ArgumentException("缺少目录树。") :
            store.SaveTree(request.Tree, request.ExpectedRevision, request.Reason), store, context));
        app.MapPost("/api/gm/mall/activities", (MallActivitiesSaveRequest request, ItemMallManagementStore store, ClientItemCatalog items, HttpContext context) => RespondCommitted(() =>
        {
            if (request.Activities is null) throw new ArgumentException("缺少活动配置。");
            request.Activities.Validate();
            var ids = request.Activities.Alchemy.Where(r => r.Enabled).Select(r => r.TemplateId)
                .Concat(request.Activities.Wish.Where(r => r.Enabled).Select(r => r.TemplateId))
                .Concat(request.Activities.Hero.Where(r => r.Enabled).Select(r => r.TemplateId)).Distinct();
            foreach (var id in ids) if (items.GetItem(id) is null) throw new ArgumentException($"物品 {id} 缺少当前客户端定义。");
            return store.SaveActivities(request.Activities, request.ExpectedRevision, request.Reason);
        }, store, context));
        app.MapPost("/api/gm/mall/activities/import", (MallActivityImportRequest request, ItemMallManagementStore store, HttpContext context) => RespondCommitted(() =>
            store.ImportArchivedActivities(request.ExpectedRevision, request.Reason), store, context));
        app.MapGet("/api/gm/mall/archives", (ItemMallManagementStore store) => Respond(() => Results.Ok(new { archives = store.Archives(), history = store.History() })));
        app.MapPost("/api/gm/mall/save", (MallSaveRequest request, ItemMallManagementStore store, ClientItemCatalog items, HttpContext context) => RespondCommitted(() =>
        {
            if (request.Row?.Product is null) throw new ArgumentException("请提供完整商品。");
            if (request.Row.Enabled && items.GetItem(request.Row.Product.TemplateId) is null)
                throw new ArgumentException($"物品 {request.Row.Product.TemplateId} 没有当前客户端定义，无法上架。");
            return store.Save(request.Row, request.OriginalCategory, request.OriginalPosition, request.ExpectedRevision, request.Reason, request.ClearPurchaseLimit);
        }, store, context));
        app.MapPost("/api/gm/mall/delete", (MallDeleteRequest request, ItemMallManagementStore store, HttpContext context) => RespondCommitted(() =>
            store.Delete(request.Category, request.Position, request.ExpectedRevision, request.Reason), store, context));
        app.MapPost("/api/gm/mall/import", (MallImportRequest request, ItemMallManagementStore store, HttpContext context) => RespondCommitted(() =>
            store.ImportCatalog(Convert.FromBase64String(request.PayloadBase64), request.Source, request.ExpectedRevision, request.Reason), store, context))
            .WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(6_000_000));
        app.MapPost("/api/gm/mall/reload", async (ItemMallManagementStore store, HttpContext context) =>
        {
            var publication=await ServiceSnapshotPublisher.PublishAsync(Environment.CurrentDirectory,ServiceSnapshotKind.Mall,
                reloadSource:true,cancellationToken:context.RequestAborted);
            if(publication.Applied) return Respond(() => { store.Reload(); return Results.Ok(new {committed=false,revision=store.Snapshot().Revision,publication=publication.Observations}); });
            return Results.Ok(new {committed=false,publication=publication.Observations});
        });
    }

    private static async Task<IResult> RespondCommitted(Func<long> mutation, ItemMallManagementStore store, HttpContext context)
    {
        long? revision=null;
        var rejected=Respond(() => { revision=mutation(); return Results.Ok(); });
        if(revision is null) return rejected;
        // Mutation is already committed. A failed publication is returned as
        // such; it never turns into a second save/import/delete operation.
        var current=store.Snapshot();
        var publication=await ServiceSnapshotPublisher.PublishAsync(Environment.CurrentDirectory,ServiceSnapshotKind.Mall,
            revision,ItemMallManagementStore.ContentHash(current),cancellationToken:context.RequestAborted);
        return Results.Ok(new {revision,committed=true,publication=publication.Observations});
    }

    private static IResult Respond(Func<IResult> action)
    {
        try { return action(); }
        catch (InvalidOperationException error) { return Results.Conflict(new { message = error.Message }); }
        catch (Exception error) when (error is ArgumentException or InvalidDataException or FormatException or OverflowException)
        { return Results.BadRequest(new { message = error.Message }); }
        catch (Exception error) when (Impact.Server.Persistence.StorageFailure.IsUnique(error))
        { return Results.Conflict(new { message = "分类与位置编号已被占用，请选择其他位置。" }); }
        catch (Exception error) when (Impact.Server.Persistence.StorageFailure.IsDatabase(error) || error is IOException)
        { return Results.Json(new { message = "商城库暂不可用，请刷新核对保存结果与数据库状态。" }, statusCode: 503); }
    }
}
