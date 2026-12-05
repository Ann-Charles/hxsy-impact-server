
namespace Impact.Server.Domain;

public sealed record ScenePlayerFuryProfile(CharacterInitialProfile Profile,
    CandidatePlayerSkillAttacker EffectAttacker, bool SameEquipment = true);

// Every delegate executes under the shared instance gate. Recalculation must
// validate before its SQLite commit and must never call scene or transport APIs.
public sealed record ScenePlayerFuryAuthority(CurrentFuryDefinition Definition,
    CandidateFuryPolicy Policy, Func<SceneKnownEnchantState> KnownSelfEffects,
    Func<float, ScenePlayerFuryProfile> Recalculate,
    IReadOnlyDictionary<uint, CandidatePlayerMeleeTarget> BiologyTargets,
    Func<CandidateFuryAreaDamageRequest, bool>? ExecuteAttackEffect = null);

public sealed record ScenePlayerFuryEvent(long Sequence, TimeSpan At, ScenePlayerLease OwnLease,
    CandidateFuryResourceUpdate Update, CharacterInitialProfile? Profile);
public sealed record ScenePlayerFurySnapshot(ScenePlayerLease OwnLease, int Value,
    uint? ActiveTierEffectId, CharacterInitialProfile? Profile);
public sealed record ScenePlayerFuryFault(ScenePlayerLease OwnLease, string Reason, bool Retryable);
public sealed record ScenePlayerFuryDispatchResult(int Updates, IReadOnlyList<ScenePlayerFuryFault> Faults);

public sealed partial class SharedSceneInstance
{
    private sealed class PlayerFuryOwner(ScenePlayerFuryAuthority authority)
    {
        public ScenePlayerFuryAuthority Authority { get; } = authority;
        public CandidatePlayerFuryResources Resources { get; } = new(authority.Definition, authority.Policy);
        public ScenePlayerFuryProfile? Profile { get; set; }
        public CandidateFuryResourceUpdate? PendingUpdate { get; set; }
        public bool Faulted { get; set; }
        public int CommittedValue { get; set; }
        public uint? CommittedTier { get; set; }
        public float CommittedAttackPercent { get; set; }
        public long AttributeRevision { get; set; }
    }

    private readonly Dictionary<ScenePlayerLease, PlayerFuryOwner> playerFury = new();
    private readonly Queue<ScenePlayerFuryEvent> playerFuryEvents = new();
    private long playerFurySequence;
    private bool furyAttributeRefreshInProgress;
    private SceneMapActionReservation? preparingMapFury;
    private readonly List<PreparedMapFuryBatch> preparedMapFuryBatches = [];
    private sealed record PreparedMapFuryBatch(IReadOnlyList<(uint ActorId, uint Hp)> Health, Func<bool> Install);

    public bool RegisterPlayerFury(ScenePlayerLease lease, ScenePlayerFuryAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(authority);
        lock (gate)
        {
            RequireNoHealthTransaction();
            if (!TryPlayer(lease, out var player) || playerFury.ContainsKey(lease)
                || player.Actor.Level is < 1 or > 100 || player.Actor.Attributes?.Offensive is not { } cache
                || cache.Level != player.Actor.Level
                || (player.Actor.Level != 1 && (cache.ProfileProvenance != PlayerEquipmentAttributeBaseline.LevelGrowthProfileProvenance
                    || cache.AttributeBaseline is not
                    {
                        IsLocalCandidate: true, ClassMask: 4,
                        CandidatePolicy: PlayerEquipmentAttributeBaseline.LevelGrowthCandidatePolicy
                    }))) return false;
            var owner = new PlayerFuryOwner(authority);
            if (!owner.Resources.TryQualifyKnownSelf(authority.KnownSelfEffects(), out _)) return false;
            playerFury.Add(lease, owner);
            return true;
        }
    }

    public float PlayerFuryAttackPercent(ScenePlayerLease lease)
    {
        lock (gate)
        {
            RequireNoHealthTransaction();
            return TryPlayer(lease, out _) && playerFury.TryGetValue(lease, out var owner)
                ? owner.CommittedAttackPercent : 0;
        }
    }

