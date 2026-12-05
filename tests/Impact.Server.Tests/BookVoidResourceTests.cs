using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static class BookVoidResourceTests
{
    internal static void Run(ClientCombatEffectProgramCatalog programs, ClientResourceCatalog resources)
    {
        var variables = new ClientSpellVariableCatalog(resources);
        var definition = variables.BookVoid.Definition;
        Require(definition.GeneratedSkills.Count == 6 && definition.GeneratedSkills.Distinct().Count() == 6
            && definition.ReleaseControls.Count == 1 && definition.UnresolvedGenerationGroups.Count == 0
            && definition.GenerationPolicy == "local-equal-logical-family-single-draw",
            "Current local logical-family generation policy changed.");
        var mastery = definition.GenerationFamilies.Single(group => group.SkillGroup == 52018);
        Require(mastery.CanonicalSkill == 52018
            && mastery.Aliases.SequenceEqual(new ushort[] { 52018, 52019, 52020, 52021, 52022 })
            && mastery.EffectIds.SequenceEqual(new uint[] { 52018 })
            && definition.GeneratedSkills.Count(mastery.Aliases.Contains) == 1,
            "Identical aliases became extra generation weights or lost the canonical representative.");
        var targeted = new ClientTargetedSkillCatalog(resources);
        foreach (var id in mastery.Aliases)
        {
            // Current original66..68 now maps the explicit single-effect shape
            // instead of rejecting the whole definition. The catalog must keep
            // the mastery's secondary root on every alias lookup route.
            var direct = targeted.Get(id, 1, out var directReason);
            var linked = targeted.GetTriggered(id, 1, out var linkedReason);
            Require(direct is { AdditionalRootEffects: { EffectId: 52021, ProbabilityPercent: 100, DurationTenths: 100 } }
                && linked is { AdditionalRootEffects: { EffectId: 52021, ProbabilityPercent: 100, DurationTenths: 100 } }
                && directReason is null && linkedReason is null,
                "An alternate definition route silently omitted the mastery's additional effects.");
        }
        foreach (var id in definition.GeneratedSkills)
            Require(targeted.Get(id, 1) is not null, "The additional-effect guard rejected a basic void spell.");
        var skills = new ClientSkillCatalog(resources);
        var profile = CharacterInitialProfile.Create(64);
        var ordinary = skills.GetLevelAbilities(profile).Select(value => value.SkillId).ToHashSet();
        Require(!definition.GeneratedSkills.Any(ordinary.Contains), "Queue grants leaked into ordinary learned skills.");
        var hooks = new PlayerSkillProfessionHooks();
        foreach (var id in definition.GeneratedSkills)
            Require(hooks.TryPrepare(profile, variables.GetByClientId(id), false, out _, out _),
                "Current generated selector3 did not qualify its profession hook.");
        var owner = new CombatEffectEntity(88, Guid.NewGuid());
        var other = new CombatEffectEntity(89, Guid.NewGuid());
        int draws = 0;
        var runtime = new CandidateCombatEffectRuntime(programs.Get, (_, _, _) => null, bound => draws++ % bound);
        runtime.RegisterOwner(owner, SceneKnownEnchantState.KnownEmpty);
        runtime.RegisterOwner(other, SceneKnownEnchantState.KnownEmpty);
        runtime.RegisterProfession(owner, 64);
        runtime.RegisterProfession(other, 4);
        CandidateBookVoidCast Gain(int amount) => new(2, amount, 0,
            runtime.ProfessionResource(owner)!.BookVoid.Revision, definition);
        void Commit(CandidateBookVoidCast cast)
        {
            Require(runtime.CanCastBookVoid(owner, cast), "Qualified owner could not commit a void cast.");
            runtime.CommitBookVoidCast(owner, cast);
        }
        var first = Gain(25);
        var expanded = definition with { GeneratedSkills = definition.GeneratedSkills.Concat(new ushort[] { 52018 }).ToArray() };
        var repeated = definition with { GeneratedSkills = Enumerable.Repeat(definition.GeneratedSkills[0], 5).ToArray() };
        Require(!runtime.CanCastBookVoid(owner, first with { Definition = expanded })
            && !runtime.CanCastBookVoid(owner, first with { Definition = repeated })
            && draws == 0 && runtime.ProfessionResource(owner)!.BookVoid is { Energy: 0, Skills.Count: 0, Revision: 0 },
            "A changed pool cardinality or duplicate IDs changed candidate weights or mutated qualification state.");
        Require(runtime.CanCastBookVoid(owner, first) && runtime.CanCastBookVoid(owner, first)
            && draws == 0 && runtime.ProfessionResource(owner)!.BookVoid.Energy == 0,
            "Qualification mutated energy or drew randomness.");
        Require(!runtime.CanCastBookVoid(other, first), "Another profession accepted a book cast.");
        Commit(first);
        Require(!runtime.CanCastBookVoid(owner, first), "An accepted cast could be replayed with its stale revision.");
        var captured = runtime.ProfessionResource(owner)!.BookVoid;
        Commit(Gain(40));
        Require(runtime.ProfessionResource(owner)!.BookVoid is { Energy: 0, Skills.Count: 1 }
            && captured is { Energy: 25, Skills.Count: 0 } && draws == 1,
            "Threshold overflow carried over, generated twice, or mutated an older snapshot.");
        for (int i = 0; i < 3; i++) Commit(Gain(50));
        var full = runtime.ProfessionResource(owner)!.BookVoid;
        Require(full.Skills.SequenceEqual(definition.GeneratedSkills.Skip(1).Take(3)),
            "Full queue failed to discard its oldest entry.");
        var forged = new CandidateBookVoidCast(3, 0, full.Skills[0], full.Revision, definition);
        Require(!runtime.CanCastBookVoid(owner, forged), "Non-tail release was admitted.");
        var release = forged with { SkillId = full.Skills[^1] };
        Commit(release);
        Require(runtime.ProfessionResource(owner)!.BookVoid.Skills.SequenceEqual(full.Skills.Take(2))
            && !runtime.CanCastBookVoid(owner, release) && draws == 4,
            "Release did not pop exactly one tail or drew a fresh skill.");
        var state = runtime.ProfessionResource(owner)!.BookVoid;
        var payload = CharacterResourcePackets.BookVoid(state.Energy, state.Skills);
        var reader = new PacketReader(payload);
        Require(reader.U16() == 37227 && reader.U32() == state.Energy && reader.U16() == state.Skills.Count,
            "Book notification header/energy/count differs from the current reader.");
        foreach (var id in state.Skills) Require(reader.U32() == id, "Book queue order or DWORD width changed.");
        reader.End();
        Require(programs.Get(52011).Program is { Gaps.Count: 0 } leech
            && leech.Once.OfType<CandidateEffectSiphonCommand>().Single() is { MinimumRate: 15, MaximumRate: 15 },
            "Current1021 siphon is still missing or decoded with a different rate.");
    }

    private static void Require(bool condition, string message)
    { if (!condition) throw new InvalidOperationException(message); }
}
