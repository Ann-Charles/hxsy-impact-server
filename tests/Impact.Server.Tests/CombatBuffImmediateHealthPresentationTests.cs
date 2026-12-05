using System.Buffers.Binary;
using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

// Current Catalog + the original collision's immutable identity/time values.
// No Scene, account, runtime owner, database fixture or native session exists.
internal static class CombatBuffImmediateHealthPresentationTests
{
    internal static Task Run()
    {
        var resources = new ClientResourceCatalog(ClientResourceIdentity.DatabasePath(Directory.GetCurrentDirectory()),
            ClientResourceIdentity.GameSha256, ClientResourceIdentity.PackageIndexSha256);
        var catalog = new CurrentSkillEffectCatalog(resources).Programs;
        var carrierProgram = catalog.Get(51370).Program
            ?? throw new InvalidDataException("Current reflection carrier is absent.");
        var projected = carrierProgram.EventProgram?.Program
            ?? throw new InvalidDataException("Current reflection HP projection is absent.");
        Require(carrierProgram.Gaps.Count == 0 && carrierProgram.BasicAttributes.Count > 0
            && projected.Gaps.Count == 0 && projected.Conditions.Count > 0
            && projected.Once is [CandidateEffectPeriodicHealthAction { UsesTargetMaxHp: true, MinimumRate: 5, MaximumRate: 5 }],
            "The current complete conditional MaxHP recovery graph changed.");
        var owner = new CombatEffectEntity(2962, Guid.Parse("c67f8a10-f2c8-42ec-9817-1affe63b3c0e"));
        var carrier = new CandidateCombatEffectInstance(Guid.Parse("45961391-92fb-4c4e-b642-a56f82114da6"),
            carrierProgram.Definition, owner, 98, 1, TimeSpan.FromTicks(1324171959), TimeSpan.FromTicks(1584171959));
        var projection = new CandidateCombatEffectInstance(Guid.Parse("3638b553-e6b0-47b5-88b9-f80d3f294037"),
            projected.Definition, owner, 98, 1, TimeSpan.FromTicks(1345283061), TimeSpan.FromTicks(1346283061));
        Require(CombatBuffPresentationPolicy.RequiresNativeView(carrier)
            && !CombatBuffPresentationPolicy.RequiresNativeView(projection),
            "The carrier lost its view or the complete conditional once-HP wrapper acquired a duplicate native slot.");

        CandidateCombatEffectInstance WithProgram(CandidateCombatEffectProgram program) => projection with
            { Definition = program.Definition with { RuntimeProgram = program } };
        var health = (CandidateEffectPeriodicHealthAction)projected.Once.Single();
        foreach (var negative in new[]
        {
            WithProgram(projected with { Gaps = ["explicit-unknown-command"] }),
            WithProgram(projected with { Once = [new CandidateEffectThreatCommand(2, 1)] }),
            WithProgram(projected with { Controls = [new(2, CandidateEffectControl.NoAttack)] }),
            WithProgram(projected with { PeriodicCommands = [health] }),
            WithProgram(projected with { Once = [health with { CasterRecoveryRate = 1 }] }),
            WithProgram(projected with { Once = [health with { EffectId = health.EffectId + 1 }] }),
            WithProgram(projected with { Once = [health with { MaximumRate = 6 }] }),
            projection with { ExpiresAt = null },
            projection with { ExpiresAt = projection.AppliedAt },
            projection with { Definition = projected.Definition with { RuntimeProgram = null } }
        }) Require(CombatBuffPresentationPolicy.RequiresNativeView(negative),
            "An unknown, stateful, periodic, unpinned or invalid-lifetime projection lost its strict native-view boundary.");
        foreach (uint id in new uint[] { 51331, 51319 })
        {
            var persistent = catalog.Get(id).Program?.EventProgram?.Program
                ?? throw new InvalidDataException("Current persistent projection is absent.");
            Require(CombatBuffPresentationPolicy.RequiresNativeView(WithProgram(persistent)),
                "A current attribute/periodic projection was hidden with once-HP.");
        }
        var formula = catalog.Get(52502).Program?.EventProgram?.Program
            ?? throw new InvalidDataException("Current formula-HP projection is absent.");
        Require(!CombatBuffPresentationPolicy.RequiresNativeView(WithProgram(formula)),
            "The prior formula-HP presentation capability regressed.");

        BuffDisplayState View(CandidateCombatEffectInstance instance) => new(
            new(BuffSourceKind.Combat, owner, instance.InstanceId.ToString("N")), instance.Definition.EffectId, 481,
            new(1, 0, 98, ushort.MaxValue, 0), BuffClockDomain.Scene, instance.ExpiresAt?.Ticks,
            instance.Definition.MultipleSources, instance.AppliedAt.Ticks);
        var at = new BuffDisplayTime(DateTimeOffset.UnixEpoch.Ticks, projection.AppliedAt);
        byte revision = 0;
        var lifecycle = new BuffDisplayLifecycle();
        try
        {
            _ = lifecycle.Prepare(BuffSourceKind.Combat, [View(carrier), View(projection)], at, TimeSpan.Zero,
                value => value == owner, () => ++revision);
            throw new InvalidOperationException("The real same-slot collision guard was bypassed.");
        }
        catch (InvalidDataException) { }
        Require(revision == 0, "Collision validation partially published a view.");
        var retained = new[] { carrier, projection }.Where(CombatBuffPresentationPolicy.RequiresNativeView).Select(View).ToArray();
        var added = lifecycle.Prepare(BuffSourceKind.Combat, retained, at, TimeSpan.Zero,
            value => value == owner, () => ++revision);
        Require(added.Packets.Count == 1 && Message(added.Packets[0]) == BuffPackets.AddMessage,
            "The exact original carrier was not published once.");
        added.Commit();
        var afterProjection = at with { SceneElapsed = projection.ExpiresAt!.Value + TimeSpan.FromTicks(1) };
        var unchanged = lifecycle.Prepare(BuffSourceKind.Combat, [View(carrier)], afterProjection, TimeSpan.FromSeconds(1),
            value => value == owner, () => ++revision);
        Require(unchanged.Packets.Count == 0 && revision == 1,
            "Transient wrapper expiry removed or renewed the longer carrier.");
        unchanged.Commit();
        var end = at with { SceneElapsed = carrier.ExpiresAt!.Value };
        var removed = lifecycle.Prepare(BuffSourceKind.Combat, [], end, TimeSpan.FromSeconds(30),
            value => value == owner, () => ++revision);
        Require(removed.Packets.Count == 1 && Message(removed.Packets[0]) == BuffPackets.RemoveMessage,
            "The original carrier's own removal was lost.");
        removed.Commit();
        Require(carrier.Definition.MultipleSources == false && projection.Definition.MultipleSources == false
            && projection.ExpiresAt!.Value - projection.AppliedAt == TimeSpan.FromMilliseconds(100),
            "The value probe changed source flags or the real projection lifetime.");
        Console.WriteLine("Immediate HP event presentation: current conditional MaxHP + original collision values, carrier kept, transient wrapper omitted, strict unknown/stateful/periodic/attribute guards and accurate carrier expiry PASS.");
        return Task.CompletedTask;
    }

    private static ushort Message(byte[] packet) => BinaryPrimitives.ReadUInt16LittleEndian(packet);
    private static void Require(bool condition, string reason)
    { if (!condition) throw new InvalidOperationException(reason); }
}
