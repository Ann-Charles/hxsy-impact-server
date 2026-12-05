using Impact.Server.Domain;
using Impact.Service.Contracts;

namespace Impact.Server.Persistence;

// Only terminal validation inside the entry's memory preparation turn. I/O,
// unknown commits, owner/version conflicts and unavailable authorities retain
// their original recovery obligations instead of being labeled refusals.
public static class EntryQualificationFailures
{
    public static bool IsCertain(Exception error) => error switch
    {
        ServiceContractException contract => contract.Error == ServiceContractError.InvalidValue,
        InvalidDataException or InventoryOperationException or ArgumentException or FormatException or OverflowException => true,
        _ => false
    };
}
