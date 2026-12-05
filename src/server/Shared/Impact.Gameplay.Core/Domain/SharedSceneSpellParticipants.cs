using System.Collections.ObjectModel;

namespace Impact.Server.Domain;

public sealed partial class SharedSceneInstance
{
    private readonly Dictionary<CombatEffectEntity, uint> spellBuffSourceKeys = new();
    private uint nextSpellBuffSourceKey;
    private readonly HashSet<CandidateCombatEffectRuntime> ordinarySpellMetadataRuntimes = new();
    private PlayerTeamMemberships teamMemberships = new();
    private bool teamMembershipsBound;
    private string? lastSpellParticipantFailure;

    public void BindTeamMemberships(PlayerTeamMemberships memberships)
    {
        ArgumentNullException.ThrowIfNull(memberships);
        lock (gate)
        {
            if (teamMembershipsBound && !ReferenceEquals(teamMemberships, memberships))
                throw new InvalidOperationException("Scene already has a team authority.");
            teamMemberships = memberships; teamMembershipsBound = true;
        }
    }

    private Entry? FriendlyPlayerOwner(Entry entry)
    {
        if (entry.Actor.Kind == SceneActorKind.Player) return MapActorRetiring(entry) ? null : entry;
        if (entry.Actor.IsAlive && entry.FixedEmitter is { } fixedEmitter && FixedEmitterSourceAlive(fixedEmitter)
            && TryPlayer(fixedEmitter.Owner, out var fixedOwner)) return fixedOwner;
        // A biology template, displayed owner number or nearby player does not
        // establish friendship. Resolve the current summon and its exact live
        // player lease, including the source-effect lifetime when it has one.
        return entry.Actor.IsAlive && !MapActorRetiring(entry) && entry.Summon is { } summon
            && OwnedSummonSourceAlive(summon) && TryPlayer(summon.Owner, out var owner)
            && owner.Actor.IsAlive && !MapActorRetiring(owner) ? owner : null;
    }

    private bool FriendlyPlayers(Entry source, Entry recipient)
        => FriendlyPlayerOwner(source)?.CharacterId is { } first
            && FriendlyPlayerOwner(recipient)?.CharacterId is { } second && teamMemberships.SameTeam(first, second);

    private IReadOnlyList<CombatEffectEntity> FriendlyRecipients(Entry source, float radius)
        => actors.Values.Where(entry => entry.Actor.IsAlive && entry.Token is not null && !MapActorRetiring(entry) && FriendlyPlayers(source, entry)
            && (ReferenceEquals(entry, source) || ScenePlayerTargetSkillAreaPolicy.Contains(
                source.Actor.Position, entry.Actor.Position, radius, 0)))
            .OrderBy(entry => entry.Actor.ActorId)
            .Select(entry => new CombatEffectEntity(entry.Actor.ActorId, entry.Token!.Value)).ToArray();

    public IReadOnlyList<CombatEffectEntity> SelectCenteredFriendlySpellTargets(ScenePlayerLease source,
        CurrentTargetedSkillDefinition definition)
    {
        lock (gate)
        {
            if (!TryPlayer(source, out var player) || !player.Actor.IsAlive)
                throw new InvalidDataException("friendly-spell-caster-unavailable");
            if (!CandidateCenteredFriendlySpellRadius.TrySelect(definition, out var radius))
                throw new InvalidDataException("friendly-spell-centered-range-unmapped");
            using var admission = teamMemberships.EnterAdmission();
            return FriendlyRecipients(player, radius);
        }
    }

    // Local candidate policy: an opaque, scene-unique DWORD for each exact
    // incarnation. Retain departed casters until scene disposal so a surviving
    // target buff never changes its discriminator or aliases a reconnect.
    public bool TryPrepareSpellParticipants(ScenePlayerLease source, CandidateCombatEffectRuntime runtime,
        out IReadOnlyDictionary<CombatEffectEntity, uint>? sourceKeys, float? friendlyRadius = null, bool advanceActors = true,
        CombatEffectEntity? friendlyTarget = null, IReadOnlyList<uint>? selfRoots = null)
        => TryPrepareSpellParticipants(new CombatEffectEntity(source.ActorId, source.Token), runtime, out sourceKeys, friendlyRadius, advanceActors, friendlyTarget, selfRoots);

