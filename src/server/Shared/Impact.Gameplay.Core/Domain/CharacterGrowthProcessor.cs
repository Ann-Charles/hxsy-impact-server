namespace Impact.Server.Domain;

// Every experience source delegates level thresholds, permanent growth and the
// level-up health policy here. Reward producers do not own these decisions.
internal static class CharacterGrowthProcessor
{
    internal static (CharacterInitialProfile Durable, CharacterInitialProfile Live, CharacterExperienceAdvance Advance) Process(
        CharacterInitialProfile before, ulong experience, Func<ushort, ulong> threshold,
        Func<CharacterInitialProfile, CharacterInitialProfile> initializeStatPoints,
        Func<CharacterInitialProfile, CharacterInitialProfile> initializeAdventureRoad,
        Func<CharacterInitialProfile, CharacterInitialProfile> projectPermanent,
        Func<CharacterInitialProfile, CharacterInitialProfile>? projectActive, bool runtimeDetached,
        bool forcePermanentProjection = false)
    {
        var advance = CharacterExperiencePolicy.Advance(before.Level, before.Experience, experience, threshold);
        var after = before with { Experience = advance.Experience };
        if (advance.LeveledUp)
            after = after with
            {
                Level = advance.Level, Provenance = PlayerEquipmentAttributeBaseline.LevelGrowthProfileProvenance,
                EquipmentAttributeBaseline = null
            };
        after = initializeStatPoints(after);
        if (advance.LeveledUp || projectActive is not null || forcePermanentProjection)
        {
            after = projectPermanent(initializeAdventureRoad(after));
            after = after with { CurrentHp = HealthAfterGrowth(before.CurrentHp, after.MaxHp, advance.LeveledUp, runtimeDetached) };
        }
        var live = projectActive?.Invoke(after) ?? after;
        live = live with { CurrentHp = HealthAfterGrowth(after.CurrentHp, live.MaxHp, advance.LeveledUp, runtimeDetached) };
        return (after, live, advance);
    }

    internal static uint HealthAfterGrowth(uint currentHp, uint maximumHp, bool leveledUp, bool runtimeDetached)
        => !runtimeDetached && leveledUp && currentHp != 0 ? maximumHp : Math.Min(currentHp, maximumHp);
}
