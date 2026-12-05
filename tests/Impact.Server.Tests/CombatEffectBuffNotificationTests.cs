using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static class CombatEffectBuffNotificationTests
{
    public static Task Run()
    {
        var resources = new ClientResourceCatalog("work/runtime/sqlite/impact_client_18_0_1_58.db",
            "21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2",
            "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388");
        var definition = new ClientCombatEffectCatalog(resources).Get(120675).Definition!;
        var owner = new CombatEffectEntity(50, Guid.NewGuid());
        var caster = new CombatEffectEntity(51, Guid.NewGuid());
        var at = TimeSpan.FromSeconds(1);
        var instance = new CandidateCombatEffectInstance(Guid.NewGuid(), definition, caster, 7, 1, at,
            at + TimeSpan.FromMilliseconds(1000.1));
        var binding = new CurrentEffectBuffBinding(instance.InstanceId, owner, new(1, 0, 7, 55, 0), 903,
            "explicit isolated current wire metadata fixture");
        CandidateEffectBatchResult Result(CandidateEffectChange change) => new(true, [], [new(owner, change)]);
        var bindings = new List<CurrentEffectBuffBinding> { binding };
        var frames = CombatEffectBuffNotifications.Prepare(Result(new(CandidateEffectChangeKind.Added, instance)), at, bindings);
        bindings.Clear();
        var packet = new PacketReader(frames.Single().Render(at, 44));
        Require(packet.U16() == BuffPackets.AddMessage && packet.U32() == 50 && packet.U32() == 120675
            && packet.U32() == 11 && packet.Byte() == 44 && packet.U16() == 1 && packet.U32() == 0
            && packet.U16() == 7 && packet.U16() == 55 && packet.U32() == 903 && packet.U32() == 0
            && packet.Byte() == 0, "Finite notification changed explicit metadata, identity or partial-tick rounding.");
        packet.End();
        packet = new PacketReader(frames.Single().Render(at + TimeSpan.FromMilliseconds(900), 45));
        packet.U16(); packet.U32(); packet.U32();
        Require(packet.U32() == 2, "Delayed notification renewed its original duration.");
        var expired = frames.Single().Render(at + TimeSpan.FromSeconds(2), 46);
        Require(expired.SequenceEqual(BuffPackets.Remove(50, 120675, 903, 46)), "Delayed expired addition revived a buff.");
        Require(frames.Single().RenderWithPresentationRefresh(at + TimeSpan.FromSeconds(2), 46)
            .Zip(BuffPackets.RemoveWithPresentationRefresh(50, 120675, 903, 46))
            .All(pair => pair.First.SequenceEqual(pair.Second)), "Delayed removal omitted native presentation cleanup.");
        var permanent = instance with { ExpiresAt = null };
        var forever = CombatEffectBuffNotifications.Prepare(Result(new(CandidateEffectChangeKind.Refreshed, instance, permanent)), at, [binding]);
        Require(forever.Single().Render(at, 47).SequenceEqual(BuffPackets.AddPermanent(50, 120675, 903, binding.Presentation, 47)),
            "Permanent refresh lost its native sentinel.");
        var removal = CombatEffectBuffNotifications.Prepare(Result(new(CandidateEffectChangeKind.Expired, instance)), at, [binding]);
        Require(removal.Single().Render(at, 48).SequenceEqual(BuffPackets.Remove(50, 120675, 903, 48)),
            "Removal changed its explicitly captured source discriminator.");
        Require(removal.Single().RenderWithPresentationRefresh(at, 48).Count == 2
            && frames.Single().RenderWithPresentationRefresh(at, 44).Count == 1,
            "Removal refresh was absent or incorrectly applied to an active buff.");
        foreach (var invalid in new[] { binding with { Owner = owner with { Incarnation = Guid.NewGuid() } },
            binding with { InstanceId = Guid.NewGuid() }, binding with { Provenance = "" },
            binding with { Presentation = binding.Presentation with { StackCount = 2 } },
            binding with { Presentation = binding.Presentation with { Group = 1 } } })
            Reject(() => CombatEffectBuffNotifications.Prepare(Result(new(CandidateEffectChangeKind.Added, instance)), at, [invalid]));
        Reject(() => CombatEffectBuffNotifications.Prepare(Result(new(CandidateEffectChangeKind.Added, instance)), at, []));
        var zero = CombatEffectBuffNotifications.Prepare(Result(new(CandidateEffectChangeKind.Added, instance with { ExpiresAt = at })), at, [binding]);
        Require(zero.Single().Removal && zero.Single().Render(at, 49).SequenceEqual(BuffPackets.Remove(50, 120675, 903, 49)),
            "Zero-lifetime roots must close the native source without an invalid zero-TTL addition.");
        Reject(() => CombatEffectBuffNotifications.Prepare(Result(new(CandidateEffectChangeKind.Added,
            instance with { ExpiresAt = at - TimeSpan.FromTicks(1) })), at, [binding]));
        Reject(() => frames.Single().Render(at - TimeSpan.FromTicks(1), 0));
        VerifyOrdinaryInstanceMapping(resources, owner, instance, at);
        return Task.CompletedTask;
    }

    private static void VerifyOrdinaryInstanceMapping(ClientResourceCatalog resources, CombatEffectEntity owner,
        CandidateCombatEffectInstance instance, TimeSpan at)
    {
        CandidateEffectBatchResult Result(CandidateCombatEffectInstance before, CandidateCombatEffectInstance? after = null)
            => new(true, [], [new(owner, new(after is null ? CandidateEffectChangeKind.Added : CandidateEffectChangeKind.Refreshed,
                before, after))]);
        var initial = instance with { Level = 7, Stack = 2 };
        var bindings = CurrentOrdinaryEffectBuffBindings.Resolve(Result(initial), _ => 903,
            "qualified isolated ordinary source");
        Require(bindings.Single().Presentation == new CurrentBuffPresentation(2, 0, 7, ushort.MaxValue, 0)
            && bindings.Single().SourceKey == 903, "Current ordinary level or template-period fallback mapping differs.");
        var zero = initial with { Level = 0, Stack = 3 };
        var refresh = CurrentOrdinaryEffectBuffBindings.Resolve(Result(initial, zero), _ => 904,
            "qualified changed source");
        Require(refresh.Single().Presentation is { StackCount: 3, Field58: 0, Field60: ushort.MaxValue }
            && refresh.Single().InstanceId == initial.InstanceId && refresh.Single().SourceKey == 904,
            "A native zero-level refresh inherited old metadata or lost source migration.");
        var fury = initial with { Definition = new ClientCombatEffectCatalog(resources).Get(51244).Definition!, Level = 1, Stack = 1 };
        var periodic = CurrentOrdinaryEffectBuffBindings.Resolve(Result(fury), _ => owner.ActorId,
            "qualified own Fury source");
        Require(periodic.Single().Presentation is { Field58: 1, Field60: 10 },
            "The current period metadata disagrees with the independently observed Fury fields.");
        var reader = new PacketReader(CombatEffectBuffNotifications.Prepare(Result(zero), at,
            CurrentOrdinaryEffectBuffBindings.Resolve(Result(zero), _ => 903, "qualified zero-level source"))
            .Single().Render(at, 1));
        reader.U16(); reader.U32(); reader.U32(); reader.U32(); reader.Byte();
        Require(reader.U16() == 3 && reader.U32() == 0 && reader.U16() == 0 && reader.U16() == ushort.MaxValue
            && reader.U32() == 903 && reader.U32() == 0 && reader.Byte() == 0,
            "The mapped current fields changed before native serialization.");
        reader.End();
        foreach (var invalid in new[] { initial with { Level = 1000 }, initial with { Stack = ushort.MaxValue },
            initial with { Definition = initial.Definition with { PeriodTenths = 32768 } },
            initial with { Definition = initial.Definition with { PeriodTenths = 65536 } } })
            RejectData(() => CurrentOrdinaryEffectBuffBindings.Resolve(Result(invalid), _ => 903, "qualified fixture source"));
        RejectData(() => CurrentOrdinaryEffectBuffBindings.Resolve(Result(initial), _ => null, "unknown fixture source"));
        RejectData(() => CurrentOrdinaryEffectBuffBindings.Resolve(Result(initial), _ => 0, "zero fixture source"));
        RejectData(() => CurrentOrdinaryEffectBuffBindings.Resolve(Result(initial), _ => 903, ""));
    }

    private static void RejectData(Action action)
    { try { action(); } catch (InvalidDataException) { return; } throw new InvalidOperationException("Unknown ordinary metadata accepted."); }

    private static void Reject(Action action)
    { try { action(); } catch (ArgumentException) { return; } throw new InvalidOperationException("Unknown native notification inputs were accepted."); }
    private static void Require(bool value, string reason)
    { if (!value) throw new InvalidOperationException(reason); }
}