    public bool TryPrepareSpellParticipants(CombatEffectEntity caster, CandidateCombatEffectRuntime runtime,
        out IReadOnlyDictionary<CombatEffectEntity, uint>? sourceKeys, float? friendlyRadius = null, bool advanceActors = true,
        CombatEffectEntity? friendlyTarget = null, IReadOnlyList<uint>? selfRoots = null)
    {
        sourceKeys = null;
        lock (gate)
        {
            lastSpellParticipantFailure = null;
            bool Refuse(string reason) { lastSpellParticipantFailure = reason; return false; }
            RequireNoHealthTransaction();
            if (advanceActors) UpdateActors();
            using var admission = teamMemberships.EnterAdmission();
            if (!TryControlOwner(caster, out var casterEntry)) return Refuse("caster-incarnation-unavailable");
            if (friendlyRadius is { } radius && (!float.IsFinite(radius) || radius <= 0)) return Refuse("friendly-radius-unqualified");
            if (friendlyTarget is { } friend && (!TryControlOwner(friend, out var recipient)
                || !recipient!.Actor.IsAlive || MapActorRetiring(recipient) || !FriendlyPlayers(casterEntry!, recipient))) return Refuse("friendly-target-unqualified");
            var areaRecipients = new List<CombatEffectEntity>();
            IReadOnlyList<(CombatEffectEntity Caster, CombatEffectEntity Center, float Radius)> areas;
            try { areas = runtime.FriendlyAreaParticipants(caster, selfRoots); }
            catch (InvalidDataException error)
            {
                if (advanceActors) Console.WriteLine($"effect participant graph refused: caster=0x{caster.ActorId:X8}, reason={error.Message}");
                return Refuse("friendly-graph: " + error.Message);
            }
            foreach (var area in areas)
            {
                if (!TryControlOwner(area.Caster, out var source) || !TryControlOwner(area.Center, out var center))
                    return Refuse($"friendly-area-incarnation-unavailable: source={area.Caster}; center={area.Center}");
                areaRecipients.AddRange(actors.Values.Where(entry => entry.Actor.IsAlive && entry.Token is not null
                    && !MapActorRetiring(entry) && FriendlyPlayers(source!, entry)
                    && ScenePlayerTargetSkillAreaPolicy.Contains(center!.Actor.Position, entry.Actor.Position, area.Radius, 0))
                    .Select(entry => new CombatEffectEntity(entry.Actor.ActorId, entry.Token!.Value)));
            }
            var participants = actors.Values.Where(entry => entry.Actor.Kind == SceneActorKind.Biology
                    && (entry.Actor.IsOffensiveTarget || entry.Actor.OwnerActorId == caster.ActorId) || casterEntry!.Actor.Kind == SceneActorKind.Biology
                    && entry.Actor.Kind == SceneActorKind.Player)
                .Select(entry => new CombatEffectEntity(entry.Actor.ActorId, entry.Token ?? entry.Incarnation))
                .Concat(friendlyRadius is { } range && casterEntry!.Actor.Kind == SceneActorKind.Player
                    ? FriendlyRecipients(casterEntry, range) : [])
                .Concat(friendlyTarget is { } exactFriend ? new[] { exactFriend } : [])
                .Concat(areaRecipients)
                .Append(caster).Distinct().ToArray();
            var registered = runtime.RegisteredOwners.ToHashSet();
            // Baseline ID/stack snapshots do not contain enough information to
            // reconstruct element contributions or lifetime. Existing runtime
            // owners already hold the real instances; new owners require the
            // complete empty ordinary-scene baseline.
            var unavailable = participants.FirstOrDefault(owner => !registered.Contains(owner)
                && (!actors[owner.ActorId].KnownEnchants.IsComplete
                    || actors[owner.ActorId].KnownEnchants.Stacks.Count != 0));
            if (unavailable != default) return Refuse($"new-owner-baseline-unavailable: owner={unavailable}; "
                + $"complete={actors[unavailable.ActorId].KnownEnchants.IsComplete}; roots={string.Join(',', actors[unavailable.ActorId].KnownEnchants.Stacks.Keys)}");
            if (!TryEnsureCombatEffectOwners(runtime, participants, advanceActors: false))
                return Refuse("owner-registration-or-state-fence: " + DescribeSpellParticipantFences(runtime, participants));
            foreach (var owner in participants)
                runtime.UpdatePassiveMarkers(owner, actors[owner.ActorId].Actor.Attributes);
            foreach (var owner in participants)
                if (!spellBuffSourceKeys.ContainsKey(owner)) spellBuffSourceKeys.Add(owner, checked(++nextSpellBuffSourceKey));
            ordinarySpellMetadataRuntimes.Add(runtime);
            sourceKeys = new ReadOnlyDictionary<CombatEffectEntity, uint>(spellBuffSourceKeys.ToDictionary());
            return true;
        }
    }

