using System.Buffers.Binary;
using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static class WeaponExpertPresentationTests
{
    internal static Task Run()
    {
        // This overlay is loaded by production startup, so JSON syntax and
        // evidence paths alone cannot validate newly added annotations.
        var rmi = RmiCatalog.Load("docs/protocols/rmi-semantics.18.0.1.58.json");
        Require(rmi.Find(RmiChannel.Zone, PlayerSkillModifierPackets.Message) is not null
            && rmi.Find(RmiChannel.Zone, PlayerSkillRegistrationPackets.ReplacementMessage) is not null,
            "Native specialization annotations are missing from the startup catalog.");
        var resources = new ClientResourceCatalog(ClientResourceIdentity.DatabasePath(Directory.GetCurrentDirectory()),
            ClientPlayerAttributeCatalog.CurrentGameSha256, ClientPlayerAttributeCatalog.CurrentPackageIndexSha256);
        var items = new ClientItemCatalog(new(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256), resources);
        var attributes = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new(resources));
        var growth = new CharacterExperienceStore(new(resources), attributes);
        var skills = new ClientSkillCatalog(resources);
        var effects = new ClientWeaponExpertEffectCatalog(resources);
        var experts = new ClientWeaponExpertCatalog(resources);
        var inventory = new InventorySnapshot([new(0, 30), new(1, 32, InventoryContainerKind.Equipment)], []);
        VerifyLearningGate(growth, attributes, skills, effects, experts, inventory);
        VerifyRemoval(growth, attributes, skills, effects, experts, inventory);
        var initial = growth.PreviewSetLevel(CharacterInitialProfile.Create(131072), inventory, 80).Durable;
        var registrations = skills.GetLevelAbilities(initial).ToDictionary(a => a.SkillId, a => (ushort)a.RawValue);
        var client = new NativeSkills(registrations);
        // Independent native model: registration of an existing key only
        // changes its value, so the original implementation cannot replace it.
        client.Apply(new PacketWriter(41655).U16(52558).U16(52981).U16(80).U32(0).Build());
        Require(client.Shortcut == 52558 && client.Learned.Contains(52558) && !client.Learned.Contains(52981),
            "S41655 fixture does not reproduce the existing-key branch of140435950.");

        var before = initial;
        IReadOnlyDictionary<ushort, ushort> serverSkills = registrations;
        IReadOnlyDictionary<PlayerSkillModifierKey, int> published = new Dictionary<PlayerSkillModifierKey, int>();
        var clientGroups = new Dictionary<(ushort, ushort), int>();
        foreach (ushort tier in new ushort[] { 1, 30, 60 })
        {
            var state = experts.Initialize(initial.Level, initial.ClassMask, WeaponExpertState.Empty);
            state = state.Replace(initial.ClassMask, 0, WeaponExpertBranch.Initial with { Level = tier }) with { SelectedBranch = 0 };
            var after = attributes.Rebuild(initial with { WeaponExpert = state }, inventory).Profile;
            var projection = GameWeaponExpertBusiness.PrepareSkills(skills, effects, before, after, serverSkills, CharacterQuestAssetState.Empty.Hotbars);
            foreach (var frame in projection.Frames) client.Apply(frame);
            var expected = (ushort)(tier == 1 ? 52981 : tier == 30 ? 52982 : 52983);
            Require(client.Shortcut == expected && client.Learned.Contains(expected) && !client.Learned.Contains(52558)
                && client.Values.GetValueOrDefault(expected) == 80 && projection.Skills.GetValueOrDefault((ushort)52558) == 0,
                $"Tier{tier} did not replace the native key/hotbar or retire server base eligibility.");
            Require(skills.AssessLearning(expected, new(after.Level, after.ClassMask, after.SecondaryClassMask, projection.Skills))
                    .Status == PlayerSkillLearningStatus.KnownConditionsMet
                && skills.AssessLearning(52558, new(after.Level, after.ClassMask, after.SecondaryClassMask, projection.Skills))
                    .Status == PlayerSkillLearningStatus.NotRegistered,
                "The native variant and authoritative learning gate disagree.");
            var frameSnapshot = after.AttributeBuildPlan!.CreateFactory(2807).ReadSnapshot(DateTimeOffset.UnixEpoch);
            var panel = PlayerPanelAttributePackets.ConditionalAttributes(2807, frameSnapshot)
                .Single(packet => U16(packet, 6) == 1022);
            // Current setter1403D8610:4*1022-1992=2096. Speed UI and
            // cooldown14053BA30 read this signed integer divided by100.
            var nativeRaw = (int)MathF.Round(BitConverter.UInt32BitsToSingle(U32(panel, 8)), MidpointRounding.AwayFromZero);
            Require(4 * U16(panel, 6) - 1992 == 2096 && nativeRaw == (tier == 1 ? 200 : tier == 30 ? 300 : 400)
                && frameSnapshot.Core!.Speed == initial.DerivedField80,
                "2086 was omitted, scaled as speed points or published to the wrong native field.");
            var modifiers = PlayerSkillModifierPackets.Values(frameSnapshot);
            foreach (var packet in PlayerSkillModifierPackets.Changes(modifiers, published)) ApplyGroup(packet);
            Require(clientGroups[(17, 52556)] == (tier == 1 ? 2 : tier == 30 ? 4 : 8),
                "The current native group17 map did not receive this tier's absolute DOT modifier.");
            foreach (var packet in PlayerSkillModifierPackets.Changes(modifiers, new Dictionary<PlayerSkillModifierKey, int>())) ApplyGroup(packet);
            Require(clientGroups[(17, 52556)] == (tier == 1 ? 2 : tier == 30 ? 4 : 8), "Repeated group state accumulated a delta.");
            Require(PlayerSkillModifierPackets.Changes(modifiers, modifiers).Count == 0,
                "An unchanged snapshot repeats native group updates.");
            var repeated = GameWeaponExpertBusiness.PrepareSkills(skills, effects, after, after, projection.Skills, CharacterQuestAssetState.Empty.Hotbars);
            Require(repeated.Frames.Length == 0, "An unchanged specialization repeats skill replacement/new-skill notification.");
            before = after; serverSkills = projection.Skills; published = modifiers;
        }
        // Reproduce a shared growth refresh registering the original skill
        // before the final specialization edit. The old implementation let it
        // remain active and overwrote the variant's display/state.
        var leveled = before with { Level = 81 };
        var refreshed = serverSkills.ToDictionary(); refreshed[52558] = 81;
        client.Apply(new PacketWriter(41655).U16(52558).U16(52558).U16(81).U32(0).Build());
        var levelPlan = GameWeaponExpertBusiness.PrepareSkills(skills, effects, before, leveled, refreshed, CharacterQuestAssetState.Empty.Hotbars);
        foreach (var packet in levelPlan.Frames) client.Apply(packet);
        Require(client.Shortcut == 52983 && !client.Learned.Contains(52558) && client.Values[52983] == 81
            && levelPlan.Skills.GetValueOrDefault((ushort)52558) == 0, "A level refresh revived the superseded base registration.");
        var restored = GameWeaponExpertBusiness.PrepareSkills(skills, effects, leveled, initial, levelPlan.Skills, CharacterQuestAssetState.Empty.Hotbars);
        foreach (var packet in restored.Frames) client.Apply(packet);
        Require(client.Shortcut == 52558 && client.Learned.Contains(52558) && !client.Learned.Contains(52983)
            && restored.Skills.GetValueOrDefault((ushort)52983) == 0 && restored.Skills[52558] == 80,
            "Revocation did not restore the ordinary skill and remove old variant eligibility.");
        var cleared = initial.AttributeBuildPlan!.CreateFactory(2807).ReadSnapshot(DateTimeOffset.UnixEpoch);
        foreach (var packet in PlayerSkillModifierPackets.Changes(PlayerSkillModifierPackets.Values(cleared), published)) ApplyGroup(packet);
        Require(clientGroups[(17, 52556)] == 0
            && PlayerPanelAttributePackets.ConditionalAttributeValues(2807, cleared)[1022] == 0,
            "Removed specialization left stale native scalar/group contributions.");
        Console.WriteLine("VERIFIED weapon expert: current tiers1/30/60, true native replacement/hotbar, server variant/base gates, repeat, growth restoration, key1022 scaling, absolute groups and zero withdrawal.");
        return Task.CompletedTask;

        void ApplyGroup(byte[] packet)
        {
            Require(U16(packet, 0) == 19225 && packet.Length == 14, "Current group reader requires twoWORD/twoDWORD.");
            var key = (U16(packet, 2), U16(packet, 4));
            //1404CA630 inserts field36, updates an existing node fromfield40.
            clientGroups[key] = unchecked((int)U32(packet, clientGroups.ContainsKey(key) ? 10 : 6));
        }
    }

    internal static Task RunLearningGate()
    {
        var resources = new ClientResourceCatalog(ClientResourceIdentity.DatabasePath(Directory.GetCurrentDirectory()),
            ClientPlayerAttributeCatalog.CurrentGameSha256, ClientPlayerAttributeCatalog.CurrentPackageIndexSha256);
        var items = new ClientItemCatalog(new(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256), resources);
        var attributes = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new(resources));
        VerifyLearningGate(new(new(resources), attributes), attributes, new(resources), new(resources), new(resources),
            new([new(0, 30), new(1, 32, InventoryContainerKind.Equipment)], []));
        return Task.CompletedTask;
    }

    internal static Task RunRemoval()
    {
        var resources = new ClientResourceCatalog(ClientResourceIdentity.DatabasePath(Directory.GetCurrentDirectory()),
            ClientPlayerAttributeCatalog.CurrentGameSha256, ClientPlayerAttributeCatalog.CurrentPackageIndexSha256);
        var items = new ClientItemCatalog(new(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256), resources);
        var attributes = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new(resources));
        VerifyRemoval(new(new(resources), attributes), attributes, new(resources), new(resources), new(resources),
            new([new(0, 30), new(1, 32, InventoryContainerKind.Equipment)], []));
        return Task.CompletedTask;
    }

    private static void VerifyRemoval(CharacterExperienceStore growth, ClientStrengtheningAttributeCatalog attributes,
        ClientSkillCatalog skills, ClientWeaponExpertEffectCatalog effects, ClientWeaponExpertCatalog experts,
        InventorySnapshot inventory)
    {
        var initial = growth.PreviewSetLevel(CharacterInitialProfile.Create(131072), inventory, 13).Durable;
        var state = experts.Initialize(initial.Level, initial.ClassMask, WeaponExpertState.Empty) with { SelectedBranch = 0 };
        var left = attributes.Rebuild(initial with { WeaponExpert = state }, inventory).Profile;
        var bars = CharacterQuestAssetState.Empty.Hotbars.Select(bar => (IReadOnlyList<ulong>)bar.ToArray()).ToArray();
        ((ulong[])bars[0])[0] = 0x06000CD4B000CD4B;
        ((ulong[])bars[3])[7] = 0x11ABCDEF12345678;
        var initialSkills = skills.GetLevelAbilities(initial).ToDictionary(a => a.SkillId, a => (ushort)a.RawValue);
        var native = new NativeSkills(initialSkills);
        var enabled = GameWeaponExpertBusiness.PrepareSkills(skills, effects, initial, left, initialSkills, CharacterQuestAssetState.Empty.Hotbars);
        foreach (var frame in enabled.Frames) native.Apply(frame);
        Require(native.Learned.Contains(52560), "Current left-route grant fixture changed.");
        var right = attributes.Rebuild(left with { WeaponExpert = left.WeaponExpert with { SelectedBranch = 1 } }, inventory).Profile;
        var switched = GameWeaponExpertBusiness.PrepareSkills(skills, effects, left, right, enabled.Skills, bars);
        foreach (var frame in switched.Frames) native.Apply(frame);
        Console.WriteLine($"Branch switch: oldLearned={native.Learned.Contains(52560)}, oldRaw={native.Values.GetValueOrDefault((ushort)52560)}, newLearned={native.Learned.Contains(52561)}");
        Require(!native.Learned.Contains(52560) && !native.Values.ContainsKey(52560)
            && !switched.Skills.ContainsKey(52560) && native.Learned.Contains(52561),
            "Switching expertise leaves the withdrawn grant in the native learned set as a level0 skill.");
        Require(native.Hotbars.SelectMany(bar => bar).SequenceEqual(bars.SelectMany(bar => bar))
            && native.Values[52555] == 13 && native.Values[62005] == 1,
            "Learned-set withdrawal changed opaque shortcut values or unrelated skill levels.");
        var repeat = GameWeaponExpertBusiness.PrepareSkills(skills, effects, right, right, switched.Skills, bars);
        Require(repeat.Frames.Length == 0, "An unchanged branch repeats learned-set replacement.");
        var restored = GameWeaponExpertBusiness.PrepareSkills(skills, effects, right, left, switched.Skills, bars);
        foreach (var frame in restored.Frames) native.Apply(frame);
        Require(native.Learned.Contains(52560) && !native.Learned.Contains(52561), "Switching back left the old right-route grant.");
        var legacyZero = restored.Skills.ToDictionary(); legacyZero[52561] = 0;
        var cleaned = GameWeaponExpertBusiness.PrepareSkills(skills, effects, left, left, legacyZero, bars);
        native.Apply(PlayerSkillRegistrationPackets.Register(52561, 1));
        foreach (var frame in cleaned.Frames) native.Apply(frame);
        Require(!native.Learned.Contains(52561) && !cleaned.Skills.ContainsKey(52561), "A legacy zero tombstone survived cleanup.");
        var revoked = GameWeaponExpertBusiness.PrepareSkills(skills, effects, left, initial, cleaned.Skills, bars);
        foreach (var frame in revoked.Frames) native.Apply(frame);
        Require(!native.Learned.Contains(52560) && !native.Learned.Contains(52561)
            && native.Hotbars.SelectMany(bar => bar).SequenceEqual(bars.SelectMany(bar => bar)),
            "Revocation failed to remove the grant or preserve complete shortcut state.");
        var level24 = growth.PreviewSetLevel(left, inventory, 24).Durable;
        var base24 = level24 with { WeaponExpert = WeaponExpertState.Empty };
        var registry24 = skills.GetLevelAbilities(base24).ToDictionary(a => a.SkillId, a => (ushort)a.RawValue);
        var native24 = new NativeSkills(registry24);
        var active24 = GameWeaponExpertBusiness.PrepareSkills(skills, effects, base24, level24, registry24, bars);
        foreach (var frame in active24.Frames) native24.Apply(frame);
        var right24 = level24 with { WeaponExpert = level24.WeaponExpert with { SelectedBranch = 1 } };
        var switched24 = GameWeaponExpertBusiness.PrepareSkills(skills, effects, level24, right24, active24.Skills, bars);
        foreach (var frame in switched24.Frames) native24.Apply(frame);
        Require(U16(switched24.Frames[0], 0) == 26144 && native24.Shortcut == 52558
            && native24.Learned.Contains(52558) && native24.Values[52558] == 24
            && !native24.Learned.Contains(52981) && !native24.Learned.Contains(52560),
            "Full withdrawal snapshot and true variant restoration were ordered incorrectly.");
        Console.WriteLine("PASS specialization removal: branch switch/back, revocation, legacy zero cleanup, repeat, complete hotbars and unrelated values.");
    }

    private static void VerifyLearningGate(CharacterExperienceStore growth, ClientStrengtheningAttributeCatalog attributes,
        ClientSkillCatalog skills, ClientWeaponExpertEffectCatalog effects, ClientWeaponExpertCatalog experts,
        InventorySnapshot inventory)
    {
        var initial = growth.PreviewSetLevel(CharacterInitialProfile.Create(131072), inventory, 5).Durable;
        var state = experts.Initialize(initial.Level, initial.ClassMask, WeaponExpertState.Empty) with { SelectedBranch = 0 };
        var before = attributes.Rebuild(initial with { WeaponExpert = state }, inventory).Profile;
        var registered = GameWeaponExpertBusiness.PrepareSkills(skills, effects, initial, before,
            skills.GetLevelAbilities(initial).ToDictionary(a => a.SkillId, a => (ushort)a.RawValue), CharacterQuestAssetState.Empty.Hotbars).Skills;
        Require(skills.GetByClientId(52558)!.MainRequiredLevel == 24, "Current base-skill learning fixture changed.");
        var history = registered.ToDictionary(); history[52558] = 0;
        Require(!skills.GetLevelAbilities(before, history).Any(a => a.SkillId == 52558),
            "A withdrawn zero value is mistaken for positive learning history.");
        history[52558] = 24;
        Require(skills.GetLevelAbilities(before, history).Any(a => a.SkillId == 52558 && a.RawValue == 5)
            && skills.AssessLearning(52558, new(before.Level, before.ClassMask, before.SecondaryClassMask, history))
                .Status == PlayerSkillLearningStatus.BelowRequiredLevel,
            "Positive ordinary downgrade history or its separate learning gate was lost.");
        foreach (ushort level in new ushort[] { 6, 7, 23, 24 })
        {
            var after = growth.PreviewSetLevel(before, inventory, level).Durable;
            var ordinary = skills.GetLevelAbilities(after, registered);
            var fresh = ordinary.Where(a => registered.GetValueOrDefault(a.SkillId) == 0).ToArray();
            var refreshed = registered.ToDictionary();
            foreach (var ability in ordinary) refreshed[ability.SkillId] = ability.RawValue;
            var projected = GameWeaponExpertBusiness.PrepareSkills(skills, effects, before, after, refreshed, CharacterQuestAssetState.Empty.Hotbars);
            Console.WriteLine($"Learning gate level={level}: freshBase={fresh.Any(a => a.SkillId == 52558)}, variantRaw={projected.Skills.GetValueOrDefault((ushort)52981)}, swaps={projected.Frames.Count(p => U16(p, 0) == 49406)}");
            if (level < 24)
                Require(!fresh.Any(a => a.SkillId == 52558)
                    && projected.Skills.GetValueOrDefault((ushort)52558) == 0
                    && projected.Skills.GetValueOrDefault((ushort)52981) == 0
                    && !projected.Frames.Any(p => U16(p, 0) == 49406),
                    "An unlearned base skill or variant was revived and pushed to the native hotbar below level24.");
            else
                Require(fresh.Any(a => a.SkillId == 52558)
                    && projected.Skills.GetValueOrDefault((ushort)52558) == 0
                    && projected.Skills.GetValueOrDefault((ushort)52981) == 24
                    && projected.Frames.Count(p => U16(p, 0) == 49406) == 1,
                    "The actual base-skill unlock did not activate exactly one qualified replacement.");
            before = after; registered = projected.Skills;
        }
        // A previously positive, now under-level registration must not bypass
        // the base learning gate or create a native learned entry with raw0.
        var downgraded = growth.PreviewSetLevel(before, inventory, 23).Durable;
        var withdrawn = GameWeaponExpertBusiness.PrepareSkills(skills, effects, before, downgraded, registered, CharacterQuestAssetState.Empty.Hotbars);
        Require(withdrawn.Skills.GetValueOrDefault((ushort)52981) == 0
            && !withdrawn.Frames.Any(p => U16(p, 0) == 49406), "Downgrade created an unqualified/zero-valued native replacement.");
        var repeated = GameWeaponExpertBusiness.PrepareSkills(skills, effects, downgraded, downgraded, withdrawn.Skills, CharacterQuestAssetState.Empty.Hotbars);
        Require(repeated.Frames.Length == 0, "Under-level zero registrations revived on repeat.");
        var deselected = downgraded with { WeaponExpert = downgraded.WeaponExpert with { SelectedBranch = -1 } };
        var removed = GameWeaponExpertBusiness.PrepareSkills(skills, effects, downgraded, deselected, withdrawn.Skills, CharacterQuestAssetState.Empty.Hotbars);
        Require(removed.Skills.GetValueOrDefault((ushort)52558) == 0
            && !removed.Frames.Any(p => U16(p, 0) == 49406), "Under-level removal installed the locked base skill.");
        Console.WriteLine("PASS specialization learning gate: below24 growth/repeat, actual24 unlock, downgrade and under-level withdrawal.");
    }

    private sealed class NativeSkills(IReadOnlyDictionary<ushort, ushort> initial)
    {
        internal HashSet<ushort> Learned = initial.Keys.ToHashSet();
        internal Dictionary<ushort, ushort> Values = initial.ToDictionary();
        internal IReadOnlyList<IReadOnlyList<ulong>> Hotbars = [];
        internal ushort Shortcut = 52558;
        internal void Apply(byte[] packet)
        {
            if (U16(packet, 0) == 41655)
            { Learned.Add(U16(packet, 2)); Values[U16(packet, 2)] = U16(packet, 6); }
            else if (U16(packet, 0) == 61419)
            {
                for (int i = 0; i < U16(packet, 2); i++)
                    if (Values.ContainsKey(U16(packet, 4 + 4 * i))) Values[U16(packet, 4 + 4 * i)] = U16(packet, 6 + 4 * i);
            }
            else if (U16(packet, 0) == 49406)
            {
                Require(packet.Length == 12 && U16(packet, 2) == U16(packet, 6) && U16(packet, 4) == U16(packet, 8),
                    "Native swap requires old/new registration and definition identities, plus rawWORD.");
                Learned.Remove(U16(packet, 2)); Values.Remove(U16(packet, 2));
                Learned.Add(U16(packet, 4)); Values[U16(packet, 4)] = U16(packet, 10);
                if (Shortcut == U16(packet, 6)) Shortcut = U16(packet, 8);
            }
            else if (U16(packet, 0) == 26144)
            {
                Require(U32(packet, 2) == 0, "Unqualified native field32 producer.");
                int offset = 8;
                var retained = Values.ToDictionary();
                Learned.Clear(); Values.Clear();
                for (int i = 0; i < U16(packet, 6); i++)
                {
                    var id = U16(packet, offset);
                    Require(U16(packet, offset + 2) == 1 && U16(packet, offset + 4) == id,
                        "Learned key/definition vector differs from the current registration producer.");
                    offset += 6; Learned.Add(id); Values[id] = retained.GetValueOrDefault(id);
                }
                var count = U16(packet, offset); offset += 2;
                var bars = new List<IReadOnlyList<ulong>>();
                for (int i = 0; i < count; i++)
                {
                    var slots = U16(packet, offset); offset += 2;
                    var bar = new ulong[slots];
                    for (int j = 0; j < slots; j++)
                    { bar[j] = BinaryPrimitives.ReadUInt64LittleEndian(packet.AsSpan(offset)); offset += 8; }
                    bars.Add(bar);
                }
                Require(offset == packet.Length && bars.Count == 4 && bars.All(bar => bar.Count == 8),
                    "Learned-set snapshot omitted or malformed complete native hotbars.");
                Hotbars = bars;
            }
            else throw new InvalidDataException("Unexpected skill native message.");
        }
    }
    private static ushort U16(byte[] packet, int offset) => BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(offset));
    private static uint U32(byte[] packet, int offset) => BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(offset));
    private static void Require(bool condition, string message) { if (!condition) throw new InvalidDataException(message); }
}
