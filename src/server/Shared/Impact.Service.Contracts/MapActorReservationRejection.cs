namespace Impact.Service.Contracts;

// Issued by the actual Map only after checking its admission gate and fencing
// this owner epoch against any late reservation. It is not a timeout inference.
public sealed record MapActorReservationRejection(ServiceInstanceIdentity Map, CharacterOwnerIdentity Owner,
    Guid OperationId, string FixedSeedHash)
{
    public void Validate(ServiceInstanceIdentity expectedMap, CharacterOwnerIdentity expectedOwner, Guid original, string seedHash)
    {
        Map.RequireKind(ServiceKind.Map); Owner.Validate(); ContractValue.Guid(OperationId); ContractValue.Sha256(FixedSeedHash);
        ContractValue.Require(Map == expectedMap && Owner == expectedOwner && OperationId == original && FixedSeedHash == seedHash,
            "Map reservation refusal changed its real authority, owner, original operation or seed.", ServiceContractError.IdentityConflict);
    }
}
