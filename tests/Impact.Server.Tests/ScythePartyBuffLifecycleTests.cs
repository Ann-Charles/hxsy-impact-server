using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;

// Added for concentrated execution. No development-time gameplay run.
internal static class ScythePartyBuffLifecycleTests
{
    public static void Run(ClientResourceCatalog resources, ClientCombatEffectProgramCatalog programs)
    {
        var spells = new ClientTargetedSkillCatalog(resources);
        var scythe = spells.Get(52508, 30)!;
        var whip = spells.Get(52559, 30)!;
        var earth = spells.Get(51508, 30)!;
        Require(CandidateEffectSkillOrigin.IsExclusivePartyBuff(scythe)
            && CandidateEffectSkillOrigin.IsExclusivePartyBuff(whip)
            && CandidateEffectSkillOrigin.IsExclusivePartyBuff(earth), "Current party-buff family lost its shared capability.");
        Require(!CandidateEffectSkillOrigin.IsExclusivePartyBuff(scythe with { DefinitionFlags = 0 })
            && !CandidateEffectSkillOrigin.IsExclusivePartyBuff(scythe with { TargetMode = 1 }),
            "A generic friendly/self skill acquired profession-party exclusivity.");
        foreach (var root in new uint[] { 52508, 52563 })
            Require(CandidateEffectSkillOrigin.RemoveOnWeaponClassChange(programs.Get(root).Program!.Definition),
                "Scythe normal/master root lost the class-change lifecycle flag.");
        var caster = new CombatEffectEntity(9701, Guid.NewGuid());
        var oldFriend = new CombatEffectEntity(9702, Guid.NewGuid());
        var newFriend = new CombatEffectEntity(9703, Guid.NewGuid());
        var otherCaster = new CombatEffectEntity(9704, Guid.NewGuid());
        var runtime = new CandidateCombatEffectRuntime(programs.Get, (_, _, _) => null, _ => 0);
        foreach (var owner in new[] { caster, oldFriend, newFriend, otherCaster })
            runtime.RegisterOwner(owner, SceneKnownEnchantState.KnownEmpty);
        runtime.RegisterProfession(caster, 2048 | 131072);
        CandidateCombatEffectApplication Root(CurrentTargetedSkillDefinition spell, CombatEffectEntity from,
            CombatEffectEntity to, uint? effect = null, sbyte chance = 100)
            => new(effect ?? spell.EffectIds.Single(), from, to, 30, 1, 1000)
            {
                SpellSource = spell,
                RootAdmission = new(new(true, true, "Concentrated source test"), chance, "Current resource spell root")
            };
        void Cast(CurrentTargetedSkillDefinition spell, CombatEffectEntity from, params CombatEffectEntity[] recipients)
            => Commit(runtime.PrepareBatch(recipients.Select(to => Root(spell, from, to)).ToArray(), TimeSpan.Zero));
        bool Has(CombatEffectEntity target, uint id) => runtime.Snapshot(target).Any(i => i.Definition.EffectId == id);

        Cast(earth, otherCaster, oldFriend);
        Commit(runtime.PrepareBatch([Root(scythe, caster, caster, 52563), Root(scythe, caster, oldFriend, 52563)], TimeSpan.Zero));
        var refused = runtime.PrepareBatch([Root(whip, caster, caster, chance: 0)], TimeSpan.Zero);
        Commit(refused);
        Require(Has(caster, 52563) && Has(oldFriend, 52563), "A refused incoming root erased the previous party buff.");
        var change = runtime.PrepareBatch([Root(whip, caster, caster), Root(whip, caster, newFriend)], TimeSpan.Zero);
        var stale = runtime.PrepareBatch([Root(whip, caster, caster)], TimeSpan.Zero);
        Require(Has(oldFriend, 52563), "Party replacement published before commit.");
        Commit(change);
        Require(!stale.TryCommit(() => { }) && !Has(oldFriend, 52563) && !Has(caster, 52563)
            && Has(oldFriend, earth.EffectIds.Single()) && Has(newFriend, whip.EffectIds.Single()),
            "Replacement missed the old out-of-range recipient, erased another caster or accepted a stale result.");
        Cast(scythe, caster, caster, oldFriend);
        Require(!Has(newFriend, whip.EffectIds.Single()) && Has(oldFriend, 52508), "Reverse main/sub replacement failed.");
        Require(runtime.PartyBuffRecipients(caster).ToHashSet().SetEquals(new[] { caster, oldFriend }),
            "Removed origin metadata kept a phantom party recipient.");

        Cast(earth, otherCaster, caster);
        var reset = runtime.PrepareWeaponClassChange(caster, 2048 | 131072, 2048, TimeSpan.Zero);
        var abandoned = runtime.PrepareWeaponClassChange(caster, 2048 | 131072, 2048, TimeSpan.Zero);
        Require(reset.Result.Accepted && Has(caster, 52508) && Has(oldFriend, 52508)
            && runtime.ProfessionResource(caster)!.ClassMask == (2048 | 131072),
            "Reset preparation changed the live buffs or profession mask.");
        Commit(reset);
        Require(!abandoned.TryCommit(() => { }) && runtime.PartyBuffRecipients(caster).Count == 0
            && !Has(caster, 52508) && !Has(caster, earth.EffectIds.Single())
            && !Has(oldFriend, 52508) && Has(oldFriend, earth.EffectIds.Single())
            && runtime.ProfessionResource(caster)!.ClassMask == 2048,
            "Class reset lost exact source cleanup, recipient isolation or the new profession mask.");
        Require(runtime.AttributeSources(caster).Count == 0, "Reset left a removed Buff contribution behind.");
        runtime.RegisterProfession(caster, 2048 | 128);
        Require(runtime.ProfessionResource(caster)!.ClassMask == (2048 | 128), "New secondary class could not be registered after reset.");
        Require(!runtime.PrepareWeaponClassChange(caster, 2048 | 131072, 2048, TimeSpan.Zero).Result.Accepted,
            "A stale before-class mask could remove new profession state.");

        Cast(scythe, caster, caster, newFriend);
        var retired = runtime.PreparePartyBuffSourceRemoval(caster, TimeSpan.Zero);
        Require(Has(newFriend, 52508), "Source retirement published before commit.");
        Commit(retired);
        Require(!Has(newFriend, 52508) && Has(oldFriend, earth.EffectIds.Single()),
            "Source retirement left an old-incarnation party buff or removed a foreign source.");

        var external = new CandidateCombatEffectRuntime(programs.Get, (_, _, _) => null, _ => 0);
        external.RegisterOwner(caster, new(true, new Dictionary<uint, ushort> { [52508] = 1 }));
        Require(!external.PrepareWeaponClassChange(caster, 2048, 2048, TimeSpan.Zero).Result.Accepted,
            "An external effect without its rollback owner was silently cleared.");
    }
    private static void Commit(CandidateEffectBatchProposal proposal)
        => Require(proposal.Result.Accepted && proposal.TryCommit(() => { }), proposal.Result.Reason ?? "Party effect commit failed.");
    private static void Require(bool condition, string message)
    { if (!condition) throw new InvalidOperationException(message); }
}
