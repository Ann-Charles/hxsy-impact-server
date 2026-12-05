using Impact.Server.Domain;
using Impact.Server.Runtime;

namespace Impact.Server.Persistence;

public sealed record DeferredMonsterReward(Guid Incarnation, uint BiologyId, ulong BaseExperience,
    ulong AwardedExperience, long CreatedUtcMs, long PolicyRevision);
public sealed record CharacterAssetMutation<T>(InventorySnapshot Inventory, CharacterInitialProfile Profile, T Result)
{
    public bool Changed { get; init; } = true;
    public IReadOnlyList<DeferredMonsterReward> Deaths { get; init; } = [];
    public IReadOnlyList<GroundTreasure> GroundAdded { get; init; } = [];
    public IReadOnlyList<GroundTreasure> GroundRemoved { get; init; } = [];
    public ItemRecoveryState? Recovery { get; init; }
    public CharacterLocation? Location { get; init; }
    public CharacterQuestAssetState? Quests { get; init; }
    public CharacterAppearance? Appearance { get; init; }
    public IReadOnlyList<StrengtheningAssetReceipt> StrengtheningOperations { get; init; } = [];
}
public sealed record CharacterAssetMutationContext(CharacterAssetSnapshot State, Func<long> AllocateItem,
    Func<long> AllocateGround, Func<Guid, bool> HasDeath, Func<uint, bool> HasGroundRemoval);

public sealed partial class CharacterAssetCoordinator
{
    // The same role sequence orders purchases, combat resources and rewards.
    // Calculation is pure until the whole proposal is accepted; no PG callback.
    public T Mutate<T>(long account, long character, Func<CharacterAssetMutationContext, CharacterAssetMutation<T>> calculate,
        Action<T>? publishMemory = null, Action<Action>? commitMemory = null)
    {
        using var memory = EnterMemoryBoundary();
        var e = Get(account, character);
        using var command = RequireCommandMutation(account, character);
        lock (Gate(e))
        {
            RequireCommandAuthority(e, command);
            RequireAdmission(e);
            using var identities = new IdentityProposal(this, e);
            var mutation = calculate(new(Snapshot(e),
                identities.AllocateItem, identities.AllocateGround,
                id => e.SeenDeaths.Contains(id), id => e.RemovedGround.Contains(id)));
            if (!mutation.Changed)
            {
                var runtimeProfile = e.Profile!;
                if (runtimeProfile.AttributeBuildPlan is null && mutation.Profile.AttributeBuildPlan is { } qualified)
                {
                    // JSON deliberately omits this immutable runtime input.
                    // A cold canonical rebuild can therefore be a durable
                    // no-op while still supplying metadata required in Game.
                    // Never smuggle a lasting value or equipment change into
                    // that no-op installation.
                    if (runtimeProfile != mutation.Profile
                        || !e.Inventory!.Containers.SequenceEqual(mutation.Inventory.Containers)
                        || !e.Inventory.Items.SequenceEqual(mutation.Inventory.Items)
                        || qualified.Sources.Count == 0)
                        throw new InvalidDataException("A runtime attribute-plan installation changed durable role or equipment values.");
                    runtimeProfile = runtimeProfile with
                    {
                        AttributeBuildPlan = qualified,
                        NativePanelFlatAdjustments = mutation.Profile.NativePanelFlatAdjustments
                    };
                }
                // A scene owner still validates its no-op receipt. No sequence,
                // reserved identity or pending persistence state is consumed.
                if (commitMemory is not null) commitMemory(() => { });
                e.Profile = runtimeProfile;
                return mutation.Result;
            }
            var fixedMutation = FreezeMutation(e, mutation);
            var ids = identities.Capture();
            var accepted = false;
            void Accept()
            {
                if (accepted) throw new InvalidOperationException("An asset proposal can be accepted only once.");
                AcceptFixedMutation(e, fixedMutation, ids);
                accepted = true;
            }
            if (commitMemory is null) Accept();
            else
            {
                commitMemory(Accept);
                if (!accepted) throw new InvalidOperationException("The memory owner did not accept its asset proposal.");
            }
            AfterFixedAcceptance(e);
            publishMemory?.Invoke(mutation.Result);
            return mutation.Result;
        }
    }

    // The only asset installation path for ordinary Mutate and fixed Game/Map
    // Commit. Preparation freezes and qualifies the same mutation beforehand.
    private CharacterAssetMutation<T> FreezeMutation<T>(Entry e, CharacterAssetMutation<T> mutation, bool requireCapacity = true)
    {
        var result = mutation with
        {
            Inventory = Freeze(mutation.Inventory), Profile = FreezeProfile(mutation.Profile, e.Profile),
            Recovery = mutation.Recovery?.Freeze() ?? e.Recovery, Quests = mutation.Quests?.Freeze() ?? e.Quests,
            Deaths = Array.AsReadOnly(mutation.Deaths.ToArray()),
            GroundAdded = Array.AsReadOnly(mutation.GroundAdded.ToArray()),
            GroundRemoved = Array.AsReadOnly(mutation.GroundRemoved.ToArray()),
            StrengtheningOperations = Array.AsReadOnly(mutation.StrengtheningOperations.ToArray())
        };
        if (result.Appearance is not null && (e.Appearance is null || e.EquipmentEligibility is null))
            throw new InvalidDataException("Appearance mutation requires loaded character appearance and equipment qualification.");
        if (requireCapacity) RequireRetainedCapacity(e, result.Inventory, result.Profile, result.Recovery!, result.Deaths,
            result.GroundAdded, result.GroundRemoved, result.Quests!, result.StrengtheningOperations);
        return result;
    }

