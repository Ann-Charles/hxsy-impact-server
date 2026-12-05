using Impact.Service.Contracts;

namespace Impact.Map.Runtime;

// Local-only publication metadata. No scope/delegate/runtime reference is
// serialized; the transport receives the frozen common proof value instead.
public interface IMapPublicationContext
{
    IDisposable BindInputPrefix(long inputPrefix);
    long CurrentInputPrefix { get; }
    IDisposable BindPublication(long inputPrefix, CommonCompletionProof completion);
    void EnqueueCommonResult(long inputPrefix, CommonCompletionProof completion, IReadOnlyList<byte[]> frames);
    IDisposable BindCommonCompletion(CommonCompletionProof completion);
}
