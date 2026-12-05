using System.Security.Cryptography;
using Impact.Map.Runtime;
using Impact.Persistence.Contracts;
using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;
using Impact.Service.Contracts;
using Impact.World.Operations;

internal static partial class MapRuntimeProductionRetirementTests
{
    private static void VerifyBaselineIncrementAndEquipment(ClientResourceCatalog resources, ClientItemCatalog items,
        CharacterInitialProfile profile, InventorySnapshot inventory)
    {
        VerifyTransferredEquipmentEventPrograms(resources, items);
        var game = Identity(ServiceKind.Game); var map = Identity(ServiceKind.Map);
        var owner = new CharacterOwnerIdentity(new(1, 1), game, 1, "projection-fixture");
        var actor = new SceneActorIdentity(new("projection-map", 0, 1, map), 1, Guid.NewGuid(), Guid.NewGuid());
        CommonOperationIdentity Root() => new(Guid.NewGuid(), Guid.NewGuid(), owner, actor,
            new("projection-fixture", 1, 1, new('a', 64), 1), CommonConsistency.OrdinaryMemory, null);
        var skills = new Dictionary<ushort, ushort>();
        var baseline = MapAssetProjection.CreateView(profile, inventory, 10, skills);
        var bag = new InventoryItem(9000, 1, 0, 0, 10534, 2);
        var changedProfile = profile with { CurrentHp = 17, Experience = 30,
            ExtendedProperties = new Dictionary<ushort, ulong> { [1] = 900 }, GuildMemberCurrency = 70,
            WeaponClassChangeReadyUtcMs = 1000, QuestDisabledMissions = [9], AdventureRoadNodes = [1] };
        var after = MapAssetProjection.CreateView(changedProfile, inventory with { Items = inventory.Items.Append(bag).ToArray() }, 11);
        var identity = Root();
        var update = MapAssetProjection.CreateUpdate(identity, baseline, after, 0);
        Require(!MapAssetProjection.HasProjectionChanges(update) && update.ProjectionRevision == 0
            && update.AssetRevision == 11 && update.Profile is null && update.EquipmentView is null
            && update.AttributeSources is null && update.EquipmentEvents is null && update.RegisteredSkills is null,
            "Game-only XP, balances, UI state, online HP or normal bags generated a Map projection replacement.");
        var wire = ArchiveJson.ToElement(update);
        var transported = ArchiveJson.DeserializeValue<MapAssetUpdate>(wire);
        var applied = MapAssetProjection.ApplyUpdate(baseline, 0, identity, transported);
        Require(applied.AssetRevision == 11 && applied.Profile.Experience == 0 && applied.Profile.CurrentHp == 0
            && applied.Profile.ExtendedProperties.Count == 0 && applied.EquipmentView.Containers.All(value => value.Kind == InventoryContainerKind.Equipment)
            && applied.EquipmentView.Items.All(value => value.InstanceId != bag.InstanceId)
            && MapAssetProjection.CombatInputsEqual(baseline, applied),
            "A typed no-facet update mirrored Game assets or lost its equivalent permanent baseline.");
        foreach (var changed in new[]
        {
            update with { OperationId = Guid.NewGuid() },
            update with { Owner = new(owner.Key, owner.Authority, owner.Epoch + 1, owner.Token) },
            update with { Actor = new(actor.Scene, actor.ActorId, actor.LeaseToken, Guid.NewGuid()) },
            update with { ExpectedProjectionRevision = 1 },
            update with { ProjectionRevision = 1 },
            update with { ExpectedAssetRevision = 12 },
            update with { AssetRevision = 9 }
        })
            RejectBusinessSource(() => MapAssetProjection.ApplyUpdate(baseline, 0, identity, changed),
                "foreign or nonmonotonic baseline-relative increment");
        var skillUpdate = MapAssetProjection.CreateUpdate(Root(), baseline, baseline with
        { AssetRevision = 11, RegisteredSkills = new Dictionary<ushort, ushort> { [5] = 1 } }, 0);
        Require(skillUpdate.RegisteredSkills is { Count: 1 } && MapAssetProjection.HasProjectionChanges(skillUpdate)
            && skillUpdate.ProjectionRevision == 1 && skillUpdate.Profile is null && skillUpdate.AttributeSources is null,
            "A genuine ability replacement did not advance only its own Map projection facet.");
        Console.WriteLine($"Map projection bytes: baseline={ArchiveJson.Canonicalize(ArchiveJson.ToElement(baseline)).Length}; "
            + $"Game-only increment={ArchiveJson.Canonicalize(wire).Length}; semantic empty delta and strict version binding verified.");

        var native = new ClientMainWeaponCatalog(resources, new ClientMainWeaponStrengtheningAdapter(resources, items.GetItem));
        var permanent = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new(resources));
        var combinations = new ClientEquipmentQualityComboCatalog(resources);
        Require(new ClientCurrentFuryCatalog(resources).TryGetDefinition(out var furyDefinition, out var furyReason),
            furyReason ?? "Canonical Fury timing fixture is unavailable.");
        var skillDefinition = new ClientTargetedSkillCatalog(resources).Get(51501, 1)
            ?? throw new InvalidDataException("Canonical axe skill timing fixture is unavailable.");
        var skillTiming = new ClientPlayerSkillTimingCatalog(resources);
        var timingInputs = new PlayerSkillTimingInputs(0, 0,
            checked((int)MathF.Round(float.Parse(skillDefinition.ClientCastIntervalTenthsRaw,
                System.Globalization.CultureInfo.InvariantCulture), MidpointRounding.AwayFromZero)),
            "Canonical permanent equipment plus explicit current Fury stage; no cooldown modifiers");
        var containers = new InventoryContainer[] { new(0, 30), new(1, 18, InventoryContainerKind.Equipment) };
        var armor = StarterInventory.ForClass(4).Select((entry, index) => new InventoryItem(index + 2, 1, 1,
            entry.Slot, entry.TemplateId, 1, entry.Durability, entry.BindFlags, entry.Field58)).ToArray();
        var axe = new InventoryItem(1, 1, 1, 5, 10002, 1, 100, Field58: 100);
        InventorySnapshot Equipment(InventoryItem? weapon) => new(containers, weapon is null ? armor : armor.Append(weapon).ToArray());
        var previous = new Dictionary<float, (MapAssetView View, PlayerWeaponResourceReceipt Receipt)>();
        foreach (var weapon in new InventoryItem?[] { axe, axe with { Durability = 99 }, axe with { Durability = 0 }, null })
        foreach (var fury in new[] { 0f }.Concat(furyDefinition!.Tiers.Select(value => value.AttackPercent)))
        {
            var snapshot = Equipment(weapon);
            var raw = profile with { CurrentHp = 73 };
            var projected = permanent.Rebuild(raw, snapshot);
            var view = MapAssetProjection.CreateView(projected.Profile, snapshot, 1, skills);
            var plan = view.Profile.AttributeBuildPlan!;
            var qualified = PlayerCombatEquipmentProjection.QualifyTransferredIdentity(native, combinations, view.Profile,
                view.EquipmentView, 1, plan);
            var active = new WeaponAttributePercentages(fury, 0, 0, 0, 0, 0);
            previous.TryGetValue(fury, out var preceding);
            var result = PlayerCombatEquipmentProjection.ComposeQualified(view.Profile, view.EquipmentView, plan,
                qualified, active, 17, native.GetDefaultOrdinaryRange(), activeProjection: preceding.Receipt);
            Require(native.TryRebuildEquipment(raw, snapshot, active, out var expected, out var reason),
                reason ?? "Native reference projection did not qualify.");
            var reference = expected ?? throw new InvalidDataException(reason ?? "Native reference projection was absent.");
            Require(result.EquipmentProjection!.OffensiveCache == reference.OffensiveCache
                && result.EquipmentProjection.DefensiveCache == reference.DefensiveCache && result.Profile.MaxHp == reference.Profile.MaxHp
                && result.Capability?.Weapon == reference.MainWeapon?.Weapon
                && result.Capability?.ActionId == reference.MainWeapon?.ActionId
                && result.Capability?.AttackAttribute == reference.MainWeapon?.AttackAttribute,
                "Transferred permanent sources changed shared core/rounding, main identity, action or attack element.");
            if (weapon is null)
                Require(result.Capability is null && result.UnarmedCapability is { ActionId: 1020 },
                    "Explicit empty main hand retained an armed capability or lost its qualified unarmed action.");
            else if (weapon.Durability == 100 && fury == 0)
                Require(result.Profile.DerivedField72 == 332, "Plain canonical axe/starter damage drifted from the established reference.");
            if (weapon is { Durability: 100 } && result.Capability is { } castWeapon)
            {
                Require(skillTiming.TryCreateQualified(castWeapon, new byte[32], skillDefinition,
                    1.5f, .5f, timingInputs, out var cast, out var timingReason)
                    && cast.SourceCache == castWeapon.SourceCache
                    && cast.Attacker == ClientMainWeaponCatalog.ComposeSkillAttacker(castWeapon),
                    $"Canonical skill timing mixed permanent and active Fury stages: fury={fury}; reason={timingReason}.");
                if (fury > 0)
                    Require(!skillTiming.TryCreateQualified(view.Profile, new byte[32], skillDefinition,
                        ClientMainWeaponCatalog.ComposeSkillAttacker(castWeapon), castWeapon.SourceCache,
                        1.5f, .5f, timingInputs, out _, out var mismatch)
                        && mismatch == "skill-timing-source-cache-mismatch",
                        "The explicit timing core accepted a permanent profile paired with a Fury-composed cache.");
            }
            if (preceding.Receipt is not null && preceding.View is not null && MapAssetProjection.AttributeInputsEqual(preceding.View, view)
                && preceding.Receipt.ActiveAttributePercentages == active)
                Require(ReferenceEquals(result.EquipmentProjection.OffensiveCache, preceding.Receipt.EquipmentProjection!.OffensiveCache),
                    "An unchanged permanent plan and Fury rate recalculated the active core for a durability-only identity update.");
            previous[fury] = (view, result);
        }
        var buffPlan = permanent.Rebuild(profile with { CurrentHp = 73 }, Equipment(axe)).Profile.AttributeBuildPlan!;
        var factory = buffPlan.CreateFactory(17);
        var buff = new AttributeSource(AttributeSourceKind.Buff, "projection-expiry-fixture");
        var now = DateTimeOffset.UnixEpoch;
        factory.ReplaceSource(buff, [factory.Create(buff, 1, "basic.flat.attack", 30,
            PlayerAttributeMacroFactory.EquipmentAdd, now.AddSeconds(1))]);
        var activeBuff = factory.ReadSnapshot(now);
        buffPlan.Publish(factory);
        Require(factory.ReadSnapshot(now).Core!.MainWeaponAttack == activeBuff.Core!.MainWeaponAttack
            && factory.ReadSnapshot(now.AddSeconds(1)).Core!.MainWeaponAttack == 332
            && activeBuff.Core.MainWeaponAttack > 332,
            "Permanent-source publication removed a live Buff stage or retained its expired contribution.");
    }

    private static async Task<MapGameBusinessResult> VerifyLocalSourceCompletion(MapCommonParticipantAdapter adapter,
        MapRuntime runtime, CommonOperationCoordinator coordinator, CommonParticipantJournal local,
        ServiceInstanceIdentity game, MapGameBusinessRequest source, MapAssetView view, long sequence, bool abort,
        MemoryOutput output)
    {
        var bytes = ArchiveJson.Canonicalize(ArchiveJson.ToElement(source));
        var hash = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        var identity = new CommonOperationIdentity(source.OperationId, Guid.NewGuid(), source.Binding.Owner, source.Binding.Actor,
            new("map/gamebusiness", 1, 1, hash, bytes.Length), CommonConsistency.OrdinaryMemory, null);
        var participant = CommonParticipantIdentity.ForCharacter(identity.Owner);
        var plan = new CommonOperationPlan(identity, [participant]);
        var reference = new MapGameBusinessSourceReference(source.OperationId, source.Binding, source.SourceSequence,
            source.Facts.BeforeAssetRevision, identity.FixedProposal);
        Require(ReferenceEquals(runtime.ResolveGameBusinessSource(identity, reference), source),
            "The single Game participant did not retain its actual original Map source.");
        var baseline = MapAssetProjection.Freeze(view with { AssetRevision = source.Facts.BeforeAssetRevision });
        var frame = GmChatPackets.Reply("Game-only-source-" + sequence);
        var update = MapAssetProjection.CreateUpdate(identity, baseline, view with { BusinessFrames = [frame] }, 0);
        Require(!MapAssetProjection.HasProjectionChanges(update), "The Game-only terminal fixture unexpectedly changed Map facets.");
        coordinator.Admit(plan, sequence, bytes.Length);
        var prepared = local.Prepare(plan, participant, sequence, Guid.NewGuid(), source.Facts.BeforeAssetRevision, hash, bytes.Length);
        coordinator.RecordPrepared(game, prepared);
        if (abort)
        {
            var decision = coordinator.Decide(identity, Guid.NewGuid(), CommonDecisionKind.Abort);
            local.ObserveDecision(game, decision, participant);
            coordinator.RecordAborted(game, local.RecordAborted(identity, participant));
        }
        else
        {
            var decision = coordinator.Decide(identity, Guid.NewGuid(), CommonDecisionKind.Commit);
            local.ObserveDecision(game, decision, participant);
            coordinator.RecordApplied(game, local.RecordApplied(identity, participant, view.AssetRevision));
            var finalize = coordinator.DecideFinalize(identity, Guid.NewGuid());
            local.ObserveFinalize(game, finalize, participant);
            var completion = coordinator.RecordFinalized(game, local.RecordFinalized(identity, participant))!;
            coordinator.RecordCompletionConfirmed(game, local.ConfirmCompletion(game, completion, participant));
        }
        var completed = coordinator.Resolve(identity)!;
        var request = new MapGameLocalCompletionRequest(reference, completed, update);
        request.Validate();
        bool IsFixedFrame(byte[] value) => value.AsSpan().SequenceEqual(frame);
        var beforeFrames = output.Frames.Count(IsFixedFrame);
        var beforePublications = output.CommonPublications.Count;
        var beforeMap = adapter.Capture(identity.Actor).Operations.Count;
        var budgetField = typeof(MapCommonParticipantAdapter).GetField("dataBytes",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
            ?? throw new InvalidDataException("Actual Map data-lane byte accounting field is unavailable.");
        var budgetGate = typeof(MapCommonParticipantAdapter).GetField("admission",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.GetValue(adapter)
            ?? throw new InvalidDataException("Actual Map data-lane accounting gate is unavailable.");
        long RetainedBytes()
        {
            lock (budgetGate) return (long)(budgetField.GetValue(adapter)
                ?? throw new InvalidDataException("Actual Map data-lane byte accounting value is unavailable."));
        }
        var beforeBytes = RetainedBytes();
        var terminalBytes = checked(beforeBytes + CommonOperationMetadataBudget.EstimateSourceObservation(identity));
        foreach (var changed in new[]
        {
            request with { Source = reference with { SourceSequence = reference.SourceSequence + 1 } },
            request with { Update = update with { Owner = new(identity.Owner.Key, identity.Owner.Authority,
                identity.Owner.Epoch + 1, identity.Owner.Token) } },
            request with { Update = update with { ExpectedProjectionRevision = 1, ProjectionRevision = 1 } },
            request with { Update = update with { Profile = view.Profile } },
            request with { Update = update with { SceneChange = new() { CurrentHp = 1 } } }
        })
            await RejectRelease(() => adapter.CompleteGameLocalAsync(game, changed),
                "Game-only completion accepted a foreign source, wrong baseline or scene mutation.");
        if (!abort)
            await RejectRelease(() => adapter.CompleteGameLocalAsync(game, request with
                { Completed = completed with { CompletionConfirmed = [] } }),
                "Game-only completion accepted an unconfirmed local Commit.");
        else
            await RejectRelease(() => adapter.CompleteGameLocalAsync(game, request with
                { Completed = completed with { Aborted = [] } }),
                "Game-only source was released without the actual unique Game Abort receipt.");
        Require(output.Frames.Count(IsFixedFrame) == beforeFrames && output.CommonPublications.Count == beforePublications,
            "A rejected Game-only terminal request published frames or replaced the original source.");
        Require(RetainedBytes() == beforeBytes,
            "A bad Game-only source, baseline or terminal proof leaked Map data-lane capacity.");
        await adapter.CompleteGameLocalAsync(game, ArchiveJson.DeserializeValue<MapGameLocalCompletionRequest>(ArchiveJson.ToElement(request)));
        Require(adapter.Capture(identity.Actor).Operations.Count == beforeMap,
            "A Game-only terminal observation fabricated a Map participant operation.");
        var actualFrames = output.Frames.Count(IsFixedFrame);
        Require(actualFrames == beforeFrames + (abort ? 0 : 1)
            && output.CommonPublications.Count == beforePublications + (abort ? 0 : 1)
            && (abort || output.CommonPublications.Last() == (source.ReceiveSequence, source.OperationId)),
            "Actual single Game Commit/Abort lost its fixed result, published an aborted candidate or changed input/root binding.");
        Require(RetainedBytes() == terminalBytes,
            "A completed Game-only Commit/Abort retained its full request/proof flight instead of exactly one source observation.");
        await adapter.CompleteGameLocalAsync(game, request);
        Require(output.Frames.Count(IsFixedFrame) == actualFrames && output.CommonPublications.Count == beforePublications + (abort ? 0 : 1),
            "An exact Game-only terminal replay published twice.");
        Require(RetainedBytes() == terminalBytes,
            "An exact Game-only terminal replay charged source-observation or in-flight bytes twice.");
        await RejectRelease(() => adapter.CompleteGameLocalAsync(game, request with
            { Update = update with { BusinessFrames = [GmChatPackets.Reply("changed-result")] } }),
            "A completed Game-only root accepted changed result frames on replay.");
        Require(RetainedBytes() == terminalBytes,
            "A rejected changed-result terminal replay leaked or discarded the original source-observation capacity.");
        Require(adapter.Unresolved == 0, "A terminal Game-only source left unresolved Map publication metadata.");
        return new(source.OperationId, true, !abort, "Actual Game-only source terminal proof verified.", completed.Completion);
    }
}
