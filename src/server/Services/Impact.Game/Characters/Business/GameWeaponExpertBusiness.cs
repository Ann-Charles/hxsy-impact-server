using Impact.Map.Runtime;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

namespace Impact.Server.Hosting;

internal sealed class GameWeaponExpertBusiness(WeaponExpertServices services)
{
    internal static bool Handles(ushort message) => message is WeaponExpertPackets.ChangeRequest
        or WeaponExpertPackets.LearnRequest or WeaponExpertPackets.ResetRequest;
    internal CharacterAssetMutation<MapAssetView> Plan(ushort message, PacketReader reader,
        CharacterAssetMutationContext context, Character character, MapGameBusinessRequest source)
    {
        if (!source.Facts.CharacterProgressAllowed || source.Facts.InCombat || source.Facts.CurrentHp == 0)
            throw new InvalidDataException("weapon-expert-player-busy");
        short? branch = null; IReadOnlyDictionary<uint, short>? delta = null;
        if (message == WeaponExpertPackets.ChangeRequest) branch = WeaponExpertPackets.ReadBranch(reader);
        else if (message == WeaponExpertPackets.LearnRequest) delta = WeaponExpertPackets.ReadLearn(reader);
        else reader.End();
        var mutation = services.Store.PlanMemory(context, character, branch, delta,
            message == WeaponExpertPackets.ResetRequest, source.Facts.CapturedUtcMs, null);
        var result = mutation.Result;
        var frames = States(source.Binding.Actor.ActorId, result.Profile).ToList();
        if (result.GoldAfter is { } gold) frames.AddRange(CurrencyStatePublisher.PrepareBalance(1, gold));
        return GameEquipmentItemBusiness.MapMutation(context, mutation, frames.ToArray());
    }
    internal static byte[][] States(uint actor, CharacterInitialProfile profile) =>
        [WeaponExpertPackets.State(profile.WeaponExpert), WeaponExpertPackets.Budget(actor, profile.WeaponExpert.Budget(profile.ClassMask)),
            WeaponExpertPackets.Selection(actor, profile.WeaponExpert.SelectedBranch)];

    internal static (IReadOnlyDictionary<ushort, ushort> Skills, byte[][] Frames) PrepareSkills(
        ClientSkillCatalog skills, ClientWeaponExpertEffectCatalog effects, CharacterInitialProfile before,
        CharacterInitialProfile after, IReadOnlyDictionary<ushort, ushort> registered,
        IReadOnlyList<IReadOnlyList<ulong>>? hotbars = null)
    {
        var old = WithRoad(effects.Project(before, new PlayerAttributeFactory(1, PlayerAttributeMacroFactory.QualifiedDefinitions)),
            skills.ProjectAdventureRoadSkills(before));
        var desired = WithRoad(effects.Project(after, new PlayerAttributeFactory(1, PlayerAttributeMacroFactory.QualifiedDefinitions)),
            skills.ProjectAdventureRoadSkills(after));
        return PrepareSkills(skills, old, desired, after, registered, hotbars);
    }

    private static WeaponExpertEffectProjection WithRoad(WeaponExpertEffectProjection expert, AdventureRoadEffectProjection road)
    {
        var swaps = expert.SwappedSkills.ToDictionary();
        foreach (var (from, to) in road.SwappedSkills)
        {
            if (swaps.TryGetValue(from, out var existing) && existing != to)
                throw new InvalidDataException($"permanent-skill-swap-conflict/{from}");
            swaps[from] = to;
        }
        return expert with { GrantedSkills = expert.GrantedSkills.Concat(road.GrantedSkills).ToHashSet(), SwappedSkills = swaps };
    }

