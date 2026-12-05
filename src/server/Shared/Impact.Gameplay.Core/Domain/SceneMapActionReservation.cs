namespace Impact.Server.Domain;

// An in-process Map capability retained by the joint-operation root. It owns
// real actor/effect reservations; it is never serialized or granted by a DTO.
public sealed class SceneMapActionReservation
{
    private readonly Func<Func<object?>, object?> execute;
    private readonly Action<bool> release;
    private bool installed, completed;
    private readonly List<Action<bool>> releaseResources = [];
    private int settledResources;
    public Guid OperationId { get; }
    public ScenePlayerLease Source { get; }
    public IReadOnlyList<CombatEffectEntity> Participants { get; }
    public SharedSceneActor BeforeSource { get; }
    public bool IsObservation { get; }
    internal SceneMapActionReservation(Guid operation, ScenePlayerLease source,
        IReadOnlyList<CombatEffectEntity> participants, SharedSceneActor beforeSource,
        Func<Func<object?>, object?> execute, Action<bool> release, bool isObservation = false)
    {
        OperationId = operation; Source = source; Participants = participants;
        BeforeSource = beforeSource; this.execute = execute; this.release = release; IsObservation = isObservation;
    }
    public T Inspect<T>(Func<T> inspect)
    {
        if (completed) throw new InvalidOperationException("Map action reservation is retired.");
        return (T)execute(() => inspect())!;
    }
    public T Install<T>(Func<T> install)
    {
        if (completed || installed) throw new InvalidOperationException("Map fixed action is closed or already installed.");
        // An unexpected exception may follow a native cut. Retain this root and
        // prohibit Abort instead of declaring that an installation did not run.
        installed = true;
        return (T)execute(() => install())!;
    }
    public void ConfirmCompletion()
    {
        if (completed) return;
        if (!installed) throw new InvalidOperationException("A Map completion requires its actual installation.");
        ReleaseResources(true); release(true); completed = true;
    }
    public void AbortBeforeCommit()
    {
        if (completed) return;
        if (installed) throw new InvalidOperationException("A Map installed/unknown action cannot be changed to Abort.");
        ReleaseResources(false); release(false); completed = true;
    }
    internal void RetainUntilRelease(Action dispose)
    {
        if (completed) throw new InvalidOperationException("Map action reservation is retired.");
        releaseResources.Add(_ => dispose());
    }
    internal void RetainUntilSettlement(Action<bool> settle)
    {
        if (completed) throw new InvalidOperationException("Map action reservation is retired.");
        releaseResources.Add(settle);
    }
    private void ReleaseResources(bool completed)
    {
        // A later resource may fail after an earlier one really settled. A
        // replay retains the same decision and resumes its unfinished suffix;
        // it cannot consume a producer prefix or publish a generator twice.
        while (settledResources < releaseResources.Count)
        {
            releaseResources[settledResources](completed);
            settledResources++;
        }
        releaseResources.Clear(); settledResources = 0;
    }
}
