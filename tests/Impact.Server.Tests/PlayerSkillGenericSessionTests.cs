using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class PlayerTargetSkillSessionTests
{
    internal static async Task VerifyGenericIceSkillsOnly()
    {
        var before = ReferenceHash();
        var resources = new ClientResourceCatalog(Canonical, GameHash, IndexHash);
        var map = new ClientSceneCatalog(Canonical, GameHash, IndexHash).GetMap(2)!;
        foreach (ushort skill in new ushort[] { 52333, 52334 })
        {
            var f = new Fixture(resources, map, equip: true, classMask: 1u << 20, testWeapon: 110196, targetMaxHp: 10000);
            await using var wire = await Transport.Open(f);
            await wire.Enter();
            var hp = TargetActor(f).CurrentHp;
            await wire.Skill(skill, f.TargetActorId);
            var starts = await wire.Drain();
            var events = f.World.Snapshot().PlayerSkillEvents!;
            Require(events.Count > 0, $"Formal ice skill{skill} never reached the shared executor; replies={string.Join(',', starts.Select(Id))}.");
            var plan = events.Single().Plan;
            Require(plan.Profile.OrderedEffects is not null && plan.Profile.BuffNotifications is not null
                && plan.Profile.HitOffsets.Count == 4
                && plan.Profile.DamageAllocation == PlayerSkillDamageAllocation.PerImpact
                && plan.Profile.Definition.Damage.Attribute == 4
                && plan.Profile.Definition.FormulaKey == 1
                && TargetedSkillEventPackets.FromEvent(events.Single()).All(expected => starts.Any(packet => packet.SequenceEqual(expected)))
                && wire.Wear.Calls == 0,
                $"Ice skill{skill} bypassed ordered/native execution or wore the weapon at request time.");
            f.Clock.AdvanceTo(plan.StartedAt + plan.Profile.HitOffsets[0]);
            var count = f.World.DispatchPlayerTargetSkills();
            Require(count > 0, $"Ice skill{skill} failed at first hit: {string.Join(';', f.World.ReadPlayerTargetSkillFaults().Select(fault => fault.Reason))}");
            await wire.Refresh(); var packets = await wire.Drain();
            var cut = f.World.Snapshot().PlayerSkillEvents!.Single(item => item.Kind == SceneOrdinaryCombatEventKind.CutCommitted);
            Require(TargetActor(f).CurrentHp < hp && cut.HealthChange is { ActualDamage: > 0 }
                && cut.Plan.Result is not null && cut.Effects is { Accepted: true }
                && wire.Wear.Calls == 1 && f.Axe.Durability == 99
                && packets.Any(packet => Id(packet) == BuffPackets.AddMessage)
                && f.World.ReadPlayerTargetSkillFaults().Count == 0,
                $"Ice skill{skill} did not publish HP, ordinary buff, one wear and an accepted whole effect batch.");
            var active = f.World.Snapshot().CombatBuffs!.Active;
            var expected = skill == 52333 ? 120675u : 120679u;
            Require(active.Any(buff => buff.Instance.Definition.EffectId == expected),
                $"Ice skill{skill} omitted its actual current effect graph child/root{expected}.");
            var totalDamage = cut.HealthChange!.ActualDamage;
            var resultCount = packets.Count(packet => Id(packet) == SkillResultPackets.Message);
            var buffAddCount = packets.Count(packet => Id(packet) == BuffPackets.AddMessage);
            for (var index = 1; index < plan.Profile.HitOffsets.Count; index++)
            {
                f.Clock.AdvanceTo(plan.StartedAt + plan.Profile.HitOffsets[index]);
                Require(f.World.DispatchPlayerTargetSkills() > 0, $"Ice skill{skill} lost cut{index}.");
                await wire.Refresh(); var next = await wire.Drain();
                var slice = f.World.Snapshot().PlayerSkillEvents!.Last(item => item.Kind == SceneOrdinaryCombatEventKind.CutCommitted);
                Require(slice.SliceIndex == index && slice.HealthChange is { ActualDamage: > 0 }
                    && slice.PresentationAmount == cut.Plan.Result!.ResolvedDamage
                    && next.All(packet => Id(packet) != BuffPackets.AddMessage)
                    && wire.Wear.Calls == 1, $"Ice skill{skill} repeated a Buff/wear or lost a damage cut.");
                totalDamage += slice.HealthChange!.ActualDamage;
                resultCount += next.Count(packet => Id(packet) == SkillResultPackets.Message);
            }
            Require(resultCount == 4 && buffAddCount > 0 && hp - TargetActor(f).CurrentHp == totalDamage
                && totalDamage == 4L * cut.Plan.Result!.ResolvedDamage && f.World.DispatchPlayerTargetSkills() == 0,
                $"Ice skill{skill} divided a per-impact formula again or failed authoritative four-impact HP damage.");
            f.Clock.AdvanceTo(plan.StartedAt + TimeSpan.FromSeconds(6));
            f.World.DispatchPlayerTargetSkills();
            await wire.Refresh(); var expiry = await wire.Drain();
            Require(f.World.Snapshot().CombatBuffs!.Active.Count == 0
                && expiry.Any(packet => Id(packet) == BuffPackets.RemoveMessage)
                && wire.Wear.Calls == 1 && f.World.ReadCombatEffectFaults().Count == 0,
                $"Ice skill{skill} lost natural expiry, native removal or repeated its wear.");
            Console.WriteLine($"Formal TCP ice{skill}: four full impacts of {cut.Plan.Result!.ResolvedDamage}, actual total={totalDamage}, first-cut Buff + expiry + one wear PASS.");
        }
        await VerifyContinuousIceSkills(resources, map);
        Require(before.SequenceEqual(ReferenceHash()), "Generic ice Session tests modified canonical resources.");
    }

    private static async Task VerifyContinuousIceSkills(ClientResourceCatalog resources, SceneMapData map)
    {
        var placement = map.Biology.Where(p => p.ClientId.HasValue && ScenePlacementPolicy.Evaluate(p).SpawnEligible
            && p.Definition.CandidateModelBounds is not null
            && CandidateSceneGeneratorProfile.Create(p) is null
            && SceneOrdinaryAiProfileFactory.CreateForPlacement(p) is not null
            && SceneBiologyPlayerCombatProfile.TryCreate(p.Definition, out _, out _))
            .OrderByDescending(p => p.Definition.TemplateMaxHp).First();
        var f = new Fixture(resources, map, equip: true, classMask: 1u << 20, testWeapon: 110196,
            targetPlacement: placement.ClientId, targetMaxHp: 10000);
        await using var wire = await Transport.Open(f);
        await wire.Enter();
        // An effect ID snapshot without its lifecycle/contributions must not
        // be adopted as a zero element baseline by the formal adapter.
        f.SetTargetEffects(new(true, new Dictionary<uint, ushort> { [120675] = 1 }));
        await RejectWithoutConsumption(f, wire, 52333, f.TargetActorId);
        f.SetTargetEffects(SceneKnownEnchantState.KnownEmpty);
        ScenePlayerTargetSkillPlan? first = null, second = null;
        for (var index = 0; index < 3; index++)
        {
            var skill = index == 1 ? (ushort)52334 : (ushort)52333;
            if (index == 1) f.Clock.AdvanceTo(first!.StartedAt + TimeSpan.FromMilliseconds(first.Profile.CastGateTenths * 100L + 100));
            if (index == 2)
            {
                var at = first!.StartedAt + TimeSpan.FromMilliseconds(first.Profile.CooldownTenths * 100L + 100);
                var gate = second!.StartedAt + TimeSpan.FromMilliseconds(second.Profile.CastGateTenths * 100L + 100);
                f.Clock.AdvanceTo(at > gate ? at : gate);
            }
            await wire.Skill(skill, f.TargetActorId); var starts = await wire.Drain();
            var start = f.World.Snapshot().PlayerSkillEvents!.Last(item => item.Kind == SceneOrdinaryCombatEventKind.Started);
            Require(start.Plan.Profile.Definition.SkillId == skill && starts.Any(packet => Id(packet) == SkillCastPackets.StartMessage),
                "A successive formal cast was refused or reused an old plan.");
            var plan = start.Plan;
            if (index == 0) first = plan;
            if (index == 1) second = plan;
            f.Clock.AdvanceTo(plan.StartedAt + plan.Profile.HitOffsets[0]);
            Require(f.World.DispatchPlayerTargetSkills() > 0,
                "Continuous ice cast failed: " + string.Join(';', f.World.ReadPlayerTargetSkillFaults().Select(fault => fault.Reason)));
            await wire.Refresh(); var packets = await wire.Drain();
            var cut = f.World.Snapshot().PlayerSkillEvents!.Last(item => item.Kind == SceneOrdinaryCombatEventKind.CutCommitted);
            var elements = cut.Plan.Profile.Definition.Damage.ElementModifiers!;
            Require(ReferenceEquals(first!.Profile.OrderedEffects!.Runtime, plan.Profile.OrderedEffects!.Runtime)
                && elements.TargetSpellElementRate == (index == 0 ? 0 : 3)
                && elements.SelfSpellElementRate == (index == 2 ? 3 : 0)
                && wire.Wear.Calls == index + 1 && f.Axe.Durability == 99 - index
                && packets.Any(packet => Id(packet) == SkillResultPackets.Message)
                && f.World.ReadPlayerTargetSkillFaults().Count == 0,
                "Successive Session casts replaced the scene runtime, ignored live source/target elements or duplicated wear.");
            for (var slice = 1; slice < plan.Profile.HitOffsets.Count; slice++)
            {
                f.Clock.AdvanceTo(plan.StartedAt + plan.Profile.HitOffsets[slice]);
                Require(f.World.DispatchPlayerTargetSkills() > 0, "A continuous ice cast lost a follow-up cut.");
                await wire.Refresh(); await wire.Drain();
            }
        }
        Console.WriteLine("Formal continuous TCP 52333 -> 52334 -> 52333: same scene runtime, received ice3 + self ice3 consumed by next damage; unowned baseline rejected without wear PASS.");
    }
}
