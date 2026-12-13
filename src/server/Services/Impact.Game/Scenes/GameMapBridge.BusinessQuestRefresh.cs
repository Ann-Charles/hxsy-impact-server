using Impact.Map.Runtime;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Protocol;

namespace Impact.Game;

internal sealed partial class GameMapBridge
{
    private CharacterAssetMutation<MapAssetView> RefreshBusinessQuestGoals(CharacterAssetMutationContext context,
        CharacterAssetMutation<MapAssetView> planned, MapGameBusinessRequest source,
        out IReadOnlyDictionary<ushort, ushort> nextTemporarySkills)
    {
        var after = context.State with
        {
            Inventory = planned.Inventory, Profile = planned.Profile,
            Quests = planned.Quests ?? context.State.Quests,
            Recovery = planned.Recovery ?? context.State.Recovery,
            Appearance = planned.Appearance ?? context.State.Appearance
        };
        var frames = planned.Result.BusinessFrames.ToList();
        AddUniqueFrames(frames, MailboxStatePublisher.Prepare(context.State.Profile.Mailbox, planned.Profile.Mailbox,
            source.Facts.CapturedUtcMs, server.MapInventory.GetDefinition));
        var changed = planned.Changed;
        var observedEnchants = source.EventStep?.SelfBuff is { Preview: false, Diagnostic: null } newBuff
            ? newBuff.AfterEnchants : source.Facts.Enchants;
        if (server.MapQuestServices is { } services)
        {
            var enchants = source.EventStep?.SelfBuff is { Preview: false, Diagnostic: null } sceneBuff
                ? sceneBuff.AfterEnchants
                : planned.Result.SceneChange?.SelfItem is not null && source.Facts.SelfItem is { Preview: false, Diagnostic: null } actual
                    ? actual.AfterEnchants : source.Facts.Enchants;
            if (planned.Result.SceneChange?.RemoveEffects is { Count: > 0 } removals)
            {
                var removed = removals.ToHashSet();
                enchants = enchants with { Stacks = enchants.Stacks.Where(value => !removed.Contains(value.Key)).ToDictionary(),
                    TypeStacks = new Dictionary<uint, ushort>(), TypesComplete = false };
            }
            observedEnchants = enchants;
            var store = services.Create(new(source.Facts.FuryPercent, 0, 0, 0, 0, 0)).WithEnchantFacts(enchants);
            var refresh = store.PlanRefreshMemory(context with { State = after },
                source.Binding.Owner.Key.AccountId, source.Binding.Owner.Key.CharacterId);
            after = after with { Quests = refresh.Quests ?? after.Quests };
            changed |= refresh.Changed;
            if (refresh.Changed || !ReferenceEquals(context.State.Inventory, after.Inventory)
                || context.State.Profile.Level != after.Profile.Level
                || !ReferenceEquals(context.State.Quests, after.Quests))
            {
                AddUniqueFrames(frames, GameQuestBusiness.PrepareRefresh(context.State, refresh.Result.Snapshot));
                // These dependencies must be emitted after new quest rows,
                // even if the bag did not change during this operation.
                frames.AddRange(InventoryPackets.HeldItemQuantities(after.Inventory, server.MapInventory.GetDefinition,
                    refresh.Result.Snapshot.InventoryGoals.Where(g => g.Kind is 2 or 10).Select(g => g.ItemId).ToHashSet()));
            }
        }
        var earned = server.MapAchievements.RestoreEarned(after.Profile.Achievements,
            after.Quests.Progress.Values.Where(p => p.Status == Impact.Server.Domain.Quests.QuestStatus.Completed)
                .Select(p => p.MissionId), source.Facts.CapturedUtcMs);
        if (!ReferenceEquals(earned, after.Profile.Achievements))
        {
            var newAwards = earned.Completed.Where(a => !after.Profile.Achievements.Completed.Any(old => old.Id == a.Id)).ToArray();
            if (newAwards.Length != 0)
                AddUniqueFrames(frames, [AchievementPackets.State(new(newAwards, []), server.MapAchievements.Points(earned), acquired: true)]);
            AddUniqueFrames(frames, [AchievementPackets.Titles(earned)]);
            after = after with { Profile = after.Profile with { Achievements = earned } };
            planned = planned with { Profile = after.Profile }; changed = true;
        }
        var benefitProfile = server.MapBenefits.ObserveDay(after, source.Facts.CapturedUtcMs);
        if (benefitProfile != after.Profile)
        {
            after = after with { Profile = benefitProfile }; planned = planned with { Profile = benefitProfile }; changed = true;
        }
        var oldBenefits = NewbieBenefitPackets.Snapshot(server.MapBenefits, context.State);
        var newBenefits = NewbieBenefitPackets.Snapshot(server.MapBenefits, after);
        if (!oldBenefits[0].AsSpan().SequenceEqual(newBenefits[0]) || !oldBenefits[1].AsSpan().SequenceEqual(newBenefits[1]))
            AddUniqueFrames(frames, newBenefits);
        if (after.Profile.QuestTrackingSlots is { } tracking)
        {
            var reconciled = Impact.Server.Domain.Quests.QuestTracking.Project(tracking,
                after.Quests.Progress.Values.ToArray(), after.Profile.QuestDisabledMissions);
            if (!tracking.SequenceEqual(reconciled))
            {
                after = after with { Profile = after.Profile with { QuestTrackingSlots = reconciled } };
                planned = planned with { Profile = after.Profile };
                changed = true;
            }
        }
        var registered = businessSkills.GetValueOrDefault(source.Binding.Owner)
            ?? server.MapSkills?.GetLevelAbilities(context.State.Profile).ToDictionary(value => value.SkillId, value => (ushort)value.RawValue)
            ?? new Dictionary<ushort, ushort>();
        var next = planned.Result.RegisteredSkills?.ToDictionary() ?? registered.ToDictionary();
        var learningChanged = context.State.Profile.Level != after.Profile.Level
            || context.State.Profile.ClassMask != after.Profile.ClassMask
            || context.State.Profile.SecondaryClassMask != after.Profile.SecondaryClassMask
            || !context.State.Profile.UtilityAbilities.SequenceEqual(after.Profile.UtilityAbilities);
        if (planned.Result.RegisteredSkills is null && learningChanged && server.MapSkills is { } skills)
        {
            var abilities = skills.GetLevelAbilities(after.Profile, registered);
            var fresh = abilities.Where(value => !registered.TryGetValue(value.SkillId, out var raw) || raw == 0).ToArray();
            var updated = abilities.Where(value => registered.TryGetValue(value.SkillId, out var raw)
                && raw != 0 && raw != value.RawValue).ToArray();
            foreach (var ability in abilities) next[ability.SkillId] = ability.RawValue;
            AddUniqueFrames(frames, fresh.Select(value => PlayerSkillRegistrationPackets.Register(value.SkillId, value.RawValue)));
            if (updated.Length != 0) AddUniqueFrames(frames, [PlayerSkillRegistrationPackets.UpdateValues(updated)]);
        }
        if (server.MapSkills is { } skillCatalog && server.MapExpertServices is { } expertServices
            && (context.State.Profile.WeaponExpert != after.Profile.WeaponExpert || context.State.Profile.Level != after.Profile.Level
                || context.State.Profile.ClassMask != after.Profile.ClassMask
                || !context.State.Profile.AdventureRoadNodes.SequenceEqual(after.Profile.AdventureRoadNodes)))
        {
            var expert = GameWeaponExpertBusiness.PrepareSkills(skillCatalog, expertServices.Effects,
                context.State.Profile, after.Profile, next, after.Quests.Hotbars);
            next = expert.Skills.ToDictionary();
            AddUniqueFrames(frames, expert.Frames);
            AddUniqueFrames(frames, GameWeaponExpertBusiness.States(source.Binding.Actor.ActorId, after.Profile));
        }
        // This final value is frozen with the whole common proposal. It is only
        // adopted by Game/Map after both complete; no live skill registry changes here.
        nextTemporarySkills = ReadTemporarySkills(observedEnchants, next);
        var learnedSetReplaced = frames.Any(frame => frame.Length >= 2
            && BitConverter.ToUInt16(frame) == PlayerSkillRegistrationPackets.LearnedSetMessage);
        AddUniqueFrames(frames, PrepareTemporarySkillFrames(source.Binding.Owner, next, nextTemporarySkills, after.Quests.Hotbars,
            learnedSetReplaced));
        // If a weapon class changed or LearnedSet replaced +3872 while an Eidolon is summoned,
        // keep the active Eidolon's combo skill(s) synchronized on the client.
        if (source.Facts.Eidolon is { } activeEidolon && planned.Result.SceneChange?.Eidolon is null)
        {
            var weaponChanged = context.State.Profile.ClassMask != after.Profile.ClassMask
                || context.State.Profile.SecondaryClassMask != after.Profile.SecondaryClassMask;
            if (weaponChanged || frames.Any(frame => frame.Length >= 2
                && BitConverter.ToUInt16(frame) == PlayerSkillRegistrationPackets.LearnedSetMessage))
            {
                var nextCombo = ResolveEidolonComboSkills(after.Profile, activeEidolon.PartnerClientId);
                if (weaponChanged)
                {
                    var obsolete = ResolveEidolonComboSkills(context.State.Profile, activeEidolon.PartnerClientId)
                        .Where(id => !nextCombo.Contains(id))
                        .Select(id => new KeyValuePair<ushort, ushort>(id, 0)).ToArray();
                    if (obsolete.Length != 0) AddUniqueFrames(frames, [PlayerSkillRegistrationPackets.UpdateRegisteredStates(obsolete)]);
                }
                AddUniqueFrames(frames, nextCombo.Select(id => PlayerSkillRegistrationPackets.Register(id, 1)));
            }
        }
        var view = planned.Result with
        {
            AssetRevision = checked(context.State.LocalSequence + (changed ? 1 : 0)),
            BusinessFrames = frames.ToArray(), RegisteredSkills = next
        };
        // Durable HP is a cold restart baseline. Ordinary online requests only
        // change Map HP through their typed scene delta, never through saving
        // an incidental live observation in the role profile.
        var durable = planned.Profile with { CurrentHp = Math.Min(context.State.Profile.CurrentHp, planned.Profile.MaxHp) };
        return new GameSceneEventBusiness(server).RegisterPending(context,
            planned with { Profile = durable, Changed = changed, Quests = after.Quests, Result = view }, source);
    }

    private static void AddUniqueFrames(List<byte[]> target, IEnumerable<byte[]> frames)
    {
        foreach (var frame in frames)
            if (!target.Any(existing => existing.AsSpan().SequenceEqual(frame))) target.Add(frame.ToArray());
    }
}
