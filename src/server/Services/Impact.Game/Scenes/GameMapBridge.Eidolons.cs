using System.Collections.Concurrent;
using Impact.Map.Runtime;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Protocol;
using Impact.Service.Contracts;

namespace Impact.Game;

internal sealed partial class GameMapBridge
{
    // One Archive read at owner admission; no request-time PG or 60s lease polling.
    // Owning/team mutation remains closed until its current native adapter exists.
    private readonly ConcurrentDictionary<CharacterOwnerIdentity, EidolonSnapshot> eidolonBaselines = new();
    private byte[][] QuestEidolonRewardFrames(CharacterOwnerIdentity owner, CharacterInitialProfile before, CharacterInitialProfile after)
    {
        if (before.QuestEidolonRewards.SequenceEqual(after.QuestEidolonRewards)
            && before.QuestEidolonMinimumLevel == after.QuestEidolonMinimumLevel) return [];
        if (!eidolonBaselines.TryGetValue(owner, out var baseline))
            throw new InvalidDataException("Quest Eidolon reward lost its original account baseline.");
        var prior = QuestEidolonRewards.Project(baseline, before);
        var next = QuestEidolonRewards.Project(baseline, after);
        var frames = new List<byte[]>();
        foreach (var team in next.Team)
        {
            var owned = next.Owned.Single(p => p.PartnerClientId == team.PartnerClientId);
            var old = prior.Owned.SingleOrDefault(p => p.PartnerClientId == team.PartnerClientId);
            if (!prior.Team.Contains(team)) frames.Add(EidolonPackets.AddTeamMember(team.Slot, team.PartnerClientId));
            if (!prior.Team.Contains(team) || old?.Level != owned.Level)
            {
                frames.Add(EidolonPackets.Level(team.Slot, owned.Level));
                frames.Add(EidolonPackets.Star(team.Slot, owned.Star));
                frames.AddRange(EidolonPackets.BaseAttributes(team.Slot, server.ReadEidolonBaseAttributes(owned)));
            }
        }
        return frames.ToArray();
    }
    // Account-scoped transient claims use the existing Game ingress turn. They
    // retain uncertain common roots and are never timed out into a second owner.
    private readonly Dictionary<(long Account, uint Partner), (CharacterOwnerIdentity Owner, Guid Root, Guid SummonRoot)> eidolonClaims = new();

