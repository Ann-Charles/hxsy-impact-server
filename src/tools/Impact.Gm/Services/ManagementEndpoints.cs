using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace Impact.Gm.Services;

public sealed record CreateAccountRequest(string? LoginName, string? Password);
public sealed record ResetPasswordRequest(string? Password);

public static class ManagementEndpoints
{
    public static void MapManagement(this WebApplication app)
    {
        app.MapPost("/api/gm/characters/map-move/preview", (HttpContext context, FiveServiceManagement management)
            => management.ForwardAsync(context, Impact.Service.Contracts.ServiceManagementOperation.OfflineMapMovePreview));
        app.MapPost("/api/gm/characters/map-move/apply", (HttpContext context, FiveServiceManagement management)
            => management.ForwardAsync(context, Impact.Service.Contracts.ServiceManagementOperation.OfflineMapMoveApply));
        app.MapPost("/api/gm/quests/retest/preview", (HttpContext context, FiveServiceManagement management)
            => management.ForwardAsync(context, Impact.Service.Contracts.ServiceManagementOperation.QuestRetestPreview));
        app.MapPost("/api/gm/quests/retest/apply", (HttpContext context, FiveServiceManagement management)
            => management.ForwardAsync(context, Impact.Service.Contracts.ServiceManagementOperation.QuestRetestApply));
        app.MapGet("/api/gm/accounts", (string? keyword, int? page, int? pageSize, GmManagementStore store) =>
            Respond(() => Results.Ok(store.Accounts(keyword ?? "", page ?? 1, pageSize ?? 25))));
        app.MapGet("/api/gm/characters", (string? keyword, long? accountId, int? page, int? pageSize, GmManagementStore store) =>
            Respond(() => Results.Ok(store.Characters(keyword ?? "", accountId, page ?? 1, pageSize ?? 25))));
        app.MapGet("/api/gm/characters/{id:long}", (long id, GmManagementStore store, ClientItemCatalog catalog) => Respond(() =>
        {
            var detail = store.Character(id);
            if (detail is null) return Error("角色不存在。", 404);
            var names = new Dictionary<uint, string>();
            foreach (var template in detail.Items.Select(i => i.TemplateId).Distinct())
            {
                try { names[template] = catalog.GetItem(template)?.Name ?? "资料中未找到"; }
                catch (Exception e) when (Impact.Server.Persistence.StorageFailure.IsDatabase(e) || e is InvalidDataException or OverflowException or FormatException)
                { names[template] = "物品资料暂不可用"; }
            }
            return Results.Ok(new
            {
                detail.Character,
                detail.Profile,
                detail.Containers,
                items = detail.Items.Select(i => new
                {
                    instanceId = i.InstanceId.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    i.ContainerId,
                    i.Slot,
                    i.TemplateId,
                    name = names[i.TemplateId],
                    i.Quantity,
                    i.Durability,
                    i.BindFlags
                })
            });
        }));
        app.MapPost("/api/gm/accounts", (CreateAccountRequest request, GmManagementStore store, LocalAccountStore accounts) => Respond(() =>
        {
            _ = store.Accounts("", 1, 1);
            var result = accounts.Register(request.LoginName!, request.Password!);
            return result.Status switch
            {
                AccountRegistrationStatus.Success => Results.Json(new { accountId = result.AccountId!.Value.ToString(), message = "账号已创建。" }, statusCode: 201),
                AccountRegistrationStatus.DuplicateAccount => Error("账号名已存在。", 409),
                AccountRegistrationStatus.InvalidAccount => Error("账号名须为 1–32 位英文字母或数字。", 400),
                _ => Error("密码须为 8–128 位，不能包含控制字符。", 400)
            };
        }));
        app.MapPost("/api/gm/accounts/{id:long}/password", (long id, ResetPasswordRequest request, GmManagementStore store, LocalAccountStore accounts) => Respond(() =>
        {
            _ = store.Accounts("", 1, 1);
            return accounts.ResetPassword(id, request.Password!) switch
            {
                AccountPasswordResetStatus.Success => Results.Ok(new { message = "密码已重置，下次登录使用新密码。" }),
                AccountPasswordResetStatus.NotFound => Error("账号不存在。", 404),
                AccountPasswordResetStatus.PasswordNotSet => Error("历史账号尚未绑定登录名，请通过登录器注册原账号。", 409),
                _ => Error("密码须为 8–128 位，不能包含控制字符。", 400)
            };
        }));
    }

    private static IResult Respond(Func<IResult> action)
    {
        try { return action(); }
        catch (ArgumentException e) { return Error(e.Message, 400); }
        catch (Exception e) when (Impact.Server.Persistence.StorageFailure.IsDatabase(e) || e is InvalidDataException or IOException or JsonException)
        { return Error("本地账号库暂不可用，请检查游戏服数据库与版本。", 503); }
    }
    private static IResult Error(string message, int code) => Results.Json(new { message }, statusCode: code);
}
