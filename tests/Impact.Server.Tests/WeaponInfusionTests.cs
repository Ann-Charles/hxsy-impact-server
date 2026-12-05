using System.Text.Json;
using System.Text.Json.Nodes;
using Impact.Map.Runtime;
using Impact.Server.Domain;
using Impact.Server.Protocol;
using Impact.Server.Persistence.ClientData;

internal static class WeaponInfusionTests
{
    internal static object VerifyCanonicalEffects(ClientResourceCatalog resources, CharacterInitialProfile current,
        IReadOnlyList<EidolonState> actualOwned)
    {
        if (actualOwned.Count == 0) throw new InvalidDataException("Infusion replay requires the retained account's actual owned roster.");
        var partner = actualOwned.OrderBy(p => p.PartnerClientId).First();
        var id = checked((ushort)partner.PartnerClientId);
        var state = WeaponInfusionState.Empty.Replace(current.ClassMask, new(0, 0, id))
            .Replace(current.ClassMask, new(1, 0, id)).Replace(current.ClassMask, new(0, 1, id)).WithOwnedStars(actualOwned);
        var profile = current with { WeaponInfusion = state };
        var catalog = new ClientWeaponInfusionEffectCatalog(resources);
        var factory = new PlayerAttributeFactory(1, PlayerAttributeMacroFactory.QualifiedDefinitions);
        var projected = catalog.Project(profile, factory);
        Require(projected.Sources.Count == 3 * partner.Star
            && projected.Sources.Select(s => s.Source).Distinct().Count() == projected.Sources.Count,
            "The same partner across slots/columns lost a distinct ranked source.");
        Require(projected.Events.Count > 0 && projected.Events.Select(e => e.CooldownSourceIdentity).Distinct().Count() == projected.Events.Count
            && projected.Events.GroupBy(e => e.EffectId).Any(g => g.Count() >= 3),
            "Shared Enchant IDs swallowed independent infusion cast/cooldown sources.");
        foreach (var trigger in projected.Events)
        {
            var origin = trigger.InfusionSource!;
            Require(trigger.SpellGroups.SequenceEqual(catalog.Groups(current.ClassMask, origin.Slot))
                && trigger.SourceQualifierHash is { Length: 64 }, "Infusion event lost its group or canonical parameter qualifier.");
        }
        var withdrawn = catalog.Project(profile with { WeaponInfusion = state.Replace(current.ClassMask, new(0, 0, 0)) }, factory);
        Require(withdrawn.Sources.Count == 2 * partner.Star
            && withdrawn.Events.Count == projected.Events.Count * 2 / 3
            && withdrawn.Events.All(e => e.InfusionSource is not { Slot: 0, Tier: 0 }),
            "Withdrawal removed another slot/column or retained the removed source.");
        var otherMask = resources.GetAll("C_WeaponSkill.ini").Select(r => uint.Parse(r.Fields[1]))
            .First(mask => mask != current.ClassMask);
        var switched = catalog.Project(profile with { ClassMask = otherMask }, factory);
        Require(switched.Sources.Count == 0 && switched.Events.Count == 0,
            "A main profession switch retained another profession's infusion sources.");
        Expect(() => state.WithOwnedStars([]));
        Expect(() => catalog.Project(profile with { WeaponInfusion = new(state.Weapons) }, factory));

        var map = new MapGameplayCatalogs(resources, new(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256));
        var transmitted = JsonSerializer.Deserialize<MapAssetView>(JsonSerializer.Serialize(new MapAssetView(profile,
            new InventorySnapshot([], []), projected.Sources, projected.Events, 1)))!;
        var rebound = map.FreezeTransferredAssetView(transmitted);
        Require(rebound.EquipmentEvents.Count == projected.Events.Count
            && rebound.EquipmentEvents.All(e => e.Program.Gaps.Count == 0),
            "Map failed to rebind the original infusion events to local canonical programs.");
        var first = transmitted.EquipmentEvents[0];
        void Forgery(EquipmentEffectEvent changed) => Expect(() => map.FreezeTransferredAssetView(transmitted with
        { EquipmentEvents = transmitted.EquipmentEvents.Skip(1).Prepend(changed).ToArray() }));
        Forgery(first with { DurationTenths = first.DurationTenths + 1 });
        Forgery(first with { SpellGroups = [ushort.MaxValue] });
        Forgery(first with { SourceQualifierHash = new string(first.SourceQualifierHash![0] == 'a' ? 'b' : 'a', 64) });
        Forgery(first with { InfusionSource = first.InfusionSource! with { SoulRowId = uint.MaxValue } });
        Forgery(first with { InfusionSource = first.InfusionSource! with { PartnerId = ushort.MaxValue } });
        var audit = catalog.AuditCurrentRows();
        return new { ActualPartner = id, partner.Star, Sources = projected.Sources.Count, Events = projected.Events.Count,
            DistinctCooldowns = projected.Events.Select(e => e.CooldownSourceIdentity).Distinct().Count(),
            Rows = audit.Count, SupportedRows = audit.Count(row => row.Supported), RejectedRows = audit.Count(row => !row.Supported),
            Rejections = audit.Where(row => !row.Supported).ToArray(),
            Boundary = "retained roster, detached planners and actual transfer codec; no live cast/PG write/client animation claim" };
    }

