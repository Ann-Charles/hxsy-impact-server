using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class FiveServiceLiveProtocolTests
{
    private sealed record BossEidolonSkill(ushort Skill, string Name, uint TargetMode, uint Animation,
        bool Utility, bool PositiveHealthGraph, bool FriendlySelectionGraph, double[] HitMilliseconds,
        double EndMilliseconds, double CooldownMilliseconds, uint[] Roots, uint[] ReachableEffects, string[] GraphGaps);
    private sealed record BossEidolonPlan(long Character, byte Slot, EidolonState Owned, uint ExpectedPicture,
        uint ExpectedBirthHp, string Model, string ModelPath, BossEidolonSkill[] Skills,
        IReadOnlyDictionary<ushort, ushort> CommandActions);
    private sealed record BossEidolonBinding(BossEidolonPlan Plan, EidolonNativeActor Native,
        PersistentCombatRoster.OwnerObservation Owner, BossNativeFrame Birth, bool IdentityQualified, string Boundary,
        long SummonRequestedAt);
    private sealed record BossEidolonControl(long Character, uint Actor, byte Slot, string Phase,
        ushort Operation, ushort? Skill, uint? Mode, uint Target, byte ClaimedStatus,
        BossNativeFrame StatusSource, long At, string OutgoingHex, bool Sent, string? Error, string Boundary);
    private sealed record BossEidolonAction(long Observer, uint Cast, ushort Skill, uint Source, uint Target, uint Animation, long At, string Hex);
    private sealed record BossEidolonHealth(long Observer, long At, ushort Channel, uint Source, uint Target,
        int? Effect, long Delta, string Hex);
    private sealed record BossEidolonBuff(long Observer, long At, uint Target, uint Effect, uint SourceKey,
        ushort Stacks, int RemainingTenths, bool Removal, string Hex);
    private sealed record BossEidolonDamagePoint(long At, uint Target, BossNativeFrame[] Frames,
        long ExactPetDamage, long AllDirectDamage, long S53742Delta, long S45144Delta,
        bool SharedHpLossObserved, bool AllDirectResultsReconciled, bool ExclusivePetDirectResults, string Boundary);
    private sealed record BossEidolonUtility(BossEidolonAction Action, BossEidolonBuff[] CandidateFriendlyBuffs,
        BossEidolonHealth[] PositiveRecipientHp, BossRecoveryFrame[] AnonymousRecoveryPresentation,
        WhipWireResult[] ExactPetRecoveryResults, BossEidolonHealth[] ExactPetRecoveryEffectHp, bool ExactPetRecoveryWithHp,
        uint[] OtherPetActorsWithOverlappingActions, string Boundary)
    {
        public bool ExactPetRecoveryAmountMatchedOwnHp { get; init; }
    }
    private sealed record BossEidolonSkillObservation(BossEidolonSkill Expected, BossEidolonAction[] ActualActions,
        WhipWireResult[] ExactSourceResults, BossEidolonDamagePoint[] DamagePublicationPoints,
        BossEidolonUtility[] UtilityWindows, string Status, string[] UnverifiedSemantics);
    private sealed record BossEidolonContribution(long Character, uint Partner, uint Actor, uint Boss,
        BossEidolonBinding Identity, BossEidolonSkillObservation[] Skills, ushort[] UnobservedSkills,
        ushort[] UnexpectedActionSkills, WhipWireResult[] AllExactSourceResults,
        BossEidolonHealth[] ExactSourceEffectHp, BossNativeFrame[] LifetimeFrames,
        bool ActualActionAndDamageWithHpObserved, bool FullSkillAcceptance, string Boundary)
    {
        public bool PureRecoveryContributionPermitted { get; init; }
        public bool ActualActionAndExactRecoveryWithHpObserved => Boss != 0 && Identity.IdentityQualified
            && Skills.Any(skill => skill.ActualActions.Length > 0 && skill.UtilityWindows.Any(window => window.ExactPetRecoveryWithHp
                && window.ExactPetRecoveryAmountMatchedOwnHp));
        public bool OriginalPetAliveInObservedLifetime => LifetimeFrames.All(frame => frame.Opcode != SceneEntityPackets.RemoveMessage
            && (frame.Opcode != ActorStatePackets.ControlFlagsMessage || Convert.FromHexString(frame.Hex) is { Length: 11 } packet
                && (BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(6)) & BiologyDeathPackets.DeadActorFlag) == 0));
        public bool IndependentContributionQualified => ActualActionAndDamageWithHpObserved
            || PureRecoveryContributionPermitted && OriginalPetAliveInObservedLifetime && ActualActionAndExactRecoveryWithHpObserved;
    }

    private static bool IsPureBossRecoveryEidolon(BossEidolonPlan plan) => plan.Skills.Length > 0
        && plan.Skills.All(skill => skill.Utility && skill.GraphGaps.Length == 0)
        && plan.Skills.Any(skill => skill.PositiveHealthGraph);

    private static BossEidolonPlan ReadBossEidolonPlan(Character character, BusinessDatabaseTarget target,
        ClientResourceCatalog resources, ClientEidolonCatalog catalog, ClientItemCatalog items)
    {
        // Read-only current persistent business state. Never change formation,
        // grant/level a partner, or replace an already-live owner here.
        var store = new EidolonStore(target, new(target, items.GetItem), catalog.GetEidolon, catalog.GetKey, catalog.GetWash);
        var snapshot = store.Get(character.AccountId, character.Id, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        var slot = snapshot.Team.SingleOrDefault(value => value.Slot == 0)
            ?? throw new InvalidDataException("Actual retained Boss member has no persistent Eidolon slot0: " + character.Id);
        var owned = snapshot.Owned.Single(value => value.PartnerClientId == slot.PartnerClientId);
        var appearance = catalog.GetCombatAppearance(owned.PartnerClientId, owned.Level, owned.Star);
        var combat = appearance.Combat ?? throw new InvalidDataException("Actual retained Eidolon has no qualified current combat plan.");
        var model = new ClientMotionCatalog(resources).GetBiology(appearance.PictureId).Definition
            ?? throw new InvalidDataException("Actual retained Eidolon has no current model association.");
        var effects = new CurrentSkillEffectCatalog(resources);
        var expected = combat.Skills.Actions.Values.Select(action =>
        {
            var visited = new HashSet<uint>();
            var gaps = new List<string>();
            var healing = action.IsOwnedUtility && (int.TryParse(action.Definition.RawFields[55], out var attack) && attack > 0
                || int.TryParse(action.Definition.RawFields[58], out var formula) && formula > 0);
            var friendly = action.IsOwnedUtility;
            void Visit(uint effect)
            {
                if (effect == 0 || !visited.Add(effect)) return;
                if (visited.Count > 128) { gaps.Add("bounded-effect-discovery-limit"); return; }
                var lookup = effects.Programs.Get(effect);
                if (lookup.Program is not { } program) { gaps.Add($"effect{effect}:{lookup.Reason}"); return; }
                foreach (var candidate in program.EventProgram is { } evt ? new[] { program, evt.Program } : new[] { program })
                {
                    gaps.AddRange(candidate.Gaps.Select(gap => $"effect{effect}:{gap}"));
                    healing |= candidate.Definition.Kind == 1 && candidate.PeriodicHealth.Any(health =>
                        health.MinimumRate >= 0 && health.MaximumRate >= 0
                        && (health.MaximumRate > 0 || health.MaximumAttackRate > 0));
                    if (candidate.GeneratedStart.Count > 0) gaps.Add($"effect{effect}:generated-system-effects-not-expanded-by-native-audit");
                    foreach (var command in candidate.Once.Concat(candidate.End).Concat(candidate.PeriodicCommands))
                    {
                        switch (command)
                        {
                            case CandidateEffectChildCommand child: foreach (var id in child.ChildIds) Visit(id); break;
                            case CandidateEffectTargetChildCommand child:
                                friendly |= child.Friendship == 1 && child.TargetMode is 3 or 4 or 7 or 8;
                                Visit(child.ChildId); break;
                            case CandidateEffectChildByTypeCommand child: Visit(child.ChildId); break;
                            case CandidateEffectConditionalChildrenCommand child: foreach (var id in child.ChildIds) Visit(id); break;
                            case CandidateEffectHurtCountCommand child: Visit(child.ChildId); break;
                            case CandidateEffectAreaChildCommand child: Visit(child.Application.EffectId); break;
                            case CandidateEffectGroundFieldCommand child: foreach (var id in child.Definition.EffectIds) Visit(id); break;
                            case CandidateEffectFormulaHealthCommand { EffectKind: 1, MinimumRate: >= 0, MaximumRate: > 0 }: healing = true; break;
                            case CandidateEffectPeriodicHealthAction { EffectKind: 1, MinimumRate: >= 0, MaximumRate: > 0 }: healing = true; break;
                            case CandidateEffectTriggeredSpellCommand or CandidateEffectForcedSkillCommand:
                                gaps.Add($"effect{effect}:triggered-spell-observation-closure-not-expanded"); break;
                        }
                    }
                    foreach (var child in candidate.Shields.SelectMany(shield => new[] { shield.BreakEffectId, shield.ExpireEffectId })
                        .Concat(candidate.DeathProtections.Select(value => value.ChildId))
                        .Concat(candidate.HealthFloors.Select(value => value.ChildId))
                        .Concat(candidate.SpellHits.Select(value => value.EffectId))) Visit(child);
                }
            }
            var roots = action.Definition.EffectIds.Concat(action.Definition.AdditionalRootEffects is { } additional
                ? new[] { additional.EffectId } : []).Where(id => id != 0).Distinct().ToArray();
            foreach (var effect in roots) Visit(effect);
            return new BossEidolonSkill(action.Definition.SkillId, action.Definition.RawFields[26], action.Definition.TargetMode,
                action.Definition.AnimationSelector, action.IsOwnedUtility, healing, friendly,
                action.Hits.Select(hit => hit.TotalMilliseconds).ToArray(), action.End.TotalMilliseconds,
                action.Cooldown.TotalMilliseconds, roots, visited.Order().ToArray(), gaps.Distinct().ToArray());
        }).OrderBy(skill => skill.Skill).ToArray();
        return new(character.Id, slot.Slot, owned, appearance.PictureId, appearance.TemplateHp,
            model.ModelKey, model.ModelResource?.VirtualPath ?? "", expected,
            combat.Skills.OwnedCommandActions.ToDictionary(pair => pair.Key, pair => pair.Value));
    }

    private static BossEidolonBinding BindBossEidolon(Role role, BossEidolonPlan plan,
        PersistentCombatRoster.OwnerObservation owner, BossNativeFrame[] frames, long summonRequestedAt)
    {
        var actual = role.eidolonNativeActors.Values.Single();
        var births = frames.Where(frame => frame.Observer == role.Character.Id && frame.Opcode == SceneEntityPackets.SpawnMessage)
            .Where(frame => BinaryPrimitives.ReadUInt32LittleEndian(Convert.FromHexString(frame.Hex).AsSpan(2)) == actual.Actor).ToArray();
        Require(actual.Owner == role.Character.Id && plan.Character == role.Character.Id && owner.OwnerPresent
            && actual.Level == plan.Owned.Level && actual.Picture == plan.ExpectedPicture
            && actual.Hp == plan.ExpectedBirthHp && actual.MaxHp == plan.ExpectedBirthHp && births.Length == 1
            && summonRequestedAt > 0 && births.Single().At >= summonRequestedAt,
            "Actual retained Eidolon birth differs from its exact owner, slot0 partner level/model/HP or owner generation.");
        return new(plan, actual, owner, births.Single(), true,
            "Read-only persisted Owned/slot0 plus actual S62569, C13189 and source-owned S36124 birth. Wire has picture/owner/level/HP, not star or partner ID; those are tied through the exact persisted requested slot. No graphical model rendering or guardian claim.", summonRequestedAt);
    }

    private static async Task SendBossEidolonControl(Role role, BossEidolonBinding binding, string phase,
        ushort operation, ushort? skill, ConcurrentQueue<BossNativeFrame> wire,
        ConcurrentQueue<BossEidolonControl> controls)
    {
        Require(binding.IdentityQualified && binding.Plan.Character == role.Character.Id
            && role.eidolonNativeActors.TryGetValue(binding.Native.Actor, out var actual) && actual == binding.Native,
            "Eidolon toolbar setup lost the exact original bound actor.");
        var statusSource = wire.Where(frame => frame.Observer == role.Character.Id
            && frame.At >= binding.SummonRequestedAt && frame.Opcode == EidolonPackets.AttributeMessage)
            .Where(frame => Convert.FromHexString(frame.Hex) is { Length: >= 6 } packet
                && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(2)) == binding.Plan.Slot
                && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(4)) == 3)
            .OrderBy(frame => frame.At).LastOrDefault()
            ?? throw new InvalidDataException("This summon has no actual slot/status S2962 source for toolbar setup.");
        var reader = new PacketReader(Convert.FromHexString(statusSource.Hex));
        reader.U16(); reader.U16(); reader.U16(); var value = reader.U32(); reader.String(); reader.End();
        Require(value == 1, "The current original Eidolon slot is not natively active; no claimed status is invented.");
        var status = checked((byte)value);
        byte[] request;
        if (skill is { } selected)
        {
            Require(operation is >= 101 and <= 103 && binding.Plan.CommandActions.TryGetValue(operation, out var mapped)
                && mapped == selected && binding.Plan.Skills.Any(definition => definition.Skill == selected),
                "Eidolon automatic operation has no exact current catalog operation/skill mapping.");
            request = new PacketWriter(EidolonRequests.CommandMessage).U16(binding.Plan.Slot).U16(operation)
                .U32(0).U32(1).Byte(status).Build();
        }
        else
        {
            Require(operation is 2 or 3, "Only explicit current defense/attack stance is allowed here.");
            request = new PacketWriter(EidolonRequests.StanceMessage).U16(operation).U16(binding.Plan.Slot).Build();
        }
        var at = Stopwatch.GetTimestamp();
        var sent = false; string? error = null;
        try { await role.PartyWire.Send(request); sent = true; }
        catch (Exception failure) when (failure is not OutOfMemoryException) { error = failure.ToString(); throw; }
        finally
        {
            controls.Enqueue(new(role.Character.Id, binding.Native.Actor, binding.Plan.Slot, phase, operation, skill,
                skill.HasValue ? 1u : null, 0, status, statusSource, at, Convert.ToHexString(request), sent, error,
                "Real toolbar configuration input only: stance or existing catalog operation mode1/target0, never mode2 forced cast. S2962 is the original status source, not a command ACK. Failures and later natural AI/contribution remain separate proof."));
        }
    }

    private static bool IsBossEidolonControlFailure(BossNativeFrame frame)
        => frame.Opcode == RequestFailurePackets.FailureMessage && Convert.FromHexString(frame.Hex) is { Length: 10 } packet
            && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)) is EidolonRequests.StanceMessage or EidolonRequests.CommandMessage;

    private static BossEidolonContribution[] ObserveBossEidolons(BossEidolonBinding[] bindings,
        BossNativeFrame[] encounter, BossNativeFrame[] allFrames, uint boss, IReadOnlySet<uint> players,
        IReadOnlySet<long>? pureRecoveryOwners = null)
    {
        var actions = encounter.Where(frame => frame.Opcode == MonsterSkillEventPackets.ActionMessage)
            .Select(ReadBossEidolonAction).Where(action => bindings.Any(binding => binding.Plan.Character == action.Observer
                && binding.Native.Actor == action.Source)).ToArray();
        var output = new List<BossEidolonContribution>();
        foreach (var binding in bindings.OrderBy(value => value.Plan.Character))
        {
            var pet = binding.Native.Actor;
            var owner = binding.Plan.Character;
            var lifetime = allFrames.Where(frame => frame.Observer == owner && frame.At >= binding.Birth.At
                && frame.Opcode is SceneEntityPackets.RemoveMessage or ActorStatePackets.ControlFlagsMessage)
                .Where(frame => Convert.FromHexString(frame.Hex) is { Length: >= 6 } packet
                    && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)) == pet).ToArray();
            var terminal = lifetime.Where(frame => frame.Opcode == SceneEntityPackets.RemoveMessage
                || Convert.FromHexString(frame.Hex) is { Length: 11 } packet
                    && (BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(6)) & BiologyDeathPackets.DeadActorFlag) != 0)
                .Select(frame => frame.At).DefaultIfEmpty(long.MaxValue).Min();
            var view = encounter.Where(frame => frame.Observer == owner && frame.At >= binding.Birth.At && frame.At < terminal).ToArray();
            var sourceActions = actions.Where(action => action.Observer == owner && action.Source == pet && action.At < terminal)
                .DistinctBy(action => action.Cast).OrderBy(action => action.At).ToArray();
            var results = view.Where(frame => frame.Opcode == SkillResultPackets.Message)
                .Select(frame => (Frame: frame, Result: WhipReadDamage(Convert.FromHexString(frame.Hex))))
                .Where(value => value.Result is { } result && result.Source == pet).ToArray();
            var sourceEffectHealth = view.Where(frame => frame.Opcode == MeleeAttributeResultPackets.Message)
                .Select(ReadBossEidolonHealth).OfType<BossEidolonHealth>().Where(value => value.Source == pet).ToArray();
            var skillRows = new List<BossEidolonSkillObservation>();
            foreach (var skill in binding.Plan.Skills)
            {
                var observedActions = sourceActions.Where(action => action.Skill == skill.Skill).ToArray();
                var ownResults = results.Where(value => value.Result!.Skill == skill.Skill).ToArray();
                var damagePoints = new List<BossEidolonDamagePoint>();
                bool InActualAction(BossNativeFrame frame) => observedActions.Any(action =>
                {
                    var next = sourceActions.FirstOrDefault(candidate => candidate.At > action.At);
                    var offset = Stopwatch.GetElapsedTime(action.At, frame.At).TotalMilliseconds;
                    return offset >= 0 && offset <= skill.EndMilliseconds + 500 && (next is null || frame.At < next.At)
                        && skill.HitMilliseconds.Any(hit => Math.Abs(offset - hit) <= 500);
                });
                foreach (var hit in ownResults.Where(value => IsPositiveBossPetDamage(value.Result!)
                    && InActualAction(value.Frame) && (boss == 0 || value.Result!.Target == boss)))
                {
                    var target = hit.Result!.Target;
                    var publication = view.Where(frame => Math.Abs(Stopwatch.GetElapsedTime(hit.Frame.At, frame.At).TotalMilliseconds) <= 100
                        && (frame.Opcode == SkillResultPackets.Message && WhipReadDamage(Convert.FromHexString(frame.Hex))?.Target == target
                            || frame.Opcode is ActorStatePackets.PropertyDeltaMessage or MeleeAttributeResultPackets.Message
                                && NativeProbeHpDelta([Convert.FromHexString(frame.Hex)], target) != 0)).ToArray();
                    if (damagePoints.Any(point => point.Target == target && point.Frames.Any(frame => frame.At == hit.Frame.At && frame.Hex == hit.Frame.Hex))) continue;
                    var direct = publication.Where(frame => frame.Opcode == SkillResultPackets.Message)
                        .Select(frame => WhipReadDamage(Convert.FromHexString(frame.Hex))).OfType<WhipWireResult>()
                        .Where(IsPositiveBossPetDamage).ToArray();
                    var delta = publication.Where(frame => frame.Opcode == ActorStatePackets.PropertyDeltaMessage)
                        .Sum(frame => NativeProbeHpDelta([Convert.FromHexString(frame.Hex)], target));
                    var effectDelta = publication.Where(frame => frame.Opcode == MeleeAttributeResultPackets.Message)
                        .Sum(frame => NativeProbeHpDelta([Convert.FromHexString(frame.Hex)], target));
                    damagePoints.Add(new(hit.Frame.At, target, publication, direct.Where(value => value.Source == pet).Sum(value => value.Value),
                        direct.Sum(value => value.Value), delta, effectDelta, delta < 0 || effectDelta < 0,
                        direct.Length > 0 && direct.Sum(value => value.Value) == -delta,
                        direct.Length > 0 && direct.All(value => value.Source == pet),
                        "One exact pet source/skill/target result and this owner's +/-100ms publication. Other direct sources and S45144 remain separate; MaxHP clamp, overkill and anonymous competing effects can prevent numeric reconciliation. Shared HP loss is correlation, not exclusive pet damage attribution."));
                }
                var utility = new List<BossEidolonUtility>();
                if (skill.Utility || skill.PositiveHealthGraph || skill.FriendlySelectionGraph)
                foreach (var action in observedActions)
                {
                    var pureRecovery = pureRecoveryOwners?.Contains(owner) == true && IsPureBossRecoveryEidolon(binding.Plan);
                    var next = sourceActions.FirstOrDefault(candidate => candidate.At > action.At && (!pureRecovery
                        || candidate.Skill == skill.Skill || binding.Plan.Skills.SingleOrDefault(value => value.Skill == candidate.Skill)
                            ?.ReachableEffects.Intersect(skill.ReachableEffects).Any() != false));
                    var windowEnd = action.At + (long)((skill.EndMilliseconds + 1000) * Stopwatch.Frequency / 1000d);
                    if (pureRecovery) windowEnd = checked(encounter.Select(frame => frame.At).DefaultIfEmpty(action.At).Max() + 1);
                    if (next is not null) windowEnd = Math.Min(windowEnd, next.At);
                    bool InWindow(long at) => at >= action.At && at < windowEnd;
                    // A target's own observer is authoritative for its player
                    // HP stream. Never add the other four AOI copies again.
                    var friendlyView = encounter.Where(frame => players.Contains(checked((uint)frame.Observer)) && InWindow(frame.At)).ToArray();
                    var buffs = friendlyView.Where(frame => frame.Opcode is BuffPackets.AddMessage or BuffPackets.RemoveMessage)
                        .Select(ReadBossEidolonBuff).Where(value => value.Target == value.Observer && players.Contains(value.Target)
                            && skill.ReachableEffects.Contains(value.Effect)).ToArray();
                    var positive = friendlyView.Where(frame => frame.Opcode is ActorStatePackets.PropertyDeltaMessage or MeleeAttributeResultPackets.Message)
                        .Select(ReadBossEidolonHealth).OfType<BossEidolonHealth>()
                        .Where(value => value.Target == value.Observer && players.Contains(value.Target) && value.Delta > 0).ToArray();
                    var recovery = friendlyView.Where(frame => frame.Opcode == HealingPackets.RecoveryPresentationMessage)
                        .Where(frame => BinaryPrimitives.ReadUInt32LittleEndian(Convert.FromHexString(frame.Hex).AsSpan(6)) == frame.Observer)
                        .Select(ReadBossRecovery).Where(value => value.Amount > 0 && (value.Flags & HealingPackets.RecoveryFlag) != 0).ToArray();
                    var sourced = results.Where(value => InWindow(value.Frame.At) && value.Result!.Skill == skill.Skill
                        && players.Contains(value.Result.Target)
                        && value.Result.Value > 0 && (value.Result.Flags & SkillResultPackets.HealingPresentation) != 0).ToArray();
                    var effectRecovery = sourceEffectHealth.Where(hp => hp.Delta > 0 && InWindow(hp.At)
                        && players.Contains(hp.Target) && hp.Effect is { } effect && skill.ReachableEffects.Contains(checked((uint)effect))).ToArray();
                    var qualified = sourced.Any(value => positive.Any(hp => hp.Target == value.Result!.Target
                            && Math.Abs(Stopwatch.GetElapsedTime(value.Frame.At, hp.At).TotalMilliseconds) <= 100))
                        || effectRecovery.Any(source => positive.Any(hp => hp.Target == source.Target
                            && Math.Abs(Stopwatch.GetElapsedTime(source.At, hp.At).TotalMilliseconds) <= 100));
                    var exactAmount = sourced.Any(value => positive.Any(hp => hp.Target == value.Result!.Target
                            && hp.Delta == value.Result.Value && Math.Abs(Stopwatch.GetElapsedTime(value.Frame.At, hp.At).TotalMilliseconds) <= 100))
                        || effectRecovery.Any(source => positive.Any(hp => hp.Target == source.Target && hp.Delta == source.Delta
                            && Math.Abs(Stopwatch.GetElapsedTime(source.At, hp.At).TotalMilliseconds) <= 100));
                    utility.Add(new(action, buffs, positive, recovery, sourced.Select(value => value.Result!).ToArray(), effectRecovery, qualified,
                        actions.Where(other => other.Source != pet && bindings.Any(candidate => candidate.Native.Actor == other.Source)
                                && InWindow(other.At)).Select(other => other.Source).Distinct().ToArray(),
                        pureRecovery
                            ? "Actual original pure-healing pet in this same encounter only. Its sourced HOT may outlive the animation/other disjoint-root utility actions; capture ends at the actual encounter tail or next same-skill/shared-root action. Exact own-actor/skill results or reachable-effect S45144 require equal recipient-own positive HP within100ms for independent recovery credit. This is exact actor/effect/amount contribution, not an invented castID or full duration/formula claim; source-less recovery is never credited."
                            : "Actual same-team recipient-native Buff/HP/recovery inside this action's sourced End+1000ms, truncated at the next action of this pet. Exact pet-source S45144 is read from the pet owner's actual stream, then paired with recipient-own positive HP within100ms; publication can be unavailable for a peer without a native known target. SourceKey has no native actor mapping and S219 recovery may have source0. Missing exact source stays candidate; other HOT and longer tails are not assigned automatically.")
                    { ExactPetRecoveryAmountMatchedOwnHp = exactAmount });
                }
                var damaged = damagePoints.Any(point => point.SharedHpLossObserved);
                var status = observedActions.Length == 0 ? "not-observed-in-encounter"
                    : damaged ? "exact-source-damage-and-shared-hp-loss"
                    : utility.Any(value => value.ExactPetRecoveryWithHp) ? "exact-pet-source-recovery-with-positive-hp"
                    : utility.Any(value => value.CandidateFriendlyBuffs.Length > 0 || value.PositiveRecipientHp.Length > 0)
                        ? "action-and-candidate-friendly-effect-window"
                    : ownResults.Length > 0 ? "action-and-results-no-positive-damage-proof" : "action-only";
                skillRows.Add(new(skill, observedActions, ownResults.Select(value => value.Result!).ToArray(), damagePoints.ToArray(),
                    utility.ToArray(), status, ["Static canonical qualification is not execution.",
                        "Buff publication does not prove modifier magnitude, CC duration or each child consumer.",
                        "Anonymous/overlapping recovery is not credited as this pet's exact healing."]));
            }
            var actionDamage = boss != 0 && skillRows.Any(skill => skill.ActualActions.Length > 0
                && skill.DamagePublicationPoints.Any(point => point.Target == boss && point.SharedHpLossObserved));
            output.Add(new(owner, binding.Plan.Owned.PartnerClientId, pet, boss, binding, skillRows.ToArray(),
                skillRows.Where(skill => skill.ActualActions.Length == 0).Select(skill => skill.Expected.Skill).ToArray(),
                sourceActions.Select(action => action.Skill).Except(binding.Plan.Skills.Select(skill => skill.Skill)).ToArray(),
                results.Select(value => value.Result!).ToArray(), sourceEffectHealth, lifetime, actionDamage, false,
                "Per actual persisted owner/partner and exact source-owned actor; one owner observer for direct results, each recipient's own observer for friendly HP/Buffs. Per-pet exact damage/recovery and Boss victory are separate. Mixed offensive pets retain the damage gate; the explicit current all-utility/positive-HP category may prove independent exact recovery without inventing damage. Not all3 skills, friend/heal magnitudes, manual/link/guardian, graphics or full lifecycle acceptance.")
            { PureRecoveryContributionPermitted = pureRecoveryOwners?.Contains(owner) == true && IsPureBossRecoveryEidolon(binding.Plan) });
        }
        return output.ToArray();
    }

    private static bool IsPositiveBossPetDamage(WhipWireResult value) => value.Value > 0
        && (value.Flags & (SkillResultPackets.MissPresentation | SkillResultPackets.HealingPresentation)) == 0;

    private static BossEidolonAction ReadBossEidolonAction(BossNativeFrame frame)
    {
        var packet = Convert.FromHexString(frame.Hex);
        Require(packet.Length >= 44, "Actual Eidolon S47988 action is truncated.");
        return new(frame.Observer, BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)), BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(6)),
            BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(8)), BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(24)),
            BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(40)), frame.At, frame.Hex);
    }

    private static BossEidolonHealth? ReadBossEidolonHealth(BossNativeFrame frame)
    {
        var packet = Convert.FromHexString(frame.Hex);
        if (frame.Opcode == ActorStatePackets.PropertyDeltaMessage && packet.Length == 12
            && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(6)) == ActorStatePackets.CurrentHpProperty)
            return new(frame.Observer, frame.At, frame.Opcode, 0, BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)),
                null, BinaryPrimitives.ReadInt32LittleEndian(packet.AsSpan(8)), frame.Hex);
        if (frame.Opcode != MeleeAttributeResultPackets.Message) return null;
        var effect = MeleeAttributeResultPackets.Parse(packet[2..]);
        return effect.AttributeKey != ActorStatePackets.CurrentHpProperty ? null
            : new(frame.Observer, frame.At, frame.Opcode, effect.SourceActorId, effect.TargetActorId,
                effect.Field40, effect.RawValues.Sum(value => (long)value), frame.Hex);
    }

    private static BossEidolonBuff ReadBossEidolonBuff(BossNativeFrame frame)
    {
        var packet = Convert.FromHexString(frame.Hex);
        var removed = frame.Opcode == BuffPackets.RemoveMessage;
        Require(packet.Length >= (removed ? 19 : 29), "Actual Eidolon utility Buff frame is truncated.");
        return new(frame.Observer, frame.At, BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)),
            BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(6)),
            BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(removed ? 15 : 25)),
            removed ? (ushort)0 : BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(15)),
            removed ? 0 : BinaryPrimitives.ReadInt32LittleEndian(packet.AsSpan(10)), removed, frame.Hex);
    }
}
