using System.Buffers.Binary;
using System.Diagnostics;
using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class FiveServiceLiveProtocolTests
{
    private sealed record PartyPetBuff(uint Effect, uint SourceKey, ushort Stacks, long ExpiresUnixMilliseconds,
        long AddedTimestamp, int SourceRow, uint ConflictGroup, string? SourceSha256);
    private sealed record PartyPetState(uint Actor, ushort Template, uint Owner, long VisibilityGeneration,
        long BirthTimestamp, long? CurrentHp, uint? CurrentMaxHp, string? MaximumUncertainty, string BirthHex,
        IReadOnlyList<PartyPetBuff> ActiveBuffs, IReadOnlyList<PartyPetBuff> Type204Sources, bool Type204Qualified);
    private sealed record PartyPetWire(ushort Opcode, uint Actor, long VisibilityGeneration, long Timestamp,
        long Value, uint Source, uint Effect, uint SourceKey, ushort Flags, ushort Animation, string Hex);
    private sealed record PartyScytheHealingSnapshot(uint Owner, long CapturedTimestamp, long Observer,
        string Baseline, IReadOnlyList<PartyPetState> Pets)
    {
        public IReadOnlyList<PartyPetState> CasterPets { get; init; } = [];
    }

    private static async Task<Role> PreparePartyScytheHealing(Role owner, IReadOnlyList<Role> roles,
        uint[] targets, ClientSkillCatalog skills, ClientCombatEffectProgramCatalog programs,
        List<PartyCastReceipt> receipts, string evidence, Func<Role, Task> waitReleased)
    {
        owner.partyScythePrograms = programs;
        var prior = owner.PartyOwnedScytheSummons().Select(p => p.Key).ToHashSet();
        // This is an actual learned native summon, after the independent52511
        // check. It never edits HP, templates, ownership or persisted state.
        var summon = SelectPartyRotation(owner, skills, null).Single(value => PartySkillGroup(value) == 52503);
        var fresh = await owner.PartyCast(summon, targets, "scythe-healing-fresh-summons", 7000);
        receipts.Add(fresh);
        Require(PartyCastCompleted(fresh), "The actual fresh summon preparation was refused.");
        await owner.WaitPartyScytheSummons();
        var born = owner.CapturePartyScytheHealing(checked((uint)owner.Character.Id), "new-owned-summons/S36124");
        await Write("scythe-healing-fresh-summons.json", new { PreviousActors = prior, Summon = fresh, Before = born });
        Require(born.Pets.Count == 3 && born.Pets.All(p => !prior.Contains(p.Actor)
                && p.BirthTimestamp >= fresh.RequestSentTimestamp
                && p.ActiveBuffs.All(buff => buff.Effect != 120625)),
            "Healing preparation did not replace all three old protected summons with fresh actual actors.");
        if (born.Pets.All(PartyPetHealingEligible)) return owner;

        // A peer reopens ordinary visibility while the pet owner stays in Map.
        // Its newS36124 observes the actual current maximum, not the old birth
        // maximum after52511. Existing buffs are identified before reentry so
        // their visibility replay cannot be mistaken for a fresh max mutation.
        var peer = roles.First(role => role != owner);
        peer.partyScythePrograms = programs;
        peer.partyScytheExistingBuffs = born.Pets.SelectMany(p => p.ActiveBuffs.Select(buff =>
            (Key: (p.Actor, buff.Effect, buff.SourceKey), buff.Stacks))).ToDictionary(p => p.Key, p => p.Stacks);
        await peer.ReturnToSelection(); await waitReleased(peer); await peer.EnterZone();
        await peer.ReturnToPartyBoss(roles[0].whipSpawnPositionForParty);
        await AwaitPartyVisibility([peer], targets);
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        PartyScytheHealingSnapshot refreshed;
        do
        {
            refreshed = peer.CapturePartyScytheHealing(checked((uint)owner.Character.Id), "peer-selection-reentry/S36124");
            if (refreshed.Pets.Count == 3 && refreshed.Pets.All(p => p.Type204Qualified)) break;
            await Task.Delay(25, deadline.Token);
        } while (true);
        await Write("scythe-healing-peer-refresh.json", new { OwnerStayedInMap = owner.Character.Id,
            Observer = peer.Character.Id, Original = born, Refreshed = refreshed });
        Require(refreshed.Pets.Select(p => p.Actor).ToHashSet().SetEquals(born.Pets.Select(p => p.Actor)),
            "Refreshing peer visibility changed or lost the original owner's actual summons.");
        Require(refreshed.Pets.All(PartyPetHealingEligible),
            "Actual summons are full, lack a current maximum/type204, or changed after the native baseline; no missing HP was fabricated. See scythe-healing-peer-refresh.json.");
        return peer;

        Task Write(string name, object value) => File.WriteAllTextAsync(Path.Combine(evidence, name),
            JsonSerializer.Serialize(value, new JsonSerializerOptions { WriteIndented = true }));
    }

    private static bool PartyPetHealingEligible(PartyPetState pet)
        => pet.Owner != 0 && pet.CurrentMaxHp is > 0 && pet.CurrentHp is > 0
            && pet.CurrentHp < pet.CurrentMaxHp && pet.MaximumUncertainty is null && pet.Type204Qualified;

    private static async Task VerifyPartyScytheHealing(Role owner, Role observer, PlayerSkillDefinition skill,
        PartyCastReceipt receipt, ClientCombatEffectProgramCatalog programs, string evidence)
    {
        var before = receipt.ScytheHealingBefore ?? throw new InvalidDataException("52513 has no actual send-fence pet snapshot.");
        var after = observer.CapturePartyScytheHealing(checked((uint)owner.Character.Id), "after52513");
        var roots = PartyRootIds(owner, skill);
        var rootFrames = receipt.BuffFrames.Where(f => f.Opcode == BuffPackets.AddMessage
            && f.Actor == owner.Character.Id && roots.Contains(f.Effect) && f.SourceKey != 0).ToArray();
        var sourceKeys = rootFrames.Select(f => f.SourceKey).Distinct().ToArray();
        var wrapper = programs.Get(51324).Program;
        var selector = wrapper is null ? [] : wrapper.Once.Concat(wrapper.PeriodicCommands).Concat(wrapper.End)
            .OfType<CandidateEffectTargetChildCommand>().Where(c => c.TargetMode == 8 && c.ChildId == 51325).ToArray();
        var actual = observer.ReadPartyPetWire(receipt.RequestSentTimestamp, receipt.ObservationEndTimestamp,
            before.Pets.Select(p => p.Actor).ToHashSet());
        var casterActual = owner.ReadPartyPetWire(receipt.RequestSentTimestamp, receipt.ObservationEndTimestamp,
            before.Pets.Select(p => p.Actor).ToHashSet());
        var casterAfter = owner.CapturePartyScytheHealing(checked((uint)owner.Character.Id), "caster-after52513");
        var outcomes = before.Pets.Select(pet =>
        {
            var wire = actual.Where(frame => frame.Actor == pet.Actor && frame.VisibilityGeneration == pet.VisibilityGeneration).ToArray();
            var casterBefore = before.CasterPets.SingleOrDefault(value => value.Actor == pet.Actor);
            var casterFinal = casterAfter.Pets.SingleOrDefault(value => value.Actor == pet.Actor);
            var casterWire = casterActual.Where(frame => frame.Actor == pet.Actor
                && frame.VisibilityGeneration == casterBefore?.VisibilityGeneration).ToArray();
            // ZoneSceneRuntime replays committed effect health only when
            // item.Source==observerLease. The caster receives53742+219; a
            // peer receives final53742 synchronization. Their local visibility
            // generations are independent and must never be interchanged.
            var deltas = casterWire.Where(frame => frame.Opcode == ActorStatePackets.PropertyDeltaMessage && frame.Value > 0).ToArray();
            var recovery = casterWire.Where(frame => frame.Opcode == HealingPackets.RecoveryPresentationMessage
                && frame.Source == 0 && frame.Value > 0 && frame.Flags == HealingPackets.RecoveryPresentationFlags
                && frame.Animation == HealingPackets.DirectResultAnimation).ToArray();
            var peerDeltas = wire.Where(frame => frame.Opcode == ActorStatePackets.PropertyDeltaMessage && frame.Value > 0).ToArray();
            // S219 is presentation only; consume matches one-to-one and never
            // apply its amount to HP a second time. Neither packet has a cast ID.
            var unused = recovery.ToList();
            var pairs = deltas.Select(delta =>
            {
                var match = unused.FirstOrDefault(frame => frame.Value == delta.Value);
                if (match is not null) unused.Remove(match);
                return new { Delta = delta, Recovery = match };
            }).ToArray();
            var child = receipt.BuffFrames.Where(frame => frame.Opcode == BuffPackets.AddMessage
                && frame.Actor == pet.Actor && frame.Effect == 51325).ToArray();
            var final = after.Pets.SingleOrDefault(value => value.Actor == pet.Actor);
            return new { Before = pet, After = final, PositiveHp = deltas.Sum(frame => frame.Value), Pairs = pairs,
                CasterBefore = casterBefore, CasterAfter = casterFinal, CasterWire = casterWire, PeerPositiveHp = peerDeltas,
                UnpairedRecovery = unused, ChildBuffs = child,
                ChildSourceQualified = child.Length != 0 && child.All(frame => sourceKeys.Contains(frame.SourceKey)),
                ContinuousActor = final is not null && final.Owner == pet.Owner && final.VisibilityGeneration == pet.VisibilityGeneration,
                CasterContinuousActor = casterBefore is not null && casterFinal is not null
                    && casterBefore.Owner == pet.Owner && casterFinal.Owner == pet.Owner
                    && casterBefore.Template == pet.Template && casterFinal.Template == pet.Template
                    && casterBefore.CurrentHp == pet.CurrentHp && casterFinal.CurrentHp == final?.CurrentHp
                    && casterBefore.VisibilityGeneration == casterFinal.VisibilityGeneration,
                ExactHpAccounting = final is not null && pet.CurrentHp + wire.Where(frame => frame.Opcode is
                    ActorStatePackets.PropertyDeltaMessage or MeleeAttributeResultPackets.Message).Sum(frame => frame.Value) == final.CurrentHp,
                CasterExactHpAccounting = casterBefore is not null && casterFinal is not null
                    && casterBefore.CurrentHp + casterWire.Where(frame => frame.Opcode is
                        ActorStatePackets.PropertyDeltaMessage or MeleeAttributeResultPackets.Message).Sum(frame => frame.Value) == casterFinal.CurrentHp,
                Complete = deltas.Length > 0 && pairs.All(pair => pair.Recovery is not null) && unused.Count == 0
                    && deltas.Select(frame => frame.Value).Order().SequenceEqual(peerDeltas.Select(frame => frame.Value).Order()) };
        }).ToArray();
        var qualified = before.Owner == owner.Character.Id && before.Pets.Count == 3
            && before.Pets.All(PartyPetHealingEligible) && roots.All(root => rootFrames.Any(frame => frame.Effect == root))
            && sourceKeys.Length == 1 && wrapper is { Gaps.Count: 0 } && selector.Length == 1;
        var passed = qualified && outcomes.All(value => value.Complete && value.ContinuousActor && value.ExactHpAccounting
            && value.CasterContinuousActor && value.CasterExactHpAccounting
            && (value.ChildBuffs.Length == 0 || value.ChildSourceQualified));
        await File.WriteAllTextAsync(Path.Combine(evidence, "scythe-52513-three-pet-healing.json"), JsonSerializer.Serialize(new
        {
            Skill = skill.SkillId, SourceActor = owner.Character.Id, Observer = observer.Character.Id,
            Before = before, After = after, RootFrames = rootFrames, RelayFrames = receipt.BuffFrames.Where(f => f.Effect == 51324),
            Selector = selector, Outcomes = outcomes, Wire = actual, CasterWire = casterActual, CasterAfter = casterAfter,
            Qualified = qualified, Passed = passed,
            SourceBoundary = "S53742 has no source; S219 source is deliberately zero. ZoneSceneRuntime's item.Source==observerLease gate publishes committed effect53742+219 only to the caster; the refreshed peer supplies currentS36124 max/HP and final53742 synchronization. Each observer retains its own visibility generation. Exact52513 roots, current mode8/51325 graph, type204, isolated request and three continuous owned actors qualify this window. A published51325 Buff must also match the original caster source.",
            LeaseBoundary = "S36124 exposes owner actor and this observer's visibility generation; it does not expose the server's incarnation/lease token. Remove or a new birth invalidates the prior generation."
        }, new JsonSerializerOptions { WriteIndented = true }));
        Require(passed, "52513 lacked three exact currently injured/type204 owned-pet positive S53742/S219 pairs or lost its native actor/source/HP boundary. See scythe-52513-three-pet-healing.json.");
        Console.WriteLine($"PARTY scythe52513: char={owner.Character.Id}; three fresh owned injured pets; positiveHp={string.Join(',', outcomes.Select(value => value.PositiveHp))}; exact53742+219 PASS.");
    }

    private sealed partial class Role
    {
        private sealed record PartyPetLive(uint Actor, ushort Template, uint Owner, long Generation, long BirthAt,
            long? Hp, uint? Maximum, string? MaximumUncertainty, string BirthHex);
        private readonly object partyPetGate = new();
        private readonly Dictionary<uint, PartyPetLive> partyPets = new();
        private readonly Dictionary<(uint Actor, uint Effect, uint Source), PartyPetBuff> partyPetBuffs = new();
        private readonly List<PartyPetWire> partyPetWire = [];
        private long partyPetGeneration;
        internal ClientCombatEffectProgramCatalog? partyScythePrograms;
        internal IReadOnlyDictionary<(uint Actor, uint Effect, uint Source), ushort> partyScytheExistingBuffs
            = new Dictionary<(uint, uint, uint), ushort>();

        private void ResetPartyPetView()
        {
            lock (partyPetGate) { partyPets.Clear(); partyPetBuffs.Clear(); partyPetWire.Clear(); }
        }
        private void ObservePartyPetBirth(uint actor, ushort template, uint owner, long? hp, uint? maximum, byte[] packet)
        {
            if (template is < 38807 or > 38812 || owner == 0) return;
            lock (partyPetGate)
            {
                foreach (var key in partyPetBuffs.Keys.Where(k => k.Actor == actor).ToArray()) partyPetBuffs.Remove(key);
                partyPets[actor] = new(actor, template, owner, ++partyPetGeneration, Stopwatch.GetTimestamp(), hp, maximum,
                    hp is null || maximum is null or 0 ? "S36124 current/max missing" : null, Convert.ToHexString(packet));
            }
        }
        private void ObservePartyPetPacket(byte[] packet)
        {
            var id = Id(packet); var at = Stopwatch.GetTimestamp();
            lock (partyPetGate)
            {
                if (id == SceneEntityPackets.RemoveMessage && packet.Length == 6)
                {
                    var removed = BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2));
                    partyPets.Remove(removed);
                    foreach (var key in partyPetBuffs.Keys.Where(k => k.Actor == removed).ToArray()) partyPetBuffs.Remove(key);
                    return;
                }
                uint actor, source = 0, effect = 0, sourceKey = 0; long value = 0; ushort flags = 0, animation = 0;
                if (id == ActorStatePackets.PropertyDeltaMessage && packet.Length == 12
                    && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(6)) == ActorStatePackets.CurrentHpProperty)
                { actor = BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)); value = BinaryPrimitives.ReadInt32LittleEndian(packet.AsSpan(8)); }
                else if (id == MeleeAttributeResultPackets.Message)
                {
                    var result = MeleeAttributeResultPackets.Parse(packet[2..]);
                    if (result.AttributeKey != ActorStatePackets.CurrentHpProperty) return;
                    actor = result.TargetActorId; source = result.SourceActorId; effect = checked((uint)result.Field40);
                    value = result.RawValues.Sum(v => (long)v);
                }
                else if (id == HealingPackets.RecoveryPresentationMessage && packet.Length == 20)
                {
                    source = BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)); actor = BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(6));
                    value = BinaryPrimitives.ReadInt32LittleEndian(packet.AsSpan(10)); flags = BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(14));
                    animation = BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(16));
                }
                else if (PartyBuff(packet, 0) is { } buff)
                {
                    actor = buff.Actor; effect = buff.Effect; sourceKey = buff.SourceKey;
                    if (!partyPets.TryGetValue(actor, out var target)) return;
                    var definition = partyScythePrograms?.GetDefinition(effect).Definition;
                    if (id == BuffPackets.AddMessage)
                        partyPetBuffs[(actor, effect, sourceKey)] = new(effect, sourceKey, buff.Stacks ?? 0,
                            buff.RemainingTenths is < 0 ? long.MaxValue : DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + (buff.RemainingTenths ?? 0) * 100L,
                            at, definition?.SourceRow ?? 0, definition?.ConflictGroup ?? 0, definition?.SourceSha256);
                    else partyPetBuffs.Remove((actor, effect, sourceKey));
                    var replay = id == BuffPackets.AddMessage && partyScytheExistingBuffs.TryGetValue((actor, effect, sourceKey), out var oldStack)
                        && oldStack == buff.Stacks;
                    if (!replay && (definition is null || definition.Macros.Any(m => m.Kind is 2001 or 2002
                        || m.Kind is 2081 or 2082 or 2085 or 2088 && m.RawParameters.Count >= 4
                            && decimal.TryParse(m.RawParameters[3], out var amount) && amount != 0)))
                        partyPets[actor] = target with { MaximumUncertainty = $"maximum-affecting or unknown Buff lifecycle: {effect}/{sourceKey}" };
                }
                else return;
                if (!partyPets.TryGetValue(actor, out var pet)) return;
                partyPetWire.Add(new(id, actor, pet.Generation, at, value, source, effect, sourceKey, flags, animation, Convert.ToHexString(packet)));
                if (id is ActorStatePackets.PropertyDeltaMessage or MeleeAttributeResultPackets.Message && pet.Hp is { } prior)
                {
                    var hp = Math.Max(0, prior + value);
                    partyPets[actor] = pet with { Hp = hp, MaximumUncertainty = pet.Maximum is { } max && hp > max
                        ? "observed HP exceeds last S36124 maximum" : pet.MaximumUncertainty };
                }
            }
        }
        internal PartyScytheHealingSnapshot CapturePartyScytheHealing(uint owner, string baseline)
        {
            lock (partyPetGate)
            {
                var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                var conditions = partyScythePrograms?.Get(51325).Program?.Conditions;
                var pets = partyPets.Values.Where(p => p.Owner == owner).OrderBy(p => p.Actor).Select(pet =>
                {
                    var buffs = partyPetBuffs.Where(pair => pair.Key.Actor == pet.Actor).Select(pair => pair.Value)
                        .Where(buff => buff.ExpiresUnixMilliseconds > now && buff.Stacks > 0).ToArray();
                    var types = buffs.Where(buff => buff.ConflictGroup == 204 && buff.SourceKey != 0).ToArray();
                    var stack = types.Sum(buff => buff.Stacks);
                    var qualified = conditions is { Count: > 0 } && conditions.All(condition => condition is
                        { ByType: true, EffectId: 204, RequirePresent: true, SubjectCaster: false, SubjectOwner: false }
                        && stack >= condition.MinimumStack && stack <= condition.MaximumStack);
                    return new PartyPetState(pet.Actor, pet.Template, pet.Owner, pet.Generation, pet.BirthAt, pet.Hp,
                        pet.Maximum, pet.MaximumUncertainty, pet.BirthHex, buffs, types, qualified);
                }).ToArray();
                return new(owner, Stopwatch.GetTimestamp(), Character.Id, baseline, pets);
            }
        }
        internal PartyPetWire[] ReadPartyPetWire(long from, long until, IReadOnlySet<uint> actors)
        { lock (partyPetGate) return partyPetWire.Where(frame => frame.Timestamp >= from && frame.Timestamp <= until && actors.Contains(frame.Actor)).ToArray(); }
    }
}
