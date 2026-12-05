using System.Buffers.Binary;
using Impact.Map.Runtime;
using Impact.Server.Domain;
using Impact.Server.Domain.Quests;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Persistence.Archive;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;
using Impact.Service.Contracts;

internal static partial class WeaponGemBusinessTests
{
    private const string Absent = "work/tmp/weapon-jade-no-storage.db";
    internal static Task Run()
    {
        var resources = Resources();
        var items = new ClientItemCatalog(new(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256), resources);
        var gems = new ClientWeaponGemCatalog(resources);
        var main = new ClientMainWeaponCatalog(resources, new ClientMainWeaponStrengtheningAdapter(resources, items.GetItem));
        var attributes = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, main);
        var growth = new CharacterExperienceStore(new(resources), attributes);
        var inventory = new InventoryStore(Absent, items.GetItem);
        var weapons = new PlayerWeaponResourceStore(Absent, main);
        var business = new GameWeaponGemBusiness(inventory, weapons, gems);
        var bag = new InventorySnapshot([new(0, 30), new(1, 32, InventoryContainerKind.Equipment), WeaponGemInventory.Container(gems.Capacity)], []);
        var profile = growth.PreviewSetLevel(CharacterInitialProfile.Create(4), bag, 6).Durable;
        var prototype = InventoryItemFactory.CreateBase(items.GetItem(130101)!, 191) with { InstanceId = 900, Slot = 0 };
        var state = new CharacterAssetSnapshot(bag with { Items = [prototype] }, profile, 1, 0, 0);
        Reject(state, WeaponGemPackets.EquipRequest, Equip(0, 0, 0));
        state = state with { Profile = CharacterFeatures.Grant(profile, CharacterFeatures.WeaponGems) };
        var equipped = Plan(state, WeaponGemPackets.EquipRequest, Equip(0, 0, 0));
        var gem = equipped.Inventory.Items.Single();
        Require(gem.InstanceId == prototype.InstanceId && gem.CharacterId == 191 && gem.ContainerId == WeaponGemInventory.ContainerId
            && gem.Slot == 0 && equipped.Profile.MaxHp == profile.MaxHp + 14 && equipped.Profile.DerivedField72 == profile.DerivedField72 + 66,
            "Task jade did not preserve its owned instance and contribute canonical HP/attack.");
        Require(MapGameBusinessMessages.Contains(WeaponGemPackets.EquipRequest) && MapGameBusinessMessages.Contains(WeaponGemPackets.UnequipRequest),
            "Modern Map ingress does not admit the native gem family.");
        VerifyState(equipped.Result.BusinessFrames.Single(p => Id(p) == WeaponGemPackets.StateMessage), gems.Capacity, 130101);
        Require(equipped.Result.BusinessFrames.Where(p => Id(p) == InventoryPackets.SlotUpdateMessage)
            .All(p => BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(2)) != 2), "Gem state was encoded as ordinary inventory kind2.");
        var source = Adopt(state, equipped);
        var removed = Plan(source, WeaponGemPackets.UnequipRequest, Unequip(0));
        Require(removed.Inventory.Items.Single().InstanceId == prototype.InstanceId
            && removed.Inventory.Items.Single().ContainerId == 0 && removed.Profile.MaxHp == profile.MaxHp
            && removed.Profile.DerivedField72 == profile.DerivedField72,
            "Unequip rerolled the item or left a permanent attribute contribution.");
        Reject(Adopt(source, removed), WeaponGemPackets.UnequipRequest, Unequip(0));
        Reject(state, WeaponGemPackets.EquipRequest, Equip(0, 0, checked((ushort)(gems.Capacity - 1))));
        var swappedSource = source with { Inventory = source.Inventory with { Items = [gem, prototype with { InstanceId = 901, Slot = 1 }] } };
        var swapped = Plan(swappedSource, WeaponGemPackets.EquipRequest, Equip(0, 1, 0));
        Require(swapped.Inventory.Items.Single(i => i.InstanceId == 900).ContainerId == 0
            && swapped.Inventory.Items.Single(i => i.InstanceId == 901).ContainerId == WeaponGemInventory.ContainerId,
            "Gem replacement lost the displaced item instead of using a swap.");
        var full = source with { Inventory = source.Inventory with { Items = source.Inventory.Items.Concat(
            Enumerable.Range(0, 30).Select(slot => prototype with { InstanceId = 1000 + slot, Slot = (ushort)slot })).ToArray() } };
        Reject(full, WeaponGemPackets.UnequipRequest, Unequip(0));
        Expect<InventoryOperationException>(() => GameInventoryBusiness.Address(state.Inventory, new(2, 0, 0)));
        var restored = ArchiveDomainJson.Decode<CharacterInitialProfile>(ArchiveDomainJson.Encode(equipped.Profile));
        Require(CharacterFeatures.Has(restored, CharacterFeatures.WeaponGems), "Archive profile serialization lost the feature reward.");
        Require(weapons.ProjectSnapshot(restored, equipped.Inventory).Profile.MaxHp == equipped.Profile.MaxHp,
            "Reentry attribute rebuilding duplicates or loses jade stats.");

        var family = resources.GetAll("C_Item.ini").Where(row => row.Fields[8] == "119").ToArray();
        var eligible = 0; var aboveNormalLevel = 0; var blocked = new List<string>();
        foreach (var row in family)
        {
            var definition = gems.Get(row.ClientId!.Value);
            var item = InventoryItemFactory.CreateBase(items.GetItem(definition.Id)!, 191) with { InstanceId = 2000 + definition.Id, Slot = 0 };
            var level = (ushort)Math.Max(6, (int)definition.RequiredLevel);
            if (level > CharacterExperiencePolicy.MaximumNormalLevel)
            {
                var capped = CharacterFeatures.Grant(growth.PreviewSetLevel(profile, bag, CharacterExperiencePolicy.MaximumNormalLevel).Durable, CharacterFeatures.WeaponGems);
                Reject(new(bag with { Items = [item] }, capped, 1, 0, 0), WeaponGemPackets.EquipRequest, Equip(0, 0, 0));
                aboveNormalLevel++; continue;
            }
            var templateProfile = definition.ActiveWeaponClass == 0 ? profile : CharacterInitialProfile.Create(definition.ActiveWeaponClass);
            var baseline = CharacterFeatures.Grant(growth.PreviewSetLevel(templateProfile, bag, level).Durable, CharacterFeatures.WeaponGems);
            var candidate = new CharacterAssetSnapshot(bag with { Items = [item] }, baseline, 1, 0, 0);
            CharacterAssetMutation<MapAssetView> accepted, back;
            try
            {
                accepted = Plan(candidate, WeaponGemPackets.EquipRequest, Equip(0, 0, 0));
                back = Plan(Adopt(candidate, accepted), WeaponGemPackets.UnequipRequest, Unequip(0));
            }
            catch (InvalidDataException error) { blocked.Add($"type119/{definition.Id}: {error.Message}"); continue; }
            Require(back.Profile.MaxHp == baseline.MaxHp && back.Profile.DerivedField72 == baseline.DerivedField72
                && back.Inventory.Items.Single().InstanceId == item.InstanceId, $"type119/{definition.Id}: ownership/stat retirement failed.");
            eligible++;
        }
        foreach (var diagnostic in blocked) Console.WriteLine("BLOCKED " + diagnostic);
        Require(blocked.Count == 0, $"Weapon jade family still has {blocked.Count} blocked definitions.");
        var quests = new ClientQuestCatalog(resources);
        var mission = quests.Get(3242)!;
        Require(mission.FeatureRewards.SequenceEqual(new[] { CharacterFeatures.WeaponGems })
            && !mission.Scripts[QuestPhase.RewardAction].Raw.Contains("Unlock", StringComparison.Ordinal),
            "Task reward did not add a server feature reward or rewrote canonical client bytes.");
        var repaired = quests.RestoreCompletedFeatures(profile, [3242]);
        Require(CharacterFeatures.Has(repaired, CharacterFeatures.WeaponGems)
            && quests.RestoreCompletedFeatures(repaired, [3242]) == repaired,
            "Already-delivered task feature reconciliation is missing or non-idempotent.");
        var questStore = NativeQuestStore.CreateCurrent(Absent, resources, inventory, attributes);
        var objectives = mission.Scripts[QuestPhase.Objective].Instructions.ToDictionary(i => new QuestObjectiveKey(3242, i.Slot),
            i => long.Parse(i.Arguments[1]));
        var settlement = state with { Profile = profile, Inventory = bag, Quests = CharacterQuestAssetState.Empty with
        { Progress = new Dictionary<uint, QuestProgress> { [3241] = new(3241, QuestStatus.Completed, 1), [3242] = new(3242, QuestStatus.Ready, 1) },
            Objectives = objectives } };
        var reward = questStore.PlanOperationMemory(Context(settlement), 161, 191, 3242, QuestOperation.TurnIn);
        Require(reward.Result.Commit.Planning.Success && CharacterFeatures.Has(reward.Profile, CharacterFeatures.WeaponGems)
            && reward.Inventory.Items.Any(i => i.TemplateId == 130101) && reward.Quests!.Progress[3242].Status == QuestStatus.Completed,
            "The real task turn-in did not atomically commit the feature and jade reward.");
        var duplicate = questStore.PlanOperationMemory(Context(settlement with { Profile = reward.Profile, Inventory = reward.Inventory, Quests = reward.Quests! }),
            161, 191, 3242, QuestOperation.TurnIn);
        Require(!duplicate.Result.Commit.Planning.Success && !duplicate.Changed, "Reward replay re-granted the jade or feature.");
        VerifySharedEffects(resources);
        Require(!File.Exists(Absent), "Pure gem operations opened a business database.");
        Console.WriteLine($"Weapon gem family definitions={family.Length}; equip/unequip={eligible}; normal-level-gate rejection={aboveNormalLevel}; slots={gems.Capacity}; feature reward missions={quests.GetAll().Count(q => q.FeatureRewards.Count != 0)}");
        return Task.CompletedTask;

        CharacterAssetMutation<MapAssetView> Plan(CharacterAssetSnapshot current, ushort message, byte[] body) =>
            business.Plan(message, new(body), Context(current), Request(current, message, body));
        void Reject(CharacterAssetSnapshot current, ushort message, byte[] body)
        {
            try { Plan(current, message, body); }
            catch (Exception error) when (error is InvalidDataException or InventoryOperationException)
            { Require(business.Rejected(message, current, 191, error)[0].SequenceEqual(RequestFailurePackets.Failure(message)), "Rejection lost its native failure response."); return; }
            throw new InvalidOperationException("Invalid gem operation succeeded.");
        }
    }

    internal static async Task PgReload()
    {
        var resources = Resources(); var gems = new ClientWeaponGemCatalog(resources);
        var items = new ClientItemCatalog(new(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256), resources);
        var main = new ClientMainWeaponCatalog(resources, new ClientMainWeaponStrengtheningAdapter(resources, items.GetItem));
        var attributes = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, main);
        var growth = new CharacterExperienceStore(new(resources), attributes);
        await using var fixture = await DevelopmentDatabaseTestFixture.CreateAsync("weapon-gem-reload");
        using var scope = fixture.Enter(); var account = fixture.CreateAccount("gems"); var character = fixture.CreateCharacter(account, 0, "宝玉恢复");
        new CharacterProgressStore(fixture.Target).GetOrCreate(character);
        var inventory = new InventoryStore(fixture.Target, items.GetItem);
        inventory.EnsureInitial(account, character.Id, "weapon-gem-reload", [new(0, 30), new(1, 32, InventoryContainerKind.Equipment), WeaponGemInventory.Container(gems.Capacity)], []);
        var assets = fixture.Target.EnableAssets(new(SaveIntervalMs: 30000, MaximumUnsavedAgeMs: 30000));
        var session = Guid.NewGuid(); await assets.AttachAsync(account, character.Id, session);
        try
        {
            assets.Mutate(account, character.Id, context =>
            {
                var profile = CharacterFeatures.Grant(growth.PreviewSetLevel(context.State.Profile, context.State.Inventory, 6).Durable, CharacterFeatures.WeaponGems);
                var item = InventoryItemFactory.CreateBase(items.GetItem(130101)!, character.Id) with
                { InstanceId = context.AllocateItem(), ContainerId = WeaponGemInventory.ContainerId, Slot = 0 };
                var after = context.State.Inventory with { Items = [item] };
                profile = new PlayerWeaponResourceStore(Absent, main).ProjectSnapshot(profile, after).Profile;
                return new CharacterAssetMutation<long>(after, profile, item.InstanceId);
            });
            var before = await assets.ReadAsync(account, character.Id);
            await assets.FlushAsync(character.Id); await assets.DetachAsync(character.Id, session);
            session = Guid.NewGuid(); await assets.AttachAsync(account, character.Id, session);
            var reloaded = await assets.ReadAsync(account, character.Id);
            Console.WriteLine("PG gem before=" + System.Text.Json.JsonSerializer.Serialize(before.Inventory.Items.Single())
                + "; after=" + System.Text.Json.JsonSerializer.Serialize(reloaded.Inventory.Items.Single())
                + $"; feature={CharacterFeatures.Has(reloaded.Profile, CharacterFeatures.WeaponGems)}; hp={before.Profile.MaxHp}/{reloaded.Profile.MaxHp}");
            Require(reloaded.Inventory.Items.Single() == before.Inventory.Items.Single()
                && CharacterFeatures.Has(reloaded.Profile, CharacterFeatures.WeaponGems)
                && reloaded.Profile.MaxHp == before.Profile.MaxHp,
                "Async Archive save/reload lost the gem instance, ownership, feature or permanent attributes.");
        }
        finally { await assets.DetachAsync(character.Id, session); }
    }
    private static ClientResourceCatalog Resources() => new("work/runtime/sqlite/impact_client_18_0_1_58.db",
        ClientPlayerAttributeCatalog.CurrentGameSha256, ClientPlayerAttributeCatalog.CurrentPackageIndexSha256);
    private static CharacterAssetMutationContext Context(CharacterAssetSnapshot state) => new(state, () => 9000,
        () => throw new InvalidOperationException("No cold storage in gem planning."), _ => false, _ => false);
    private static CharacterAssetSnapshot Adopt(CharacterAssetSnapshot source, CharacterAssetMutation<MapAssetView> mutation) =>
        source with { Inventory = mutation.Inventory, Profile = mutation.Profile };
    private static MapGameBusinessRequest Request(CharacterAssetSnapshot state, ushort message, byte[] body)
    {
        ServiceInstanceIdentity Identity(ServiceKind kind) => new(kind, Guid.NewGuid(), Guid.NewGuid());
        var game = Identity(ServiceKind.Game); var map = Identity(ServiceKind.Map); var gateway = Identity(ServiceKind.Gateway);
        var owner = new CharacterOwnerIdentity(new(161, 191), game, 1, "weapon-gem-repro");
        var actor = new SceneActorIdentity(new("2", 0, 1, map), 191, Guid.NewGuid(), Guid.NewGuid());
        var connection = new GatewayConnectionIdentity(gateway, 1, Guid.NewGuid(), ClientEndpoint.Zone);
        var facts = new MapGameBusinessFacts(Math.Min(17u, state.Profile.MaxHp), state.Profile.MaxHp, state.Profile.MaxHp,
            state.Profile.Level, 0, 10000, 1, new(0, 0), SceneKnownEnchantState.KnownEmpty, [])
        { ItemsAllowed = true, CharacterProgressAllowed = true };
        return new(Guid.NewGuid(), new(owner, actor, connection, 1, map, Guid.NewGuid()), 1,
            new PacketWriter(message).Raw(body).Build(), facts);
    }
    private static byte[] Equip(ushort group, ushort slot, ushort gem) => new PacketWriter(0).U16(group).U16(slot).U16(gem).Build()[2..];
    private static byte[] Unequip(ushort slot) => new PacketWriter(0).U16(slot).Build()[2..];
    private static void VerifyState(byte[] packet, ushort capacity, uint item)
    {
        var r = new PacketReader(packet); Require(r.U16() == WeaponGemPackets.StateMessage && r.U32() == 191, "Wrong native gem state identity.");
        Require(r.U16() == capacity, "Wrong slot vector width."); for (ushort slot = 0; slot < capacity; slot++) Require(r.U16() == slot, "Wrong gem slot order.");
        for (var vector = 0; vector < 6; vector++)
        { Require(r.U16() == capacity, "Each native vector needs an independent u16 count."); for (var slot = 0; slot < capacity; slot++)
            Require(r.U32() == (vector == 0 && slot == 0 ? item : 0), "Gem template/combo/strength vector differs."); }
        r.End();
    }
    private static ushort Id(byte[] value) => BinaryPrimitives.ReadUInt16LittleEndian(value);
    private static void Expect<T>(Action action) where T : Exception { try { action(); } catch (T) { return; } throw new InvalidOperationException($"Expected {typeof(T).Name}."); }
    private static void Require(bool value, string reason) { if (!value) throw new InvalidOperationException(reason); }
}
