namespace Impact.Server.Domain;

public sealed record PlayerRevivePoint(ushort MapClientId, string SceneKey, uint NodeId,
    ScenePoint Position, string Provenance);
