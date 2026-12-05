using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;
using Microsoft.Data.Sqlite;

internal static partial class PlayerTargetSkillSessionTests
{
    internal static async Task VerifyLevelTwoCombatOnly()
    {
        var before = ReferenceHash();
        var resources = new ClientResourceCatalog(Canonical, GameHash, IndexHash);
        var map = new ClientSceneCatalog(Canonical, GameHash, IndexHash).GetMap(2)!;
        foreach (var classMask in new uint[] { 4, 1u << 20 })
        {
            // Only the isolated target HP is enlarged to keep one target alive
            // across the before/after upgrade comparison; damage inputs remain current.
            var f = new Fixture(resources, map, equip: true, classMask: classMask,
                testWeapon: classMask == 4 ? 10002u : 110196u, targetMaxHp: 50000);
            var skill = (ushort)(classMask == 4 ? 51501 : 52333);
            var adapter = new ClientMainWeaponStrengtheningAdapter(resources, f.Inventory.GetDefinition);
            var xp = new CharacterExperienceStore(new(resources),
                new(resources, f.Inventory.GetDefinition, new ClientMainWeaponCatalog(resources)), adapter);
            await using (var wire = await Transport.Open(f))
            {
                await wire.Enter();
                if (classMask == 4)
                {
                    for (var i = 0; i < 2; i++)
                    {
                        await CastGrowthSkill(f, wire, skill);
                        var plan = f.World.Snapshot().PlayerSkillEvents!.Last().Plan;
                        f.Clock.AdvanceTo(plan.StartedAt + TimeSpan.FromSeconds(1));
                        Require(f.World.DispatchPlayerFury().Faults.Count == 0, "Pre-upgrade Fury faulted.");
                        await wire.Refresh(); await wire.Drain();
                        f.Clock.AdvanceTo(plan.StartedAt + TimeSpan.FromMilliseconds(plan.Profile.CooldownTenths * 100L));
                    }
                    Require(f.Fury?.ActiveTierEffectId is not null, "Upgrade did not exercise an active Fury tier.");
                }
                var previous = f.World.Snapshot().Actors.Single(a => a.Kind == SceneActorKind.Player);
                var tier = f.Fury?.ActiveTierEffectId;
                var percent = tier is null ? 0 : f.World.PlayerFuryAttackPercent(f.Fury!.OwnLease);
                // Failure must leave scene, session and persistence at the prior level;
                // retry below performs the actual threshold transaction once.
                var published = false;
                try
                {
                    await wire.CommitProgress<CharacterExperienceReceipt>((_, _) => throw new InvalidDataException("test-reward-failure"),
                        _ => { published = true; return []; });
                    throw new InvalidOperationException("A failed progress callback was accepted.");
                }
                catch (InvalidDataException error) when (error.Message == "test-reward-failure") { }
                Require(!published && f.Progress.GetOrCreate(f.Character).Level == 1
                    && f.World.Snapshot().Actors.Single(a => a.Kind == SceneActorKind.Player) == previous,
                    "Failed reward published packets or changed the live level/cache.");
                var commit = await wire.CommitProgress((actor, activePercent) =>
                {
                    Require(actor.Level == 1 && activePercent == percent, "Upgrade did not capture the live level and Fury source.");
                    using var connection = new SqliteConnection($"Data Source={f.DatabasePath}"); connection.Open();
                    using var transaction = connection.BeginTransaction();
                    var receipt = xp.ApplyRewardInTransaction(connection, transaction, f.Character.Id, 543,
                        new(activePercent, 0, 0, 0, 0, 0));
                    Require(receipt.Profile.Level == 2 && PlayerOffensiveCacheSnapshot.TryCreate(receipt.Profile, out _)
                        && PlayerCombatCacheSnapshot.TryCreate(receipt.Profile, out _), "The staged XP profile was not qualified before commit.");
                    wire.ValidateProgressProfile(receipt.Profile);
                    transaction.Commit();
                    return new ScenePersistedHealth<CharacterExperienceReceipt>(receipt,
                        receipt.Profile.CurrentHp, receipt.Profile.MaxHp, receipt.Profile);
                }, transition => CharacterExperiencePackets.CommittedTransition(checked((uint)f.Character.Id), transition.Result),
                    alreadyLocked: classMask != 4);
                Require(commit is not null, "The live progress commit lost its scene lease.");
                var committed = commit!;
                var packets = await wire.Drain();
                var current = f.World.Snapshot().Actors.Single(a => a.Kind == SceneActorKind.Player);
                Require(committed.Profile.Level == 2 && committed.Profile.CurrentHp == committed.Profile.MaxHp
                    && current.Level == 2 && current.OffensiveCacheRevision > previous.OffensiveCacheRevision
                    && current.CombatCacheRevision > previous.CombatCacheRevision
                    && PlayerOffensiveCacheSnapshot.TryCreate(committed.Profile, out var cache) && current.OffensiveCache == cache
                    && packets.Count == 3 && Id(packets[0]) == CharacterExperiencePackets.LevelUpMessage
                    && packets.Any(p => Id(p) == InitialStatsPackets.DerivedStatsMessage)
                    && f.Fury?.ActiveTierEffectId == tier,
                    "Upgrade failed to publish the committed level/cache/health or changed the active Fury tier.");
                Require(f.Weapons.TryCreate(committed.Profile, f.Inventory.Get(f.Character.AccountId, f.Character.Id),
                    new(percent, 0, 0, 0, 0, 0), out var weapon, out var reason)
                    && weapon.SourceCache == current.OffensiveCache, "Upgrade dropped the active equipment source: " + reason);
                if (classMask != 4) Require(committed.Profile.DerivedField48 == 155, "L2 cannon lost baseline150 plus2043.");
                await CastGrowthSkill(f, wire, skill);
                await wire.Ordinary(f.TargetActorId); await wire.Drain();
                var ordinary = f.World.ReadPlayerOrdinaryCombatEvents(0).Last(e => e.Kind == SceneOrdinaryCombatEventKind.Started);
                f.Clock.AdvanceTo(ordinary.At + TimeSpan.FromSeconds(10));
                Require(f.World.DispatchPlayerOrdinaryCombat() > 0, "L2 ordinary attack failed to commit its current cuts.");
                await wire.Refresh(); await wire.Drain();
                Require(f.World.ReadPlayerOrdinaryCombatEvents(ordinary.Sequence).Any(e => e.HealthChange is { ActualDamage: > 0 }),
                    "L2 ordinary attack did not change target HP.");
            }
            await using (var reconnect = await Transport.Open(f))
            {
                await reconnect.Enter();
                Require(f.Progress.GetOrCreate(f.Character).Level == 2 && (classMask != 4 || f.Fury is not null),
                    "L2 reconnect failed to restore the level or register the class4 Fury owner.");
                await CastGrowthSkill(f, reconnect, skill);
            }
            Console.WriteLine($"PASS L2 live upgrade/reconnect ordinary+skill class={classMask}, preserved active Fury source={classMask == 4}.");
        }
        Require(before.SequenceEqual(ReferenceHash()), "The L2 combat verification modified canonical resources.");
    }

