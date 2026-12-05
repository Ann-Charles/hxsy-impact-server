using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;

public static class CurrentFuryCatalogTests
{
    public static Task Run()
    {
        var path = Path.Combine("work", "runtime", "sqlite", "impact_client_18_0_1_58.db");
        if (!File.Exists(path)) return Task.CompletedTask;
        var resources = new ClientResourceCatalog(path,
            "21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2",
            "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388");
        Require(resources.GetAll("C_Spell.ini").Any(row => row.Fields[62].Contains(';')),
            "The no-associated-spell audit did not exercise the real multi-effect rows.");
        var catalog = new ClientCurrentFuryCatalog(resources);
        Require(catalog.TryGetDefinition(out var definition, out var reason), reason ?? "Current Fury definition missing.");
        Require(definition!.Tiers.Select(t => t.EffectId).SequenceEqual(new uint[] { 51241, 51242, 51243, 51244 }),
            "The actual macro family did not match the independently observed current tier IDs.");
        Require(definition.Tiers.All(t => t.PeriodTenths == 10 && t.ConflictGroup == 11241)
            && definition.Tiers.Select(t => t.AttackPercent).SequenceEqual(new float[] { 1, 2, 3, 5 }),
            "Current period, conflict group or2085 contribution mapping drifted.");
        var attack = definition.Tiers[3].OnAttack;
        Require(attack is
        {
            TransitionCooldownTenths: 0, TargetKind: 4, Friendship: 0, Radius: 6,
            PreserveOriginalCaster: false, Damage.NoAssociatedSpellConfirmed: true
        }
            && attack.Damage.EffectId == 51245 && attack.Damage.RawFields[8] == "36864",
            "Moved macro/event/CD/child/spell absence did not consume the actual current columns.");
        Require(catalog.TryGetDamageInputs(attack!.Damage, 1, out var damage, out reason)
            && damage == new CandidatePlayerSkillDamageInputs(50, 50, 36, 10, 0, 0, 0, 0, 0),
            reason ?? "Caster-valid-level formula composition drifted.");
        Require(!catalog.TryGetDamageInputs(attack.Damage, 0, out _, out _), "An unknown formula key was accepted as a constant.");
        Require(definition.Tiers.All(t => t.PeriodicSelf.Condition.EffectId == 50370
            && t.PeriodicSelf.Macros.Any(m => m.Kind == 3103)),
            "The whole periodic child condition was omitted.");
        return Task.CompletedTask;
    }

    private static void Require(bool condition, string message)
    { if (!condition) throw new InvalidOperationException(message); }
}
