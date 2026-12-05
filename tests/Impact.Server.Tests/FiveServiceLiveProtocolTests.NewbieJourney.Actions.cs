using System.Buffers.Binary;
using System.Diagnostics;
using Impact.Server.Domain;
using Impact.Server.Domain.Quests;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class FiveServiceLiveProtocolTests
{
    private sealed partial class Role
    {
        private async Task JourneyMonsterObjective(QuestDefinition mission, QuestInstruction goal, ClientSceneCatalog scenes,
            ClientResourceCatalog resources, ClientItemCatalog items)
        {
            var biology = uint.Parse(goal.Arguments[0]);
            if(!scenes.GetMap(map)!.Biology.Any(p => p.BiologyClientId==biology)
                && !partyActorBiology.Any(p => p.Value==biology))
            {
                var destinations=resources.GetMapsContainingBiology(biology);
                Require(destinations.Count==1,$"Objective producer map is missing or ambiguous: biology={biology},actual={map}.");
                await JourneyTravelToMap(destinations[0],resources);
            }
            var treasure = goal.Name == "MonsterTreasureGot";
            var combatPlacement=scenes.GetMap(map)!.Biology.FirstOrDefault(p => p.BiologyClientId==biology);
            if(combatPlacement is not null && !LocalSceneInteraction.IsGatherable(combatPlacement.Definition))
                await JourneyRecoverBeforeCombat(resources,items,scenes,TimeSpan.FromMinutes(10));
            var requested = uint.Parse(goal.Arguments[treasure ? 3 : 1]);
            var key = ((ulong)mission.Id << 48) | (1UL << 32) | biology;
            bool Complete() => treasure ? journeyItems.Where(p => p.Key.Kind == 0 && p.Value.Template == uint.Parse(goal.Arguments[2])).Sum(p => p.Value.Quantity) >= requested
                : journeyGoals.GetValueOrDefault(key) >= requested;
            for (var attempt = 0; !Complete() && attempt < 20; attempt++)
            {
                var placements = scenes.GetMap(map)!.Biology.Where(p => p.BiologyClientId == biology)
                    .OrderBy(p => Math.Pow(p.X - x, 2) + Math.Pow(p.Y - y, 2)).ToArray();
                Require(placements.Length != 0, $"No canonical producer placement for objective biology={biology} map={map}.");
                var gathering = LocalSceneInteraction.IsGatherable(placements[0].Definition);
                var target = await JourneyActor(biology, placements[0]);
                var point = JourneyPosition(target);
                await JourneyMove(new(point.X + .5f, point.Y), "journey-objective");
                point = JourneyPosition(target);
                await JourneyMove(point, "journey-objective-follow");
                var beforeCount = treasure ? journeyItems.Where(p => p.Key.Kind == 0 && p.Value.Template == uint.Parse(goal.Arguments[2])).Sum(p => p.Value.Quantity)
                    : journeyGoals.GetValueOrDefault(key);
                bool Credited() => treasure ? journeyItems.Where(p => p.Key.Kind == 0 && p.Value.Template == uint.Parse(goal.Arguments[2])).Sum(p => p.Value.Quantity) > beforeCount
                    : journeyGoals.GetValueOrDefault(key) > beforeCount;
                bool IsCredit(byte[] packet)
                {
                    if (Id(packet) == RequestFailurePackets.FailureMessage) return true;
                    if (Id(packet) == QuestPackets.ProgressMessage && packet.Length >= 13 && packet[2] == 1)
                    {
                        var raw = BinaryPrimitives.ReadUInt64LittleEndian(packet.AsSpan(3));
                        var expected = ((ulong)mission.Id << 48) | ((treasure ? 2UL : 1UL) << 32) | biology;
                        if (raw == expected && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(11)) > beforeCount) return true;
                    }
                    if (!treasure) return false;
                    var item = uint.Parse(goal.Arguments[2]);
                    if (Id(packet) == InventoryPackets.SlotUpdateMessage && packet.Length >= 14)
                        return BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(2)) == 0
                            && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(8)) == item
                            && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(12)) > beforeCount;
                    return false;
                }
                using var receipt = zone!.Observe(IsCredit, 8);
                using var producerEnded = gathering ? zone.Observe(p =>
                    Id(p) == SceneEntityPackets.RemoveMessage && p.Length == 6
                        && BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(2)) == target
                    || Id(p) == ActorStatePackets.ControlFlagsMessage && p.Length == 11
                        && BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(2)) == target
                        && (BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(6)) & ActorStatePackets.DeadActorFlag) != 0, 4) : null;
                var tools = new ClientItemUseCatalog(resources, itemCatalog: items);
                var tool = journeyItems.Where(p => p.Key.Kind == 0).Select(p => (Item: p.Value.Template, Definition: tools.LookupTargetTool(p.Value.Template).Definition))
                    .FirstOrDefault(p => p.Definition is not null && p.Definition.Checks.Any(c => biology >= c.Minimum && biology <= c.Maximum));
                if (tool.Definition is not null)
                {
                    Console.WriteLine($"Journey target tool {tool.Item} -> actor={target}, biology={biology}.");
                    await JourneyUse(tool.Item, target);
                }
                else if (gathering)
                {
                    var skill = new ClientGatherSkillCatalog(resources).Definitions.OrderBy(s => s.SkillId).First();
                    await zone.Send(new PacketWriter(CombatRequests.TargetedSkillMessage).U16(skill.SkillId).U32(target).U16(0).Build());
                }
                else
                {
                    Console.WriteLine($"Journey ordinary combat actor={target}, biology={biology}, hp={partyTargetHp.GetValueOrDefault(target)}.");
                    await zone.Send(new PacketWriter(TargetSelectionRequests.SelectionMessage).U32(target).Build());
                    // Native ordinary mode0 is one attack input, not a server
                    // auto-combat toggle. Repeat the client input on its clock.
                    var budget = Stopwatch.GetTimestamp();
                    var skillCatalog = new ClientSkillCatalog(resources);
                    var learned = partyLearned.Where(p => p.Value > 0).Select(p => skillCatalog.GetByClientId(p.Key))
                        .Where(s => s is not null && s.ClassMask != 0 && (s.ClassMask & (uint)Character.ClassId) != 0
                            && s.Targeting?.TargetMode == 4).Select(s => s!).OrderBy(s => s.MainRequiredLevel).ThenBy(s => s.SkillId).ToArray();
                    var useSkills = partyTargetMaxHp.GetValueOrDefault(target) > CaptureBossHealth().Maximum * 4 && learned.Length > 0;
                    for (var swing = 0; swing < 300 && Stopwatch.GetElapsedTime(budget).TotalMinutes < 20
                        && !Credited() && partyTargetHp.GetValueOrDefault(target) > 0; swing++)
                    {
                        Require(BossOwnHp > 0, "Natural combat player died; no GM recovery performed.");
                        await JourneyDrinkIfNeeded(tools);
                        point = JourneyPosition(target);
                        await JourneyMove(point, "journey-combat-follow");
                        if (useSkills)
                        {
                            await JourneyWaitControls(CandidateEffectControl.NoMagic,CandidateEffectControl.NoKungfu);
                            var skill = learned[swing % learned.Length];
                            var beforeHp = partyTargetHp.GetValueOrDefault(target);
                            var cast = await ProbeWhipSkill(skill,[target],swing+1,3500);
                            if(await JourneyRecoverNativeControlRace(cast)) continue;
                            Require(!cast.Rejected,$"Real learned skill rejected: skill={skill.SkillId},target={target}; see native frames.");
                            Console.WriteLine($"Journey real skill={skill.SkillId}; accepted={cast.Accepted}; targetHP={beforeHp}->{partyTargetHp.GetValueOrDefault(target)}; ownHP={BossOwnHp}; delta={cast.TargetHpDelta}.");
                            continue;
                        }
                        await WaitBossOrdinaryReady(this,journeyWire,target,budget,1200,"newbie-journey");
                        await JourneyWaitControls(CandidateEffectControl.NoAttack);
                        var sent = Stopwatch.GetTimestamp();
                        await zone.Send(new PacketWriter(CombatRequests.OrdinaryAttackMessage).U32(target).Byte(0).Build());
                        try { await WaitBossOrdinaryFirstOutcome(this,journeyWire,target,sent,20000,
                            () => Stopwatch.GetElapsedTime(budget).TotalSeconds<1200); }
                        catch (InvalidOperationException) when (BossOwnHp > 0 && partyTargetHp.GetValueOrDefault(target) == 0)
                        {
                            // Death/quest publication can precede the ordinary
                            // observer's cut. Require this owner's actual PMS
                            // credit below; death alone never passes the goal.
                            Console.WriteLine("Journey target died; awaiting the exact owned objective receipt.");
                            break;
                        }
                        Console.WriteLine($"Journey swing={swing + 1}; targetHP={partyTargetHp.GetValueOrDefault(target)}; ownHP={BossOwnHp}.");
                    }
                    Require(Credited() || partyTargetHp.GetValueOrDefault(target) == 0,
                        $"Natural combat budget ended: mission={mission.Id},actor={target},remainingHP={partyTargetHp.GetValueOrDefault(target)},ownHP={BossOwnHp}; no forced death substituted.");
                }
                using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(75));
                var observed = (await receipt.ReadAsync(deadline.Token)).Payload;
                Require(Id(observed) != RequestFailurePackets.FailureMessage, "Native objective producer rejected request="
                    + BinaryPrimitives.ReadUInt32LittleEndian(observed.AsSpan(2)));
                ObserveNewbieJourney(observed,items); // Absolute goal/item values; no observer-order dependency.
                if (producerEnded is not null)
                {
                    // Inventory/quest credit may arrive before the depleted
                    // resource's death and AOI removal. Do not select that same
                    // resource again during the publication gap.
                    var ended = (await producerEnded.ReadAsync(deadline.Token)).Payload;
                    ObserveNewbieJourney(ended,items);
                }
                Require(BossOwnHp > 0, "Natural journey combat killed the player; no GM recovery performed.");
                await zone.Send(new PacketWriter(CombatRequests.OrdinaryAttackMessage).U32(0).Byte(2).Build());
                Console.WriteLine($"Journey objective credited mission={mission.Id}, biology={biology}.");
                if(map==622 && !treasure) journeyNaturalBossKilled=true;
            }
            Require(Complete(), $"Natural objective attempt bound reached: mission={mission.Id}, biology={biology}.");
        }
        private async Task<uint> JourneyActor(uint biology, SceneBiologyPlacement placement)
        {
            KeyValuePair<uint,ushort> Find() => partyActorBiology.Where(p => p.Value == biology && partyTargetHp.GetValueOrDefault(p.Key, 1) > 0)
                .OrderBy(p => Math.Pow(partyTargetPositions[p.Key].X-x,2)+Math.Pow(partyTargetPositions[p.Key].Y-y,2)).FirstOrDefault();
            var target = Find(); if (target.Key != 0) return target.Key;
            using var born = zone!.Observe(p => Id(p) == SceneEntityPackets.SpawnMessage && p.Length >= 17
                && BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(6)) == biology, 8);
            await JourneyMove(new(placement.X, placement.Y), "journey-producer-approach");
            target = Find();
            if (target.Key == 0)
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
                await born.ReadAsync(timeout.Token); target = Find();
            }
            Require(target.Key != 0, "Objective producer absent from actual AOI: " + biology);
            return target.Key;
        }
        private async Task JourneyUse(uint template, uint actor)
        {
            await JourneyAwaitCutscene();
            await JourneyWaitControls(CandidateEffectControl.NoItem);
            var source = journeyItems.First(p => p.Key.Kind == 0 && p.Value.Template == template).Key;
            await zone!.Send(new PacketWriter(ItemUseRequests.NormalMessage).U16(source.Kind).U16(source.Group).U16(source.Slot)
                .U32(actor).U32(template).String("").U16(0).U16(0).U16(0).Build());
        }
        private long journeyPotionReady;
        private async Task JourneyEquipRewardGem(uint template, ClientItemCatalog items)
        {
            if (journeyGems.Values.Contains(template)) return;
            var free = journeyGems.Where(p => p.Value == 0).OrderBy(p => p.Key).Select(p => (ushort?)p.Key).FirstOrDefault();
            Require(free is not null,"No native gem slot exists for the newly rewarded gem; no feature gate bypass.");
            var source = journeyItems.Single(p => p.Key.Kind == 0 && p.Value.Template == template).Key;
            using var equipped = zone!.Observe(p => Id(p) == WeaponGemPackets.StateMessage || Id(p) == RequestFailurePackets.FailureMessage,4);
            await zone.Send(new PacketWriter(WeaponGemPackets.EquipRequest).U16(source.Group).U16(source.Slot).U16(free!.Value).Build());
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            var response = (await equipped.ReadAsync(timeout.Token)).Payload;
            Require(Id(response) == WeaponGemPackets.StateMessage,"Normally rewarded gem equip was rejected; no feature/level change substituted.");
            ObserveNewbieJourney(response,items);
            Require(journeyGems.GetValueOrDefault(free.Value) == template,"Gem native state did not confirm the actual reward template.");
            Console.WriteLine($"Journey equipped normally rewarded gem {template} in native slot={free.Value}.");
        }
        private async Task JourneyDrinkIfNeeded(ClientItemUseCatalog uses, int thresholdPercent=75)
        {
            if (BossOwnHp * 100 >= CaptureBossHealth().Maximum*thresholdPercent || DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() < journeyPotionReady) return;
            var potion = journeyItems.Where(p => p.Key.Kind == 0 && p.Value.Quantity > 0)
                .Select(p => (Item: p.Value.Template, Use: uses.GetByClientId(p.Value.Template)))
                .Where(p => p.Use is not null && p.Use.RequiredLevel<=journeyLevel
                    && (p.Use.ClassMask==0 || (p.Use.ClassMask&(uint)Character.ClassId)!=0)
                    && p.Use.RecoveryEffects.Any(e => e.HpPerTick>0))
                .OrderByDescending(p => JourneyHealingRate(p.Use!)).FirstOrDefault();
            if (potion.Use is null) return;
            await JourneyUse(potion.Item, 0);
            journeyPotionReady = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + Math.Max(potion.Use.CooldownMilliseconds,
                potion.Use.RecoveryEffects.Max(e => e.TickCount * e.TickIntervalMilliseconds)) + 250;
            Console.WriteLine("Journey uses its normally earned healing item " + potion.Item);
        }
    }
}