    private CharacterAssetMutation<MapAssetView> PlanEidolon(CharacterAssetMutationContext context,
        MapGameBusinessRequest source)
    {
        var request = EidolonRequests.ParseSpace(Body(source));
        var owner = source.Binding.Owner;
        if (request.TeamSlot >= 4 || request.Operation is not (EidolonRequests.RecallOperation or EidolonRequests.SummonOperation))
            throw new InvalidDataException("Unsupported eidolon slot/operation.");
        if (!eidolonBaselines.TryGetValue(owner, out var baseline))
            throw new InvalidDataException("The original account eidolon baseline is unavailable.");
        baseline = ProjectEidolonBaseline(owner, context.State.Profile);
        var team = baseline.Team.SingleOrDefault(value => value.Slot == request.TeamSlot)
            ?? throw new InvalidDataException("The original eidolon team slot is empty.");
        var owned = baseline.Owned.SingleOrDefault(value => value.PartnerClientId == team.PartnerClientId)
            ?? throw new InvalidDataException("The team partner is not owned by this account.");
        var summon = request.Operation == EidolonRequests.SummonOperation;
        // Preserve earlier compatibility leases owned by a different live
        // session; modern Map actions themselves never create these PG leases.
        if (summon && baseline.Active.Any(value => value.PartnerClientId == team.PartnerClientId
            && value.ExpiresUtcMs > source.Facts.CapturedUtcMs && value.SessionId != source.Binding.Connection.ConnectionGeneration))
            throw new InvalidDataException("Eidolon is occupied by an earlier session.");
        if (summon)
        {
            if (source.Facts.CurrentHp == 0) throw new InvalidDataException("Dead actors cannot summon eidolons.");
            lock (ingress)
            {
                var key = (owner.Key.AccountId, team.PartnerClientId);
                if (eidolonClaims.TryGetValue(key, out var prior) && prior.Owner != owner)
                    throw new InvalidDataException("Another character of this account occupies the eidolon.");
                if (eidolonGrowthClaims.TryGetValue(key, out var growth) && growth.Owner != owner)
                    throw new InvalidDataException("Another character retains this partner's pending growth.");
                if (!eidolonClaims.ContainsKey(key)) eidolonClaims.Add(key, (owner, source.OperationId, Guid.Empty));
            }
        }
        var frames = new List<byte[]>();
        if (source.Facts.Eidolon is { } old && old.Slot != request.TeamSlot)
            frames.Add(EidolonPackets.Status(old.Slot, false));
        frames.Add(EidolonPackets.Status(request.TeamSlot, summon));
        frames.Add(EidolonPackets.State(summon, request.TeamSlot, source.Facts.EidolonComboCooldownTenths));
        // Current .63 SkillMainWnd (0x140C94CB0/0x140C96190) requires the active partner's
        // Kind4 combo skill to be registered in +3872 (S41655 skips popup/auto-hotbar for kind4)
        // to display "精通" and allow dragging; recalling zeros the value while S554 greys the icon.
        AddEidolonComboSkillFrames(frames, context.State.Profile,
            oldPartnerId: source.Facts.Eidolon?.PartnerClientId,
            nextPartnerId: summon ? owned.PartnerClientId : null);
        return NoBusinessChange(context, frames.ToArray()) with
        {
            Result = View(context.State) with
            {
                BusinessFrames = frames.ToArray(),
                SceneChange = new() { Eidolon = new(request.TeamSlot, owned.PartnerClientId, owned.Level, summon) { Star = owned.Star } }
            }
        };
    }

    private void CompleteEidolonClaim(MapGameBusinessRequest source, EidolonSceneChange change)
    {
        lock (ingress)
        {
            foreach (var key in eidolonClaims.Where(pair => pair.Value.Owner == source.Binding.Owner
                && (!change.Summon || pair.Key.Partner != change.PartnerClientId)).Select(pair => pair.Key).ToArray())
                eidolonClaims.Remove(key);
            if (change.Summon)
            {
                var key = (source.Binding.Owner.Key.AccountId, change.PartnerClientId);
                if (!eidolonClaims.TryGetValue(key, out var prior) || prior.Owner != source.Binding.Owner)
                    throw new InvalidDataException("Completed eidolon lost its original account claim.");
                eidolonClaims[key] = (prior.Owner, Guid.Empty, source.OperationId);
            }
        }
    }

    private CharacterAssetMutation<MapAssetView> AddEidolonRetirementFrames(
        CharacterAssetMutation<MapAssetView> planned, MapGameBusinessRequest source)
    {
        if (source.Facts.EidolonRetirements.Count == 0) return planned;
        if (source.Kind != MapGameBusinessSourceKind.RecoveryTick)
            throw new InvalidDataException("Eidolon retirement facts require their retained Map recovery source.");
        var frames = new List<byte[]>();
        foreach (var retired in source.Facts.EidolonRetirements)
        {
            if (retired.Owner.ActorId != source.Binding.Actor.ActorId || retired.Owner.Token != source.Binding.Actor.LeaseToken
                || retired.Eidolon.SummonOperationId == Guid.Empty || retired.Eidolon.Slot >= 4
                || retired.Eidolon.PartnerClientId == 0)
                throw new InvalidDataException("Eidolon retirement changed its original actor or summon root.");
            if (source.Facts.Eidolon is not { } current || current.Slot != retired.Eidolon.Slot)
                frames.Add(EidolonPackets.Status(retired.Eidolon.Slot, false));
        }
        if (source.Facts.Eidolon is null)
        {
            frames.Add(EidolonPackets.State(false, source.Facts.EidolonRetirements[0].Eidolon.Slot));
            foreach (var retired in source.Facts.EidolonRetirements)
                AddEidolonComboSkillFrames(frames, planned.Profile, oldPartnerId: retired.Eidolon.PartnerClientId, nextPartnerId: null);
        }
        return planned with { Result = planned.Result with { BusinessFrames = [.. planned.Result.BusinessFrames, .. frames] } };
    }

