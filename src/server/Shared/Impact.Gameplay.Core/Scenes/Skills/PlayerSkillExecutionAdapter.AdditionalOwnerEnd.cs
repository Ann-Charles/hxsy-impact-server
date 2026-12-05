using Impact.Server.Domain;

namespace Impact.Server.Hosting;

public static partial class PlayerSkillExecutionAdapter
{
    // Qualification covers both the complete ordinary modifier graph and every
    // finite End terminal. The original program, including End, is executed by
    // the common owner; this view never removes a command from execution.
    private static bool IsFiniteOwnerEndModifierGraph(PlayerTargetSkillServices services,
        CandidateCombatEffectProgram program)
    {
        if (program.Definition.Kind != 1 || program.End.Count == 0
            || !IsOwnerSelfModifierGraph(services, program with { End = [] }, new HashSet<uint>())) return false;
        foreach (var command in program.End)
        {
            if (command is not CandidateEffectTargetChildCommand
                {
                    TargetMode: 6 or 13, OriginalCaster: true, Friendship: 1,
                    InclusiveProbability: 100, InheritLevel: false, DurationTenths: > 0
                } child
                || child.ChildId == program.Definition.EffectId
                || services.Effects.Programs.Get(child.ChildId).Program is not { Gaps.Count: 0 } terminal
                || !CandidateStarballResourceCapabilities.IsFiniteOwnerTerminal(terminal, child.DurationTenths)) return false;
        }
        return true;
    }
}
