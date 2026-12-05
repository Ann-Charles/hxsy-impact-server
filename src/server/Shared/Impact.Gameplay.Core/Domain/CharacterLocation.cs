namespace Impact.Server.Domain;

// A location is a committed scene observation, never a requested movement destination.
// MapClientId retains the current client's original map key; SceneKey identifies its resource.
public sealed record CharacterLocation(ushort MapClientId, string SceneKey, long InstanceId,
    ScenePoint Position, long UpdatedUtcMs)
{
    public bool BelongsTo(uint mapClientId, SceneInstanceKey scene) =>
        MapClientId == mapClientId && string.Equals(SceneKey, scene.MapId, StringComparison.Ordinal)
        && InstanceId == scene.InstanceId;

    public void Validate()
    {
        if (MapClientId == 0 || string.IsNullOrWhiteSpace(SceneKey) || SceneKey.Length > 64
            || !string.Equals(SceneKey, SceneKey.Trim(), StringComparison.Ordinal)
            || InstanceId < 0 || UpdatedUtcMs < 0
            || !float.IsFinite(Position.X) || !float.IsFinite(Position.Y))
            throw new InvalidDataException("Character location must have a valid current map, scene, finite XY and timestamp.");
    }
}
