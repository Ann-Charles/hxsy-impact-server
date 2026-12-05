namespace Impact.Gm.Services;

// Future online GM adapter. Local management routes use shared persistence stores.
public interface IGmGateway
{
    Task<GmResult<IReadOnlyList<AccountSummary>>> FindAccountsAsync(string keyword, CancellationToken cancellationToken);
    Task<GmResult<IReadOnlyList<DungeonSummary>>> FindDungeonsAsync(string keyword, CancellationToken cancellationToken);
    Task<GmResult> ChangeAccountAsync(AccountChange request, CancellationToken cancellationToken);
    Task<GmResult> GrantItemAsync(ItemGrant request, CancellationToken cancellationToken);
    Task<GmResult> ChangeDungeonAsync(DungeonChange request, CancellationToken cancellationToken);
}

public enum GmResultStatus { Success, NotImplemented, Rejected, Unavailable }
public record GmResult(GmResultStatus Status, string Message);
public sealed record GmResult<T>(GmResultStatus Status, string Message, T? Data = default) : GmResult(Status, Message);
public sealed record AccountSummary(long AccountId, string LoginName, string State, int CharacterCount);
// Client IDs are original client_id values, never the catalog's auto-increment primary key.
public sealed record DungeonSummary(uint ClientId, string Name, string State, int? ActiveInstances);
public enum AccountAction { Create, Disable, Enable, ResetPassword }
public sealed record AccountChange(long? AccountId, string? LoginName, AccountAction Action, string Reason);
public sealed record ItemGrant(long CharacterId, uint ItemClientId, int Quantity, string Reason);
public enum DungeonAction { Open, Close, Reset }
public sealed record DungeonChange(uint DungeonClientId, string? InstanceId, DungeonAction Action, string Reason);
