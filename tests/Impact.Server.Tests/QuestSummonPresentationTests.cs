using System.Buffers.Binary;
using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static class QuestSummonPresentationTests
{
    public static async Task Run()
    {
        var resources = new ClientResourceCatalog("work/runtime/sqlite/impact_client_18_0_1_58.db",
            ClientPlayerAttributeCatalog.CurrentGameSha256, ClientPlayerAttributeCatalog.CurrentPackageIndexSha256);
        var effects = new CurrentSkillEffectCatalog(resources);
        var browse = new ClientPresentationBrowseCatalog(resources);
        var family = resources.GetAll("C_Enchant.ini").Where(row => row.Fields.Length == 63 && row.ClientId.HasValue
            && Enumerable.Range(0, 4).Any(slot => row.Fields[9 + slot * 7] == "1070"
                && row.Fields[12 + slot * 7] is not ("" or "0"))).ToArray();
        var programs = family.Select(row => (Id: row.ClientId!.Value, Lookup: effects.Programs.Get(row.ClientId!.Value))).ToArray();
        var commands = programs.SelectMany(p => p.Lookup.Program?.Once.OfType<CandidateEffectSummonCommand>()
            .Where(c => c.PresentationEffectId > 0).Select(c => (p.Id, Program: p.Lookup.Program, Command: c)) ?? []).ToArray();
        Require(commands.Length >= 20 && commands.All(c => browse.GetActorEffect(c.Command.PresentationEffectId) is not null),
            "Special summon family was not compiled against exact current FX references.");
        Require(programs.Where(p => p.Id is 10857 or 10866).All(p => p.Lookup.Program is null
            || p.Lookup.Program.Gaps.Any(g => g.Contains("s00001-unavailable", StringComparison.Ordinal))),
            "A missing current FX stem was silently remapped.");
        Directory.CreateDirectory("work/exports/18.0.1.58_21b311448cd9/quest-patrol-summon-presentation-20261011");
        File.WriteAllText("work/exports/18.0.1.58_21b311448cd9/quest-patrol-summon-presentation-20261011/special-family.json",
            JsonSerializer.Serialize(programs.Select(p => new { p.Id, p.Lookup.Reason, p.Lookup.Program?.Gaps,
                Summons = p.Lookup.Program?.Once.OfType<CandidateEffectSummonCommand>().Select(c => new
                { c.Count, c.Definition.ClientId, c.PresentationEffectId, c.PresentationBone, c.LifetimeTenths }) }), new JsonSerializerOptions { WriteIndented = true }));
        // Select whole public shapes, not production per-ID exceptions. Preserve
        // other unresolved macros as diagnostics; native tests isolate1070 only.
        var monsterSkills = new ClientMonsterSkillCatalog(resources);
        var probe = ZoneSceneRuntime.CreateSharedScene(new(3, "QualificationFixture", "S003", [], [], []), new Clock(), monsterSkills: monsterSkills.Get);
        var lease = probe.World.RegisterPlayer(1, 1, new(100, 100), 100, 100);
        var participant = new CombatEffectEntity(lease.ActorId, lease.Token);
        var birthReady = commands.Where(c => probe.World.CanPrepareWorldEffectActions([new(participant, participant, c.Command)])).ToArray();
        File.WriteAllText("work/exports/18.0.1.58_21b311448cd9/quest-patrol-summon-presentation-20261011/special-world-family.json",
            JsonSerializer.Serialize(commands.Select(c => new { c.Id, BiologyId = c.Command.Definition.ClientId,
                c.Command.PresentationEffectId, c.Command.PresentationBone,
                BirthReady = birthReady.Contains(c), c.Program.Gaps,
                AiRuntime = c.Command.Definition.CandidateAiMovement?.Runtime is not null,
                AiSkillSelector = c.Command.Definition.CandidateAiMovement?.Runtime?.Field9,
                SkillActions = monsterSkills.Get(c.Command.Definition)?.Actions.Count,
                SkillGaps = monsterSkills.Get(c.Command.Definition)?.Gaps }), new JsonSerializerOptions { WriteIndented = true }));
        var cases = birthReady.Where(c => c.Program.Gaps.Count == 0 && c.Command.LifetimeTenths >= 50)
            .GroupBy(c => (c.Command.PresentationBone, Multiple: c.Command.Count > 1))
            .Select(g => g.First()).ToArray();
        Console.WriteLine($"World-qualified births: {birthReady.Length}/{commands.Length}; native presentation shapes: "
            + string.Join(';', cases.Select(c => $"{c.Id}/{c.Command.PresentationBone}/{c.Command.Count}")));
        Require(cases.Any(c => c.Command.PresentationBone == 11) && cases.Any(c => c.Command.Count > 1),
            "Native family lacks current single/multiple birth coverage.");
        // Current bone4 source templates retain separate AI/combat gaps. Prove
        // their wire fields on an already qualified current birth template;
        // this fixture is not a claim that those source roots can fully execute.
        var bone4 = commands.First(c => c.Command.PresentationBone == 4);
        cases = cases.Concat([(bone4.Id, bone4.Program,
            bone4.Command with { Definition = cases[0].Command.Definition, LifetimeTenths = 50 })]).ToArray();
        using var directory = new SqliteTestDirectory("quest-summon-presentation-tcp");
        var characters = new CharacterStore(Path.Combine(directory.Path, "business.db")); characters.Initialize();
        var items = new ClientItemCatalog(new(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256), resources);
        var inventory = new InventoryStore(characters.DatabasePath, items.GetItem);
        var progress = new CharacterProgressStore(characters.DatabasePath);
        var locations = new CharacterLocationStore(characters.DatabasePath);
        var equipment = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new(resources));
        var starter = new QuestStarterEffects(resources, inventory);
        var store = NativeQuestStore.CreateCurrent(characters.DatabasePath, resources, inventory, equipment, starterEffects: starter);
        var services = new QuestSessionServices(new(resources), store, _ => store, starter.SceneEvents, new(characters.DatabasePath));
        var map = new SceneMapData(3, "PresentationFixture", "S003", [], [], []);
        foreach (var current in cases)
        {
            var clock = new Clock(); var scene = ZoneSceneRuntime.CreateSharedScene(map, clock, monsterSkills: monsterSkills.Get);
            Character Create(string suffix)
            {
                var name = "FX" + current.Id + suffix; var account = characters.GetOrCreateLocalAccount(name);
                var character = characters.Create(account, 0, name, 4, new byte[32]);
                inventory.EnsureInitial(account, character.Id, name, [new(0, 30), new(1, 32, InventoryContainerKind.Equipment)], []);
                locations.Save(account, character.Id, new(3, "S003", 0, new(100, 100), DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()));
                return character;
            }
            Task<NativeQuestSessionTests.Transport> Open(Character character) => NativeQuestSessionTests.Transport.Open(
                character, progress, inventory, map, scene, new(resources), services, locationStore: locations);
            await using var first = await Open(Create("A")); await using var second = await Open(Create("B"));
            await first.Enter(); await second.Enter(); await Task.Delay(400); await first.Drain(); await second.Drain();
            var owner = new CombatEffectEntity(first.Lease.ActorId, first.Lease.Token);
            var isolated = current.Program with { Once = [current.Command], Conditions = [] };
            var runtime = new CandidateCombatEffectRuntime(_ => new(isolated, null), (_, _, _) => null, _ => 1);
            Require(scene.World.TryCommitCombatEffectState(runtime.PrepareOwnerRegistrations([
                new(owner, SceneKnownEnchantState.KnownEmpty, CandidateEffectControlSnapshot.KnownEmpty)])), "Native FX owner binding failed.");
            var before = scene.World.Snapshot().LastWorldEffectSequence;
            var failed = runtime.PrepareBatch([new(current.Id, owner, owner, 1, 1, -1)], scene.World.Snapshot().Elapsed);
            try { scene.World.TryCommitCombatEffectState(failed, persist: () => throw new IOException("rollback fixture")); }
            catch (IOException) { }
            Require(scene.World.Snapshot().Actors.All(a => a.Kind == SceneActorKind.Player)
                && scene.World.Snapshot().LastWorldEffectSequence == before, "Rollback published a birth FX.");
            var proposal = runtime.PrepareBatch([new(current.Id, owner, owner, 1, 1, -1)], scene.World.Snapshot().Elapsed);
            Require(scene.World.TryCommitCombatEffectState(proposal), $"Current special summon{current.Id} failed world commit: {proposal.Result.Reason}");
            var born = scene.World.Snapshot().Actors.Where(a => a.Kind == SceneActorKind.Biology).ToArray();
            Require(born.Length == current.Command.Count && !scene.World.TryCommitCombatEffectState(proposal), "Special summon duplicated or lost count.");
            await Task.Delay(600);
            VerifyWire(await first.Drain()); VerifyWire(await second.Drain());
            await using (var late = await Open(Create("C")))
            {
                var wire = (await late.Enter()).Concat(await late.Drain()).ToArray();
                Require(wire.All(p => Id(p) != ActorPresentationPackets.EffectMessage), "A new observer replayed historical birth FX.");
            }
            await Task.Delay(400);
            Require((await first.Drain()).All(p => Id(p) != ActorPresentationPackets.EffectMessage), "FX repeated on refresh.");
            var events = scene.World.Snapshot().WorldEffectEvents.Where(e => e.ActorPresentation is not null).ToArray();
            Require(events.Length == born.Length && events.All(scene.World.OwnsWorldEffect), "FX lost exact newborn incarnation.");
            clock.Advance(current.Command.LifetimeTenths / 10d + .1); scene.World.Snapshot();
            clock.Advance(61); scene.World.Snapshot();
            Require(events.All(e => !scene.World.OwnsWorldEffect(e)), "Retired summon kept a publishable FX owner.");
            void VerifyWire(IReadOnlyList<byte[]> wire)
            {
                foreach (var actor in born)
                {
                    var spawn = wire.Select((p, i) => (p, i)).Single(x => Id(x.p) == SceneEntityPackets.SpawnMessage && U32(x.p, 2) == actor.ActorId);
                    var fx = wire.Select((p, i) => (p, i)).Single(x => Id(x.p) == ActorPresentationPackets.EffectMessage && U32(x.p, 18) == actor.ActorId);
                    Require(spawn.i < fx.i && U32(fx.p, 2) == 0 && U32(fx.p, 6) == 0 && U32(fx.p, 10) == 0
                        && U32(fx.p, 14) == current.Command.PresentationEffectId
                        && BitConverter.UInt32BitsToSingle(U32(fx.p, 22)) == current.Command.PresentationBone,
                        "Birth FX lost native duration/action/mode/bone or preceded actor registration.");
                }
            }
        }
        var preview = GmPresentationPackets.ActorEffect(7, 12341, 3, 1001);
        Require(preview.SequenceEqual(ActorPresentationPackets.AttachedEffect(7, 12341, 30, 1001)), "Shared encoder changed GM wire fields.");
        Require(BitConverter.UInt32BitsToSingle(U32(ActorPresentationPackets.AttachedEffect(7, 12341, bone: -1), 22)) == -1,
            "Signed native bone input was truncated.");
        Require(BitConverter.UInt32BitsToSingle(U32(ActorPresentationPackets.AttachedEffect(7, 12341, bone: 7), 22)) == 7,
            "Native bone7 did not round-trip independently of missing FX1.");
        directory.Complete();
        Console.WriteLine($"VERIFIED {family.Length} current special-FX source rows, {commands.Length} compiled1070 commands; {cases.Length - 1} original native TCP shapes plus bone4 wire fixture: birth-before-FX, two observers, rollback, exact-once, late observer, expiry and shared GM encoding. Other root/AI/combat gaps retain diagnostics.");
    }
    private static ushort Id(byte[] packet) => BinaryPrimitives.ReadUInt16LittleEndian(packet);
    private static uint U32(byte[] packet, int at) => BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(at));
    private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    private sealed class Clock : TimeProvider
    {
        private long now;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => Interlocked.Read(ref now);
        public void Advance(double seconds) => Interlocked.Add(ref now, TimeSpan.FromSeconds(seconds).Ticks);
    }
}
