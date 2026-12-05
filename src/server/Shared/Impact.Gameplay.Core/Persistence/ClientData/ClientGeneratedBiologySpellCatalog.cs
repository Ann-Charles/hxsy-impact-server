using System.Collections.Concurrent;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

internal sealed class ClientGeneratedBiologySpellCatalog(ClientResourceCatalog resources)
{
    private readonly ClientTargetedSkillCatalog spells = new(resources);
    private readonly ClientSceneCatalog scenes = new(resources);
    private readonly Lazy<ClientMonsterSkillCatalog> actions = new(() => new(resources));
    private readonly ConcurrentDictionary<(ushort Skill, ushort Level), CurrentTargetedSkillDefinition> definitions = new();
    private readonly ConcurrentDictionary<(uint Biology, ushort Skill, ushort Level), SceneMonsterSkillAction> qualifiedActions = new();

    internal bool IsGeneratedKind(ushort skill)
        => resources.GetByClientId("C_Spell.ini", skill) is { Count: 1 } rows && rows[0].Fields.Length == 87
            && rows[0].Fields[28] == "6" && rows[0].Fields[33] is "" or "0";

    internal CurrentTargetedSkillDefinition GetDefinition(ushort skill, ushort level)
        => definitions.GetOrAdd((skill, level), key =>
        {
            if (resources.GetSourceInfo("C_Spell.ini") is not { ColumnCount: 87, Sha256: ClientSpellRootFieldEvidence.SourceSha256 }
                || level is < 1 or > 100)
                throw new InvalidDataException("generated-biology-spell-current-source-or-reference-unavailable");
            var spell = spells.GetForBiology(key.Skill, key.Level, out var reason)
                ?? throw new InvalidDataException($"generated-biology-spell/{key.Skill}/level{key.Level}: {reason}");
            CandidateGeneratedBiologySpellCapabilities.RequireDefinition(spell);
            return spell;
        });

    internal SceneMonsterSkillAction GetAction(uint biology, ushort skill, ushort level)
        => qualifiedActions.GetOrAdd((biology, skill, level), key =>
        {
            var spell = GetDefinition(key.Skill, key.Level);
            var source = scenes.GetBiologyDefinition(key.Biology);
            if (LocalSceneInteraction.FromDefinition(source).Type != 5)
                throw new InvalidDataException("generated-biology-spell-current-npc-template-unqualified");
            // This existing biology action reader already qualifies model/action
            // association and exact native hit/end metadata for centered damage.
            var action = actions.Value.GetOwnedAction(source, key.Skill, key.Level)
                ?? throw new InvalidDataException($"generated-biology-spell-model-action-unavailable/{key.Biology}/{key.Skill}");
            if (action.Definition.SpellSha256 != spell.SpellSha256 || action.Definition.FormulaSha256 != spell.FormulaSha256
                || !action.Definition.RawFields.SequenceEqual(spell.RawFields))
                throw new InvalidDataException("generated-biology-spell-action-source-identity-changed");
            return action;
        });
}
