using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Protocol;

namespace Impact.Server.Hosting;

public sealed partial class ZoneSession
{
    private IReadOnlySet<ushort> expertSkills = new HashSet<ushort>();
    private IReadOnlyDictionary<ushort, ushort> expertSwaps = new Dictionary<ushort, ushort>();

    private async Task SendWeaponExpertAsync(IGameConnection connection, CancellationToken ct)
    {
        if (weaponExpert is null) return;
        await SynchronizeWeaponExpertSkillsAsync(connection, ct);
        await connection.SendAsync(WeaponExpertPackets.State(profile.WeaponExpert), ct);
        await connection.SendAsync(WeaponExpertPackets.Budget(sceneLease.ActorId,
            profile.Level < weaponExpert.Catalog.OpeningLevel ? 0 : profile.WeaponExpert.Budget(profile.ClassMask)), ct);
        await connection.SendAsync(WeaponExpertPackets.Selection(sceneLease.ActorId,
            profile.Level < weaponExpert.Catalog.OpeningLevel ? (short)-1 : profile.WeaponExpert.SelectedBranch), ct);
    }

    private async Task SynchronizeWeaponExpertSkillsAsync(IGameConnection connection, CancellationToken ct)
    {
        if (weaponExpert is null || skillCatalog is null) return;
        var projection = weaponExpert.Effects.Project(profile, new PlayerAttributeFactory(sceneLease.ActorId,
            PlayerAttributeMacroFactory.QualifiedDefinitions));
        var bars = hotbarStore?.Get(character.AccountId, character.Id);
        var prepared = GameWeaponExpertBusiness.PrepareSkills(skillCatalog,
            new([], [], expertSkills, expertSwaps), projection, profile, registeredSkills,
            bars is { Count: 0 } ? CharacterQuestAssetState.Empty.Hotbars : bars);
        foreach (var packet in prepared.Frames) await connection.SendAsync(packet, ct);
        registeredSkills = prepared.Skills.ToDictionary();
        expertSkills = projection.GrantedSkills;
        expertSwaps = projection.SwappedSkills;
    }

    private async Task HandleWeaponExpertAsync(ushort message, PacketReader reader, IGameConnection connection, CancellationToken ct)
    {
        bool committed = false;
        try
        {
            short? branch = null; IReadOnlyDictionary<uint, short>? delta = null;
            if (message == WeaponExpertPackets.ChangeRequest) branch = WeaponExpertPackets.ReadBranch(reader);
            else if (message == WeaponExpertPackets.LearnRequest) delta = WeaponExpertPackets.ReadLearn(reader);
            else reader.End();
            if (weaponExpert is null || !CanChangeWeaponClass()) throw new InvalidDataException("weapon-expert-player-busy-or-unavailable");
            var transition = await CommitPlayerProgressCoreAsync((actor, fury) =>
            {
                if (!CanChangeWeaponClass()) throw new InvalidDataException("weapon-expert-player-busy");
                void Commit(WeaponExpertCommit proposed, Action save) { ValidatePlayerProgressProfile(proposed.Profile); save(); committed = true; }
                var active = FuryPercentages(fury);
                var result = branch is { } side ? weaponExpert.Store.Change(character, side, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), Commit, active)
                    : delta is not null ? weaponExpert.Store.Learn(character, delta, Commit, active)
                    : weaponExpert.Store.Reset(character, Commit, active);
                return new ScenePersistedHealth<WeaponExpertCommit>(result, Math.Min(actor.CurrentHp, result.Profile.MaxHp),
                    result.Profile.MaxHp, result.Profile with { CurrentHp = Math.Min(actor.CurrentHp, result.Profile.MaxHp) });
            }, async (result, token) =>
            {
                committed = true;
                if (result.Result.Changed) await PublishPlayerDerivedSnapshotAsync(connection, sceneLease.ActorId, profile, token);
                if (result.Result.GoldAfter is { } gold) await CurrencyStatePublisher.PublishBalanceAsync(connection, 1, gold, token);
                await SendWeaponExpertAsync(connection, token);
                if (result.Result.Changed) await PublishPassiveAttributeSnapshotAsync(connection, token);
                if (result.Before.CurrentHp != profile.CurrentHp && scene is not null) await scene.RefreshAsync(connection, token);
                Log($"weapon expert committed: request={message}, class={profile.ClassMask}, branch={profile.WeaponExpert.SelectedBranch}, changed={result.Result.Changed}");
            }, ct, memoryPlan: (source, fury, scope) =>
            {
                if (!CanChangeWeaponClass()) throw new InvalidDataException("weapon-expert-player-busy");
                var proposed = weaponExpert.Store.PlanMemory(source, character, branch, delta, branch is null && delta is null,
                    DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), FuryPercentages(fury));
                var live = proposed.Result.Profile;
                live = live with { CurrentHp = scope.ProjectCurrentHp(live) };
                return proposed.Project(result => new ScenePersistedHealth<WeaponExpertCommit>(
                    result with { Profile = live }, live.CurrentHp, live.MaxHp, live));
            });
            if (transition is null) throw new InvalidDataException("weapon-expert-scene-unavailable");
        }
        catch (Exception error) when (!committed && error is InvalidDataException or OverflowException)
        {
            Log($"weapon expert rejected: request={message}, reason={error.Message}");
            await connection.SendAsync(RequestFailurePackets.Failure(message), ct);
            await SendWeaponExpertAsync(connection, ct);
            await connection.SendAsync(ChannelTextPackets.Literal(error.Message == "Insufficient currency balance."
                ? "金币不足，无法重置武器专精。" : "武器专精操作未完成，点数和金币未消耗。"), ct);
        }
    }
}
