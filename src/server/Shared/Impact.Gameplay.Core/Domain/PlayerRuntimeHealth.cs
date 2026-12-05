namespace Impact.Server.Domain;

// Constructed from a leased scene actor while holding the scene transaction gate.
// A transient limit is never written over the durable equipment/level inputs.
public sealed record PlayerRuntimeHealth(uint CurrentHp, uint MaxHp, uint CommittedMaxHp, ushort Level)
{
    public static PlayerRuntimeHealth FromActor(SharedSceneActor actor)
    {
        if (actor.Kind != SceneActorKind.Player || actor.MaxHp == 0 || actor.CurrentHp > actor.MaxHp)
            throw new InvalidDataException("runtime-health-actor-unavailable");
        if (actor.Attributes?.Core is { PanelProfile.AttributeBuildPlan: not null } core && core.MaxHp != actor.MaxHp)
            throw new InvalidDataException("runtime-health-snapshot-limit-mismatch");
        return new(actor.CurrentHp, actor.MaxHp, actor.CommittedMaxHp ?? actor.MaxHp, actor.Level);
    }

    public CharacterInitialProfile Project(CharacterInitialProfile stored)
    {
        if (MaxHp == 0 || CurrentHp > MaxHp)
            throw new InvalidDataException("runtime-health-observation-invalid");
        if (stored.Level != Level || stored.MaxHp != CommittedMaxHp)
            throw new InvalidDataException("runtime-health-persisted-state-mismatch");
        return stored with { CurrentHp = CurrentHp, MaxHp = MaxHp };
    }
}
