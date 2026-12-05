using Impact.Server.Persistence.ClientData;

namespace Impact.Server.Domain;

public sealed record KfmActionDefinition(int ActionId, string KfPath, int SequenceId,
    int SourceByteOffset, int SourceByteLength);

// This is a static KFM action registry input. Native runtime first registers
// placeholders, then loads the referenced KF sequence on demand. Presence here
// does not claim successful live loading or choose the manager's default family.
public sealed record ModelActionDefinition(ClientKfmResource Source, string RootName,
    IReadOnlyList<KfmActionDefinition> Actions, int ParsedByteCount)
{
    public KfmActionDefinition? FindAction(int actionId) => actionId > 0
        ? Actions.SingleOrDefault(action => action.ActionId == actionId) : null;

    public string Interpretation => "Current canonical KFM action IDs, KF references and sequence indices confirmed; explicit server action selection is a local candidate, and native live playback remains conditional.";
}