    private void AcceptFixedMutation<T>(Entry e, CharacterAssetMutation<T> mutation, AssetIdentityReservation identities)
    {
        if (!mutation.Changed) return;
        // Validate both ID streams before modifying either the asset state or
        // sequence. No new random result, catalog lookup or database call.
        _ = checked(e.Sequence + 1);
        ConsumeIdentities(e, identities);
        RecordMutation(e);
        e.Inventory = mutation.Inventory; e.Profile = mutation.Profile; e.Recovery = mutation.Recovery!;
        e.Quests = mutation.Quests!;
        e.Appearance = mutation.Appearance ?? e.Appearance;
        if (mutation.Appearance is not null)
            e.EquipmentEligibility = e.EquipmentEligibility! with { BodyType = e.Appearance!.BodyType };
        if (mutation.Location is { } location) e.PendingLocation = location;
        e.Deaths.AddRange(mutation.Deaths);
        e.GroundAdded.AddRange(mutation.GroundAdded); e.GroundRemoved.AddRange(mutation.GroundRemoved);
        e.StrengtheningOperations.AddRange(mutation.StrengtheningOperations);
        foreach (var treasure in mutation.GroundRemoved) e.RemovedGround.Add(treasure.ActorId);
        foreach (var death in mutation.Deaths)
            if (e.SeenDeaths.Add(death.Incarnation)) e.DeathHistory.Enqueue(death.Incarnation);
        commands.NoteMemoryAcceptance(e.Account, e.Character, e.Sequence);
    }

    private void AfterFixedAcceptance(Entry e)
    {
        // Keep recent replay identities and every pending death receipt. Durable
        // replay continues to use the original Archive/PG receipt.
        while (e.DeathHistory.Count > 4096 && !e.Deaths.Any(d => d.Incarnation == e.DeathHistory.Peek()))
            e.SeenDeaths.Remove(e.DeathHistory.Dequeue());
        if ((e.Instances.Count < options.InstanceReserveSize / 2 || e.GroundIds.Count < options.InstanceReserveSize / 2)
            && e.Refilling is null) e.Refilling = CharacterCommandExecution.StartDetached(() => Refill(e));
    }

    // Called with the exact dead scene lease reserved and its buff removal
    // proposal prevalidated. One role mutation accepts all lasting revive data;
    // the scene publishes HP without waiting for this batch to reach PG.
    public CharacterReviveCommit Revive(long account, long character, SharedSceneActor actor,
        PlayerRevivePoint point, long instance, long nowUtcMs)
    {
        if (actor.Kind != SceneActorKind.Player || actor.ActorId != character || actor.IsAlive
            || actor.MaxHp == 0 || actor.Level == 0)
            throw new InvalidDataException("Revive requires the current dead player incarnation.");
        return Mutate(account, character, context => PlanFixedRevive(context, actor.Level,
            actor.CommittedMaxHp ?? actor.MaxHp, point, instance, nowUtcMs, captureOnlineHp: true));
    }

    // Map has already frozen and reserved the exact dead actor and canonical
    // safe point. This is the same lasting-result algorithm as local revival;
    // its current online HP remains the scene authority unless explicitly
    // captured by the compatibility caller.
    public CharacterAssetMutation<CharacterReviveCommit> PlanFixedRevive(CharacterAssetMutationContext context,
        ushort observedLevel, uint committedMaxHp, PlayerRevivePoint point, long instance, long nowUtcMs,
        bool captureOnlineHp = false)
        => PlanFixedReviveMemory(context, observedLevel, committedMaxHp, point, instance, nowUtcMs, captureOnlineHp);

    internal static CharacterAssetMutation<CharacterReviveCommit> PlanFixedReviveMemory(CharacterAssetMutationContext context,
        ushort observedLevel, uint committedMaxHp, PlayerRevivePoint point, long instance, long nowUtcMs,
        bool captureOnlineHp = false)
    {
        var location = new CharacterLocation(point.MapClientId, point.SceneKey, instance, point.Position, nowUtcMs);
        location.Validate();
        var stored = context.State.Profile;
        if (observedLevel == 0 || committedMaxHp == 0 || stored.Level != observedLevel || stored.MaxHp != committedMaxHp)
            throw new CharacterAssetUnavailableException("Revive attributes changed; refresh the character memory snapshot.");
        var profile = stored with { CurrentHp = captureOnlineHp ? 1 : stored.CurrentHp, ActorFlags = stored.ActorFlags & ~1u };
        var removed = Array.AsReadOnly(context.State.Recovery.Effects.Select(e => e.EffectId)
            .Concat(context.State.Quests.SceneBuffs.Keys).Distinct().ToArray());
        var result = new CharacterReviveCommit(profile, location, removed);
        return new(context.State.Inventory, profile, result)
        {
            Recovery = context.State.Recovery with { Effects = [] }, Location = location,
            Quests = context.State.Quests with { SceneBuffs = new Dictionary<uint, QuestPersistentSceneBuff>() }
        };
    }

    private void RequireAdmission(Entry e)
    {
        if (!e.Loaded || e.Paused || e.Retired || e.Quarantined
            || e.LeaseUntil <= DateTimeOffset.UtcNow.ToUnixTimeMilliseconds())
            throw new CharacterAssetUnavailableException("Character assets require loading, an ordered barrier or persistence recovery.");
        if (e.CommonPending is not null)
            throw new CharacterAssetUnavailableException("Only this character's conflicting assets await the original common operation; unrelated roles continue.");
    }
}
