using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;

// Source coverage only during development; execute with the concentrated suite.
internal static class ScytheSelectionProtectionTests
{
    public static void Run(ClientResourceCatalog resources, ClientCombatEffectProgramCatalog programs)
    {
        VerifySelection(resources, programs);
        VerifyProtection(programs, 120619, 120621);
        VerifyProtection(programs, 120625, 120627);
        var condition = programs.Get(51330).Program!.Conditions.Single();
        Require(condition.SubjectOwner && !condition.RequirePresent, "3109 lost the absent owner-effect branch.");
        var empty = SceneKnownEnchantState.KnownEmpty;
        var marked = empty with { Stacks = new Dictionary<uint, ushort> { [50723] = 1 } };
        Require(condition.TryEvaluate(marked, marked, empty, out var allowed) && allowed,
            "Pet condition read target/caster instead of its owner.");
        Require(condition.TryEvaluate(empty, empty, marked, out allowed) && !allowed,
            "Owner specialization failed to suppress the default pet spell.");
        Require(condition.TryEvaluate(empty, empty, null, out allowed) && !allowed,
            "A missing owner satisfied an absent-effect predicate.");
        foreach (uint id in new uint[] { 51298, 51299, 51300, 51301, 51302, 51303, 51304, 51305, 51306, 51307, 51308, 51309,
            52566, 52567, 52568, 52569, 52570, 52571, 52572, 52573, 52574, 52575, 52576, 52577, 51323, 52557, 52558 })
            Require(programs.Get(id).Program is { Gaps.Count: 0 }, $"Birth graph effect{id} still has a command gap.");
    }

    private static void VerifySelection(ClientResourceCatalog resources, ClientCombatEffectProgramCatalog programs)
    {
        var family = new ClientSummonSelectionCatalog(resources).Family(2048)!;
        Require(family is { Capacity: 3, TemplateGroup: 38707 }
            && family.Effects.SequenceEqual(new uint[] { 51292, 51293, 51294, 51295, 51296, 51297 }),
            "Current resource-derived selection family changed.");
        var owner = new CombatEffectEntity(9501, Guid.NewGuid());
        var runtime = new CandidateCombatEffectRuntime(programs.Get, (_, _, _) => null, _ => 0);
        runtime.RegisterOwner(owner, SceneKnownEnchantState.KnownEmpty);
        runtime.RegisterProfession(owner, 2048);
        foreach (var choice in family.Effects.Take(3))
            Commit(runtime.PrepareSummonSelection(owner, family, choice, 0, TimeSpan.Zero));
        Require(runtime.PersistentSnapshot(owner).Count == 3, "Selection bypassed the common permanent effect snapshot.");
        Require(!runtime.PrepareSummonSelection(owner, family, 51295, 0, TimeSpan.Zero).Result.Accepted,
            "A fourth selection bypassed capacity.");
        Require(!runtime.PrepareSummonSelection(owner, family, 51292, 51293, TimeSpan.Zero).Result.Accepted,
            "Duplicate choice removed an existing slot.");
        var replacement = runtime.PrepareSummonSelection(owner, family, 51295, 51293, TimeSpan.Zero);
        var stale = runtime.PrepareSummonSelection(owner, family, 51296, 51293, TimeSpan.Zero);
        Require(runtime.Snapshot(owner).Any(i => i.Definition.EffectId == 51293), "Preparing replacement changed the live selection.");
        Commit(replacement);
        Require(!stale.TryCommit(() => { }) && runtime.PersistentSnapshot(owner).Count == 3
            && !runtime.Snapshot(owner).Any(i => i.Definition.EffectId == 51293),
            "A stale replacement committed or the selected slot was not atomically replaced.");
        var roundTrip = runtime.PersistentSnapshot(owner).Select(i => i.Definition.EffectId).Order().ToArray();
        Require(roundTrip.SequenceEqual(new uint[] { 51292, 51294, 51295 }), "Selection snapshot lost the chosen forms.");
    }

    private static void VerifyProtection(ClientCombatEffectProgramCatalog programs, uint protectionId, uint ownerChild)
    {
        var owner = new CombatEffectEntity(9601, Guid.NewGuid());
        var pet = new CombatEffectEntity(9602, Guid.NewGuid());
        var definition = programs.Get(protectionId).Program!.Definition;
        var marker = programs.CommandFactory.Compile(definition with
        {
            EffectId = 900701, ClientKey = "900701", ConflictGroup = 204, Flags = 4096,
            Macros = [], EventMacroSlots = [], EventKind = 0, EventProbability = 0
        });
        var runtime = new CandidateCombatEffectRuntime(id => id == 900701 ? new(marker, null) : programs.Get(id),
            (_, _, _) => null, _ => 0, selectTargets: (_, _, _) => [owner]);
        runtime.RegisterOwner(owner, SceneKnownEnchantState.KnownEmpty);
        runtime.RegisterOwner(pet, SceneKnownEnchantState.KnownEmpty);
        Require(runtime.Apply(900701, pet, pet, 1, 1, -2, TimeSpan.Zero).Accepted, "Pet type204 marker failed.");
        Require(runtime.Apply(protectionId, owner, pet, 1, 1, 100, TimeSpan.Zero).Accepted, "Current protection did not install.");
        var uncommitted = runtime.PrepareBatch([], TimeSpan.Zero);
        var stale = runtime.PrepareBatch([], TimeSpan.Zero);
        var lethal = uncommitted.ResolveHealthChange(pet, 20, 100, -20);
        Require(lethal.After == 100 && lethal.Healing == 80 && lethal.ProtectionEffectId == protectionId
            && runtime.DeathProtectionSnapshot(pet).Single().RemainingHits == 1,
            "Exact lethal failed to restore max HP or preparation consumed live protection.");
        _ = stale.ResolveHealthChange(pet, 20, 100, -999);
        Commit(uncommitted);
        Require(!stale.TryCommit(() => { }) && runtime.DeathProtectionSnapshot(pet).Count == 0
            && runtime.Snapshot(owner).Any(i => i.Definition.EffectId == ownerChild),
            "Protection consumption/owner child escaped the atomic effect commit.");
        var next = runtime.PrepareBatch([], TimeSpan.Zero);
        Require(next.ResolveHealthChange(pet, 100, 100, -100).After == 0, "Consumed protection blocked a second death.");
        // Abandon the lethal proposal, then reinstall a new independent instance.
        Require(runtime.Apply(protectionId, owner, pet, 1, 1, 100, TimeSpan.Zero).Accepted, "Protection reapply failed.");
        Require(runtime.DeathProtectionSnapshot(pet).Single().RemainingHits == 1, "Reapply retained an exhausted counter.");
        var staged = runtime.PrepareBatch([], TimeSpan.Zero);
        Require(staged.ResolveHealthChange(pet, 20, 100, -19).After == 1
            && staged.ResolveHealthChange(pet, 20, 100, -1).After == 100
            && staged.ResolveHealthChange(pet, 20, 100, -7).After == 93,
            "Same-batch damage ignored the recovered staged HP or consumed protection on a nonlethal hit.");
        Require(runtime.DeathProtectionSnapshot(pet).Single().RemainingHits == 1,
            "Abandoning a staged hit consumed live protection.");
    }

    private static void Commit(CandidateEffectBatchProposal proposal)
        => Require(proposal.Result.Accepted && proposal.TryCommit(() => { }), proposal.Result.Reason ?? "Effect commit failed.");
    private static void Require(bool condition, string message)
    { if (!condition) throw new InvalidOperationException(message); }
}
