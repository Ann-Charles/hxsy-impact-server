using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class SharedScenePlayerTargetSkillTests
{
    private static async Task VerifyAttributeNativeTransport()
    {
        var resources = new ClientResourceCatalog("work/runtime/sqlite/impact_client_18_0_1_58.db",
            "21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2",
            "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388");
        var programs = new ClientCombatEffectProgramCatalog(new(resources), new(resources));
        var f = new Fixture();
        var caster = new CombatEffectEntity(f.Player.ActorId, f.Player.Token);
        var target = new CombatEffectEntity(f.Target.Actor.ActorId, f.Target.Incarnation);
        var graph = new CandidateCombatEffectRuntime(programs.Get, (_, _, _) => null, _ => 0, (_, _, _) => null,
            qualifyAttributeOverride: (_, _, _) => new(ushort.MaxValue, CandidateEffectAttributePolicy.LatestActiveApplication,
                true, true, "explicit stable scene attribute baseline and exclusive slot fixture"));
        Require(f.World.TryEnsureCombatEffectOwners(graph, [caster, target]), "Attribute owners failed to bind to the scene.");
        f.Profile = f.Profile with
        {
            Definition = f.Profile.Definition with { EnchantId = 130325, EffectIds = [130325] },
            EffectKeys = [true, false],
            Effects = new(contexts => graph.PrepareBatch([new(130325, caster, target, 1, 1, 50)], contexts[0].At),
                "canonical2164 skill transport fixture")
        };
        var otherLease = f.World.RegisterPlayer(2, 2, new(0, 1), 100, 100);
        await using var owner = await Transport.Open(f.Scene, f.Player);
        await using var other = await Transport.Open(f.Scene, otherLease);
        Require(await owner.Refresh() && await other.Refresh(), "Attribute observers failed to enter.");
        await owner.Drain(); await other.Drain();
        Require(f.Begin(() => new(true), out _) is null, "Canonical2164 skill failed to reserve.");
        await owner.Refresh(); await other.Refresh(); await owner.Drain(); await other.Drain();
        f.Clock.Advance(TimeSpan.FromMilliseconds(200));
        Require(f.World.DispatchPlayerTargetSkills() == 1 && f.Hp == 950
            && f.World.TryReadCombatAttributeOverride(target, out var attribute) && attribute!.NativeOverride == 4,
            "The actual skill cut failed to commit HP and the canonical attribute together.");
        Require(await owner.Refresh() && await other.Refresh(), "Attribute impact observers failed.");
        AssertAttribute(await owner.Drain(), target.ActorId, 4);
        AssertAttribute(await other.Drain(), target.ActorId, 4);
        Require(await owner.Refresh() && !(await owner.Drain()).Any(packet => Id(packet) == ActorAttributePackets.OverrideMessage),
            "An unchanged override repeated its native notification.");

        bool Grant(uint id, CombatEffectEntity receiver, int duration) => f.World.TryCommitCombatEffectState(
            graph.PrepareBatch([new(id, caster, receiver, 1, 1, duration)], f.World.Snapshot().Elapsed));
        Require(Grant(130322, target, 50) && Grant(130325, target, 10), "Attribute overlap/refresh failed.");
        f.Clock.Advance(TimeSpan.FromMilliseconds(1000));
        Require(await owner.Refresh() && await other.Refresh(), "Natural attribute expiry failed.");
        AssertAttribute(await owner.Drain(), target.ActorId, 1);
        AssertAttribute(await other.Drain(), target.ActorId, 1);
        Require(graph.AttributeState(target).NativeOverride == 1 && f.World.ReadCombatEffectFaults().Count == 0,
            "Expiry did not restore the older active wind override through the scene clock.");

        await using var late = await Transport.Open(f.Scene, otherLease);
        Require(await late.Refresh(), "Late attribute observer failed.");
        var birth = await late.Drain();
        Require(birth.Count == 2 && Id(birth[0]) == SceneEntityPackets.SpawnMessage,
            "An attribute restored before its actor existed or replayed old skill history.");
        AssertAttribute(birth, target.ActorId, 1);
        Require(f.World.MovePlayer(f.Player, new(100, 0)), "Attribute fixture visibility movement failed.");
        Require(await owner.Refresh(), "Attribute target visibility exit failed.");
        var leave = await owner.Drain();
        Require(leave.Any(packet => Id(packet) == SceneEntityPackets.RemoveMessage)
            && !leave.Any(packet => Id(packet) == ActorAttributePackets.OverrideMessage), "Visibility exit emitted a stale override.");
        f.Clock.Advance(TimeSpan.FromMilliseconds(2000));
        Require(f.World.MovePlayer(f.Player, new(0, 0)), "Attribute fixture reentry movement failed.");
        Require(await owner.Refresh(), "Attribute target visibility reentry failed.");
        var reentry = await owner.Drain();
        Require(reentry.Count != 0 && Id(reentry[0]) == SceneEntityPackets.SpawnMessage, "Reentry restored the attribute before spawn.");
        AssertAttribute(reentry, target.ActorId, 1);

        f.Clock.Advance(TimeSpan.FromMilliseconds(2000));
        Require(await owner.Refresh() && await other.Refresh() && await late.Refresh(), "Final attribute expiry failed.");
        AssertAttribute(await owner.Drain(), target.ActorId, ushort.MaxValue);
        AssertAttribute(await other.Drain(), target.ActorId, ushort.MaxValue);
        AssertAttribute(await late.Drain(), target.ActorId, ushort.MaxValue);
        Require(await owner.Refresh() && !(await owner.Drain()).Any(packet => Id(packet) == ActorAttributePackets.OverrideMessage),
            "Attribute clear repeated after final expiry.");
        var removal = graph.PrepareRemoval(target, [130322]);
        Require(f.World.TryCommitCombatEffectState(removal), "Empty attribute removal failed.");
        Require(Grant(130327, caster, -2) && await owner.Refresh() && await other.Refresh(), "Own permanent attribute grant failed.");
        AssertAttribute(await owner.Drain(), caster.ActorId, 6);
        Require(!(await other.Drain()).Any(packet => Id(packet) == ActorAttributePackets.OverrideMessage),
            "Another player's unregistered native actor received an override.");
        await using var restored = await Transport.Open(f.Scene, f.Player);
        Require(await restored.Refresh(), "Own attribute reconnect failed.");
        AssertAttribute(await restored.Drain(), caster.ActorId, 6, expectedAttributeCount: 2);
        var ownRemoval = graph.PrepareRemoval(caster, [130327]);
        Require(f.World.TryCommitCombatEffectState(ownRemoval) && await restored.Refresh(), "Own permanent attribute removal failed.");
        AssertAttribute(await restored.Drain(), caster.ActorId, ushort.MaxValue);
        Require(Grant(130327, caster, -2), "Old-lease attribute grant failed.");
        var replacement = f.World.RegisterPlayer(f.Player.ActorId, 1, new(0, 0), 351, 351);
        Require(!await owner.Refresh() && !f.World.Snapshot().CombatAttributes!.Overrides.ContainsKey(caster),
            "The replaced lease kept its attribute runtime or accepted an old connection.");
        await using var replacementView = await Transport.Open(f.Scene, replacement);
        Require(await replacementView.Refresh(), "Replacement attribute observer failed.");
        var replacementPackets = await replacementView.Drain();
        foreach (var packet in replacementPackets.Where(packet => Id(packet) == ActorAttributePackets.OverrideMessage))
        {
            var reader = new PacketReader(packet); reader.U16();
            Require(reader.U32() != caster.ActorId, "A replacement incarnation inherited its previous owner's permanent override.");
        }
    }

    private static void AssertAttribute(IReadOnlyList<byte[]> packets, uint actor, ushort code, int expectedAttributeCount = 1)
    {
        var attributes = packets.Where(packet => Id(packet) == ActorAttributePackets.OverrideMessage).ToArray();
        Require(attributes.Length == expectedAttributeCount, "Attribute notification count differed from current visible state.");
        var matches = 0;
        foreach (var packet in attributes)
        {
            var reader = new PacketReader(packet);
            Require(packet.Length == 8 && reader.U16() == 36517, "Current attribute packet length or ID changed.");
            var owner = reader.U32(); var value = reader.U16(); reader.End();
            if (owner == actor) { Require(value == code, "Attribute packet carried the wrong committed value."); matches++; }
        }
        Require(matches == 1, "Attribute state was missing or repeated for one native actor.");
    }
}
