using Impact.Persistence.Contracts;

namespace Impact.Server.Persistence;

public sealed partial class CharacterAssetCoordinator
{
    internal ArchiveOwnerIdentity? CaptureArchiveOwner(long account,long character)
    {
        if(!entries.TryGetValue(character,out var e))return null;
        lock(Gate(e))
        {
            if(e.Account!=account || e.Retired)throw new CharacterAssetUnavailableException("Archive role ownership changed.");
            if(e.Epoch==0)return null;
            RequireAuthority(e);return new(e.Account,e.Character,e.Token,e.Epoch);
        }
    }
    // Called only within the common strict reservation after the saved prefix
    // was drained. This is a value, never a remote transaction capability.
    internal ArchiveBusinessBaseline? CaptureArchiveBaseline(long account, long character)
    {
        if (!entries.TryGetValue(character, out var e)) return null;
        lock (Gate(e))
        {
            if (e.Account != account || e.Retired) throw new CharacterAssetUnavailableException("Archive participant ownership changed.");
            if(!e.Loaded && e.Epoch==0) return null;
            RequireAuthority(e);
            if (!e.Paused || e.Sequence != e.Persisted || e.Saving is not null)
                throw new InvalidOperationException("Strict Archive mutation requires the drained role reservation.");
            return new(new(e.Account,e.Character,e.Token,e.Epoch),e.Version,e.Persisted);
        }
    }
}

public interface IAppliedCharacterAssetPersistence
{
    void Applied(CharacterAssetBatch batch, long version);
    void Loaded(long account,long character,CharacterAssetLoad value);
    void IdentifiersInstalled(long character, bool ground, IReadOnlyList<long> identifiers) { }
}
