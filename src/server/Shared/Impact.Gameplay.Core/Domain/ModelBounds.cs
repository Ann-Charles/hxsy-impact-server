namespace Impact.Server.Domain;

// Current .58 BoundInfo loader keeps m/n biology models and r ride models in
// separate registries. A ride record is not a biology picture ID definition.
public enum ModelBoundsKind { Biology, Ride }

// Current layout: source columns 3..9 are seven floats at record+0..24.
// Radius is a V15 business candidate from source column 8 (NativeValues[5]);
// the current loader alone does not confirm its gameplay meaning.
public sealed record CandidateModelBoundsDefinition(uint PictureId, ModelBoundsKind Kind,
    string ClientKey, string ModelFile, IReadOnlyList<float> NativeValues, float CandidateRadius,
    int SourceRow, string SourceTable, string SourceVersion, string SourceSha256,
    string ResourceHash, IReadOnlyList<string> RawFields)
{
    public string Interpretation => "Current BoundInfo layout confirmed; column 8 radius is a V15 business candidate.";
}
