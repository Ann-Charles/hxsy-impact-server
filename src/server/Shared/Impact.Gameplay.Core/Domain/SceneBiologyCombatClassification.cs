namespace Impact.Server.Domain;

// Current Impact C_Biology original7 -> native int32 template category is
// already mapped by ClientSceneCatalog. These category predicates are a V15
// business candidate, not a new current protocol or formula confirmation.
public sealed record SceneBiologyCombatClassification(ushort TemplateCategory)
{
    public bool IsBoss => TemplateCategory is 4 or 11;
    public bool IsElite => TemplateCategory is 3 or 10;
    public string Category => IsBoss ? "boss" : IsElite ? "elite" : "ordinary";
    public string Evidence => "Impact .58 original7 mapped template category; V15 ZoneServer 363784bd "
        + "CMonsterTemplate.IsBoss 93E210 categories4/11, IsElite 93E230 categories3/10; candidate predicates";

    public static SceneBiologyCombatClassification? Create(SceneBiologyDefinition definition)
        => LocalSceneInteraction.FromDefinition(definition).Type == 5
            && definition.TemplateCategory is >= 0 and <= ushort.MaxValue
            ? new(checked((ushort)definition.TemplateCategory.Value)) : null;
}
