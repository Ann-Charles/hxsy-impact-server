namespace Impact.Service.Contracts;

public enum ServiceContractError { InvalidValue, Incompatible, IdentityConflict, InvalidTransition }

// This validates values, never authenticates a sender or grants a state lease.
public sealed class ServiceContractException(ServiceContractError error, string message) : ArgumentException(message)
{
    public ServiceContractError Error { get; } = error;
}

internal static class ContractValue
{
    internal static void Require(bool condition, string diagnostic,
        ServiceContractError error = ServiceContractError.InvalidValue)
    {
        if (!condition) throw new ServiceContractException(error, diagnostic);
    }

    internal static void Enum<T>(T value) where T : struct, System.Enum
        => Require(System.Enum.IsDefined(value), "An undeclared contract enum is invalid.");

    internal static void Guid(Guid value) => Require(value != System.Guid.Empty, "An empty identity is invalid.");
    internal static void Text(string? value, int maximum)
        => Require(!string.IsNullOrWhiteSpace(value) && value.Length <= maximum && !value.Any(char.IsControl),
            "Contract text must be nonempty, bounded and free of control characters.");
    internal static void Identifier(string? value, int maximum = 128)
    {
        Text(value, maximum);
        Require(!value!.Any(char.IsWhiteSpace), "A stable identifier cannot contain whitespace.");
    }

    internal static void Sha256(string? value)
        => Require(value is { Length: 64 } && value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f'),
            "A semantic hash must contain 64 lowercase SHA-256 hexadecimal characters.");

    internal static IReadOnlyList<T> Freeze<T>(IReadOnlyList<T> values, int minimum, int maximum)
    {
        ArgumentNullException.ThrowIfNull(values);
        Require(values.Count >= minimum && values.Count <= maximum, "The participant/value list exceeds its supported budget.");
        var copy = values.ToArray();
        Require(copy.All(value => value is not null), "A contract list cannot contain null values.");
        return Array.AsReadOnly(copy);
    }
}
