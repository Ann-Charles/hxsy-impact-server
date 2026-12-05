namespace Impact.Gm.Services;

// No network or database access. Empty data is not presented as a real server result.
public sealed class PlaceholderGmGateway : IGmGateway
{
    public const string PendingMessage = "GM 服务接口待接入，本次操作未查询或修改游戏数据。";

    public Task<GmResult<IReadOnlyList<AccountSummary>>> FindAccountsAsync(string keyword, CancellationToken cancellationToken) =>
        PendingQuery<AccountSummary>(cancellationToken);
    public Task<GmResult<IReadOnlyList<DungeonSummary>>> FindDungeonsAsync(string keyword, CancellationToken cancellationToken) =>
        PendingQuery<DungeonSummary>(cancellationToken);
    public Task<GmResult> ChangeAccountAsync(AccountChange request, CancellationToken cancellationToken) => Pending(cancellationToken);
    public Task<GmResult> GrantItemAsync(ItemGrant request, CancellationToken cancellationToken) => Pending(cancellationToken);
    public Task<GmResult> ChangeDungeonAsync(DungeonChange request, CancellationToken cancellationToken) => Pending(cancellationToken);

    private static Task<GmResult<IReadOnlyList<T>>> PendingQuery<T>(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(new GmResult<IReadOnlyList<T>>(GmResultStatus.NotImplemented, PendingMessage));
    }

    private static Task<GmResult> Pending(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(new GmResult(GmResultStatus.NotImplemented, PendingMessage));
    }
}
