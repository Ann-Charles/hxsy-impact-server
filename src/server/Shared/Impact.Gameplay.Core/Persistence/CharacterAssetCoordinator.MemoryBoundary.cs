namespace Impact.Server.Persistence;

public sealed partial class CharacterAssetCoordinator
{
    private static readonly AsyncLocal<bool> memoryBoundary = new();
    internal static bool MemoryOperation => memoryBoundary.Value;

    // Proposals and owner commits are synchronous memory work. They may read
    // canonical static catalogs, but must not hide business DB I/O or acquire
    // another role's mutable owner inside this role's gate.
    private static IDisposable EnterMemoryBoundary()
    {
        if (memoryBoundary.Value) throw new InvalidOperationException("An asset memory proposal cannot reenter another mutation.");
        memoryBoundary.Value = true;
        return new MemoryBoundaryScope();
    }
    private sealed class MemoryBoundaryScope : IDisposable
    {
        public void Dispose() => memoryBoundary.Value = false;
    }
}
