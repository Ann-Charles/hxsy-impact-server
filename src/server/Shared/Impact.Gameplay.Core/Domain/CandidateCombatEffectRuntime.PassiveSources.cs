namespace Impact.Server.Domain;

public sealed partial class CandidateCombatEffectRuntime
{
    internal bool PassiveRootsMatch(CombatEffectEntity entity, IReadOnlyDictionary<uint, ushort> desired)
        => owners.TryGetValue(entity, out var owner) && owner.PassiveRoots.Count == desired.Count
            && desired.All(p => owner.PassiveRoots.GetValueOrDefault(p.Key) == p.Value);

    // Desired roots are aggregated from all committed permanent sources. One
    // source disappearing cannot withdraw a root still supplied by another.
    // Descendants carry exact origin metadata, independently of effect IDs,
    // so a later ordinary spell refresh cannot be removed as passive state.
    internal CandidateEffectBatchProposal PreparePassiveRoots(CombatEffectEntity entity,
        IReadOnlyDictionary<uint, ushort> desired, TimeSpan now)
    {
        RequireNoBatchCommit();
        var work = Fork(); work.Now = now;
        if (!work.Owners.ContainsKey(entity)) return RejectedProposal("passive-root-incarnation-unavailable");
        try
        {
            var owner = work.Write(entity);
            foreach (var old in owner.PassiveRoots.Where(p => desired.GetValueOrDefault(p.Key) != p.Value).ToArray())
            {
                // End commands may create a final removal child. Execute that
                // graph, then withdraw its remaining tagged transient state.
                var budget = 128;
                while (owner.PassiveOrigins.FirstOrDefault(p => p.Value == old.Key) is { Key: var instance } && instance != Guid.Empty)
                {
                    if (--budget == 0) throw new Gap("passive-root-retirement-graph-budget-exceeded");
                    var changes = owner.Effects.RemoveInstance(instance);
                    owner.PassiveOrigins.Remove(instance);
                    // Cleanup needs the origin even after removal from the ledger.
                    owner.PassiveOrigins[instance] = old.Key;
                    Cleanup(work, entity, owner, changes);
                    owner.PassiveOrigins.Remove(instance);
                }
                owner.PassiveRoots.Remove(old.Key);
            }
            foreach (var (id, level) in desired.OrderBy(p => p.Key))
            {
                if (id == 0 || level == 0) throw new Gap("passive-root-definition-or-level-unqualified");
                if (owner.PassiveRoots.GetValueOrDefault(id) == level) continue;
                work.PassiveOrigin = id; work.PersistSelfEffect = false;
                var sourceProgram = programs(id).Program?.PassiveSourceLifecycle;
                var mutation = Apply(work, id, entity, entity, level, 1, -2, now, programOverride: sourceProgram);
                if (!mutation.Accepted) throw new Gap(mutation.Reason ?? "passive-root-admission-refused");
                owner.PassiveRoots[id] = level;
            }
            return CreateProposal(work, revision, []);
        }
        catch (Gap error) { return RejectedProposal(error.Message); }
    }
}
