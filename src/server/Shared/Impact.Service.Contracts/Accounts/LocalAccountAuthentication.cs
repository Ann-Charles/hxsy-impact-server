namespace Impact.Server.Domain;

public enum AccountPasswordResetStatus { Success, InvalidPassword, NotFound, PasswordNotSet }

public enum AccountRegistrationStatus
{
    Success,
    DuplicateAccount,
    InvalidAccount,
    InvalidPassword
}

public sealed record AccountRegistrationResult(
    AccountRegistrationStatus Status,
    long? AccountId = null,
    bool ExistingAccount = false);

public enum AccountLoginStatus
{
    Success,
    InvalidCredentials,
    PasswordNotSet,
    InvalidAccount,
    InvalidPassword
}

public sealed record AccountLoginResult(AccountLoginStatus Status, long? AccountId = null);
