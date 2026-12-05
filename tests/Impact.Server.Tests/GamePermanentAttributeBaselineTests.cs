using System.Text.Json;
using Impact.Map.Runtime;
using Impact.Persistence.Contracts;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.Archive;
using Impact.Server.Persistence.ClientData;

internal static class GamePermanentAttributeBaselineTests
{
    internal static async Task ColdReentryRuntimeMetadata()
    {
        var path = Path.Combine(Directory.GetCurrentDirectory(), "work/runtime/sqlite/impact_client_18_0_1_58.db");
        var resources = new ClientResourceCatalog(path, ClientPlayerAttributeCatalog.CurrentGameSha256,
            ClientPlayerAttributeCatalog.CurrentPackageIndexSha256);
        var items = new ClientItemCatalog(new(path, ClientPlayerAttributeCatalog.CurrentGameSha256,
            ClientPlayerAttributeCatalog.CurrentPackageIndexSha256), resources);
        var counted = new CountingAdapter(new(resources, items.GetItem));
        var catalog = new ClientMainWeaponCatalog(resources, counted);
        var inventory = new InventorySnapshot([new(0, 30), new(1, 32, InventoryContainerKind.Equipment)], []);
        var projectionOnly = new PlayerWeaponResourceStore((BusinessDatabaseTarget)Path.Combine("work", "tmp", "unused-baseline.db"), catalog);
        var qualified = projectionOnly.ProjectSnapshot(CharacterInitialProfile.Create(4), inventory).Profile;
        Require(qualified.AttributeBuildPlan is { Sources.Count: > 0 }, "Canonical setup has no qualified permanent attribute plan.");
        var json = JsonSerializer.Serialize(qualified);
        var persisted = JsonSerializer.Deserialize<CharacterInitialProfile>(json)!;
        Require(persisted.AttributeBuildPlan is null && persisted.NativePanelFlatAdjustments is null,
            "The regression must reproduce the real PG JSON runtime-metadata omission.");
        Require(qualified.NativePanelFlatAdjustments is not null,
            "Canonical setup must reproduce the panel residual lost during JSON cold loading.");
        var metadataOnly = persisted with { AttributeBuildPlan = qualified.AttributeBuildPlan,
            NativePanelFlatAdjustments = qualified.NativePanelFlatAdjustments };
        Require(persisted == metadataOnly && persisted.GetHashCode() == metadataOnly.GetHashCode(),
            "Runtime attribute/panel metadata changed durable equality or hashing.");
        Require(persisted != metadataOnly with { MaxHp = persisted.MaxHp + 1 },
            "Runtime metadata exclusion hid an actual durable HP change.");
        var persistence = new ColdPersistence(inventory, json);
        await using var target = BusinessDatabaseTarget.Remote(new Gateway(persistence));
        var assets = target.EnableAssets(new(SaveIntervalMs: 5000, MaximumUnsavedAgeMs: 20000));
        var store = new PlayerWeaponResourceStore(target, catalog);
        for (var entry = 0; entry < 2; entry++)
        {
            var session = Guid.NewGuid(); await assets.AttachAsync(1, 1, session);
            Require(assets.TryRead(1, 1, out var cold) && cold!.Profile.AttributeBuildPlan is null,
                "Cold reentry incorrectly inherited metadata from a retired Game owner.");
            var before = counted.Calls;
            var profile = await assets.RunCommandAsync(1, 1, "entry-permanent-baseline",
                () => Task.FromResult(store.EnsurePermanentAttributeBaseline(1, 1)));
            Require(counted.Calls > before && profile.AttributeBuildPlan is { Sources.Count: > 0 }
                && assets.TryRead(1, 1, out var installed) && installed!.Profile.AttributeBuildPlan is not null
                && installed.Profile.NativePanelFlatAdjustments == qualified.NativePanelFlatAdjustments
                && installed.LocalSequence == cold!.LocalSequence && installed.PersistedSequence == cold.PersistedSequence,
                "A durable no-op rebuild was returned to the seed but not installed into actual Game memory.");
            var built = counted.Calls;
            var repeated = await assets.RunCommandAsync(1, 1, "repeat-entry-permanent-baseline",
                () => Task.FromResult(store.EnsurePermanentAttributeBaseline(1, 1)));
            Require(counted.Calls == built && ReferenceEquals(profile.AttributeBuildPlan, repeated.AttributeBuildPlan),
                "An already qualified Game owner repeated the permanent equipment/passive scan.");
            Require(profile.NativePanelFlatAdjustments == repeated.NativePanelFlatAdjustments,
                "A repeated entry discarded its native panel metadata.");
            await assets.RunCommandAsync(1, 1, "native-scene-only-noop", () =>
            {
                var result = assets.Mutate(1, 1, source => new CharacterAssetMutation<MapAssetView>(source.State.Inventory,
                    source.State.Profile, MapAssetProjection.CreateView(source.State.Profile, source.State.Inventory,
                        source.State.LocalSequence)) { Changed = false });
                Require(result.AttributeSources.Count > 0, "A subsequent scene-only request cleared the reentered actor baseline.");
                return Task.FromResult(true);
            });
            await assets.DetachAsync(1, session);
            Require(assets.ActiveCharacters == 0 && persistence.Saves == 0,
                "Runtime-only baseline adoption consumed an asset sequence or created an unnecessary save.");
        }
        Require(persistence.Loads == 2 && persistence.Releases == 2,
            "The cold reentry did not exercise two actual asset-owner lifetimes.");
    }

