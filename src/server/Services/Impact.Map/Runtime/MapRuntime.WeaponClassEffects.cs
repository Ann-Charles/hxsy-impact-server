using System.Runtime.CompilerServices;
using Impact.Server.Domain;
using Impact.Server.Protocol;

namespace Impact.Map.Runtime;

public sealed partial class MapRuntime
{
    private sealed class PreparedWeaponClassEffects(MapGameWeaponClassReset facts, SceneMapPreparedEffects effects)
    {
        internal MapGameWeaponClassReset Facts { get; } = facts;
        internal SceneMapPreparedEffects Effects { get; } = effects;
        internal string? InstallationHash;
        internal bool Installed;
    }
    private sealed class WeaponClassParticipantsChanged : Exception { }
    private readonly ConditionalWeakTable<SceneMapActionReservation, PreparedWeaponClassEffects> weaponClassEffects = new();

    private bool IsWeaponClassReset(byte[] plaintext)
    {
        if (plaintext.Length < 2 || new PacketReader(plaintext).U16() != ItemUseRequests.NormalMessage) return false;
        var request = ItemUseRequests.ParseNormal(new PacketReader(plaintext.AsSpan(2).ToArray()));
        return gameplay!.ItemUse.LookupWeaponClassReset(request.TemplateId).Definition is not null;
    }

    private MapGameBusinessFacts CaptureWeaponClassEffects(ActorEntry actor, MapGameBusinessFacts facts,
        byte[] plaintext, SceneMapActionReservation reservation)
    {
        if (!IsWeaponClassReset(plaintext)) return facts;
        var world = actor.Scene.Definition.World;
        if (world.WeaponClassChangeEffectParticipants(actor.Lease).Any(p => !reservation.Participants.Contains(p)))
            throw new WeaponClassParticipantsChanged();
        if (weaponClassEffects.TryGetValue(reservation, out var previous)) return facts with { WeaponClassReset = previous.Facts };
        var profile = actor.AssetView.Profile;
        var effects = world.PrepareMapWeaponClassEffects(reservation, profile.ClassMask | profile.SecondaryClassMask, profile.ClassMask);
        var trace = effects.Result.Transitions.Select(t => new MapSelfItemTransition(t.Owner, t.Change.Kind,
            Instance(t.Change.Before), t.Change.After is { } after ? Instance(after) : null)).ToArray();
        var fixedValue = new MapGameWeaponClassReset(reservation.OperationId, profile.ClassMask, profile.SecondaryClassMask,
            profile.ClassMask, 0, ValueHash(trace));
        weaponClassEffects.Add(reservation, new(fixedValue, effects));
        return facts with { WeaponClassReset = fixedValue };
    }

    private void ValidateWeaponClassEffects(ActorEntry actor, MapAssetView view)
    {
        var before = actor.AssetView.Profile; var after = view.Profile;
        if (view.SceneChange?.WeaponClassReset is not { } installation)
        {
            if (before.ClassMask != after.ClassMask || before.SecondaryClassMask != 0 && before.SecondaryClassMask != after.SecondaryClassMask)
                throw new InvalidDataException("Class removal requires its original prepared Map effect cleanup.");
            return;
        }
        var action = RequireBusinessCapabilityAction(actor);
        if (!weaponClassEffects.TryGetValue(action.Reservation, out var prepared)
            || installation != prepared.Facts || action.Business!.Facts.WeaponClassReset != prepared.Facts
            || before.ClassMask != installation.BeforeMainMask || before.SecondaryClassMask != installation.BeforeSecondaryMask
            || after.ClassMask != installation.AfterMainMask || after.SecondaryClassMask != installation.AfterSecondaryMask)
            throw new InvalidDataException("Weapon class change lost its exact original effect cut or class masks.");
        var hash = ValueHash(installation);
        if (prepared.InstallationHash is not null && prepared.InstallationHash != hash)
            throw new InvalidDataException("Weapon class cleanup changed on replay.");
        actor.Scene.Definition.World.ValidateMapEffectBatch(prepared.Effects);
        prepared.InstallationHash = hash;
    }

    private void InstallWeaponClassEffects(ActorEntry actor, MapAssetView view)
    {
        if (view.SceneChange?.WeaponClassReset is null) return;
        var action = RequireBusinessCapabilityAction(actor);
        if (!weaponClassEffects.TryGetValue(action.Reservation, out var prepared) || prepared.InstallationHash is null)
            throw new InvalidDataException("Weapon class cleanup has no actual prepared Map cut.");
        if (prepared.Installed) return;
        actor.Scene.Definition.World.InstallMapWeaponClassEffects(actor.Lease, prepared.Effects);
        prepared.Installed = true;
    }
}
