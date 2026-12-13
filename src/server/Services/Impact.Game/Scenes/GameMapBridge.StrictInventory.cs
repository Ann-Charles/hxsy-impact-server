using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Runtime;
using Impact.Service.Contracts;

namespace Impact.Game;

internal sealed partial class GameMapBridge
{
    internal async Task<ItemMallClaimResult> ClaimMallAsync(GameWorldConnectionState world, uint deliveryId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var binding = routes.Values.Where(route => route.Admission.IsCompletedSuccessfully && route.Retirement is null)
            .Select(route => route.Admission.Result.Binding).SingleOrDefault(value =>
                value.Owner.Key.AccountId == world.AccountId && value.Owner.Key.CharacterId == world.SelectedCharacter
                && server.MapCharacters.OwnsZoneRoute(world, value.Connection.ConnectionId, value.Connection.ConnectionGeneration));
        if (binding is null)
        {
            Console.WriteLine($"Mall claim rejected before storage: delivery={deliveryId}; no ready actor route for the original World selection.");
            return new(99, deliveryId);
        }
        var completed = await StrictInventoryAsync(binding, "mall-claim", new("mall-claim", deliveryId.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            new { DeliveryId = deliveryId }, () => server.MapMall.Claim(world.AccountId, binding.Owner.Key.CharacterId, deliveryId),
            result => (result.Before, result.After),
            () => server.MapCharacters.OwnsZoneRoute(world, binding.Connection.ConnectionId, binding.Connection.ConnectionGeneration));
        return completed.Receipt;
    }

    // Shared strict inventory entrance for paid delivery and administrative grants.
    // All callbacks are application-local; Archive receives only its existing typed fixed request.
    private async Task<(T Receipt, bool Queued)> StrictInventoryAsync<T>(MapRouteBinding binding, string kind, CommandSourceIdentity source,
        object request, Func<T> execute, Func<T, (InventorySnapshot? Before, InventorySnapshot? After)> snapshots,
        Func<bool>? requireSource = null, bool publishInventory = true)
    {
        var owner = binding.Owner;
        var serial = owners.GetOrAdd(owner, _ => new(1, 1)); await serial.WaitAsync().ConfigureAwait(false);
        try
        {
            RequireOwnerActor(owner, binding.Actor);
            if (closed || !routes.TryGetValue(binding.Connection, out var route) || !route.Admission.IsCompletedSuccessfully
                || route.Admission.Result.Binding != binding || route.Retirement is not null || requireSource?.Invoke() == false)
                throw new CharacterAssetUnavailableException("Original strict inventory source or actor route has retired.");
            var operation = CharacterRoleOperation.Capture(owner.Key.AccountId, owner.Key.CharacterId, kind,
                request, source, 65536, true, CharacterCommandAccess.AssetOnly,
                persistence: CommandPersistencePolicy.DurableBeforeSuccess, expectedOwnerEpoch: owner.Epoch);
            var result = await server.MapAssets.SubmitRoleOperationAsync(operation, async () =>
            {
                var committed = await server.MapAssets.ExecuteStrictStorageAsync(owner.Key.CharacterId, kind, execute);
                // The Archive gateway normally installs the committed inventory
                // and watermark inside the same strict turn. Only historical
                // receipts lacking a typed patch require the cold recovery path.
                if (!server.MapAssets.TryRead(owner.Key.AccountId, owner.Key.CharacterId, out _))
                    await server.MapAssets.ReadAsync(owner.Key.AccountId, owner.Key.CharacterId);
                // A cold Archive reload restores durable facts, not the ignored
                // runtime attribute plan. Requalify the actual Game owner before
                // its next common proposal can replace the Map projection.
                server.MapWeapons.EnsurePermanentAttributeBaseline(owner.Key.AccountId, owner.Key.CharacterId);
                return committed;
            }, expectedFailure: error => error is ArgumentException or InvalidDataException or InventoryOperationException
                or IOException or CharacterAssetUnavailableException or AccountBankRejectedException or GuildOperationException or PlayerMailOperationException).ConfigureAwait(false);
            var (before, after) = snapshots(result);
            var queued = true;
            if (publishInventory && before is not null && after is not null)
            {
                var frames = InventoryStatePublisher.Prepare(before, after, server.MapInventory.GetDefinition).ToArray();
                queued = await QueueBusinessMessageAsync(binding, frames, CancellationToken.None).ConfigureAwait(false);
                if (!queued)
                    Console.WriteLine($"Strict inventory committed; original actor output requires resynchronization: kind={kind}, character={owner.Key.CharacterId}.");
            }
            return (result, queued);
        }
        finally { serial.Release(); }
    }
}
