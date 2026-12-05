using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Domain.Quests;
using Impact.Server.Persistence.ClientData;

namespace Impact.Server.Persistence;

public sealed partial class QuestStarterEffects
{
    private void RegisterEidolonRewards(QuestTransactionalEffects effects)
    {
        var partners = new ClientEidolonCatalog(resources);
        void Register(string kind, Func<QuestEffect, string?> validate,
            Func<CharacterInitialProfile, QuestEffect, CharacterInitialProfile> apply)
        {
            effects.Register(kind, validate, (db, tx, character, effect) =>
            {
                var before = ReadNode(db, tx, character).Deserialize<CharacterInitialProfile>()
                    ?? throw new InvalidDataException("Quest reward profile is absent.");
                var after = apply(before, effect);
                CharacterProfilePersistence.Patch(db, tx, character, new Dictionary<string, object?>
                {
                    [nameof(CharacterInitialProfile.PacketField176)] = after.PacketField176,
                    [nameof(CharacterInitialProfile.QuestEidolonRewards)] = after.QuestEidolonRewards,
                    [nameof(CharacterInitialProfile.QuestEidolonMinimumLevel)] = after.QuestEidolonMinimumLevel,
                    [nameof(CharacterInitialProfile.UtilityAbilities)] = after.UtilityAbilities
                });
            });
            effects.RegisterMemory(kind, (context, effect) => context.Profile = apply(context.Profile, effect));
        }
        Register(QuestNativeEffects.EudemonStage, e => e.Arguments.Count == 2
            && e.Arguments[0] is "0" or "3" or "4" && ushort.TryParse(e.Arguments[1], out var level) && level <= 100
            ? null : "Expected current stage 0/3/4 and minimum partner level 0..100.",
            (p, e) => p with { PacketField176 = ushort.Parse(e.Arguments[0]),
                QuestEidolonMinimumLevel = Math.Max(p.QuestEidolonMinimumLevel, ushort.Parse(e.Arguments[1])) });
        // Current RewardAddElf's original operand is resolved against C_Partner.
        // Direct grant and free-slot seeding are explicit local business policy;
        // no legacy random selection or sample-specific partner substitution.
        Register(QuestNativeEffects.AddEidolon, e => e.Arguments.Count == 1
            && uint.TryParse(e.Arguments[0], out var partner) && partners.GetEidolon(partner) is not null
            ? null : "RewardAddElf requires one unique current C_Partner key.",
            (p, e) => p with { QuestEidolonRewards = Array.AsReadOnly(p.QuestEidolonRewards
                .Append(uint.Parse(e.Arguments[0])).Distinct().Order().ToArray()) });
        Register(QuestNativeEffects.LearnSkill, e => e.Arguments.Count == 1
            && ushort.TryParse(e.Arguments[0], out var skill) && skills.Value.GetQuestAbility(skill) is not null
            ? null : "get_spell requires a current learnable utility/common skill.",
            (p, e) => p with { UtilityAbilities = Array.AsReadOnly(p.UtilityAbilities
                .Append(new InitialPlayerAbility(ushort.Parse(e.Arguments[0]), 1)).DistinctBy(a => a.SkillId).OrderBy(a => a.SkillId).ToArray()) });
    }
}
