using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;

internal static partial class SharedScenePlayerTargetSkillTests
{
    public static Task VerifyExpiryDamageCandidates()
    {
        var resources = new ClientResourceCatalog(ClientResourceIdentity.DatabasePath(Directory.GetCurrentDirectory()),
            ClientResourceIdentity.GameSha256, ClientResourceIdentity.PackageIndexSha256);
        var definitions = new ClientCombatEffectCatalog(resources);
        var factory = new ClientEffectCommandFactory(definitions, new(resources));
        foreach (var id in new uint[] { 52724, 52725, 52785, 120216 })
        {
            var definition = definitions.Get(id).Definition!;
            var macro = definition.Macros.Single(item => item.Kind == 1005);
            var program = factory.Compile(definition with { Macros = [macro], EventMacroSlots = [] });
            Require(program.Gaps.Count == 0 && program.Once.Count == 0
                && program.End.Single() is CandidateEffectDamageOnceCommand { NaturalExpiryOnly: true } damage
                && damage.Element == macro.Command!.Parameters[3], "1005 lost raw inputs or acquired an install hit.");
        }
        var actual = definitions.Get(52785).Definition!;
        Require(factory.Compile(actual).Gaps.Count == 0, "Current complete shadow child still has a decoder gap.");
        var isolated = factory.Compile(actual with { Macros = actual.Macros.Where(item => item.Kind == 1005).ToArray(), EventMacroSlots = [] });
        var command = (CandidateEffectDamageOnceCommand)isolated.End.Single();
        Require(command.SourceWeaponElement && command.Element == 7
            && CandidateDamageOnceCapabilities.ResolveElement(command, 4) == 4
            && CandidateDamageOnceCapabilities.ResolveElement(command, 0) == 0,
            "Raw7 was dropped or replaced by an unconditional physical baseline.");
        try { CandidateDamageOnceCapabilities.ResolveElement(command, null); throw new Exception("Missing source element was guessed."); }
        catch (InvalidDataException) { }
        try { CandidateDamageOnceCapabilities.ResolveElement(command, 7); throw new Exception("Unknown source element was guessed."); }
        catch (InvalidDataException) { }
        foreach (var mode in new[] { "expiry", "removal", "caster-leaves", "refreshed" })
        {
            var f = new Fixture();
            var owner = new CombatEffectEntity(f.Player.ActorId, f.Player.Token);
            var target = new CombatEffectEntity(f.Target.Actor.ActorId, f.Target.Incarnation);
            Require(f.World.TrySelectCombatEffectRuntime(new(new('a', 64), new('b', 16), "current-expiry-damage-candidate"),
                random => new CandidateCombatEffectRuntime(id => id == actual.EffectId ? new(isolated, null) : new(null, "missing"),
                    (_, _, _) => null, random.Next), out var selected), "Expiry memory runtime selection failed.");
            var runtime = selected!;
            Require(f.World.TryCommitCombatEffectState(runtime.PrepareOwnerRegistrations(
                [new(owner, SceneKnownEnchantState.KnownEmpty, CandidateEffectControlSnapshot.KnownEmpty),
                 new(target, SceneKnownEnchantState.KnownEmpty, CandidateEffectControlSnapshot.KnownEmpty)])), "Expiry owners failed.");
            Require(f.World.TryPrepareSpellParticipants(f.Player, runtime, out _), "Expiry participants failed.");
            var applied = runtime.PrepareBatch([new(actual.EffectId, owner, target, 1, 1, 10)], TimeSpan.Zero);
            Require(applied.Result.Accepted && applied.Result.WorldActions.Count == 0 && f.World.TryCommitCombatEffectState(applied),
                "Expiry effect damaged on installation or failed normal registration.");
            Require(runtime.PrepareClockAdvance(target, TimeSpan.FromMilliseconds(999)).Result.WorldActions.Count == 0,
                "Expiry effect damaged before its deadline.");
            if (mode == "removal")
            {
                var removed = runtime.PrepareRemoval(target, [actual.EffectId], TimeSpan.FromMilliseconds(500));
                Require(removed.Result.Accepted && removed.Result.WorldActions.Count == 0
                    && f.World.TryCommitCombatEffectState(removed), "Early removal manufactured expiry damage.");
            }
            if (mode == "caster-leaves") runtime.RemoveOwnerForScene(f.World, owner);
            if (mode == "refreshed")
            {
                var refreshed = runtime.PrepareBatch([new(actual.EffectId, owner, target, 1, 1, 10)], TimeSpan.FromMilliseconds(500));
                Require(refreshed.Result.Accepted && refreshed.Result.WorldActions.Count == 0
                    && f.World.TryCommitCombatEffectState(refreshed), "Refresh manufactured damage.");
            }
            var expired = runtime.PrepareClockAdvance(target, TimeSpan.FromSeconds(1));
            Require(expired.Result.Accepted && expired.Result.WorldActions.Count == (mode == "expiry" ? 1 : 0),
                "Expiry proposal ignored deadline, removal, refresh generation or exact live caster.");
            if (mode == "refreshed") Require(runtime.PrepareClockAdvance(target, TimeSpan.FromMilliseconds(1500)).Result.WorldActions.Count == 1,
                "Refreshed generation failed its own natural deadline.");
        }
        foreach (var id in new uint[] { 52785, 58107 })
        {
            var definition = definitions.Get(id).Definition!;
            var macro = definition.Macros.Single(item => item.Kind == 1121);
            var program = factory.Compile(definition with { Macros = [macro], EventMacroSlots = [] });
            Require(program.Gaps.Count == 0 && program.Once.Single() is CandidateEffectThreatCommand threat
                && threat.Amount == macro.Command!.Parameters[0] && program.End.Count == 0,
                "1121 hostile input did not join the shared once-only threat path.");
        }
        foreach (var id in new uint[] { 61137, 61138 })
            Require(factory.Compile(definitions.Get(id).Definition!).Gaps.Count > 0, "Kind1 threat acquired an invented timed multiplier.");
        Console.WriteLine("Current1005/1121 candidate: full raw family, expiry-only proposals, removal/refresh/caster identity and unknown-source refusal PASS; native HP acceptance separate.");
        return Task.CompletedTask;
    }
}
