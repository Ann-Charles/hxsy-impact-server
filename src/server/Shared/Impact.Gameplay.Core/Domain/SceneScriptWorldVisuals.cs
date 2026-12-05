namespace Impact.Server.Domain;

public abstract record SceneWorldVisualAction(uint PositionId, uint Token) : SceneEventAction(SceneEventCapabilities.WorldAction);
public sealed record SceneWorldVisualPlay(uint Position, uint Key, ScenePoint Location, float Height, uint EffectId, string ResourceKey)
    : SceneWorldVisualAction(Position, Key);
public sealed record SceneWorldVisualDelete(uint Position, uint Key) : SceneWorldVisualAction(Position, Key);
public sealed record SceneWorldVisualState(SceneWorldVisualPlay Source, TimeSpan ExpiresAt, long Revision);

public sealed partial class SharedSceneInstance
{
    private readonly Dictionary<uint, SceneWorldVisualState> scriptWorldVisuals = new();
    private long scriptWorldVisualRevision;

    private void ValidateScriptWorldVisual(SceneWorldVisualAction action)
    {
        if (action is SceneWorldVisualDelete) return;
        if (action is not SceneWorldVisualPlay play || play.Token == 0 || play.EffectId == 0
            || !float.IsFinite(play.Location.X) || !float.IsFinite(play.Location.Y) || !float.IsFinite(play.Height)
            || play.ResourceKey.Length is 0 or > 128) throw new InvalidDataException("Unqualified canonical world effect.");
        if (scriptWorldVisuals.TryGetValue(play.Token, out var existing) && existing.Source != play)
            throw new InvalidDataException("World visual token is already owned by another canonical position/effect.");
        var projected = scriptWorldVisuals.Keys.Concat(mapEventReleaseActions.Values.OfType<SceneWorldVisualPlay>().Select(value => value.Token))
            .Append(play.Token).Distinct().Take(2049).Count();
        if (projected > 2048) throw new IOException("Scene world visual awaits its bounded original source capacity.");
    }

    private bool ApplyScriptWorldVisual(SceneWorldVisualAction action)
    {
        if (mapEventReservations.TryGetValue((false, action.Token), out var owner) && owner != executingMapReservation)
            throw new IOException("Scene world visual awaits its original Map reservation.");
        ValidateScriptWorldVisual(action);
        if (action is SceneWorldVisualDelete)
        {
            if (scriptWorldVisuals.Remove(action.Token)) version++;
            return true; // Native deletion is idempotent by the original token.
        }
        var play = (SceneWorldVisualPlay)action;
        if (scriptWorldVisuals.TryGetValue(play.Token, out var existing))
        {
            if (existing.Source != play) throw new InvalidDataException("World visual token is already owned by another canonical position/effect.");
            return true; // Current native token creation does not restart an existing object.
        }
        // Current native S18972 world objects expire after600000ms. The scene
        // clock owns cleanup; neither a timer nor an actor surrogate is used.
        scriptWorldVisuals[play.Token] = new(play, elapsed + TimeSpan.FromMinutes(10), checked(++scriptWorldVisualRevision));
        version++; return true;
    }

    private void AdvanceScriptWorldVisuals()
    {
        foreach (var token in scriptWorldVisuals.Where(value => elapsed >= value.Value.ExpiresAt
            && !mapEventReservations.ContainsKey((false, value.Key))).Select(value => value.Key).ToArray())
        { scriptWorldVisuals.Remove(token); version++; }
    }
}