    private string DescribeSpellParticipantFences(CandidateCombatEffectRuntime runtime, IReadOnlyList<CombatEffectEntity> participants)
    {
        foreach (var owner in participants)
        {
            if (!TryControlOwner(owner, out var entry)) return $"incarnation={owner}";
            if (combatEffectOwners.TryGetValue(owner, out var bound) && bound != runtime) return $"different-runtime={owner}";
            if (!runtime.ContainsOwner(owner)) return $"registration={owner}";
            var known = runtime.KnownState(owner); var controls = runtime.ControlState(owner);
            if (entry!.KnownEnchants.IsComplete != known.IsComplete || entry.KnownEnchants.Stacks.Count != known.Stacks.Count
                || known.Stacks.Any(pair => entry.KnownEnchants.Stacks.GetValueOrDefault(pair.Key) != pair.Value))
                return $"known={owner}; scene=[{string.Join(',', entry.KnownEnchants.Stacks.Keys)}]; runtime=[{string.Join(',', known.Stacks.Keys)}]";
            if (entry.CombatControls.IsComplete != controls.IsComplete || entry.CombatControls.Counts.Count != controls.Counts.Count
                || controls.Counts.Any(pair => entry.CombatControls.Counts.GetValueOrDefault(pair.Key) != pair.Value))
                return $"controls={owner}; scene=[{string.Join(',', entry.CombatControls.Counts)}]; runtime=[{string.Join(',', controls.Counts)}]";
        }
        return "registration-proposal-rejected; see combat-effect-fault";
    }

    public const string OrdinarySpellRuntimePolicy = "ordinary-player-spell-v15-candidate-v1";
    public CandidateCombatEffectRuntime CreateOrdinarySpellEffectRuntime(Func<uint, CandidateCombatEffectProgramLookup> programs,
        ICandidateOrdinaryMeleeRandom random) => new(programs,
        (effect, _, _) => effect.Kind is 1 or 2 || CandidateEffectEventCapabilities.IsQualifiedDirectCarrier(effect)
            || CandidateFiniteOwnerModifierCapabilities.IsQualified(effect, programs)
            ? null : $"ordinary-spell-effect-kind-unavailable/effect{effect.EffectId}/kind{effect.Kind}",
        random.Next, (_, _, caster, target) => OrdinarySpellControlParticipants(caster, target)
            ? new(true, true, "Local ordinary spell control; exact scene participants, common counters; V15 candidate") : null,
        qualifyAttributeOverride: (_, caster, target) => QualifyOrdinarySpellAttributeOverride(caster, target),
        qualifyGenerated: (_, caster, target) => OrdinarySpellControlParticipants(caster, target)
            ? new(caster == target, "V15 generated AntiStun both-player admission; biology source refuses hidden child") : null,
        calendarNow: timeProvider.GetLocalNow, selectTargets: SelectOrdinaryEffectTargets);