    private sealed class CountingAdapter(ClientMainWeaponStrengtheningAdapter inner) : IPlayerEquipmentContributionAdapter
    {
        internal int Calls;
        public bool TryCreateContribution(MainWeaponDefinition definition, InventoryItem instance,
            out MainWeaponAttributeContribution? contribution, out string? reason)
            => inner.TryCreateContribution(definition, instance, out contribution, out reason);
        public bool TryRebuild(CharacterInitialProfile profile, InventorySnapshot inventory,
            WeaponAttributePercentages? active, out StrengtheningAttributeProjection? projection, out string? reason)
        { Calls++; return inner.TryRebuild(profile, inventory, active, out projection, out reason); }
        public bool TryCreateUnarmed(CharacterInitialProfile profile, InventorySnapshot inventory,
            WeaponAttributePercentages? active, out PlayerUnarmedCombatCapability? capability, out string? reason)
        { Calls++; return inner.TryCreateUnarmed(profile, inventory, active, out capability, out reason); }
    }
    private sealed class ColdPersistence(InventorySnapshot inventory, string json) : ICharacterAssetPersistence
    {
        internal int Loads, Saves, Releases;
        private long next = 1000;
        public CharacterAssetLoad Load(long account, long character, string token, int reserve)
            => new(inventory, JsonSerializer.Deserialize<CharacterInitialProfile>(json)!, 0, ++Loads, ReserveInstances(reserve));
        public long Save(CharacterAssetBatch batch) { Saves++; throw new InvalidOperationException("This metadata-only regression must not save a role mutation."); }
        public IReadOnlyList<long> ReserveInstances(int count) => Enumerable.Range(0, count).Select(_ => Interlocked.Increment(ref next)).ToArray();
        public IReadOnlyList<long> Renew(IReadOnlyList<CharacterAssetLease> leases) => leases.Select(value => value.Character).ToArray();
        public void Release(long character, string token) { Releases++; }
    }
    private sealed class Gateway(ICharacterAssetPersistence persistence) : IArchiveBusinessGateway
    {
        public Guid GameInstanceId { get; } = Guid.NewGuid();
        public string StorageIdentity => "memory-only-cold-baseline";
        public ArchiveStoreKind Store => ArchiveStoreKind.Business;
        public int PersistenceWorkers => 2;
        public int ForegroundCapacity => 4;
        public int MaximumQueued => 32;
        public ICharacterAssetPersistence CharacterPersistence => persistence;
        public IArchiveBusinessGateway ForStore(ArchiveStoreKind store) => throw new InvalidOperationException("No Archive I/O belongs to this metadata test.");
        public void ClearFailedSessionOperations(long account, long character)
            => throw new InvalidOperationException("No session recovery belongs to this metadata test.");
        public void RequireResolvedRoleOperations(long account, long character,
            ArchiveBusinessOperation? resumingOperation = null) { }
        public T Invoke<T>(ArchiveBusinessOperation operation, object arguments, long account = 0, long character = 0)
            => throw new InvalidOperationException("No Archive I/O belongs to this metadata test.");
        public void Invoke(ArchiveBusinessOperation operation, object arguments, long account = 0, long character = 0)
            => throw new InvalidOperationException("No Archive I/O belongs to this metadata test.");
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
    private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
}
