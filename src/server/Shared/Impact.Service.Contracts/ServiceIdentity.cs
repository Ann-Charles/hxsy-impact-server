using System.Text.Json.Serialization;

namespace Impact.Service.Contracts;

public enum ServiceKind { Gateway = 1, Login = 2, Game = 3, Map = 4, Archive = 5 }

// Deployment authorization is stable; InstanceId changes on process restart.
// Neither a PID/address nor construction of this value is authentication.
public readonly record struct ServiceInstanceIdentity
{
    public ServiceKind Kind { get; }
    public Guid DeploymentId { get; }
    public Guid InstanceId { get; }
    [JsonConstructor]
    public ServiceInstanceIdentity(ServiceKind kind, Guid deploymentId, Guid instanceId)
    {
        Kind = kind; DeploymentId = deploymentId; InstanceId = instanceId; Validate();
    }
    public void Validate()
    { ContractValue.Enum(Kind); ContractValue.Guid(DeploymentId); ContractValue.Guid(InstanceId); }
    public void RequireKind(ServiceKind kind)
    { Validate(); ContractValue.Require(Kind == kind, "The identity has a different service responsibility.", ServiceContractError.IdentityConflict); }
}

public readonly record struct TransportSessionIdentity
{
    public ServiceInstanceIdentity Source { get; }
    public ServiceInstanceIdentity Target { get; }
    public Guid SessionId { get; }
    [JsonConstructor]
    public TransportSessionIdentity(ServiceInstanceIdentity source, ServiceInstanceIdentity target, Guid sessionId)
    { Source = source; Target = target; SessionId = sessionId; Validate(); }
    public void Validate()
    {
        Source.Validate(); Target.Validate(); ContractValue.Guid(SessionId);
        ContractValue.Require(Source.InstanceId != Target.InstanceId, "A service transport must identify distinct actual process instances.");
    }
}

// Same positive account/character key as Runtime OwnerKey; no runtime reference.
public readonly record struct CharacterKey
{
    public long AccountId { get; }
    public long CharacterId { get; }
    [JsonConstructor]
    public CharacterKey(long accountId, long characterId)
    { AccountId = accountId; CharacterId = characterId; Validate(); }
    public void Validate() => ContractValue.Require(AccountId > 0 && CharacterId > 0, "A character key requires its account and character.");
}

public sealed record CharacterOwnerIdentity
{
    public CharacterKey Key { get; }
    public ServiceInstanceIdentity Authority { get; }
    public long Epoch { get; }
    public string Token { get; }
    public CharacterOwnerIdentity(CharacterKey key, ServiceInstanceIdentity authority, long epoch, string token)
    { Key = key; Authority = authority; Epoch = epoch; Token = token; Validate(); }
    public void Validate()
    { Key.Validate(); Authority.RequireKind(ServiceKind.Game); ContractValue.Require(Epoch > 0, "An acquired owner requires its actual epoch."); ContractValue.Identifier(Token); }
}

public readonly record struct SceneInstanceIdentity
{
    public string MapKey { get; }
    public long InstanceId { get; }
    public long Epoch { get; }
    public ServiceInstanceIdentity Authority { get; }
    [JsonConstructor]
    public SceneInstanceIdentity(string mapKey, long instanceId, long epoch, ServiceInstanceIdentity authority)
    { MapKey = mapKey; InstanceId = instanceId; Epoch = epoch; Authority = authority; Validate(); }
    public void Validate()
    {
        ContractValue.Text(MapKey, 256); Authority.RequireKind(ServiceKind.Map);
        ContractValue.Require(InstanceId >= 0 && Epoch > 0, "A scene requires its actual instance and fenced epoch; instance zero is the existing default map instance.");
    }
}

public readonly record struct SceneActorIdentity
{
    public SceneInstanceIdentity Scene { get; }
    public uint ActorId { get; }
    public Guid LeaseToken { get; }
    public Guid Incarnation { get; }
    [JsonConstructor]
    public SceneActorIdentity(SceneInstanceIdentity scene, uint actorId, Guid leaseToken, Guid incarnation)
    { Scene = scene; ActorId = actorId; LeaseToken = leaseToken; Incarnation = incarnation; Validate(); }
    public void Validate()
    { Scene.Validate(); ContractValue.Require(ActorId != 0, "An actor ID is required."); ContractValue.Guid(LeaseToken); ContractValue.Guid(Incarnation); }
}

public readonly record struct ConnectionGenerationIdentity
{
    public ServiceInstanceIdentity Gateway { get; }
    public long Generation { get; }
    [JsonConstructor]
    public ConnectionGenerationIdentity(ServiceInstanceIdentity gateway, long generation)
    { Gateway = gateway; Generation = generation; Validate(); }
    public void Validate()
    { Gateway.RequireKind(ServiceKind.Gateway); ContractValue.Require(Generation > 0, "A connection needs its actual positive generation."); }
}

public readonly record struct ReceivedInputIdentity
{
    public ConnectionGenerationIdentity Connection { get; }
    public long ReceiveSequence { get; }
    [JsonConstructor]
    public ReceivedInputIdentity(ConnectionGenerationIdentity connection, long receiveSequence)
    { Connection = connection; ReceiveSequence = receiveSequence; Validate(); }
    public void Validate()
    { Connection.Validate(); ContractValue.Require(ReceiveSequence > 0, "An input source needs its actual receive sequence."); }
}

public sealed record CharacterRouteBinding
{
    public CharacterOwnerIdentity Owner { get; }
    public SceneActorIdentity Actor { get; }
    public ConnectionGenerationIdentity Connection { get; }
    public long RouteGeneration { get; }
    public CharacterRouteBinding(CharacterOwnerIdentity owner, SceneActorIdentity actor,
        ConnectionGenerationIdentity connection, long routeGeneration)
    {
        ArgumentNullException.ThrowIfNull(owner); owner.Validate(); actor.Validate(); connection.Validate();
        ContractValue.Require(routeGeneration > 0, "A route must carry its actual acknowledged generation.");
        Owner = owner; Actor = actor; Connection = connection; RouteGeneration = routeGeneration;
    }
}