    private CandidateEffectAttributeQualification? QualifyOrdinarySpellAttributeOverride(
        CombatEffectEntity caster, CombatEffectEntity target)
    {
        lock (gate)
        {
            // Public participant registration gives one effect runtime the
            // exact incarnation. Template attributes remain immutable; the
            // runtime owns and transactionally publishes active2164 overrides.
            if (!OrdinarySpellControlParticipants(caster, target)
                || !combatEffectOwners.ContainsKey(target) || !TryControlOwner(target, out var recipient)) return null;
            return new(ushort.MaxValue, CandidateEffectAttributePolicy.LatestActiveApplication,
                OwnsOverrideSlot: true, CanExecute: recipient!.Actor.IsAlive && !MapActorRetiring(recipient),
                "Current2164 complete source graph; exact scene-incarnation runtime owns the override slot; "
                    + "unchanged template baseline; latest active application is an explicit local policy");
        }
    }

    private IReadOnlyList<CombatEffectEntity>? SelectOrdinaryEffectTargets(CandidateEffectTargetChildCommand command,
        CombatEffectEntity caster, CombatEffectEntity target)
    {
        lock (gate)
        {
            if (!TryControlOwner(caster, out var source)) return null;
            // V15 GetEffect2Targets 61F71E / 61F6C1: pet -> its exact
            // owner, or character -> owned pets (except controller slot4).
            // These relationship selectors do not consume the radius input.
            if (command.TargetMode == 7)
                return ReadEffectOwnerEmitter(caster, target) is { } emitter && TryControlOwner(emitter, out var pet)
                    && pet!.Summon is { } summon && TryPlayer(summon.Owner, out var owner) && owner.Actor.IsAlive
                    ? [new(summon.Owner.ActorId, summon.Owner.Token)] : [];
            if (command.TargetMode == 8)
                return source!.Actor.Kind == SceneActorKind.Player
                    ? actors.Values.Where(e => e.Actor.IsAlive && e.Summon is { BirthType: not 4 } pet
                        && pet.Owner == new ScenePlayerLease(caster.ActorId, caster.Incarnation))
                        .OrderBy(e => e.Actor.ActorId).Select(e => new CombatEffectEntity(e.Actor.ActorId, e.Incarnation)).ToArray()
                    : [];
            if (command.TargetMode == 3)
            {
                // Current type119 effects describe self/party buffs. The local
                // target-centered team policy uses exact current incarnations;
                // the shared scene action owns each recipient's application.
                if (command.Friendship != 1 || !TryControlOwner(target, out var center)) return null;
                using var teamAdmission = teamMemberships.EnterAdmission();
                return actors.Values.Where(e => e.Actor.IsAlive && e.Token is not null && !MapActorRetiring(e)
                    && FriendlyPlayers(center!, e) && ScenePlayerTargetSkillAreaPolicy.Contains(
                        center!.Actor.Position, e.Actor.Position, command.Radius, 0))
                    .OrderBy(e => e.Actor.ActorId).Select(e => new CombatEffectEntity(e.Actor.ActorId, e.Token!.Value)).ToArray();
            }
            if (command.TargetMode == 5)
            {
                // Current7001-a5 / localized nearby-random descriptions
                // establish one random recipient, not an area application.
                // Local policy centers the current affected bearer, so a
                // periodic effect and its original caster may move separately.
                // Exact friendship still comes from the shared team/summon
                // authority; no biology faction is inferred from proximity.
                if (command.Radius <= 0 || !TryControlOwner(target, out var center)
                    || !center!.Actor.IsAlive || MapActorRetiring(center)) return null;
                using var randomAdmission = teamMemberships.EnterAdmission();
                var playerOwned = FriendlyPlayerOwner(center) is not null;
                if (!playerOwned && (center.Actor.Kind != SceneActorKind.Biology || command.Friendship != 0)) return null;
                var randomFriends = playerOwned
                    ? actors.Values.Where(e => e.Actor.IsAlive && e.Token is not null && !MapActorRetiring(e)
                        && FriendlyPlayers(center, e) && ScenePlayerTargetSkillAreaPolicy.Contains(
                            center.Actor.Position, e.Actor.Position, command.Radius, 0))
                        .Select(e => new CombatEffectEntity(e.Actor.ActorId, e.Token!.Value))
                    : Enumerable.Empty<CombatEffectEntity>();
                var randomEnemies = actors.Values.Where(e => e.Actor.IsAlive && !MapActorRetiring(e)
                    && (playerOwned
                        ? e.Actor.Kind == SceneActorKind.Biology && e.Actor.IsOffensiveTarget
                            && e.Placement?.CombatClassification is not null && !e.IsMovingInvulnerable
                            && FriendlyPlayerOwner(e) is null && e.Placement.BodyRadius is { } body
                            && ScenePlayerTargetSkillAreaPolicy.Contains(center.Actor.Position, e.Actor.Position, command.Radius, body)
                        : e.Actor.Kind == SceneActorKind.Player && e.Token is not null
                            && ScenePlayerTargetSkillAreaPolicy.Contains(center.Actor.Position, e.Actor.Position, command.Radius, 0)))
                    .Select(e => new CombatEffectEntity(e.Actor.ActorId, e.Token ?? e.Incarnation));
                return (command.Friendship == 1 ? randomFriends
                    : command.Friendship == 2 ? randomEnemies.Concat(randomFriends) : randomEnemies)
                    .Distinct().OrderBy(e => e.ActorId).ThenBy(e => e.Incarnation).ToArray();
            }
            if (command.TargetMode != 4) return null;
            using var admission = teamMemberships.EnterAdmission();
            var friends = FriendlyPlayerOwner(source!) is not null ? FriendlyRecipients(source!, command.Radius) : [caster];
            if (command.Friendship == 1) return friends;
            var enemies = actors.Values.Where(e => e.Actor.Kind == SceneActorKind.Biology && e.Actor.IsAlive
                // Type2 interactables also carry the offensive selection bit.
                // This ordinary monster adapter shares the type5 classification
                // used by the primary skill damage catalog, not that UI bit alone.
                && e.Actor.IsOffensiveTarget && e.Placement?.CombatClassification is not null
                && !e.IsMovingInvulnerable && e.Placement.BodyRadius is { } body
                && ScenePlayerTargetSkillAreaPolicy.Contains(source!.Actor.Position, e.Actor.Position, command.Radius, body))
                .OrderBy(e => e.Actor.ActorId).Select(e => new CombatEffectEntity(e.Actor.ActorId, e.Incarnation));
            return command.Friendship == 2 ? enemies.Concat(friends).Distinct().ToArray() : enemies.ToArray();
        }
    }

