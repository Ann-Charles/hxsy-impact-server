using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Protocol;

namespace Impact.Server.Hosting;

public sealed partial class ZoneSession
{
    private async Task HandleCharacterAppearanceAsync(PacketReader reader, IGameConnection connection, CancellationToken ct)
    {
        bool committed = false;
        try
        {
            var selection = CharacterAppearancePackets.Read(reader);
            var assets = progress.DatabasePath.Assets;
            if (characterAppearance is null || assets is null || !CanChangeWeaponClass())
                throw new InvalidDataException("appearance-player-busy-or-unavailable");
            if (!sharedScene.TryCommitPlayerMemoryAssets(sceneLease, (actor, acceptScene) =>
            {
                if (!actor.IsAlive || !CanChangeWeaponClass()) throw new InvalidDataException("appearance-player-busy");
                return assets.Mutate(character.AccountId, character.Id,
                    context => characterAppearance.Plan(context, character.Id, selection),
                    publishMemory: appearance =>
                    {
                        character = character with { Appearance = appearance.ToBytes() };
                        committed = true;
                    }, commitMemory: acceptScene);
            }, out var accepted))
                throw new CharacterAssetUnavailableException("appearance-scene-owner-unavailable");
            // No-op proposals also return the current owner appearance without creating a save batch.
            character = character with { Appearance = accepted.ToBytes() };
            committed = true;
            // No dedicated success ACK is present in this client path. Its own confirmation
            // closes the preview; S38006 updates the existing actor and equipment panel.
            await connection.SendAsync(CharacterAppearancePackets.State(sceneLease.ActorId, accepted), ct);
            Log($"character appearance admitted: request=13726, body={accepted.BodyType}, face={accepted.Face}, hair={accepted.Hair}, hair_color={accepted.HairColor}, skin_color={accepted.SkinColor}, eye_color={accepted.EyeColor}; common background save pending");
        }
        catch (Exception error) when (!committed && error is InvalidDataException or CharacterAssetUnavailableException)
        {
            Log($"character appearance rejected: request=13726, reason={error.Message}");
            await connection.SendAsync(RequestFailurePackets.Failure(CharacterAppearancePackets.Request), ct);
            var current = progress.DatabasePath.Assets?.TryRead(character.AccountId, character.Id, out var memory) == true
                ? memory!.Appearance : null;
            await connection.SendAsync(CharacterAppearancePackets.State(sceneLease.ActorId,
                current ?? CharacterAppearance.Read(character.Appearance)), ct);
            await connection.SendAsync(ChannelTextPackets.Literal(error.Message == "appearance-remove-weapon-and-body-equipment"
                ? "请先卸下武器和身体装备，再使用造型更换。" : "造型更换未完成，已恢复当前外观。"), ct);
        }
    }
}
