using Impact.Map.Runtime;

namespace Impact.Server.Persistence;

// Cold-read evidence projected from existing completed scene journal rows.
// The row remains the durable source; this is not another completion ledger.
public readonly record struct CompletedSceneEventSource(uint MapId, uint RootEventId, long Steps);

// Packed values: a queued source has no compiled graph, cursor or per-root
// collections until it enters the bounded active window.
public readonly record struct CharacterSceneEventPending(Guid SourceId, uint MapId, uint EventId,
    long SourceSequence, long DueUtcMs)
{
    public void Validate()
    {
        if (SourceId == Guid.Empty || MapId == 0 || EventId == 0 || SourceSequence < 0 || DueUtcMs < 0)
            throw new InvalidDataException("Invalid compact character scene event source.");
    }
}

public sealed record CharacterSceneEventRetirementReceipt(Guid RetirementId, uint MapId,
    Impact.Server.Domain.ScenePlayerLease Owner, long LastSourceSequence, int SourceCount, string SourceHash, long CapturedUtcMs)
{
    public int QueuedSourceCount { get; init; }
    public string QueuedSourceHash { get; init; } = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Array.Empty<byte>())).ToLowerInvariant();
    public void Validate()
    {
        if (RetirementId == Guid.Empty || MapId == 0 || Owner.ActorId == 0 || Owner.Token == Guid.Empty
            || LastSourceSequence < 0 || SourceCount < 0 || SourceHash is not { Length: 64 }
            || !SourceHash.All(Uri.IsHexDigit) || CapturedUtcMs < 0)
            throw new InvalidDataException("Invalid fixed character scene retirement receipt.");
        if (QueuedSourceCount < 0 || QueuedSourceHash is not { Length: 64 } || !QueuedSourceHash.All(Uri.IsHexDigit))
            throw new InvalidDataException("Invalid retired compact scene queue evidence.");
    }
}

// Fixed graph position belongs to the same character asset batch as equipment,
// buffs and transfer outboxes. It never owns a separate save or execution lock.
public sealed record CharacterSceneEventAssetProgress(MapSceneEventOrigin Origin, MapSceneEventProgress Progress)
{
    public CharacterSceneEventAssetProgress Freeze()
    {
        if (Origin.RunId == Guid.Empty || !Enum.IsDefined(Origin.Kind) || Origin.MapId == 0
            || Origin.RootEventId == 0 || Origin.DelaySeconds > 3600
            || Origin.Kind == MapSceneEventOriginKind.Quest && Origin.QuestKey is null
            || Origin.NativeGatewaySelection is { } selection && (Origin.Kind != MapSceneEventOriginKind.Runtime
                || selection.GatewayId == 0 || selection.SelectedNode == 0 || selection.ActivationKind != 0 || selection.RootBranch < 0)
            || Origin.OriginIdentity == Guid.Empty)
            throw new InvalidDataException("Invalid character scene graph origin.");
        MapSceneEventProgression.Validate(Progress);
        return this with { Progress = Progress with { Pending = Array.AsReadOnly(Progress.Pending.ToArray()) } };
    }

    public static bool SameOrigin(MapSceneEventOrigin left, MapSceneEventOrigin right)
        => OriginKey(left) == OriginKey(right);

    public static (MapSceneEventOriginKind Kind, QuestSceneEventKey? Quest, Guid Identity) OriginKey(MapSceneEventOrigin origin)
        => (origin.Kind, origin.Kind == MapSceneEventOriginKind.Quest ? origin.QuestKey : null, origin.OriginIdentity);
}