    private ushort[] ResolveEidolonComboSkills(CharacterInitialProfile profile, uint partnerClientId)
    {
        if (partnerClientId == 0 || server.MapSkills is not { } skills) return [];
        var result = new List<ushort>();
        foreach (var mask in new[] { profile.ClassMask, profile.SecondaryClassMask }.Where(m => m != 0).Distinct())
        {
            var binding = skills.EidolonCombos.GetBase(partnerClientId, mask, out _);
            if (binding is not null && !result.Contains(binding.SkillId))
                result.Add(binding.SkillId);
        }
        return result.ToArray();
    }

    private void AddEidolonComboSkillFrames(List<byte[]> frames, CharacterInitialProfile profile,
        uint? oldPartnerId, uint? nextPartnerId)
    {
        var nextSkills = nextPartnerId is { } nextId ? ResolveEidolonComboSkills(profile, nextId) : [];
        if (oldPartnerId is { } oldId)
        {
            var deactivated = ResolveEidolonComboSkills(profile, oldId)
                .Where(id => !nextSkills.Contains(id))
                .Select(id => new KeyValuePair<ushort, ushort>(id, 0)).ToArray();
            if (deactivated.Length != 0)
                frames.Add(PlayerSkillRegistrationPackets.UpdateRegisteredStates(deactivated));
        }
        foreach (var id in nextSkills)
            frames.Add(PlayerSkillRegistrationPackets.Register(id, 1));
    }

    private void CompleteEidolonRetirements(MapGameBusinessRequest source)
    {
        lock (ingress)
            foreach (var retired in source.Facts.EidolonRetirements)
            {
                var key = (source.Binding.Owner.Key.AccountId, retired.Eidolon.PartnerClientId);
                if (eidolonClaims.TryGetValue(key, out var claim) && claim.Owner == source.Binding.Owner
                    && claim.Root == Guid.Empty && claim.SummonRoot == retired.Eidolon.SummonOperationId)
                    eidolonClaims.Remove(key);
            }
    }

    private void AbortEidolonClaim(MapGameBusinessRequest source)
    {
        lock (ingress)
        {
            foreach (var key in eidolonClaims.Where(pair => pair.Value.Owner == source.Binding.Owner
                && pair.Value.Root == source.OperationId).Select(pair => pair.Key).ToArray()) eidolonClaims.Remove(key);
            foreach (var key in eidolonGrowthClaims.Where(pair => pair.Value.Owner == source.Binding.Owner
                && pair.Value.Pending == source.OperationId).Select(pair => pair.Key).ToArray()) eidolonGrowthClaims.Remove(key);
        }
    }

    private void ForgetEidolonOwner(CharacterOwnerIdentity owner)
    {
        eidolonBaselines.TryRemove(owner, out _);
        lock (ingress)
        {
            foreach (var key in eidolonClaims.Where(pair => pair.Value.Owner == owner).Select(pair => pair.Key).ToArray())
                eidolonClaims.Remove(key);
            foreach (var key in eidolonGrowthClaims.Where(pair => pair.Value.Owner == owner).Select(pair => pair.Key).ToArray())
                eidolonGrowthClaims.Remove(key);
            if (!eidolonBaselines.Keys.Any(p => p.Key.AccountId == owner.Key.AccountId))
                foreach (var key in eidolonGrowth.Keys.Where(p => p.Account == owner.Key.AccountId).ToArray()) eidolonGrowth.Remove(key);
        }
    }
}