    private static async Task CastGrowthSkill(Fixture f, Transport wire, ushort skill)
    {
        var hp = TargetActor(f).CurrentHp;
        var wear = wire.Wear.Calls;
        var sequence = f.World.Snapshot().LastPlayerSkillSequence;
        await wire.Skill(skill, f.TargetActorId); await wire.Drain();
        var started = f.World.Snapshot().PlayerSkillEvents!.Single(e => e.Sequence > sequence && e.Kind == SceneOrdinaryCombatEventKind.Started);
        Require(started.Plan.Profile.Definition.FormulaKey == f.Progress.GetOrCreate(f.Character).Level,
            "Formal growth cast used the old level-one registration.");
        var packets = new List<byte[]>();
        // Advance each cut at its own due time. Jumping straight to the last
        // offset commits only the first cut and schedules remaining cuts from
        // actual dispatch time, leaving a multi-hit skill active for Ordinary.
        foreach (var offset in started.Plan.Profile.HitOffsets)
        {
            f.Clock.AdvanceTo(started.Plan.StartedAt + offset);
            Require(f.World.DispatchPlayerTargetSkills() > 0, $"Skill{skill} failed after growth: "
                + string.Join(';', f.World.ReadPlayerTargetSkillFaults().Select(fault => fault.Reason)));
            await wire.Refresh(); packets.AddRange(await wire.Drain());
        }
        // Reconnect can let the ordinary monster return and heal before this
        // hit. Assert the actual HP transaction rather than a net difference
        // spanning that independent AI lifecycle.
        var cut = f.World.Snapshot().PlayerSkillEvents!.Last(e => e.Sequence > started.Sequence
            && e.Kind == SceneOrdinaryCombatEventKind.CutCommitted);
        Require(cut.HealthChange is { ActualDamage: > 0 } change && change.BeforeHp > change.AfterHp
            && change.ActorId == f.TargetActorId && wire.Wear.Calls == wear + 1
            && packets.Any(p => Id(p) == SkillResultPackets.Message)
            && f.World.ReadPlayerTargetSkillFaults().Count == 0,
            $"Growth skill{skill} did not publish HP/native result/exactly one wear transaction: "
                + $"HP={hp}->{TargetActor(f).CurrentHp}, wear={wear}->{wire.Wear.Calls}, "
                + $"packets={string.Join(',', packets.Select(Id))}, "
                + $"faults={string.Join(';', f.World.ReadPlayerTargetSkillFaults().Select(fault => fault.Reason))}.");
    }
}
