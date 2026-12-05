using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;

internal static class TriggeredSelfRootCapabilityTests
{
    // Source and negative capability checks only; retained native release and
    // actual Clock/End results are accepted from their own run evidence.
    internal static void Run(ClientResourceCatalog resources)
    {
        var programs = new ClientCombatEffectProgramCatalog(new(resources), new(resources));
        var root = programs.Get(120884).Program!;
        var carrier = programs.Get(120886).Program!;
        var marker = programs.Get(51115).Program!;
        Require(root.Gaps.Count == 0 && root.Conditions.Count == 1 && root.Once.Count == 0
            && root.End.Single() is CandidateEffectTargetChildCommand { TargetMode: 6, DurationTenths: 1 } end
            && end.ChildId == carrier.Definition.EffectId
            && carrier.Once.Single() is CandidateEffectConditionalChildrenCommand { DurationTenths: 200 } children
            && children.ChildIds.SequenceEqual(new uint[] { 51115, 51115, 51115 })
            && marker.Definition.Macros.Count == 0,
            "Current triggered finite self marker graph lost its exact condition/End/stack identities.");
        Require(CandidateTriggeredSelfRootCapabilities.IsFiniteSelfMarkerGraph(root, programs.Get)
            && !CandidateEffectAttributeCapabilities.IsPureSelfModifier(root),
            "A finite self marker graph was discarded or misclassified as a pure attribute root.");
        var spell = programs.Get(50553).Program!;
        Require(spell.Gaps.Count == 0 && spell.Once.Single() is CandidateEffectTriggeredSpellCommand command
            && command.Skill == 51118 && command.AdditionalSelfRoot is { EffectId: 120884, DurationTenths: 1, ProbabilityPercent: 100 },
            "The real1999 graph still refuses its complete finite self root.");
        var edge = (CandidateEffectTargetChildCommand)root.End.Single();
        Require(!CandidateTriggeredSelfRootCapabilities.IsFiniteSelfMarkerGraph(root with { End = [edge with { TargetMode = 4 }] }, programs.Get),
            "An external target selector acquired caster ownership.");
        Require(!CandidateTriggeredSelfRootCapabilities.IsFiniteSelfMarkerGraph(root with { End = [edge with { DurationTenths = -1 }] }, programs.Get),
            "An unbounded marker child acquired a finite lifecycle.");
        Require(!CandidateTriggeredSelfRootCapabilities.IsFiniteSelfMarkerGraph(root, _ => new(null, "source-missing")),
            "A missing descendant was silently omitted.");
        Require(!CandidateTriggeredSelfRootCapabilities.IsFiniteSelfMarkerGraph(root, _ => new(root, null)),
            "A marker graph cycle passed closure qualification.");
        Require(!CandidateTriggeredSelfRootCapabilities.IsFiniteSelfMarkerGraph(root with { Gaps = ["unknown-current-command"] }, programs.Get),
            "An unresolved root entered the marker capability.");
        Require(!CandidateTriggeredSelfRootCapabilities.IsFiniteSelfMarkerGraph(root,
            id => id == carrier.Definition.EffectId ? new(carrier with { GrantedSkills = [51118] }, null) : programs.Get(id)),
            "A descendant skill grant was hidden behind an otherwise valid marker edge.");
        Console.WriteLine("TRIGGERED SELF ROOT: current condition/End/self-marker closure and missing, cyclic, external, unbounded, unknown and skill-grant boundaries.");
    }

    private static void Require(bool condition, string message)
    { if (!condition) throw new InvalidOperationException(message); }
}
