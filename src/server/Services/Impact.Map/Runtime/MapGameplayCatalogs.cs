using System.Collections.Concurrent;
using System.Security.Cryptography;
using Impact.Persistence.Contracts;
using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence.ClientData;

namespace Impact.Map.Runtime;

// Only the canonical read-only resource database is reachable from this
// composition. There is no business target, asset coordinator or PG pool.
public sealed class MapGameplayCatalogs
{
    public ClientResourceCatalog Resources { get; }
    internal ClientSceneCatalog Scenes { get; }
    internal ClientQuestSceneEventCatalog MissionScripts => missionScripts.Value;
    public ClientSkillCatalog Skills { get; }
    public ClientPlayerOrdinaryCombatCatalog Ordinary { get; }
    public ClientMainWeaponCatalog Weapons { get; }
    public ClientEquipmentQualityComboCatalog EquipmentCombos { get; }
    public ClientEquipmentEventCatalog EquipmentEvents { get; }
    public PlayerTargetSkillServices TargetSkills { get; }
    public ClientMonsterRewardCatalog Rewards { get; }
    public ClientWeaponExpertEffectCatalog WeaponExpert { get; }
    public ClientWeaponInfusionEffectCatalog WeaponInfusion { get; }
    public ClientPlayerReviveCatalog Revive { get; }
    public ClientItemUseCatalog ItemUse { get; }
    public ClientMountCatalog Mounts { get; }
    public ClientTransportCatalog Transport { get; }
    public ClientQuestCatalog Quests { get; }
    public ClientQuestTransportPolicy QuestTransport { get; }
    public Func<uint, ItemDefinition?> Items { get; }
    private readonly Lazy<ClientQuestSceneEventCatalog> missionScripts;
    private readonly ConcurrentDictionary<uint, Lazy<(EquipmentEffectEvent Event, string WireHash)>> transferredEvents = new();
    private readonly ConcurrentDictionary<WeaponInfusionEventSource, Lazy<(EquipmentEffectEvent Event, string WireHash)>> infusionEvents = new();

    // Event runtime identities are intentionally process-local. Both admission
    // and a typed replacement prove the source/header/current-row fingerprint,
    // then use the canonical compiler's local pinned program for expiry/rollback.
    public MapAssetView FreezeTransferredAssetView(MapAssetView view)
    {
        if (view.EquipmentEvents.Count == 0) return MapAssetProjection.Freeze(view);
        var events = new EquipmentEffectEvent[view.EquipmentEvents.Count];
        for (var index = 0; index < events.Length; index++)
        {
            var incoming = view.EquipmentEvents[index]
                ?? throw new InvalidDataException("Transferred equipment event is null.");
            var source = incoming.SourceEffectId ?? incoming.EffectId;
            if (incoming.InfusionSource is { } current) WeaponInfusion.RequireInstalledSource(view.Profile, current);
            var canonical = incoming.InfusionSource is { } infusion
                ? infusionEvents.GetOrAdd(infusion, id => new(() =>
                {
                    var value = WeaponInfusion.Event(id); return (value, EventWireHash(value));
                })).Value
                : transferredEvents.GetOrAdd(source, id => new(() =>
            {
                var value = EquipmentEvents.Get(id)
                    ?? throw new InvalidDataException($"Transferred equipment event/{id}: canonical event capability is unavailable.");
                return (value, EventWireHash(value));
            })).Value;
            if (!ReferenceEquals(incoming, canonical.Event) && EventWireHash(incoming) != canonical.WireHash)
                throw new InvalidDataException($"Transferred equipment event/{source}: source identity, header or compiled program differs from current canonical data.");
            events[index] = canonical.Event;
        }
        return MapAssetProjection.Freeze(view with { EquipmentEvents = Array.AsReadOnly(events) });
    }

    private static string EventWireHash(EquipmentEffectEvent value)
        => Convert.ToHexString(SHA256.HashData(ArchiveJson.Canonicalize(ArchiveJson.ToElement(value))));
    public MapGameplayCatalogs(ClientResourceCatalog resources, ClientDataCatalog data)
        : this(resources, data, new ClientSceneCatalog(resources))
    {
    }

    internal MapGameplayCatalogs(ClientResourceCatalog resources, ClientDataCatalog data, ClientSceneCatalog scenes)
    {
        Resources = resources;
        Scenes = scenes;
        missionScripts = new(() => new(resources));
        var items = new ClientItemCatalog(data, resources);
        Items = items.GetItem;
        Weapons = new(resources, new ClientMainWeaponStrengtheningAdapter(resources, Items));
        EquipmentCombos = new(resources);
        EquipmentEvents = new(resources);
        Ordinary = new(resources); Skills = new(resources);
        TargetSkills = new(new(resources), new(resources), new(resources), new(resources), new(resources));
        Rewards = new(resources, Items, data);
        WeaponExpert = new(resources);
        WeaponInfusion = new(resources);
        Revive = new(resources);
        ItemUse = new(resources);
        Mounts = new(resources, TargetSkills.Effects.Programs);
        Transport = new(resources);
        Quests = new(resources);
        QuestTransport = new(resources);
    }
}
