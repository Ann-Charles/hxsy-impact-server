using System.Runtime.CompilerServices;
using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

namespace Impact.Map.Runtime;

public sealed partial class MapRuntime
{
    private sealed record PreparedEidolon(EidolonSceneChange Change, EidolonSceneAppearance? Appearance, uint CooldownTenths);
    private readonly ConditionalWeakTable<ActionEntry, PreparedEidolon> preparedEidolons = new();
    private ClientEidolonCatalog? eidolonCatalog;

    private CandidateEffectSummonCommand? ProgressFollowerSource(Impact.Server.Domain.CharacterInitialProfile profile)
        => profile.EudemonStage == 0 ? (eidolonCatalog ??= new(gameplay?.Resources
            ?? throw new InvalidDataException("Map progression resources unavailable."))).GetPrefaceFollower() : null;

    private void InstallProgressFollower(ActorEntry actor, MapAssetView view)
    {
        if (actor.AssetView.Profile.EudemonStage == view.Profile.EudemonStage) return;
        actor.Scene.Definition.World.SynchronizeProgressFollower(actor.Lease, view.Profile.EudemonStage == 0,
            ProgressFollowerSource(view.Profile), RequireBusinessCapabilityAction(actor).Reservation);
    }

    private void ValidateEidolon(ActorEntry actor, MapAssetView view)
    {
        if (view.SceneChange?.Eidolon is not { } change) return;
        var action = RequireBusinessCapabilityAction(actor);
        var source = action.Business ?? throw new InvalidDataException("Eidolon requires its original Map source.");
        var body = new PacketReader(source.Plaintext);
        if (body.U16() != EidolonRequests.SpaceMessage) throw new InvalidDataException("Eidolon changed its native request.");
        var request = EidolonRequests.ParseSpace(body);
        if (actor.AssetView.RegisteredSkills?.ContainsKey(EidolonPackets.SummonSkill) != true)
            throw new InvalidDataException("Current actor has not registered the summon/recall skill.");
        if (request.TeamSlot != change.Slot || request.Operation != (change.Summon ? EidolonRequests.SummonOperation : EidolonRequests.RecallOperation)
            || change.Level == 0 || source.Facts.Eidolon != actor.Scene.Definition.World.ReadMapEidolon(actor.Lease))
            throw new InvalidDataException("Eidolon changed its fixed operation or original actor state.");
        var world = actor.Scene.Definition.World;
        if (world.EidolonParticipants(actor.Lease).Any(entity => !action.Reservation.Participants.Contains(entity)))
            throw new InvalidDataException("Eidolon replacement lacks its old pet reservation.");
        world.ValidateMapEidolon(actor.Lease, change);
        if (preparedEidolons.TryGetValue(action, out var previous))
        {
            if (previous.Change != change) throw new InvalidDataException("Prepared eidolon changed on replay.");
            return;
        }
        eidolonCatalog ??= new(gameplay?.Resources ?? throw new InvalidDataException("Map canonical eidolon resources unavailable."));
        var appearance = change.Summon ? eidolonCatalog.GetCombatAppearance(change.PartnerClientId, change.Level, change.Star) : null;
        if (appearance?.GreetingIssue is { } greetingIssue)
            log($"eidolon greeting unavailable: partner={change.PartnerClientId}, reason={greetingIssue}");
        preparedEidolons.Add(action, new(change, appearance, eidolonCatalog.GetSummonCooldownTenths()));
    }

    private void InstallEidolon(ActorEntry actor, MapAssetView view)
    {
        if (view.SceneChange?.Eidolon is not { } change) return;
        var action = RequireBusinessCapabilityAction(actor);
        if (!preparedEidolons.TryGetValue(action, out var prepared) || prepared.Change != change)
            throw new InvalidDataException("Eidolon installation lost its prepared source.");
        actor.Scene.Definition.InstallEidolon(actor.Lease, change, prepared.Appearance, prepared.CooldownTenths, action.Reservation);
        if (prepared.Appearance is { Combat: { Attributes: { TemplateAttributes: { } baseline } attributes } } appearance)
        {
            log($"Map Eidolon growth installed: character={actor.Seed.Owner.Key.CharacterId}; "
                + $"operation={action.Reservation.OperationId}; lease={actor.Lease.Token}; "
                + $"partner={change.PartnerClientId}; level={change.Level}; star={change.Star}; "
                + $"attack={baseline.FinalAttack}; critical={baseline.FinalCritical}; speed={baseline.FinalRecover}; "
                + $"maxHp={appearance.TemplateHp}; defence={baseline.FinalDefence}; dodge={attributes.DodgeRaw}. "
                + "Prepared baseline installed; joint finalization and native birth are separate receipts.");
        }
    }
}
