using Impact.Server.Protocol;

namespace Impact.Server.Domain;

public sealed partial class SharedSceneInstance
{
    // At most four real team slots per owner. A newer retirement of the same
    // slot supersedes only an older, already replaced summon root. Completion
    // acknowledgements compare the whole value and cannot consume that newer
    // incarnation. These scene facts never become PG summon leases.
    private readonly Dictionary<ScenePlayerLease, Dictionary<ushort, SceneEidolonRetirement>> eidolonRetirements = new();

    public SceneEidolonState? ReadMapEidolon(ScenePlayerLease owner)
    {
        lock (gate)
        {
            if (!TryPlayer(owner, out var player) || player.EidolonPet is not { } pet
                || !pet.Actor.IsAlive || !actors.TryGetValue(pet.Actor.ActorId, out var actual)
                || !ReferenceEquals(actual, pet) || pet.EidolonOwner != owner) return null;
            return EidolonState(player, pet);
        }
    }

    public IReadOnlyList<CombatEffectEntity> EidolonParticipants(ScenePlayerLease owner)
    {
        lock (gate)
            return TryPlayer(owner, out var player) && player.EidolonPet is { } pet
                && actors.TryGetValue(pet.Actor.ActorId, out var actual) && ReferenceEquals(actual, pet)
                ? [Entity(pet)] : [];
    }

    public bool HasMapEidolonRetirements(ScenePlayerLease owner)
    { lock (gate) return eidolonRetirements.TryGetValue(owner, out var pending) && pending.Count != 0; }

    public IReadOnlyList<SceneEidolonRetirement> CaptureMapEidolonRetirements(ScenePlayerLease owner,
        SceneMapActionReservation reservation)
    {
        lock (gate)
        {
            RequireMapBusinessOwner(owner, out _);
            if (reservation.Source != owner || reservation.IsObservation
                || reservation.OperationId != executingMapReservation)
                throw new InvalidDataException("Eidolon retirement facts require their exact exclusive Map source.");
            var captured = eidolonRetirements.TryGetValue(owner, out var pending)
                ? pending.Values.OrderBy(value => value.Eidolon.Slot).ToArray() : [];
            if (captured.Length == 0) return Array.Empty<SceneEidolonRetirement>();
            reservation.RetainUntilSettlement(completed =>
            {
                if (!completed) return;
                lock (gate)
                {
                    if (!eidolonRetirements.TryGetValue(owner, out var current)) return;
                    foreach (var retired in captured)
                        if (current.GetValueOrDefault(retired.Eidolon.Slot) == retired) current.Remove(retired.Eidolon.Slot);
                    if (current.Count == 0) eidolonRetirements.Remove(owner);
                }
            });
            return Array.AsReadOnly(captured);
        }
    }

    private static SceneEidolonState EidolonState(Entry player, Entry pet)
        => new(player.EidolonSlot, player.EidolonPartner, pet.Actor.ActorId, pet.Incarnation)
            { SummonOperationId = pet.EidolonSummonOperation };

    public void ValidateMapEidolon(ScenePlayerLease owner, EidolonSceneChange change)
    {
        lock (gate)
        {
            RequireMapBusinessOwner(owner, out var player);
            if (change.Slot >= 4 || change.PartnerClientId == 0 || change.Level is 0 or > byte.MaxValue)
                throw new InvalidDataException("Eidolon requires a valid original team slot, partner and level.");
            if (ReadPlayerSkillRemainingCooldown(owner, EidolonPackets.SummonSkill) != 0)
                throw new InvalidDataException("Eidolon summon/recall cooldown is active.");
            if (change.Summon && (!player.Actor.IsAlive || MapActorRetiring(player)))
                throw new InvalidDataException("Eidolon source is dead or retiring.");
            if (!change.Summon && player.EidolonPet is not null
                && (player.EidolonSlot != change.Slot || player.EidolonPartner != change.PartnerClientId))
                throw new InvalidDataException("Eidolon recall changed its active team identity.");
        }
    }

