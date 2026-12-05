using Impact.Server.Persistence.ClientData;

namespace Impact.Server.Hosting;

public sealed record PlayerTargetSkillServices(ClientTargetedSkillCatalog Definitions,
    ClientPlayerSkillTimingCatalog Timing, CurrentSkillEffectCatalog Effects,
    ClientSpellVariableCatalog Variables, ClientCurrentFuryCatalog Fury)
{
    public PlayerSkillProfessionHooks ProfessionHooks { get; init; } = new();
    // Explicit overrides retain their provenance; otherwise the current-source
    // Catalog supplies its separately labelled Parameter978 local candidate.
    public Impact.Server.Domain.CandidateDragonPuppetPolicy? DragonPuppetPolicy { get; init; }
    public ClientSummonSelectionCatalog SummonSelections { get; } = new(Variables.Resources);
}