    // The affected owned pet is the emitter when its owner applies an effect
    // to it. Owner-directed children retain that pet's exact source identity,
    // so simultaneous multi-source owner recovery cannot collapse into one.
    internal CombatEffectEntity? ReadEffectOwnerEmitter(CombatEffectEntity caster, CombatEffectEntity target)
    {
        lock (gate)
        {
            if (!TryControlOwner(caster, out var source) || !TryControlOwner(target, out var bearer)) return null;
            if (bearer!.Summon is { } owned && (caster == target
                || owned.Owner == new ScenePlayerLease(caster.ActorId, caster.Incarnation)
                || source!.Summon?.Owner == owned.Owner)) return target;
            return source!.Summon is not null ? caster : null;
        }
    }

    private bool OrdinarySpellControlParticipants(CombatEffectEntity caster, CombatEffectEntity target)
    {
        lock (gate)
            return TryControlOwner(caster, out var source) && TryControlOwner(target, out var victim)
                && (caster == target || FriendlyPlayers(source!, victim!)
                    || source!.Summon?.Owner == new ScenePlayerLease(target.ActorId, target.Incarnation)
                    || victim!.Summon?.Owner == new ScenePlayerLease(caster.ActorId, caster.Incarnation)
                    || source!.Summon is not null && victim!.Actor.Kind == SceneActorKind.Biology && victim.Actor.IsOffensiveTarget
                    || source!.FixedEmitter is { } emitter && FixedEmitterSourceAlive(emitter)
                        && victim!.Actor.Kind == SceneActorKind.Biology && victim.Actor.IsOffensiveTarget
                    || source!.Actor.Kind == SceneActorKind.Biology && victim!.Actor.Kind == SceneActorKind.Player
                    || source!.Actor.Kind == SceneActorKind.Player && victim!.Actor.Kind == SceneActorKind.Biology && victim.Actor.IsOffensiveTarget);
    }
}
