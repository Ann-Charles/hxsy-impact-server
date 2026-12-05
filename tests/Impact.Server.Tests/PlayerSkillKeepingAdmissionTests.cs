using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence.ClientData;

internal static class PlayerSkillKeepingAdmissionTests
{
    internal static void Run(ClientResourceCatalog resources)
    {
        var catalog = new ClientSpellVariableCatalog(resources);
        var hooks = new PlayerSkillProfessionHooks();
        foreach (ushort id in new ushort[] { 52555, 52989, 52209 })
        {
            var data = catalog.GetByClientId(id)!;
            var profile = CharacterInitialProfile.Create(4) with { ClassMask = data.WeaponClassMask };
            Require(hooks.TryPrepare(profile, data, false, out var delta, out var reason) && delta == 0 && reason is null,
                $"Keeping skill{id} was mistaken for an unavailable profession resource.");
            Require(hooks.TryPrepare(profile with { ClassMask = 0, SecondaryClassMask = data.WeaponClassMask },
                data, false, out delta, out _) && delta == 0, "Secondary-weapon keeping was rejected.");
            foreach (var invalid in new[]
            {
                data with { DefinitionFlagsRaw = 0 },
                data with { DefinitionSelectorRaw = 999 },
                data with { WeaponClassMask = 0 },
                data with { Variables = new Dictionary<ushort, IReadOnlyList<int>> { [0] = [0] } },
                data with { Variables = new Dictionary<ushort, IReadOnlyList<int>> { [0] = [-1] } },
                data with { Variables = new Dictionary<ushort, IReadOnlyList<int>> { [0] = [short.MaxValue + 1] } },
                data with { Variables = new Dictionary<ushort, IReadOnlyList<int>> { [0] = [50, 1] } },
                data with { Variables = new Dictionary<ushort, IReadOnlyList<int>> { [0] = [50], [1] = [1] } }
            })
                Require(!hooks.TryPrepare(profile, invalid, false, out delta, out _) && delta == 0,
                    "An unqualified flag, resource selector or keeping parameter vector was accepted.");
        }
        var ordinary = catalog.GetByClientId(52554)!;
        Require(hooks.TryPrepare(CharacterInitialProfile.Create(4), ordinary, false, out var ordinaryDelta, out _)
            && ordinaryDelta == 0, "Plain selector0 with no resource variables regressed.");
    }

    private static void Require(bool condition, string message)
    { if (!condition) throw new InvalidOperationException(message); }
}