    public bool PlayerFuryQualified(ScenePlayerLease lease)
    {
        lock (gate)
        {
            RequireNoHealthTransaction();
            return TryPlayer(lease, out var player) && player.Actor.IsAlive
                && playerFury.TryGetValue(lease, out var owner)
                && owner.PendingUpdate is null && !owner.Faulted
                && owner.Resources.TryQualifyKnownSelf(owner.Authority.KnownSelfEffects(), out _);
        }
    }

    public bool TryCommitPlayerWeaponAttributes<T>(ScenePlayerLease lease,
        Func<SharedSceneActor, float, ScenePersistedHealth<T>> persist,
        out SceneHealthCommit<T>? commit, IReadOnlyList<uint>? removeCombatEffects = null)
    {
        return TryCommitPlayerDurableState(lease, persist, out commit, removeCombatEffects);
    }

    public bool TryGetBiologyEnchantState(ScenePlayerLease source, SceneBiologyCombatTarget capability,
        out SceneKnownEnchantState? state)
    {
        lock (gate)
        {
            RequireNoHealthTransaction();
            state = null;
            if (!TryPlayer(source, out _) || !actors.TryGetValue(capability.Actor.ActorId, out var target)
                || target.Incarnation != capability.Incarnation || target.Actor.Kind != SceneActorKind.Biology) return false;
            state = target.KnownEnchants;
            return true;
        }
    }

    public ScenePlayerFuryDispatchResult DispatchPlayerFury()
    {
        lock (gate)
        {
            RequireNoHealthTransaction();
            UpdateActors();
            var count = 0;
            var faults = new List<ScenePlayerFuryFault>();
            foreach (var (lease, owner) in playerFury.ToArray())
            {
                if (!TryPlayer(lease, out var player)) { playerFury.Remove(lease); continue; }
                if (ActorClockReserved(player)) continue;
                if (PlayerResourcesPending(lease)) continue;
                if (owner.Faulted) continue;
                try
                {
                    if (!player.Actor.IsAlive)
                    {
                        if (owner.Resources.Value != 0 || owner.Resources.ActiveTierEffectId is not null)
                            owner.PendingUpdate = ResetFuryResources(owner);
                    }
                    else if (owner.PendingUpdate is null)
                    {
                        if (!owner.Resources.TryTick(elapsed, owner.Authority.KnownSelfEffects(), out var update, out var reason))
                            throw new InvalidDataException($"Registered Fury effect source changed qualification: {reason}");
                        owner.PendingUpdate = update;
                    }
                    if (owner.PendingUpdate is null) continue;
                    CommitPlayerFuryUpdate(lease, player, owner, owner.PendingUpdate);
                    owner.PendingUpdate = null;
                    count++;
                }
                catch (Exception error) when (Impact.Server.Persistence.StorageFailure.IsBusy(error))
                { faults.Add(new(lease, $"storage {error.Message}", true)); }
                catch (Exception error) when (Impact.Server.Persistence.StorageFailure.IsDatabase(error) || error is InvalidDataException or ArgumentException)
                { owner.Faulted = true; faults.Add(new(lease, error.Message, false)); }
            }
            return new(count, faults.AsReadOnly());
        }
    }

    public bool ResetPlayerFury(ScenePlayerLease lease, bool retainOwner = false)
    {
        lock (gate)
        {
            RequireNoHealthTransaction();
            if (!TryPlayer(lease, out var player)) return false;
            if (!playerFury.TryGetValue(lease, out var owner)) return true;
            owner.PendingUpdate = ResetFuryResources(owner);
            CommitPlayerFuryUpdate(lease, player, owner, owner.PendingUpdate);
            owner.PendingUpdate = null;
            if (!retainOwner) playerFury.Remove(lease);
            return true;
        }
    }

    private void CommitPlayerFuryCast(ScenePlayerLease lease, Entry player, int delta)
    {
        if (!playerFury.TryGetValue(lease, out var owner)) return;
        CommitPlayerFuryUpdate(lease, player, owner, owner.Resources.OnCast(delta, elapsed));
    }

