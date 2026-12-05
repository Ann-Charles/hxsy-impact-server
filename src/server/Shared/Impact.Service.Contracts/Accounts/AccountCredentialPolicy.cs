namespace Impact.Service.Contracts;

// Existing local launcher policy, shared by the sole Archive password store
// and its pure Login consumer. This does not define official SDK credentials.
public static class AccountCredentialPolicy
{
    public static bool ValidAccount(string? account) => account is { Length: >= 1 and <= 32 }
        && account.All(character => character is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9');

    public static bool ValidPassword(string? password)
    {
        if (password is not { Length: >= 8 and <= 128 }) return false;
        for (var index = 0; index < password.Length; index++)
        {
            var character = password[index];
            if (char.IsControl(character) || char.IsLowSurrogate(character)) return false;
            if (!char.IsHighSurrogate(character)) continue;
            if (++index >= password.Length || !char.IsLowSurrogate(password[index])) return false;
        }
        return true;
    }
}
