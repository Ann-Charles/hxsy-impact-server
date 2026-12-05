using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

// Canonical definition lookup and program cache. Decoding belongs to the
// command factory; execution and lifecycle belong to the shared Runtime.
public sealed class ClientCombatEffectProgramCatalog
{
    private readonly ClientCombatEffectCatalog definitions;
    private readonly ClientDefinitionCache<uint, CandidateCombatEffectProgramLookup> programs = new();
    public ClientEffectCommandFactory CommandFactory { get; }

    public ClientCombatEffectProgramCatalog(ClientCombatEffectCatalog definitions, CurrentSkillEffectCatalog predicates)
    {
        this.definitions = definitions ?? throw new ArgumentNullException(nameof(definitions));
        CommandFactory = new(definitions, predicates);
    }

    public CandidateCombatEffectProgramLookup Get(uint id) => programs.Get(id, Compile);
    // Capability selection may inspect a current source without compiling an
    // unrelated command/event owner or treating its gaps as another cast's.
    public CurrentCombatEffectLookup GetDefinition(uint id) => definitions.Get(id);
    private CandidateCombatEffectProgramLookup Compile(uint id)
    {
        var lookup = definitions.Get(id);
        return lookup.Definition is { } definition ? new(CommandFactory.Compile(definition), null) : new(null, lookup.Reason);
    }
}