    private void ExecutePlayerFuryAttack(ScenePlayerLease source, Guid actionToken)
    {
        if (!playerFury.TryGetValue(source, out var owner) || owner.PendingUpdate is not null || owner.Faulted) return;
        if (owner.Authority.ExecuteAttackEffect is not { } execute)
        {
            if (owner.Resources.ActiveTierEffectId == owner.Authority.Definition.Tiers[^1].EffectId
                && owner.Authority.Definition.Tiers[^1].OnAttack is not null)
                throw new InvalidDataException("A fourth Fury tier requires its actual attack effect consumer.");
            return;
        }
        owner.Resources.ExecuteOutgoingAttack(actionToken, elapsed, combatRandom, execute);
    }

    public bool ExecutePlayerFuryArea(ScenePlayerLease source, CandidateFuryAreaDamageRequest request,
        CandidatePlayerSkillDamageInputs damageInputs, Func<bool> sourceEffectsQualified)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(damageInputs);
        ArgumentNullException.ThrowIfNull(sourceEffectsQualified);
        lock (gate)
        {
            RequireNoHealthTransaction();
            if (!TryPlayer(source, out var player) || !player.Actor.IsAlive
                || !playerFury.TryGetValue(source, out var owner) || owner.Faulted || owner.PendingUpdate is not null
                || owner.CommittedTier != request.SourceTierEffectId || !EvaluateCombatQualification(sourceEffectsQualified)
                || owner.Profile is not { } profile || profile.Profile.Level != player.Actor.Level
                || request.Definition.TargetKind != 4 || request.Definition.Friendship != 0
                || request.Definition.PreserveOriginalCaster
                || request.Definition != owner.Authority.Definition.Tiers.Single(tier => tier.EffectId == request.SourceTierEffectId).OnAttack)
                return false;
            UpdateActors();
            // This local subset has no player faction/PVP/pet ownership. Only
            // explicitly mapped ordinary enemy biology capabilities qualify.
            var cuts = new List<(Entry Target, uint Hp, CandidateEffectHealthResolution? Resolution)>();
            CandidateEffectBatchProposal? shieldProposal = null;
            var candidates = actors.Values.Where(entry => entry.Actor.Kind == SceneActorKind.Biology
                && entry.Actor.IsAlive && entry.Actor.IsOffensiveTarget && entry.Placement is not null)
                .OrderBy(entry => entry.Actor.ActorId).ToArray();
            if (candidates.Where(victim => owner.Authority.BiologyTargets.ContainsKey(victim.Actor.BiologyId)
                && CandidateFuryAreaTargetPolicy.WithinRadius(player.Actor.Position, victim.Actor.Position,
                    request.Definition.Radius)).Any(DamageTransferParticipantsBlocked)) return false;
            foreach (var victim in candidates)
            {
                if (!owner.Authority.BiologyTargets.TryGetValue(victim.Actor.BiologyId, out var target)
                    || victim.IsMovingInvulnerable || !victim.KnownEnchants.IsComplete
                    || !CandidateFuryAreaTargetPolicy.WithinRadius(player.Actor.Position, victim.Actor.Position,
                        request.Definition.Radius)) continue;
                EnsureBiologyAttributeFactory(victim, new(victim.Actor.ActorId, victim.Incarnation));
                if (!BiologyCombatEffectsQualified(victim))
                    throw new InvalidDataException("fury-target-effect-sources-unqualified");
                var resolved = CombatDamageCalculator.Resolve(new EffectDamageRequest(profile.EffectAttacker, target,
                    damageInputs, CandidatePlayerTargetSkillBranch.NormalPlayerToOrdinaryBiologyEmptyCombatEffects,
                    CandidatePlayerMeleeParameters.V15Defaults,
                    new(player.Actor.Attributes!, new(SkillElement: damageInputs.Attribute,
                        TargetCategory: victim.Placement?.CombatClassification?.Category,
                        TargetAttribute: victim.Placement?.AgainstTargetAttribute), epochUtc + elapsed))
                { TargetAttributes = new(victim.AttributeFactory!.ReadSnapshot(epochUtc + elapsed),
                    new(SkillElement: damageInputs.Attribute, SkillGroup: 0, AttackerCategory: "hostile-player"), epochUtc + elapsed) }, combatRandom);
                var damage = PrepareCombatDamage(victim, checked((uint)resolved.ResolvedDamage), ref shieldProposal,
                    new(new(source.ActorId, source.Token), request.Definition.Damage.EffectId));
                cuts.Add((victim, damage.CurrentHp, damage.Resolution));
            }
            var presentation = new CurrentEffectDamagePresentation(checked((int)request.Definition.Damage.EffectId), 0, 0);
            if (presentation.EffectId <= 0) return false;
            var health = cuts.Select(c => (c.Target.Actor.ActorId, c.Hp, (uint?)source.ActorId)).ToArray();
            if (!TryReserveRewardDeaths(health, out var reservation)) return false;
            var mapProposal = preparingMapFury;
            CandidateEffectCommitReservation? heldEffects = null;
            if (mapProposal is not null && shieldProposal is not null)
            {
                heldEffects = shieldProposal.ReserveStorage?.Invoke();
                if (heldEffects is null) { reservation?.Dispose(); return false; }
            }
            // The trigger/cooldown consumer advances only after this whole
            // batch is admitted. No per-victim rejection can hide a partial hit.
            bool Install() => TryCommitPreparedDamage(heldEffects is not null
                ? heldEffects.Rebase() ?? throw new InvalidDataException("Fixed Map Fury shield owners changed before installation.")
                : shieldProposal, () =>
            {
                foreach (var cut in cuts)
                {
                    var change = CommitHealth(cut.Target, cut.Hp, cut.Target.Actor.MaxHp, source.ActorId, healthResolution: cut.Resolution);
                    if (change.ActualDamage > 0 && cut.Target.Actor.IsAlive && cut.Target.Ai is not null)
                        AddCombatThreat(cut.Target, new(source.ActorId, source.Token), change.ActualDamage);
                    RecordPlayerEffectDamage(source, cut.Target.Actor.ActorId, cut.Target.Incarnation, change, presentation);
                }
            }, rewardHealth: health);
            if (mapProposal is { } mapPreparation)
            {
                // This remains a local capability, never a wire callback. All
                // HP/shield cuts and RNG are fixed while their real owners are
                // held. Abort only frees the bounded natural-event capacity.
                mapPreparation.RetainUntilRelease(() => { lock (gate) reservation?.Dispose(); });
                if (heldEffects is not null) mapPreparation.RetainUntilRelease(heldEffects.Dispose);
                if (cuts.Any(cut => !mapPreparation.Participants.Contains(Entity(cut.Target))))
                    throw new InvalidDataException("Map Fury proposal lacks a real target reservation.");
                if (heldEffects?.Participants.Any(entity => !mapPreparation.Participants.Contains(entity)) == true)
                    throw new InvalidDataException("Map Fury fixed effect participant lacks its actual actor reservation.");
                RetainMapCombatEffectProduction(mapPreparation, shieldProposal);
                preparedMapFuryBatches.Add(new(health.Select(value => (value.Item1, value.Item2)).ToArray(), Install));
                return true;
            }
            using var rewardScope = reservation;
            return Install();
        }
    }

    private static CandidateFuryResourceUpdate ResetFuryResources(PlayerFuryOwner owner)
    {
        var update = owner.Resources.Reset();
        return update with
        {
            EffectCommands = owner.CommittedTier is { } tier
            ? new[] { new CandidateFuryEffectCommand(tier, false) } : Array.Empty<CandidateFuryEffectCommand>()
        };
    }

    private void CommitPlayerFuryUpdate(ScenePlayerLease lease, Entry player,
        PlayerFuryOwner owner, CandidateFuryResourceUpdate update)
    {
        CharacterInitialProfile? profile = null;
        if (update.EffectCommands.Count != 0)
        {
            ScenePlayerFuryProfile? prepared = null;
            var attributeRevision = checked(owner.AttributeRevision + 1);
            var sources = ProjectFuryBuffAttributes(player, owner.Resources.ActiveTierEffectId,
                update.ActiveAttackPercent, update.ReceivedRates);
            player.BuffAttributes!.ApplySnapshot(new(lease.ActorId, lease.Token), BuffAttributeProducer.Fury,
                attributeRevision, sources, () =>
                {
                    healthTransactionInProgress = true;
                    try { prepared = owner.Authority.Recalculate(update.ActiveAttackPercent); }
                    finally { healthTransactionInProgress = false; }
                    if (prepared.Profile.Level != player.Actor.Level)
                        throw new InvalidDataException("Fury attribute recalculation must preserve the committed level.");
                });
            owner.AttributeRevision = attributeRevision;
            // Attribute recalculation has no resurrection/healing authority.
            // In particular, death cleanup can run in the same scene commit
            // before a producer observes the new HP in its own cache.
            var rebuilt = prepared! with
            { Profile = prepared!.Profile with { CurrentHp = Math.Min(player.Actor.CurrentHp, prepared.Profile.MaxHp) } };
            furyAttributeRefreshInProgress = true;
            try { ApplyCommittedProfile(player, rebuilt.Profile, rebuilt.Profile.CurrentHp, rebuilt.Profile.MaxHp); }
            finally { furyAttributeRefreshInProgress = false; }
            CommitHealth(player, rebuilt.Profile.CurrentHp, rebuilt.Profile.MaxHp, null);
            RefreshPlayerAttributeSnapshot(player);
            // Damage totals were resolved before native key dispatch. A change
            // from this already-qualified temporary effect does not replace
            // equipment or invalidate the captured cut. Gear changes still do.
            if (rebuilt.SameEquipment && playerOrdinaryAttacks.TryGetValue(lease, out var ordinary))
                ordinary.Plan.SourceOffensiveCacheRevision = player.Actor.OffensiveCacheRevision;
            if (rebuilt.SameEquipment && playerTargetSkills.TryGetValue(lease, out var skill))
                skill.Plan = skill.Plan with { SourceOffensiveRevision = player.Actor.OffensiveCacheRevision };
            owner.Profile = rebuilt;
            profile = rebuilt.Profile;
        }
        owner.CommittedValue = update.Value;
        owner.CommittedTier = owner.Resources.ActiveTierEffectId;
        owner.CommittedAttackPercent = update.ActiveAttackPercent;
        if (!update.NotifyValue && update.EffectCommands.Count == 0 && profile is null) return;
        playerFuryEvents.Enqueue(new(++playerFurySequence, elapsed, lease, update, profile));
        while (playerFuryEvents.Count > CombatJournalLimit) playerFuryEvents.Dequeue();
        version++;
    }

    private IReadOnlyList<ScenePlayerFurySnapshot> CurrentPlayerFurySnapshots() => playerFury
        .Where(pair => TryPlayer(pair.Key, out _))
        .Select(pair => new ScenePlayerFurySnapshot(pair.Key, pair.Value.CommittedValue,
            pair.Value.CommittedTier, pair.Value.Profile?.Profile)).ToArray();

    private void SynchronizePlayerFuryProfile(Entry player, CharacterInitialProfile profile)
    {
        if (player.Token is not { } token || !playerFury.TryGetValue(new(player.Actor.ActorId, token), out var owner)) return;
        var changed = player.Actor.CombatCache != (PlayerCombatCacheSnapshot.TryCreate(profile, out var defense) ? defense : null)
            || player.Actor.OffensiveCache != (PlayerOffensiveCacheSnapshot.TryCreate(profile, out var offense) ? offense : null);
        owner.Profile = new(profile, new(checked((byte)profile.Level), checked((short)profile.Level),
            checked((int)profile.DerivedField72), checked((int)profile.DerivedField32),
            checked((int)profile.DerivedField48), checked((int)profile.DerivedField52), 0));
        if (!changed || furyAttributeRefreshInProgress) return;
        var update = new CandidateFuryResourceUpdate(owner.CommittedValue, false, [], [],
            owner.CommittedAttackPercent, owner.Resources.ReceivedRates, owner.Resources.NextTickAt);
        playerFuryEvents.Enqueue(new(++playerFurySequence, elapsed, new(player.Actor.ActorId, token), update, profile));
        while (playerFuryEvents.Count > CombatJournalLimit) playerFuryEvents.Dequeue();
    }
}
