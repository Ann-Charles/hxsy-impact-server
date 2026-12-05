using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

public sealed partial class ClientEffectCommandFactory
{
    private void DecodeFiniteParentTargetChild(CurrentCombatEffectDefinition definition,
        CurrentCombatEffectMacro macro, Emission output)
    {
        var p = macro.Command!.Parameters;
        var probability = Integer(p[0]);
        var mode = Integer(p[1]);
        var friendship = Integer(p[2]);
        var radius = checked((short)Integer(p[3]));
        var duration = Duration(p[5]);
        if (probability is <= 0 or > 100 || mode is not (1 or 3 or 4 or 6 or 7 or 8 or 13)
            || friendship is < 0 or > 2 || mode == 3 && friendship != 1 || radius < 0 || duration < 0)
            throw new FormatException("finite-parent-target-child-current-input-domain");
        var child = EffectId(p[4]);
        if (definitions.Get(child).Definition is null)
            throw new FormatException($"finite-parent-target-child-source-unavailable/{child}");
        // Current7003 wrappers use the same probability/relationship/area/child
        // vector as7004. Their omitted child time must not erase a positive
        // child's End graph by selecting the runtime's direct(-1) branch.
        // Copy only a finite admitted parent's remaining time. This is a local
        // server lifecycle candidate from current raw graphs/descriptions,
        // not a recovered official decoder or a promotion of unknown fields.
        output.Once.Add(new CandidateEffectTargetChildCommand(macro.SourceSlot, child, duration,
            probability, mode is 6 or 13, false)
        {
            TargetMode = (byte)mode, Friendship = (byte)friendship, Radius = radius,
            InheritFiniteParentLifetime = duration == 0
        });
    }
}
