namespace Impact.Server.Domain;

public sealed record ScenePlayerProfessionSnapshot(ScenePlayerLease Lease, CandidateProfessionResourceSnapshot Resource);

public sealed partial class SharedSceneInstance
{
    public CandidateDualPistolMagazineState? ReadPlayerDualPistolMagazine(ScenePlayerLease lease)
    {
        lock (gate)
        {
            RequireNoHealthTransaction();
            return TryPlayer(lease, out _) && combatEffectOwners.TryGetValue(new(lease.ActorId, lease.Token), out var runtime)
                ? runtime.ProfessionResource(new(lease.ActorId, lease.Token))?.DualPistol : null;
        }
    }

    public bool ConfigurePlayerDualPistolMagazine(ScenePlayerLease lease, CandidateCombatEffectRuntime runtime,
        CurrentDualPistolMagazineDefinition definition)
    {
        lock (gate)
        {
            RequireNoHealthTransaction();
            if (!TryPlayer(lease, out _) || !combatEffectRuntimes.Contains(runtime)) return false;
            runtime.ConfigureDualPistolMagazine(new(lease.ActorId, lease.Token), definition, elapsed);
            return true;
        }
    }
    public CandidateResonanceState? ReadPlayerResonance(ScenePlayerLease lease)
    {
        lock (gate)
        {
            RequireNoHealthTransaction();
            return TryPlayer(lease, out _) && combatEffectOwners.TryGetValue(new(lease.ActorId, lease.Token), out var runtime)
                ? runtime.ProfessionResource(new(lease.ActorId, lease.Token))?.Resonance : null;
        }
    }

    public CandidateBookVoidState? ReadPlayerBookVoid(ScenePlayerLease lease)
    {
        lock (gate)
        {
            RequireNoHealthTransaction();
            return TryPlayer(lease, out _) && combatEffectOwners.TryGetValue(new(lease.ActorId, lease.Token), out var runtime)
                ? runtime.ProfessionResource(new(lease.ActorId, lease.Token))?.BookVoid : null;
        }
    }
    public bool TryReleaseStarballSelection(ScenePlayerLease lease, out ushort skill)
    {
        lock (gate)
        {
            RequireNoHealthTransaction(); UpdateActors(); skill = 0;
            if (!playerTargetSkills.TryGetValue(lease, out var pending)
                || pending.Plan.Profile.StarballCast?.Selector != 34 || pending.ActionStarted) return false;
            skill = pending.Plan.Profile.Definition.SkillId;
            CancelPlayerTargetSkill(lease);
            return true;
        }
    }
    public ushort ReadPlayerFormFlags(ScenePlayerLease lease)
    {
        lock (gate)
        {
            RequireNoHealthTransaction(); UpdateActors();
            return TryPlayer(lease, out _) && combatEffectOwners.TryGetValue(new(lease.ActorId, lease.Token), out var runtime)
                ? runtime.ProfessionResource(new(lease.ActorId, lease.Token))?.Forms ?? 0 : (ushort)0;
        }
    }
    public void RefreshPlayerPassivePredicates(ScenePlayerLease lease)
    {
        lock (gate)
        {
            RequireNoHealthTransaction();
            if (TryPlayer(lease, out var player) && combatEffectOwners.TryGetValue(new(lease.ActorId, lease.Token), out var runtime))
                runtime.UpdatePassiveMarkers(new(lease.ActorId, lease.Token), player.Actor.Attributes);
        }
    }
    public bool RegisterPlayerProfession(ScenePlayerLease lease, CandidateCombatEffectRuntime runtime, uint mask)
    {
        lock (gate)
        {
            RequireNoHealthTransaction();
            if (!TryPlayer(lease, out _) || !combatEffectRuntimes.Contains(runtime)) return false;
            runtime.RegisterProfession(new(lease.ActorId, lease.Token), mask);
            return true;
        }
    }

    public bool TryReplacePlayerSelfEffects(ScenePlayerLease lease, CandidateCombatEffectRuntime runtime,
        IReadOnlyList<uint> family, uint selected, out string? reason)
    {
        lock (gate)
        {
            RequireNoHealthTransaction(); UpdateActors();
            reason = "player-effect-replacement-owner-unavailable";
            if (!family.Contains(selected) || !TryPlayer(lease, out var player) || !player.Actor.IsAlive
                || !combatEffectRuntimes.Contains(runtime) || PlayerResourcesPending(lease)) return false;
            var entity = new CombatEffectEntity(lease.ActorId, lease.Token);
            var proposal = runtime.PrepareReplacement(entity, family, new(selected, entity, entity, 1, 1, -2), elapsed);
            if (!proposal.Result.Accepted || !TryCommitCombatEffectStateCore(proposal, null, null, false))
            { reason = proposal.Result.Reason ?? "player-effect-replacement-commit-rejected"; return false; }
            reason = null; return true;
        }
    }

    public bool TrySelectPlayerSummon(ScenePlayerLease lease, CandidateCombatEffectRuntime runtime,
        CandidateSummonSelectionFamily family, uint selected, uint removed, out string? reason)
    {
        lock (gate)
        {
            RequireNoHealthTransaction(); UpdateActors();
            reason = "summon-selection-owner-unavailable";
            if (!TryPlayer(lease, out var player) || !player.Actor.IsAlive || PlayerResourcesPending(lease)
                || !combatEffectOwners.TryGetValue(new(lease.ActorId, lease.Token), out var owner) || owner != runtime) return false;
            var proposal = runtime.PrepareSummonSelection(new(lease.ActorId, lease.Token), family, selected, removed, elapsed);
            if (!proposal.Result.Accepted || !TryCommitCombatEffectStateCore(proposal, null, null, false))
            { reason = proposal.Result.Reason ?? "summon-selection-commit-rejected"; return false; }
            reason = null; return true;
        }
    }

    private IReadOnlyList<ScenePlayerProfessionSnapshot> ReadProfessionResources()
    {
        // The scene already owns the exact incarnation -> runtime binding.
        // Group in actor order, then retain the existing runtime traversal
        // order without probing every player in every unrelated runtime.
        var owners = new Dictionary<CandidateCombatEffectRuntime, List<ScenePlayerLease>>();
        foreach (var entry in actors.Values)
        {
            if (entry.Actor.Kind != SceneActorKind.Player || entry.Token is not { } token) continue;
            if (!combatEffectOwners.TryGetValue(new(entry.Actor.ActorId, token), out var runtime)) continue;
            if (!owners.TryGetValue(runtime, out var leases)) owners.Add(runtime, leases = []);
            leases.Add(new(entry.Actor.ActorId, token));
        }
        var result = new List<ScenePlayerProfessionSnapshot>();
        foreach (var runtime in combatEffectRuntimes)
        {
            if (!owners.TryGetValue(runtime, out var leases)) continue;
            foreach (var lease in leases)
                if (runtime.ProfessionResource(new(lease.ActorId, lease.Token)) is { } resource
                    && (resource.ClassMask & (16 | 64 | 1024 | 32768 | 65536 | 131072 | 262144 | 524288)) != 0)
                    result.Add(new(lease, resource));
        }
        return Array.AsReadOnly(result.ToArray());
    }
}
