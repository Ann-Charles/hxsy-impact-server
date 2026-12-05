namespace Impact.Server.Domain;

public sealed record SceneGatewaySelection(uint GatewayId, ushort SelectedNode, uint ActivationKind, int RootBranch);

// A later role condition may cancel the fixed branch, never switch its node.
public static class SceneGatewaySelectionPolicy
{
    public static int Select(SceneEventProgram root, ushort node, Func<SceneEventCondition, bool> condition)
    {
        var eligible = root.Branches.Select((branch, index) => (branch, index))
            .Where(pair => pair.branch.Actions.OfType<ScenePlayerTransport>().Any()
                && pair.branch.Conditions.All(condition)).ToArray();
        if (eligible.Length != 1)
            throw new InvalidDataException("Native gateway requires one unambiguous branch accepted by the original role facts.");
        ValidateBranch(root, node, eligible[0].index); return eligible[0].index;
    }
    public static void Validate(SceneEventProgram root, SceneGatewaySelection selection)
    {
        if (selection.GatewayId == 0 || selection.SelectedNode == 0 || selection.ActivationKind != 0
            || selection.RootBranch < 0 || selection.RootBranch >= root.Branches.Count)
            throw new InvalidDataException("Native gateway selection identity is invalid.");
        ValidateBranch(root, selection.SelectedNode, selection.RootBranch);
    }
    private static void ValidateBranch(SceneEventProgram root, ushort node, int index)
    {
        var branch = root.Branches[index];
        var transports = branch.Actions.OfType<ScenePlayerTransport>().ToArray();
        if (transports.Length != 1 || transports[0].MapId != node
            || branch.Actions.Any(action => action is SceneTriggerEvent))
            throw new InvalidDataException("Native gateway selected node differs from its fixed direct transport branch.");
    }
}
