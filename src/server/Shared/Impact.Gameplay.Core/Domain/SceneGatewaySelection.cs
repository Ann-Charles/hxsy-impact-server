namespace Impact.Server.Domain;

public sealed record SceneGatewaySelection(uint GatewayId, ushort SelectedNode, uint ActivationKind, int RootBranch);

// A later role condition may cancel the fixed branch, never switch its node.
public static class SceneGatewaySelectionPolicy
{
    public static int Select(SceneEventProgram root, ushort node, Func<SceneEventCondition, bool> condition)
        => SelectWithResolvedNode(root, node, condition).BranchIndex;

    public static (int BranchIndex, ushort ResolvedNode) SelectWithResolvedNode(SceneEventProgram root, ushort node,
        Func<SceneEventCondition, bool> condition)
    {
        var eligible = root.Branches.Select((branch, index) => (branch, index))
            .Where(pair => pair.branch.Actions.OfType<ScenePlayerTransport>().Any()
                && pair.branch.Conditions.All(condition)).ToArray();
        if (eligible.Length != 1)
            throw new InvalidDataException("Native gateway requires one unambiguous branch accepted by the original role facts.");
        var resolvedNode = node;
        if (resolvedNode == 0)
        {
            var transports = eligible[0].branch.Actions.OfType<ScenePlayerTransport>().ToArray();
            if (transports.Length != 1 || transports[0].MapId is 0 or > ushort.MaxValue)
                throw new InvalidDataException("Native gateway branch lacks one canonical destination node.");
            resolvedNode = (ushort)transports[0].MapId;
        }
        ValidateBranch(root, resolvedNode, eligible[0].index);
        return (eligible[0].index, resolvedNode);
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
