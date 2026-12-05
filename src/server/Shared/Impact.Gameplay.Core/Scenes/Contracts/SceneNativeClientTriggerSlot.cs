using Impact.Server.Domain;
using Impact.Service.Contracts;

namespace Impact.Map.Runtime;

// Frozen Map fact, never accepted from the client. Callback is canonical;
// Token is an opaque per-Zone-connection value and is never an event/root ID.
public sealed record MapSceneClientTriggerSource(Guid RegistrationId, MapRouteBinding Binding,
    MapSceneEventOrigin Origin, MapSceneEventCursor Dispatch, long BeforeStepSequence,
    uint CallbackEvent, ushort Token, Guid MovieOperationId, string MovieName)
{
    public SceneClientTriggerPending ToPending() => new(RegistrationId, Origin, Dispatch, BeforeStepSequence,
        CallbackEvent, Token, MovieOperationId, MovieName);
}

// Durable role-owned outbox. It carries no old actor/route authority: an
// authenticated Game admission explicitly binds this same source to its new
// Map incarnation and resends only the unfinished movie plus its registration.
public sealed record SceneClientTriggerPending(Guid RegistrationId, MapSceneEventOrigin Origin,
    MapSceneEventCursor Dispatch, long BeforeStepSequence, uint CallbackEvent, ushort Token,
    Guid MovieOperationId, string MovieName)
{
    public void Validate()
    {
        if (RegistrationId == Guid.Empty || Origin.RunId == Guid.Empty || Origin.OriginIdentity == Guid.Empty
            || Origin.MapId == 0 || Origin.RootEventId == 0 || BeforeStepSequence < 0
            || Dispatch.BranchAccepted != true || Dispatch.EventId == 0 || Dispatch.BranchIndex < 0 || Dispatch.ActionIndex < 0
            || CallbackEvent == 0 || Token == 0 || MovieOperationId == Guid.Empty || string.IsNullOrEmpty(MovieName)
            || MovieName.Length > 128 || MovieName.Contains('\0') || !MovieName.Contains("New", StringComparison.Ordinal))
            throw new InvalidDataException("Invalid durable native client-trigger outbox.");
    }
    public MapSceneClientTriggerSource Rebind(MapRouteBinding binding)
    {
        Validate();
        return new(RegistrationId, binding, Origin, Dispatch, BeforeStepSequence, CallbackEvent, Token, MovieOperationId, MovieName);
    }
}

// The native client has one slot. Reserve with the existing Map action and
// expose/consume only at its common settlement, including Abort/Unknown.
public sealed class SceneNativeClientTriggerSlot
{
    private sealed record Movie(Guid Operation, MapRouteBinding Binding, MapSceneEventOrigin Origin, string Name);
    private readonly object gate = new();
    private Movie? movie;
    private Movie? proposedMovie;
    private MapSceneClientTriggerSource? proposed;
    private MapSceneClientTriggerSource? active;
    private MapSceneClientTriggerSource? restoredSeed;
    private Guid? completion;
    private bool retired;

    public void Restore(MapRouteBinding binding, SceneClientTriggerPending pending)
    {
        lock (gate)
        {
            var rebound = pending.Rebind(binding);
            if (restoredSeed is { } original)
            {
                if (original != rebound) throw new InvalidDataException("Native movie admission replay changed its original durable source or route.");
                return; // Repeated authenticated Open cannot re-arm a consumed seed.
            }
            if (retired || proposed is not null || proposedMovie is not null || completion is not null
                || active is not null && active != rebound)
                throw new InvalidDataException("Native client-trigger restoration changed an existing original slot.");
            active = rebound; restoredSeed = rebound;
        }
    }

    public void ReserveMovie(Guid operation, MapRouteBinding binding, MapSceneEventOrigin origin, ScenePlayCutScene action)
    {
        lock (gate)
        {
            if (operation == Guid.Empty || retired || active is not null || proposed is not null
                || action.Type is 2 or 4 || !action.FileName.Contains("New", StringComparison.Ordinal))
                throw new InvalidDataException("Movie completion requires an available native mode1 NewCutScene slot.");
            var next = new Movie(operation, binding, origin, action.FileName);
            if (proposedMovie is not null && proposedMovie != next)
                throw new InvalidDataException("Another common source owns the native movie slot.");
            proposedMovie = next;
        }
    }

    public void SettleMovie(Guid operation, bool completed)
    {
        lock (gate)
        {
            if (proposedMovie?.Operation != operation) return;
            if (completed && !retired) movie = proposedMovie;
            proposedMovie = null;
        }
    }

    public MapSceneClientTriggerSource ReserveRegistration(Guid operation, MapRouteBinding binding,
        MapSceneEventStep step, SceneClientTriggerRegistration action, Func<ushort> allocateToken)
    {
        lock (gate)
        {
            if (proposed is { } replay && replay.RegistrationId == operation)
            {
                if (replay.Binding != binding || replay.Origin != step.Origin || replay.Dispatch != step.Dispatch
                    || replay.BeforeStepSequence != step.Before.StepSequence || replay.CallbackEvent != action.EventId)
                    throw new InvalidDataException("Client-trigger registration replay changed its original common source.");
                return replay;
            }
            if (retired || operation == Guid.Empty || active is not null || proposed is not null || proposedMovie is not null
                || action.Selector != 13 || action.SourceMode != 0 || action.EventId == 0
                || movie is null || movie.Binding != binding || movie.Origin != step.Origin)
                throw new InvalidDataException("Client-trigger registration lacks its committed same-root movie or a free native slot.");
            var token = allocateToken();
            if (token == 0) throw new InvalidDataException("Client-trigger allocator returned the native zero sentinel.");
            proposed = new(operation, binding, step.Origin, step.Dispatch, step.Before.StepSequence,
                action.EventId, token, movie.Operation, movie.Name);
            return proposed;
        }
    }

    public void SettleRegistration(Guid operation, bool completed)
    {
        lock (gate)
        {
            if (proposed?.RegistrationId != operation) return;
            if (completed && !retired) { active = proposed; movie = null; }
            proposed = null;
        }
    }

    public MapSceneClientTriggerSource? ReserveCompletion(Guid operation, MapRouteBinding binding, ushort token)
    {
        lock (gate)
        {
            if (retired || token == 0 || active is null || active.Binding != binding || active.Token != token) return null;
            if (completion is { } original && original != operation)
                throw new InvalidDataException("The native completion already has an unresolved original common root.");
            completion = operation; return active;
        }
    }

    public void SettleCompletion(Guid operation, bool completed)
    {
        lock (gate)
        {
            if (completion != operation) return;
            if (completed) active = null;
            completion = null;
        }
    }

    public void Retire()
    {
        lock (gate) { retired = true; active = null; proposed = null; movie = null; proposedMovie = null; completion = null; }
    }
}
