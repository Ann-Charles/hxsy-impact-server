using System.Text.Json;
using System.Text.Json.Serialization;

namespace Impact.Server.Domain;

// Client templates contain no confirmed sale price. Only local operating policy lives here.
public sealed record ItemMallLocalPolicy(uint UnitPrice = 50, ushort RecommendedCount = 6)
{
    // Keep the existing configuration key; it now caps the native 'new arrivals' showcase.
    public static ItemMallLocalPolicy Load(string path)
    {
        var policy = File.Exists(path)
            ? JsonSerializer.Deserialize<ItemMallLocalPolicy>(File.ReadAllText(path), new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true,
                UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
            }) ?? throw new InvalidDataException("Empty mall policy.")
            : new ItemMallLocalPolicy();
        if (policy.UnitPrice is 0 or > int.MaxValue || policy.RecommendedCount > 32767)
            throw new InvalidDataException("Invalid local mall price or recommendation count.");
        return policy;
    }
}
