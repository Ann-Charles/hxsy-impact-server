using System.Net;
using System.Net.Sockets;
using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Protocol;
using Microsoft.Data.Sqlite;

internal static class CharacterPreviewTests
{
    internal static async Task Run()
    {
        using var directory = new SqliteTestDirectory("character-preview-tests");
        var path = Path.Combine(directory.Path, "preview.db");
        var characters = new CharacterStore(path);
        characters.Initialize();
        var owner = characters.GetOrCreateLocalAccount("preview-owner");
        var stranger = characters.GetOrCreateLocalAccount("preview-stranger");
        var appearance = Enumerable.Range(0, 32).Select(value => (byte)(value + 1)).ToArray();
        var dressed = characters.Create(owner, 0, "已穿时装", 4, appearance);
        var bare = characters.Create(owner, 1, "未入场角色", 0x100000, appearance);
        var foreign = characters.Create(stranger, 0, "其他账号时装", 8, appearance);
        var progress = new CharacterProgressStore(path);
        progress.GetOrCreate(dressed);
        progress.GetOrCreate(foreign);
        WriteProgress(dressed, 17, 2);
        WriteProgress(foreign, 60, 4);
        var inventory = new InventoryStore(path, Define);
        InventoryContainer[] containers = [new(8, 4),
            new(13, 32, InventoryContainerKind.Equipment),
            new(24, 32, InventoryContainerKind.Equipment, 1)];
        inventory.EnsureInitial(owner, dressed.Id, "preview-fixture", containers,
            [new(13, 5, 5100, 1, 0x18),
                new(24, 1, 5210, 1),
                new(24, 2, 5200, 1, 0x10),
                new(24, 4, 5211, 1),
                new(24, 5, 5212, 1),
                new(24, 13, 5213, 1),
                new(8, 0, 5201, 1, 0x08)]);
        inventory.EnsureInitial(stranger, foreign.Id, "foreign-preview-fixture", containers,
            [new(24, 2, 5202, 1)]);
        using (var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path }.ToString()))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "UPDATE inventory_items SET quality_code=2 WHERE character_id=$id AND template_id=5200;";
            command.Parameters.AddWithValue("$id", dressed.Id);
            Require(command.ExecuteNonQuery() == 1, "Preview quality fixture was not written.");
        }

        var original = inventory.Get(owner, dressed.Id);
        var first = await ReadSessionLists(owner, characters, inventory);
        AssertList(first.Initial, characters.List(owner), inventory, progress.ReadListProgress);
        Require(first.Initial.SequenceEqual(first.Refreshed), "Unchanged list request changed selection equipment.");
        EqualSnapshot(original, inventory.Get(owner, dressed.Id));
        Require(inventory.Get(owner, bare.Id).Containers.Count == 0,
            "Listing an uninitialized character created starter containers.");
        Require(characters.List(owner).All(value => value.Id != foreign.Id), "Foreign character leaked into account list.");

        // Same World session: C38752 must read the current persisted swap instead of caching the old costume.
        var swapped = await ReadSessionLists(owner, characters, inventory, () =>
            inventory.Move(owner, dressed.Id, new(8, 0), new(24, 2)));
        Require(swapped.Initial.SequenceEqual(first.Initial), "List changed before the persisted replacement.");
        AssertList(swapped.Refreshed, characters.List(owner), inventory, progress.ReadListProgress);
        Require(!swapped.Initial.SequenceEqual(swapped.Refreshed), "Replacement kept the stale selected costume.");
        var afterSwap = inventory.Get(owner, dressed.Id);
        Require(afterSwap.Items.Single(value => value.TemplateId == 5200) is { ContainerId: 8, Slot: 0, QualityCode: 2 }
            && afterSwap.Items.Single(value => value.TemplateId == 5201) is { ContainerId: 24, Slot: 2 },
            "Preview replacement changed equipment state or lost the previous instance quality.");

        // A new encrypted connection and freshly constructed stores see the same persisted equipment.
        var reopenedInventory = new InventoryStore(path, Define);
        var reconnect = await ReadSessionLists(owner, new CharacterStore(path), reopenedInventory);
        Require(reconnect.Initial.SequenceEqual(swapped.Refreshed), "Reconnect did not retain selected costume.");
        EqualSnapshot(afterSwap, reopenedInventory.Get(owner, dressed.Id));
        var removed = await ReadSessionLists(owner, characters, inventory, () =>
            inventory.Move(owner, dressed.Id, new(24, 2), new(8, 1)));
        AssertList(removed.Refreshed, characters.List(owner), inventory, progress.ReadListProgress);
        Require(!removed.Initial.SequenceEqual(removed.Refreshed), "Unequipping retained a costume in the preview.");
        var otherAccount = await ReadSessionLists(stranger, characters, inventory);
        AssertList(otherAccount.Initial, characters.List(stranger), inventory, progress.ReadListProgress);
        Require(!otherAccount.Initial.SequenceEqual(reconnect.Initial), "Account preview reused another account's list.");

        // Same World session and a reopened connection see changed progress, identity and appearance.
        var changed = await ReadSessionLists(owner, characters, inventory, () =>
        {
            using var db = BusinessDatabase.Open(path);
            using var command = db.CreateCommand();
            command.CommandText = """
                UPDATE characters SET name='刷新后的角色',class_id=8,appearance=$appearance WHERE id=$id;
                UPDATE character_progress SET level=123,secondary_class_mask=1,experience_low=987654,experience_high=0 WHERE character_id=$id;
                """;
            command.Parameters.AddWithValue("$id", dressed.Id);
            command.Parameters.AddWithValue("$appearance", appearance.Reverse().ToArray());
            command.ExecuteNonQuery();
        });
        Require(changed.Initial.SequenceEqual(removed.Refreshed), "Selection changed before the persisted update.");
        AssertList(changed.Refreshed, characters.List(owner), inventory, progress.ReadListProgress);
        Require(!changed.Initial.SequenceEqual(changed.Refreshed), "Selection retained stale level/classes/identity.");
        var current = characters.List(owner).Single(value => value.Id == dressed.Id);
        var storedJson = ReadJson(current.Id);
        var fresh = await ReadSessionLists(owner, new CharacterStore(path), new InventoryStore(path, Define));
        Require(fresh.Initial.SequenceEqual(changed.Refreshed) && ReadJson(current.Id) == storedJson,
            "Reconnect changed or failed to restore selection progress.");
        Require(ReadJson(bare.Id) is null && inventory.Get(owner, bare.Id).Containers.Count == 0,
            "Listing initialized unentered character progress or inventory.");
        Expect<InvalidDataException>(() => progress.ReadListProgress(current with { AccountId = stranger }));
        Expect<InvalidDataException>(() => progress.ReadListProgress(dressed));
        // An absent secondary selection remains zero without rewriting the snapshot.
        using (var db = BusinessDatabase.Open(path))
        {
            using var command = db.CreateCommand();
            command.CommandText = "UPDATE character_progress SET secondary_class_mask=0 WHERE character_id=$id;";
            command.Parameters.AddWithValue("$id", current.Id);
            command.ExecuteNonQuery();
        }
        storedJson = ReadJson(current.Id);
        Require(progress.ReadListProgress(current) == new CharacterListProgress(123, 0)
            && ReadJson(current.Id) == storedJson, "Legacy selection read changed its profile or level.");
        foreach (var invalidLevel in new[] { 0, -1 })
            Expect<Microsoft.Data.Sqlite.SqliteException>(() => WriteProgress(current, invalidLevel, 0));
        WriteProgress(current, 32768, 0);
        Expect<InvalidDataException>(() => progress.ReadListProgress(current));
        WriteProgress(current, 123, 0);
        var filled = await ReadSessionLists(owner, characters, inventory, () =>
        {
            for (var slot = 2; slot < 8; slot++)
                characters.Create(owner, slot, $"额外槽位{slot}", 4, appearance);
        });
        AssertList(filled.Refreshed, characters.List(owner), inventory, progress.ReadListProgress);
        Require(characters.List(owner).Count == 8,
            "The full-account allowance fixture did not fill the local account slots.");

        // Default callers retain the original zero-map format. Reject unsafe snapshots before sending.
        AssertList(CharacterPackets.List([bare]), [bare], null);
        Expect<ArgumentException>(() => CharacterPackets.List([bare], _ => new([], [])));
        Expect<InvalidDataException>(() => CharacterPackets.List([dressed], _ =>
            new InventorySnapshot([containers[2]], [afterSwap.Items.Single(value => value.TemplateId == 5201)
                with
            { CharacterId = foreign.Id }]), Define));
        var item = afterSwap.Items.Single(value => value.TemplateId == 5201);
        Expect<InvalidDataException>(() => CharacterPackets.List([dressed], _ =>
            new InventorySnapshot([containers[2]], [item, item with { InstanceId = item.InstanceId + 1 }]), Define));
        Expect<InvalidDataException>(() => CharacterPackets.List([bare], progress: _ => new(0, 0)));
        directory.Complete();

        void WriteProgress(Character character, int level, uint secondary)
        {
            using var db = BusinessDatabase.Open(path);
            using var command = db.CreateCommand();
            command.CommandText = "UPDATE character_progress SET level=$level,secondary_class_mask=$secondary WHERE character_id=$id;";
            command.Parameters.AddWithValue("$id", character.Id);
            command.Parameters.AddWithValue("$level", level);
            command.Parameters.AddWithValue("$secondary", secondary);
            Require(command.ExecuteNonQuery() == 1, "Selection progress fixture was not written.");
        }

        string? ReadJson(long id)
        {
            using var db = BusinessDatabase.Open(path);
            using var command = db.CreateCommand();
            command.CommandText = "SELECT profile_json FROM character_profile_snapshots WHERE character_id=$id;";
            command.Parameters.AddWithValue("$id", id);
            return command.ExecuteScalar() as string;
        }
    }

    private static async Task<(byte[] Initial, byte[] Refreshed)> ReadSessionLists(long account, CharacterStore store,
        InventoryStore inventory, Action? beforeRefresh = null)
    {
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            var server = Serve();
            using var client = new TcpClient();
            await client.ConnectAsync(IPAddress.Loopback, ((IPEndPoint)listener.LocalEndpoint).Port, cancellation.Token);
            var peer = await Peer.OpenAsync(client.GetStream(), cancellation.Token);
            Require((await peer.ReadAsync(cancellation.Token)).SequenceEqual(CharacterPackets.SelectionAllowance(store.List(account).Count)),
                "Initial selection omitted its current creation allowance before list completion.");
            var first = await peer.ReadAsync(cancellation.Token);
            Require((await peer.ReadAsync(cancellation.Token)).SequenceEqual(CharacterPackets.Complete()),
                "Selection preview changed the independent completion/capability packet.");
            beforeRefresh?.Invoke();
            await peer.SendAsync(new PacketWriter(38752).Build(), cancellation.Token);
            Require((await peer.ReadAsync(cancellation.Token)).SequenceEqual(CharacterPackets.SelectionAllowance(store.List(account).Count)),
                "Selection refresh omitted its current creation allowance.");
            var refreshed = await peer.ReadAsync(cancellation.Token);
            Require((await peer.ReadAsync(cancellation.Token)).SequenceEqual(CharacterPackets.Complete()),
                "Refresh omitted selection completion.");
            await server;
            return (first, refreshed);

            async Task Serve()
            {
                using var client = await listener.AcceptTcpClientAsync(cancellation.Token);
                await using var connection = new GameConnection(client.GetStream());
                await connection.HandshakeAsync(cancellation.Token);
                var session = new CharacterSession(account, store, inventory);
                await session.SendListAsync(connection, cancellation.Token);
                var request = new PacketReader(await connection.ReceiveAsync(cancellation.Token)
                    ?? throw new InvalidDataException("Selection peer closed before C38752."));
                Require(await session.HandleAsync(request.U16(), request, connection, cancellation.Token),
                    "Real character session did not handle the list refresh.");
            }
        }
        finally { listener.Stop(); }
    }

    // Record boundaries are independently taken from Impact reader 0x141192620.
    private static void AssertList(byte[] packet, IReadOnlyList<Character> characters, InventoryStore? inventory,
        Func<Character, CharacterListProgress>? progress = null)
    {
        var reader = new PacketReader(packet);
        Require(reader.U16() == 60647 && reader.Byte() == 0 && reader.Byte() == characters.Count,
            "Preview changed selection stage or record count.");
        foreach (var character in characters)
        {
            Require(reader.U32() == character.Id && reader.String() == character.Name, "Preview changed record identity.");
            var current = progress?.Invoke(character) ?? CharacterListProgress.Initial;
            Require(reader.U16() == 1 && reader.U16() == current.Level && reader.U32() == 0 && reader.U32() == 0
                && reader.Byte() == 0 && reader.Byte() == 0 && reader.Byte() == 2
                && reader.U32() == character.ClassId && reader.U32() == current.SecondaryClassMask,
                "Preview lost current level/classes or changed independent record scalars.");
            Require(reader.Raw(32).SequenceEqual(character.Appearance) && reader.Byte() == 0,
                "Preview changed creation appearance or the independent post-appearance flag.");
            var snapshot = inventory?.Get(character.AccountId, character.Id) ?? new([], []);
            var groups = snapshot.Containers.Where(value => value.Kind == InventoryContainerKind.Equipment
                && value.GroupId <= 1).OrderBy(value => value.GroupId).ToArray();
            Require(reader.Byte() == groups.Length, "Preview equipment group count differs.");
            foreach (var group in groups)
            {
                var items = snapshot.Items.Where(value => value.ContainerId == group.Id).OrderBy(value => value.Slot).ToArray();
                Require(reader.Byte() == group.GroupId && reader.Byte() == items.Length,
                    "Preview used internal container ID or bag items as the native equipment group.");
                foreach (var item in items)
                {
                    Require(reader.U16() == item.Slot, "Preview shifted the native equipment slot.");
                    var itemWire = InventoryPackets.SlotUpdate(new(1, group.GroupId, item.Slot), item, Define).AsSpan(8).ToArray();
                    Require(reader.Raw(itemWire.Length).SequenceEqual(itemWire),
                        "Preview lost durability, binding, quality or another persisted DataItem field.");
                }
            }
            Require(reader.U16() == ushort.MaxValue && reader.U16() == 0 && reader.U16() == 8,
                "Preview shifted the three trailing record u16 fields.");
        }
        reader.End();
    }

    private static ItemDefinition? Define(uint id) => id switch
    {
        5100 => new(id, 1, 30, 5, null, "Synthetic ordinary weapon") { WireUsesDurability = true },
        5200 or 5201 or 5202 => new(id, 1, 30, 2, null, "Synthetic body costume")
        { WireUsesDurability = true, EquipmentGroup = 1, ItemType = 34 },
        5210 => new(id, 1, 30, 1, null, "Synthetic head costume") { WireUsesDurability = true, EquipmentGroup = 1 },
        5211 => new(id, 1, 30, 4, null, "Synthetic back costume") { WireUsesDurability = true, EquipmentGroup = 1 },
        5212 => new(id, 1, 30, 5, null, "Synthetic weapon costume") { WireUsesDurability = true, EquipmentGroup = 1 },
        5213 => new(id, 1, 30, 13, null, "Synthetic face costume") { WireUsesDurability = true, EquipmentGroup = 1 },
        _ => null
    };

    private static void EqualSnapshot(InventorySnapshot expected, InventorySnapshot actual) =>
        Require(expected.Containers.SequenceEqual(actual.Containers) && expected.Items.SequenceEqual(actual.Items),
            "Listing mutated persisted inventory.");

    private static void Expect<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new InvalidOperationException($"Expected {typeof(T).Name}.");
    }

    private static void Require(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
    }
}
