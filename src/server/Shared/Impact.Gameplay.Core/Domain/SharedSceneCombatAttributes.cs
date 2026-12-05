using System.Collections.Frozen;
using System.Collections.ObjectModel;

namespace Impact.Server.Domain;

public sealed record SceneCombatAttributeSnapshot(
    IReadOnlyDictionary<CombatEffectEntity, CandidateEffectAttributeSnapshot> Overrides,
    IReadOnlySet<CombatEffectEntity> Owners);

public sealed partial class SharedSceneInstance
{
    public bool TryReadCombatAttributeOverride(CombatEffectEntity owner, out CandidateEffectAttributeSnapshot? attribute)
    {
        lock (gate)
        {
            RequireNoHealthTransaction();
            UpdateActors();
            attribute = null;
            if (!TryControlOwner(owner, out _)) return false;
            attribute = combatEffectOwners.TryGetValue(owner, out var runtime)
                ? runtime.AttributeState(owner) : CandidateEffectAttributeSnapshot.Unknown;
            return true;
        }
    }

    // The runtime publishes attribute state in the same detached proposal as
    // effects and HP. Capture only committed values and exact incarnations.
    private SceneCombatAttributeSnapshot CurrentCombatAttributeSnapshot() => new(CurrentCombatAttributeOverrides(),
        actors.Values.Select(entry => new CombatEffectEntity(entry.Actor.ActorId, entry.Token ?? entry.Incarnation)).ToFrozenSet());

    private IReadOnlyDictionary<CombatEffectEntity, CandidateEffectAttributeSnapshot> CurrentCombatAttributeOverrides(
        IReadOnlySet<CombatEffectEntity>? selectedOwners = null)
    {
        var values = new Dictionary<CombatEffectEntity, CandidateEffectAttributeSnapshot>();
        IEnumerable<CombatEffectEntity> owners = selectedOwners is null ? combatEffectOwners.Keys : selectedOwners;
        foreach (var owner in owners)
        {
            if (mapBeforeAttributes.ContainsKey(owner)) continue;
            if (!TryControlOwner(owner, out _) || !combatEffectOwners.TryGetValue(owner, out var runtime)) continue;
            var attribute = runtime.AttributeState(owner);
            if (attribute.Qualified) values.Add(owner, attribute);
        }
        foreach (var (owner, attribute) in mapBeforeAttributes)
            if (attribute is not null && (selectedOwners is null || selectedOwners.Contains(owner))) values[owner] = attribute;
        return new ReadOnlyDictionary<CombatEffectEntity, CandidateEffectAttributeSnapshot>(values);
    }
}
