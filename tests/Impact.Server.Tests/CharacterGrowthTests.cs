using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;

internal static class CharacterGrowthTests
{
    internal static Task Run()
    {
        const string reference = "work/runtime/sqlite/impact_client_18_0_1_58.db";
        if (!File.Exists(reference)) throw new FileNotFoundException("Current growth validation requires the canonical reference.", reference);
        var resources = new ClientResourceCatalog(reference, PlayerCombatCacheSnapshot.ClientSha256,
            "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388");
        var growth = new ClientCharacterGrowthCatalog(resources);
        var first = growth.GetDefinition(1);
        var next = growth.GetDefinition(2);
        var last = growth.GetDefinition(150);
        Require(first.Attributes.MaxHp == 351 && next.Attributes.MaxHp == 366
            && last.Level == 150 && last.Attributes.MaxHp == 111459
            && first.SourceSha256 == ClientCharacterGrowthCatalog.SourceSha256,
            "Current client-key growth lookup confused levels or source identity.");
        Reject(() => growth.GetDefinition(0));
        Reject(() => growth.GetDefinition(151));
        var fallback = CharacterInitialProfile.Create(0x100000);
        var provider = new ClientCandidateEquipmentBaselineCatalog(resources);
        var baseline = provider.GetBaseline(fallback)!;
        var captured = fallback with
        {
            CurrentHp = (uint)first.Attributes.MaxHp,
            MaxHp = (uint)first.Attributes.MaxHp,
            DerivedField72 = (uint)first.Attributes.Attack,
            DerivedField76 = (uint)first.Attributes.Attack,
            DerivedField32 = (uint)first.Attributes.Critical,
            DerivedField80 = (uint)first.Attributes.Speed,
            DerivedField36 = (uint)first.Attributes.Defence,
            DerivedField40 = (uint)first.Attributes.Dodge,
            EquipmentAttributeBaseline = baseline
        };
        var reopened = JsonSerializer.Deserialize<CharacterInitialProfile>(JsonSerializer.Serialize(captured))!;
        Require(PlayerOffensiveCacheSnapshot.TryCreate(reopened, out _)
            && PlayerCombatCacheSnapshot.TryCreate(reopened, out _), "Captured candidate metadata lost qualification across JSON.");
        Require(!PlayerOffensiveCacheSnapshot.TryCreate(fallback, out _)
            && !PlayerCombatCacheSnapshot.TryCreate(fallback, out _), "A raw fallback gained combat qualification.");
        var replacedSource = reopened with
        { EquipmentAttributeBaseline = baseline with { SourceSha256 = new string('a', 64) } };
        Require(!PlayerOffensiveCacheSnapshot.TryCreate(replacedSource, out _)
            && !PlayerCombatCacheSnapshot.TryCreate(replacedSource, out _),
            "A syntactically valid but different C_Level hash qualified stale candidate caches.");
        var reclassified = CharacterInitialProfile.Create(4) with
        {
            EquipmentAttributeBaseline = baseline with
            { ClassMask = 4, AcceptedProfileProvenance = PlayerCombatCacheSnapshot.SupportedProfileProvenance }
        };
        Require(!PlayerOffensiveCacheSnapshot.TryCreate(reclassified, out _)
            && !PlayerCombatCacheSnapshot.TryCreate(reclassified, out _),
            "The local candidate was relabelled as the independently observed class4 source.");
        var higher = reopened with { Level = 2, EquipmentAttributeBaseline = baseline with { Level = 2 } };
        Require(growth.GetDefinition(higher.Level) == next && provider.GetBaseline(higher) is null
            && !PlayerOffensiveCacheSnapshot.TryCreate(higher, out _)
            && !PlayerCombatCacheSnapshot.TryCreate(higher, out _),
            "Reading a valid higher-level growth row expanded candidate combat eligibility.");
        var supplied = reopened with
        {
            EquipmentAttributeBaseline = baseline with
            { IsLocalCandidate = false, SourceSha256 = "independent-provider-version", Provenance = "Explicit synthetic provider contract" }
        };
        Require(PlayerOffensiveCacheSnapshot.TryCreate(supplied, out _)
            && PlayerCombatCacheSnapshot.TryCreate(supplied, out _),
            "The candidate-specific guard incorrectly rejected an independently supplied noncandidate contract.");
        return Task.CompletedTask;
    }

    private static void Reject(Action action)
    {
        try { action(); }
        catch (ArgumentOutOfRangeException) { return; }
        throw new InvalidOperationException("An out-of-source level was accepted.");
    }

    private static void Require(bool value, string message)
    { if (!value) throw new InvalidOperationException(message); }
}
