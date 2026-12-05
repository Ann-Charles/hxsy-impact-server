namespace Impact.Server.Domain;

public sealed record SceneVariableCondition(uint VariableId, uint Compare, uint Value)
    : SceneEventCondition(SceneEventCapabilities.EventState);
public abstract record SceneVariableAction(uint VariableId) : SceneEventAction(SceneEventCapabilities.EventState);
public sealed record SceneVariableChange(uint Id, uint Operator, uint Operand) : SceneVariableAction(Id);
public sealed record SceneVariableRandom(uint Id, uint Minimum, uint Maximum) : SceneVariableAction(Id);

public static class SceneVariablePolicy
{
    // Current scenes use9 for counters/+50 and10 for decrement/reset999.
    // Unsigned saturation and inclusive random endpoints are local candidates.
    public static uint Change(uint before, uint operation, uint operand) => operation switch
    {
        9 => (uint)Math.Min(uint.MaxValue, (ulong)before + operand),
        10 => operand > before ? 0 : before - operand,
        _ => throw new InvalidDataException("Unqualified scene variable operator.")
    };
    public static uint Draw(uint minimum, uint maximum, ICandidateOrdinaryMeleeRandom random)
    {
        if (minimum > maximum || (ulong)maximum - minimum >= int.MaxValue)
            throw new InvalidDataException("Unqualified scene variable random interval.");
        if (minimum == maximum) return minimum;
        var width = checked((int)((ulong)maximum - minimum + 1));
        var draw = random.Next(width);
        if (draw < 0 || draw >= width) throw new InvalidDataException("Scene variable random source escaped its bounded interval.");
        return checked(minimum + (uint)draw);
    }
}

public sealed partial class SharedSceneInstance
{
    private readonly Dictionary<uint, uint> sceneVariables = new();
    private readonly Dictionary<Guid, (SceneVariableAction Action, uint Before, uint After)> preparedSceneVariables = new();

    public uint ReadSceneVariable(uint id) { lock (gate) return sceneVariables.GetValueOrDefault(id); }

    private uint ResolveSceneVariable(SceneVariableAction action, uint before) => action switch
    {
        SceneVariableChange change => SceneVariablePolicy.Change(before, change.Operator, change.Operand),
        SceneVariableRandom random => SceneVariablePolicy.Draw(random.Minimum, random.Maximum, combatRandom),
        _ => throw new InvalidDataException("Unqualified scene variable action.")
    };

    private void PrepareSceneVariable(Guid operation, SceneVariableAction action)
    {
        if (preparedSceneVariables.TryGetValue(operation, out var previous))
        {
            if (previous.Action != action) throw new InvalidDataException("Scene variable replay changed its original canonical action.");
            return;
        }
        var before = sceneVariables.GetValueOrDefault(action.VariableId);
        preparedSceneVariables.Add(operation, (action, before, ResolveSceneVariable(action, before)));
    }

    private void ReleaseSceneVariable(Guid operation, bool completed)
    {
        if (!preparedSceneVariables.Remove(operation, out var prepared) || !completed) return;
        if (sceneVariables.GetValueOrDefault(prepared.Action.VariableId) != prepared.Before)
            throw new InvalidDataException("Reserved scene variable changed before joint release.");
        sceneVariables[prepared.Action.VariableId] = prepared.After; version++;
    }

    private bool ApplySceneVariable(SceneVariableAction action)
    {
        if (mapEventReservations.TryGetValue((false, action.VariableId), out var owner) && owner != executingMapReservation)
            throw new IOException("Scene variable awaits its original Map reservation.");
        sceneVariables[action.VariableId] = ResolveSceneVariable(action, sceneVariables.GetValueOrDefault(action.VariableId));
        version++; return true;
    }
}
