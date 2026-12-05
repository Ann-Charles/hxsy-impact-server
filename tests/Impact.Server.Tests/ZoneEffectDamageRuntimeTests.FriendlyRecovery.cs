using System.Buffers.Binary;
using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class ZoneEffectDamageRuntimeTests
{
    // Directed in-memory/loopback mechanism check, no account/DB/schema writes.
    // The real current skill only supplies the positive top-level recovery
    // category; ten HP is an explicit arithmetic input, not its gameplay value.
    public static async Task VerifyFriendlyRecoveryPublication()
    {
        var resources = new ClientResourceCatalog(ClientResourceIdentity.DatabasePath(Directory.GetCurrentDirectory()),
            ClientResourceIdentity.GameSha256, ClientResourceIdentity.PackageIndexSha256);
        var spell = new ClientTargetedSkillCatalog(resources).Get(51703, 1)
            ?? throw new InvalidDataException("The current friendly recovery source is unavailable.");
        Require(spell.Damage.Attribute == 7, "The current source is not a recovery spell.");

        var normal = new FriendlyRecoveryScene(spell);
        await using (var recipient = await Transport.Open(normal.Scene, normal.Target))
        await using (var caster = await Transport.Open(normal.Scene, normal.Source))
        {
            Require(await recipient.Refresh() && await caster.Refresh(), "Recovery observers could not initialize.");
            await recipient.Drain(); await caster.Drain();
            var entry = normal.Recover();
            Require(entry.Source == normal.Source && entry.TargetActorId == normal.Target.ActorId
                && entry.TargetIncarnation == normal.Target.Token
                && entry.Presentation.EffectId == spell.SkillId
                && entry.HealthChange is { BeforeHp: 300, AfterHp: 310, ActualHealing: 10, ActualDamage: 0 },
                "The actual top-level recovery did not reach the common committed effect journal.");
            Require(ZoneSceneRuntime.IsOwnCommittedRecovery(normal.Target, entry)
                && !ZoneSceneRuntime.IsOwnCommittedRecovery(normal.Source, entry)
                && !ZoneSceneRuntime.IsOwnCommittedRecovery(new(normal.Target.ActorId, Guid.NewGuid()), entry),
                "Recipient recovery accepted another actor/incarnation.");
            var incomingDamage = entry with
            { HealthChange = new(normal.Target.ActorId, 310, 300, 351, 10, 0, entry.HealthChange.Version, null) };
            Require(!ZoneSceneRuntime.IsOwnCommittedRecovery(normal.Target, incomingDamage),
                "The new recipient recovery category also admitted incoming damage.");
            Require(await recipient.Refresh() && await caster.Refresh(), "Committed recovery views expired.");
            var packets = (await recipient.Drain()).Where(IsHealthOrRecovery).ToArray();
            Require(packets.Length == 2, "Recipient recovery was omitted or duplicated.");
            Hp(packets[0], normal.Target.ActorId, 10);
            Recovery(packets[1], normal.Target.ActorId, 10);
            Require(!(await caster.Drain()).Any(IsHealthOrRecovery),
                "An unknown peer actor received HP-applying recovery on the caster's native view.");
            Require(await recipient.Refresh() && !(await recipient.Drain()).Any(IsHealthOrRecovery),
                "A repeated refresh replayed committed recovery HP or its green number.");
        }

        var changedSource = new FriendlyRecoveryScene(spell);
        await using (var recipient = await Transport.Open(changedSource.Scene, changedSource.Target))
        {
            Require(await recipient.Refresh(), "Source-replacement observer could not initialize."); await recipient.Drain();
            var entry = changedSource.Recover();
            changedSource.ReplaceSource();
            Require(!changedSource.World.OwnsPlayerEffectDamageSource(entry)
                && changedSource.World.OwnsPlayerEffectDamageTarget(entry), "An old source event followed a new source incarnation.");
            Require(await recipient.Refresh(), "Source-replacement recipient expired.");
            var packets = (await recipient.Drain()).Where(IsHealthOrRecovery).ToArray();
            Require(packets.Length == 1, "An old source event emitted recovery presentation after replacement.");
            Hp(packets[0], changedSource.Target.ActorId, 10); // Final authoritative HP still synchronizes.
        }

        var changedTarget = new FriendlyRecoveryScene(spell);
        await using var previous = await Transport.Open(changedTarget.Scene, changedTarget.Target);
        Require(await previous.Refresh(), "Target-replacement observer could not initialize."); await previous.Drain();
        var oldEntry = changedTarget.Recover();
        var replacement = changedTarget.ReplaceTarget();
        Require(!changedTarget.World.OwnsPlayerEffectDamageTarget(oldEntry)
            && !ZoneSceneRuntime.IsOwnCommittedRecovery(replacement, oldEntry)
            && !await previous.Refresh() && !(await previous.Drain()).Any(IsHealthOrRecovery),
            "An old target event was published by a replaced recipient lease.");
        await using var next = await Transport.Open(changedTarget.Scene, replacement);
        Require(await next.Refresh() && !(await next.Drain()).Any(IsHealthOrRecovery),
            "A new recipient replayed an earlier incarnation's recovery history.");
    }

    private static bool IsHealthOrRecovery(byte[] packet)
        => Id(packet) is ActorStatePackets.PropertyDeltaMessage or MeleeAttributeResultPackets.Message
            or HealingPackets.RecoveryPresentationMessage;

    private static void Recovery(byte[] packet, uint target, uint amount)
    {
        Require(packet.Length == 20 && Id(packet) == HealingPackets.RecoveryPresentationMessage
            && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)) == 0
            && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(6)) == target
            && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(10)) == amount
            && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(14)) == HealingPackets.RecoveryPresentationFlags
            && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(16)) == ushort.MaxValue,
            "Recovery did not retain native source0/recipient/actual amount/green-number flags.");
    }

    private sealed class FriendlyRecoveryScene
    {
        private readonly CurrentTargetedSkillDefinition spell;
        private readonly CandidateCombatEffectRuntime runtime;
        private readonly Clock clock = new();
        private readonly CharacterInitialProfile profile = CharacterInitialProfile.Create(4) with { CurrentHp = 300 };
        public ZoneSceneDefinition Scene { get; }
        public SharedSceneInstance World => Scene.World;
        public ScenePlayerLease Source { get; }
        public ScenePlayerLease Target { get; }
        public FriendlyRecoveryScene(CurrentTargetedSkillDefinition spell)
        {
            this.spell = spell;
            Scene = ZoneSceneRuntime.CreateSharedScene(new SceneMapData(2, "Memory recovery", "S002", [], [], []), clock);
            var teams = new PlayerTeamMemberships(); teams.Set(1, 1); teams.Set(2, 1); World.BindTeamMemberships(teams);
            Source = Register(1, 351); Target = Register(2, 300);
            runtime = new(_ => new(null, "No buff roots in this top-level recovery check"), (_, _, _) => null, _ => 0);
            runtime.RegisterOwner(new(Source.ActorId, Source.Token), SceneKnownEnchantState.KnownEmpty);
            runtime.RegisterOwner(new(Target.ActorId, Target.Token), SceneKnownEnchantState.KnownEmpty);
        }
        private ScenePlayerLease Register(uint actor, uint hp)
        {
            var hasDefense = PlayerCombatCacheSnapshot.TryCreate(profile, out var defense);
            var hasOffense = PlayerOffensiveCacheSnapshot.TryCreate(profile, out var offense);
            Require(hasDefense && hasOffense, "Memory recovery needs a complete combat core.");
            return World.RegisterPlayer(actor, actor, new(0, 0), hp, profile.MaxHp, profile.Level, defense,
                ScenePlayerCombatAuthority.BufferedRuntimeAttributes(_ => { }, () => { }), offense, attributeProfile: profile);
        }
        public ScenePlayerEffectDamageEvent Recover()
        {
            var action = new CandidateEffectPeriodicHealthAction(0, spell.SkillId, 10, 100, 100, 1, spell)
                { TopLevelSpellRecovery = true, EffectKind = 1 };
            var proposal = runtime.PrepareRecoveryBatch([], [], [new(new(Source.ActorId, Source.Token),
                new(Target.ActorId, Target.Token), action)], World.Snapshot().Elapsed);
            Require(World.TryCommitCombatEffectState(proposal), "Common top-level recovery commit failed: "
                + string.Join(';', World.ReadCombatEffectFaults().Select(f => f.Reason)));
            return World.Snapshot().PlayerEffectDamageEvents!.Single();
        }
        public void ReplaceSource() => _ = Register(Source.ActorId, 351);
        public ScenePlayerLease ReplaceTarget() => Register(Target.ActorId, 310);
    }
}
