namespace Impact.Server.Domain;

public sealed record MotionTextKeyDefinition(float TimeSeconds, string Name, string ClientKey,
    int SourceRow, IReadOnlyList<string> RawFields);

// Current Motion.ini is the client's text-key cache, not a replacement KFM
// animation table. It supplies original key times; playback speed and server
// damage scheduling are separate policies.
public sealed record MotionTimelineDefinition(string ModelKey, int ActionId, int DeclaredKeyCount,
    string AnimationName, string InfoClientKey, int InfoSourceRow, IReadOnlyList<string> InfoRawFields,
    IReadOnlyList<MotionTextKeyDefinition> Keys, string SourceTable, string SourceVersion,
    int FormatVersion, string SourceSha256, string ResourceHash)
{
    public string Interpretation => "Current model/action text-key cache and float seconds confirmed; server attack timing is a V15 business candidate.";
}

public sealed record BiologyMotionDefinition(uint PictureId, string ModelClientKey, string ModelFile,
    string ModelKey, int SourceRow, IReadOnlyList<string> RawFields, string SourceTable,
    string SourceVersion, int FormatVersion, string SourceSha256, string ResourceHash,
    Impact.Server.Persistence.ClientData.ClientKfmResource? ModelResource = null)
{
    public bool StaticModelLinkConfirmed => ModelResource is not null;
    public string Interpretation => StaticModelLinkConfirmed
        ? "Current selected KFM original bytes resolve the actual NIF basename/Motion key; live action loading and dynamic family remain unqualified."
        : "Current selected picture and BiologyList KFM path confirmed; matching its filename stem to the native resolved animation path is a candidate link.";
}