    // Called only during installation of the retained joint result. Actor IDs
    // are allocated once; retry uses the common action's Installed/Finalized receipt.
    public void InstallMapEidolon(ScenePlayerLease owner, EidolonSceneChange change,
        EidolonSceneAppearance? appearance, uint cooldownTenths, Action<uint>? registerPresentation,
        SceneMapActionReservation reservation)
    {
        lock (gate)
        {
            RequireMapBusinessOwner(owner, out var player);
            if (reservation.Source != owner || reservation.OperationId != executingMapReservation)
                throw new InvalidDataException("Eidolon installation changed its original common reservation.");
            var previous = player.EidolonPet;
            player.EidolonPet = null;
            var births = new List<SharedSceneActor>();
            Entry? bornPet = null;
            reservation.RetainUntilRelease(() =>
            {
                lock (gate)
                {
                    if (previous is not null) RetireEidolonActor(previous);
                    if (bornPet is not null && appearance?.Greeting is { } greeting)
                        bornPet.Actor = bornPet.Actor with
                            { BirthMotion = new(greeting.ActionId, elapsed + greeting.Duration) };
                    RevealMapBusinessBirths(reservation.OperationId, births);
                    version++;
                }
            });
            if (change.Summon)
            {
                if (appearance is null || appearance.PartnerClientId != change.PartnerClientId)
                    throw new InvalidDataException("Prepared eidolon appearance is unavailable.");
                while (generators.ContainsKey(nextTemporaryPlacementId)
                    || actors.Values.Any(e => e.Actor.PlacementId == nextTemporaryPlacementId)) nextTemporaryPlacementId--;
                var placement = new LocalScenePlacement(nextTemporaryPlacementId--, EidolonPackets.ActorTemplate,
                    player.Actor.Position, InitialMaxHp: appearance.TemplateHp, InitialLevel: (byte)change.Level,
                    RunSpeed: appearance.RunSpeed, BodyRadius: appearance.Combat?.Skills.BodyRadius)
                { MonsterSkills = appearance.Combat?.Skills, TargetCombatProfile = appearance.Combat?.Attributes };
                registerPresentation!(placement.PlacementId);
                var pet = AddBiology(placement, change.Level, appearance.TemplateHp, null, null);
                bornPet = pet;
                pet.Actor = pet.Actor with { OwnerActorId = owner.ActorId, IsEidolon = true,
                    EidolonTeamSlot = change.Slot, EidolonPartnerClientId = change.PartnerClientId };
                // Reuse the public common-birth hold: no AOI/AI observation
                // can see this new incarnation before both sides finalize.
                var entity = Entity(pet);
                mapActorReservations.Add(entity, reservation.OperationId);
                mapBusinessUnpublishedBirths.Add(entity);
                births.Add(pet.Actor);
                pet.EidolonOwner = owner; pet.EidolonMotionAt = elapsed;
                pet.EidolonSummonOperation = reservation.OperationId;
                if (appearance.Combat is { Skills: { Effects: { } effectSource } skills })
                {
                    if (!TrySelectCombatEffectRuntime(effectSource.Key,
                        random => CreateOrdinarySpellEffectRuntime(effectSource.Programs, random), out var runtime, advanceActors: false))
                        throw new InvalidDataException("Eidolon common combat effect runtime unavailable.");
                    pet.RewardOwnerCharacterId = player.CharacterId;
                    pet.Summon = new(owner, 0, runtime!, skills)
                    { LastMotionAt = elapsed, EidolonControl = EidolonControlFor(player, change.Slot) };
                }
                player.EidolonPet = pet; player.EidolonSlot = change.Slot; player.EidolonPartner = change.PartnerClientId;
            }
            playerSkillCooldowns[(owner, EidolonPackets.SummonSkill)] = elapsed + TimeSpan.FromMilliseconds(cooldownTenths * 100L);
            version++;
        }
    }

    private void RetireEidolonActor(Entry pet)
    {
        if (actors.TryGetValue(pet.Actor.ActorId, out var current) && ReferenceEquals(current, pet)) RemoveBiologyActor(pet);
        if (!actors.Values.Any(entry => entry.Actor.PlacementId == pet.Actor.PlacementId))
            retireEffectSummon?.Invoke(pet.Actor.PlacementId);
    }

    private void RemoveEidolon(Entry player, EidolonRetirementReason? reason = null)
    {
        if (reason is null) RemoveProgressFollower(player);
        var owner = player.Token is { } token ? new ScenePlayerLease(player.Actor.ActorId, token) : (ScenePlayerLease?)null;
        // Owner retirement already closes Game's exact account claims. Do not
        // leave facts from that dead lease available to a replacement owner.
        if (reason is null && owner is { } departed) eidolonRetirements.Remove(departed);
        if (player.EidolonPet is not { } pet) return;
        if (reason is { } cause && owner is { } source)
        {
            if (pet.EidolonSummonOperation == Guid.Empty)
                throw new InvalidDataException("Eidolon retirement lost its original installed summon root.");
            if (!eidolonRetirements.TryGetValue(source, out var pending))
                eidolonRetirements.Add(source, pending = new());
            pending[player.EidolonSlot] = new(source, EidolonState(player, pet), cause);
        }
        player.EidolonPet = null;
        RetireEidolonActor(pet);
        version++;
    }

    private void AdvanceEidolons()
    {
        AdvanceProgressFollowers();
        foreach (var player in actors.Values.Where(e => e.EidolonPet is not null).ToArray())
        {
            var pet = player.EidolonPet!;
            if (ActorClockReserved(player) || ActorClockReserved(pet)) continue;
            if (!player.Actor.IsAlive)
            { RemoveEidolon(player, EidolonRetirementReason.OwnerDied); continue; }
            if (!pet.Actor.IsAlive)
            { RemoveEidolon(player, EidolonRetirementReason.ActorDied); continue; }
            if (pet.EidolonOwner is not { } owner || !TryPlayer(owner, out var actualOwner)
                || !ReferenceEquals(actualOwner, player) || !actors.TryGetValue(pet.Actor.ActorId, out var actualPet)
                || !ReferenceEquals(actualPet, pet))
            { RemoveEidolon(player, EidolonRetirementReason.ActorUnavailable); continue; }
            // Combat summons already follow or approach through the shared
            // owned-summon dispatcher. Do not advance the same actor twice.
            if (pet.Summon is not null) continue;
            if (pet.Actor.BirthMotion is { } greeting && elapsed < greeting.EndsAt)
            { pet.EidolonMotionAt = elapsed; continue; }
            var age = elapsed - pet.EidolonMotionAt; pet.EidolonMotionAt = elapsed;
            // Reuse owned-pet collision, movement control and motion publication.
            AdvanceOwnedSummonMotion(pet, player.Actor.Position, policy.PlayerAiRadius, age);
        }
    }
}