    internal static (IReadOnlyDictionary<ushort, ushort> Skills, byte[][] Frames) PrepareSkills(
        ClientSkillCatalog skills, WeaponExpertEffectProjection old, WeaponExpertEffectProjection desired,
        CharacterInitialProfile after, IReadOnlyDictionary<ushort, ushort> registered,
        IReadOnlyList<IReadOnlyList<ulong>>? hotbars = null)
    {
        var basis = skills.GetLevelAbilities(after, registered).ToDictionary(a => a.SkillId, a => (ushort)a.RawValue);
        var learning = new PlayerSkillLearningContext(after.Level, after.ClassMask, after.SecondaryClassMask, basis);
        var next = registered.ToDictionary(); var frames = new List<byte[]>(); var changed = new List<KeyValuePair<ushort, ushort>>();
        var replaced = desired.SwappedSkills.Values.ToHashSet();
        var removed = new HashSet<ushort>();
        var replaceLearnedSet = false;
        foreach (var original in old.SwappedSkills.Keys.Union(desired.SwappedSkills.Keys).Order())
        {
            var previous = old.SwappedSkills.GetValueOrDefault(original, original);
            var current = desired.SwappedSkills.GetValueOrDefault(original, original);
            var value = basis.GetValueOrDefault(original);
            if (skills.AssessLearning(original, learning).Status != PlayerSkillLearningStatus.KnownConditionsMet)
            {
                // Replacement inherits the base skill's learning gate. Do not
                // install a learned native key/hotbar entry with raw0, either.
                foreach (var id in new[] { original, previous, current }.Distinct())
                {
                    if (next.Remove(id)) replaceLearnedSet = true;
                }
                continue;
            }
            if (previous != current)
            {
                if (registered.GetValueOrDefault(previous) != 0 || value != 0)
                    frames.Add(PlayerSkillRegistrationPackets.Replace(previous, current, value));
                next.Remove(previous);
                removed.Add(previous);
            }
            else if (current != original && registered.GetValueOrDefault(original) != 0)
            {
                // A shared level/class refresh may have registered the base
                // again. The real replacement must be the final native edit.
                frames.Add(PlayerSkillRegistrationPackets.Replace(original, current, value));
                removed.Add(original);
            }
            else if (registered.GetValueOrDefault(current) != value)
                changed.Add(new(current, value));
            if (current != original) next.Remove(original);
            next[current] = value;
        }
        foreach (var id in old.GrantedSkills.Union(desired.GrantedSkills))
        {
            if (replaced.Contains(id)) continue;
            var value = desired.GrantedSkills.Contains(id) ? after.Level : basis.GetValueOrDefault(id);
            var previous = removed.Contains(id) ? (ushort)0 : registered.GetValueOrDefault(id);
            if (value == 0)
            {
                next.Remove(id);
                // Also clean a tombstone left by an older zero-only producer.
                if (registered.ContainsKey(id) && !removed.Contains(id)) replaceLearnedSet = true;
                continue;
            }
            if (previous == 0 && value != 0) frames.Add(PlayerSkillRegistrationPackets.Register(id, checked((byte)value)));
            else if (previous != value) changed.Add(new(id, value));
            next[id] = value;
        }
        foreach (var key in next.Where(pair => pair.Value == 0).Select(pair => pair.Key).ToArray()) next.Remove(key);
        replaceLearnedSet |= registered.Any(pair => pair.Value == 0 && !removed.Contains(pair.Key));
        if (changed.Count != 0) frames.Add(PlayerSkillRegistrationPackets.UpdateRegisteredStates(changed));
        if (replaceLearnedSet)
        {
            if (hotbars is null) throw new InvalidDataException("weapon-expert-withdrawal-hotbar-state-missing");
            // Snapshot first: subsequent real replacements still update native
            // shortcut references, and new/current levels are installed last.
            frames.Insert(0, PlayerSkillRegistrationPackets.LearnedSet(next, hotbars));
            var values = next.Where(pair => pair.Value != 0).OrderBy(pair => pair.Key).ToArray();
            if (values.Length != 0) frames.Add(PlayerSkillRegistrationPackets.UpdateRegisteredStates(values));
        }
        return (next, frames.ToArray());
    }
}