    internal static void VerifyStateCodecAndResidual()
    {
        var initial = WeaponInfusionState.Empty;
        var first = initial.Replace(4, new(0, 0, 7));
        var otherColumn = first.Replace(4, new(0, 2, 4));
        var otherClass = otherColumn.Replace(1, new(7, 1, 7));
        Require(initial.Weapons.Count == 0 && first.Partner(4, 0, 0) == 7
            && first.Partner(4, 0, 2) == 0 && otherColumn.Partner(4, 0, 2) == 4,
            "An infusion mutation changed an earlier immutable state or another column.");
        Require(ReferenceEquals(first, first.Replace(4, new(0, 0, 7))),
            "An exact repeat is incorrectly reported as a second mutation.");
        var removed = otherColumn.Replace(4, new(0, 0, 0));
        Require(removed.Partner(4, 0, 0) == 0 && removed.Partner(4, 0, 2) == 4
            && removed.Replace(4, new(0, 2, 0)) == initial,
            "Withdrawal removed another source or left an empty durable cell.");
        Expect(() => initial.Replace(4, new(8, 0, 7)));
        Expect(() => initial.Replace(4, new(0, 3, 7)));
        Expect(() => initial.Replace(3, new(0, 0, 7)));

        var profile = CharacterInitialProfile.Create(4) with { WeaponInfusion = otherClass };
        var restored = JsonSerializer.Deserialize<CharacterInitialProfile>(JsonSerializer.Serialize(profile))!;
        Require(restored.WeaponInfusion == otherClass && restored.WeaponInfusion.Freeze() == otherClass,
            "The ordinary profile residual cannot restore the complete infusion state.");
        var old = JsonSerializer.SerializeToNode(profile)!.AsObject(); old.Remove(nameof(profile.WeaponInfusion));
        Require(old.Deserialize<CharacterInitialProfile>()!.WeaponInfusion == initial,
            "An older profile without infusion state is not backward compatible.");

        var request = new PacketWriter(WeaponInfusionPackets.RequestMessage).U16(7).U16(2).U16(4).Build();
        Require(MapGameBusinessMessages.Contains(request), "The current native request has no modern Map/Game route.");
        var input = new PacketReader(request); Require(input.U16() == 58517, "Wrong infusion request wire identity.");
        Require(WeaponInfusionPackets.Read(input) == new WeaponInfusionRequest(7, 2, 4), "Infusion request fields differ.");
        var state = new PacketReader(WeaponInfusionPackets.State(2807, restored.WeaponInfusion));
        Require(state.U16() == 34466 && state.U32() == 2807 && state.U16() == 1 && state.U32() == 2807
            && state.U16() == 2, "Native infusion actor/class map envelope differs.");
        foreach (var (mask, slots) in otherClass.Weapons.OrderBy(p => p.Key))
        {
            Require(state.U32() == mask && state.U16() == slots.Count, "Native infusion profession map differs.");
            foreach (var (slot, partners) in slots.OrderBy(p => p.Key))
            {
                Require(state.U16() == slot, "Native infusion row address differs.");
                foreach (var partner in partners) Require(state.U16() == partner, "Native infusion column value differs.");
                Require(state.U32() == 0, "Unknown native trailing field was fabricated.");
            }
        }
        state.End();
    }

    private static void Require(bool condition, string message)
    { if (!condition) throw new InvalidDataException(message); }
    private static void Expect(Action action)
    {
        try { action(); }
        catch (InvalidDataException) { return; }
        throw new InvalidDataException("An invalid infusion address was accepted.");
    }
}
