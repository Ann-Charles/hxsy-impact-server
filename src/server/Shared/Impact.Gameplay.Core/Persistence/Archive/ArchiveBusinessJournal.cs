using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Impact.Persistence.Contracts;

namespace Impact.Server.Persistence.Archive;

// A durable Game-side retry root. Arguments may contain account credentials or
// fixed random outcomes, so neither file contents nor diagnostics expose them.
public sealed class ArchiveBusinessJournal
{
    private const int MaximumEntries = 128;
    private const long MaximumRetainedBytes = 32L * 1024 * 1024;
    private const int HeaderBytes = 4 + 1 + 16 + 12 + 16 + 4;
    private static readonly byte[] Magic = Encoding.ASCII.GetBytes("IABJ");
    private static readonly byte[] KeyPurpose = Encoding.UTF8.GetBytes("impact/archive-business-journal/v1\0");
    private readonly string directory;
    private readonly byte[] key;
    private readonly object gate = new();
    private sealed class Entry(ArchiveBusinessCall call, long bytes, bool writing = false)
    {
        internal ArchiveBusinessCall Call = call;
        internal long Bytes = bytes;
        internal bool Writing = writing;
        internal bool Faulted;
    }
    private readonly Dictionary<Guid, Entry> retained = new();
    private long retainedBytes;

    public ArchiveBusinessJournal(string directory, ReadOnlyMemory<byte> serviceKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        if (serviceKey.Length < 32) throw new ArgumentException("Archive journal requires the configured service key.", nameof(serviceKey));
        this.directory = Path.GetFullPath(directory);
        var normalized = this.directory.Replace('\\', '/').TrimEnd('/');
        if (!normalized.EndsWith("/work/runtime", StringComparison.OrdinalIgnoreCase)
            && !normalized.Contains("/work/runtime/", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Archive journal files must remain under work/runtime.", nameof(directory));
        var material = new byte[KeyPurpose.Length + serviceKey.Length];
        KeyPurpose.CopyTo(material, 0); serviceKey.Span.CopyTo(material.AsSpan(KeyPurpose.Length));
        key = SHA256.HashData(material); CryptographicOperations.ZeroMemory(material);
        Directory.CreateDirectory(this.directory);
        Load();
    }

    public ArchiveBusinessCall? TryGet(ArchiveStoreKind store, long account, long character, ArchiveBusinessOperation operation)
    {
        lock (gate)
        {
            var slot = retained.Values.Where(v => v.Call.Store == store && v.Call.AccountId == account
                && v.Call.CharacterId == character).ToArray();
            if (slot.Length == 0) return null;
            if (slot.Length != 1 || slot[0].Call.Operation != operation)
                throw new CharacterAssetUnavailableException("An unresolved Archive operation owns this persistence scope; resolve it before another operation.");
            RequireReady(slot[0]); return slot[0].Call;
        }
    }

    public void Add(ArchiveBusinessCall call)
    {
        ValidateMetadata(call);
        var reservation = EstimateRetainedBytes(call);
        Entry entry;
        lock (gate)
        {
            if (retained.TryGetValue(call.OperationId, out var previous))
            {
                RequireSame(previous.Call, call); RequireReady(previous); return;
            }
            RequireFreeScope(call);
            if (retained.Count >= MaximumEntries)
                throw new CharacterAssetUnavailableException("Archive pending journal entry capacity is full; resolve retained operations first.");
            if (reservation > MaximumRetainedBytes - retainedBytes)
                throw new CharacterAssetUnavailableException("Archive pending journal byte capacity is full; resolve retained operations first.");
            entry = new(call, reservation, writing: true); retained.Add(call.OperationId, entry);
            retainedBytes += reservation;
        }
        try
        {
            ValidateHash(call);
            var bytes = WriteRecord(call, reservation, replace: false);
            lock (gate) { retainedBytes += bytes - entry.Bytes; entry.Bytes = bytes; entry.Writing = false; }
        }
        catch
        {
            // If rename outcome is uncertain, quarantine only this fixed root.
            var exists = File.Exists(FilePath(call.OperationId));
            lock (gate)
            {
                if (exists) { entry.Writing = false; entry.Faulted = true; }
                else { retained.Remove(call.OperationId); retainedBytes -= entry.Bytes; }
            }
            throw;
        }
    }

    public IReadOnlyList<ArchiveBusinessCall> GetForCharacter(ArchiveStoreKind store, long account, long character)
    {
        lock (gate)
        {
            var values = retained.Values.Where(v => v.Call.Store == store
                && (v.Call.AccountId == account && v.Call.CharacterId == character
                    || v.Call.Participants.Any(p => p.AccountId == account && p.CharacterId == character))).ToArray();
            foreach (var value in values) RequireReady(value);
            return values.Select(v => v.Call).ToArray();
        }
    }

    // Confirm mode is the durable local ResultAppliedAwaitingConfirm phase.
    // Control phase is outside the semantic operation hash and never downgrades.
    public void MarkApplied(ArchiveBusinessCall call)
    {
        ValidateMetadata(call);
        Entry entry; ArchiveBusinessCall applied;
        lock (gate)
        {
            if (!retained.TryGetValue(call.OperationId, out var previous))
                throw new InvalidDataException("Archive application marker requires its retained fixed operation.");
            RequireSame(previous.Call, call);
            RequireReady(previous);
            if (previous.Call.Mode == ArchiveBusinessCallMode.Confirm) return;
            entry = previous; entry.Writing = true;
            applied = previous.Call with { Mode = ArchiveBusinessCallMode.Confirm };
        }
        try
        {
            // Execute/Resolve/Confirm have identical encoded control lengths;
            // the reserved fixed payload is unchanged and already hash-validated.
            var bytes = WriteRecord(applied, entry.Bytes, replace: true);
            lock (gate)
            { retainedBytes += bytes - entry.Bytes; entry.Call = applied; entry.Bytes = bytes; entry.Writing = false; }
        }
        catch
        {
            lock (gate) { entry.Writing = false; entry.Faulted = true; }
            throw;
        }
    }

    private long WriteRecord(ArchiveBusinessCall call, long reservedBytes, bool replace)
    {
        var plaintext = ArchiveJson.Canonicalize(ArchiveJson.ToElement(call));
        try
        {
            var encoded = Encrypt(call.OperationId, plaintext);
            if (encoded.LongLength > reservedBytes)
                throw new InvalidDataException("Archive journal encoding exceeded its pre-reserved bounded payload.");
            var path = FilePath(call.OperationId); var temporary = path + ".tmp";
            try
            {
                using (var file = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None,
                    65536, FileOptions.WriteThrough))
                { file.Write(encoded); file.Flush(flushToDisk: true); }
                File.Move(temporary, path, overwrite: replace);
                return encoded.LongLength;
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }
        finally { CryptographicOperations.ZeroMemory(plaintext); }
    }

    public void Remove(ArchiveBusinessCall call)
    {
        ValidateMetadata(call);
        Entry entry;
        lock (gate)
        {
            if (!retained.TryGetValue(call.OperationId, out var previous)) return;
            RequireSame(previous.Call, call);
            RequireReady(previous); entry = previous; entry.Writing = true;
        }
        try
        {
            File.Delete(FilePath(call.OperationId));
            lock (gate) { retained.Remove(call.OperationId); retainedBytes -= entry.Bytes; }
        }
        catch
        {
            lock (gate) { entry.Writing = false; }
            throw;
        }
    }

    private void Load()
    {
        foreach (var path in Directory.EnumerateFiles(directory, "*.pending", SearchOption.TopDirectoryOnly))
        {
            if (retained.Count >= MaximumEntries) throw new InvalidDataException("Archive pending journal exceeds its entry budget.");
            if (!Guid.TryParseExact(Path.GetFileNameWithoutExtension(path), "N", out var id) || id == Guid.Empty)
                throw new InvalidDataException("Archive pending journal filename is invalid.");
            var info = new FileInfo(path);
            if (info.Length < HeaderBytes || info.Length > MaximumRetainedBytes - retainedBytes)
                throw new InvalidDataException("Archive pending journal exceeds its retained byte budget or is truncated.");
            var bytes = File.ReadAllBytes(path);
            var plaintext = Decrypt(id, bytes);
            try
            {
                var call = ArchiveJson.Deserialize<ArchiveBusinessCall>(ArchiveJson.Parse(plaintext));
                ValidateMetadata(call); ValidateHash(call);
                if (call.OperationId != id) throw new InvalidDataException("Archive journal filename and fixed operation identity differ.");
                RequireFreeScope(call);
                retained.Add(id, new(call, info.Length)); retainedBytes += info.Length;
            }
            finally { CryptographicOperations.ZeroMemory(plaintext); }
        }
    }

    private byte[] Encrypt(Guid id, byte[] plaintext)
    {
        if (plaintext.LongLength > MaximumRetainedBytes) throw new InvalidDataException("Archive journal request exceeds its payload limit.");
        var bytes = new byte[checked(HeaderBytes + plaintext.Length)];
        Magic.CopyTo(bytes, 0); bytes[4] = 1; id.TryWriteBytes(bytes.AsSpan(5, 16));
        var nonce = bytes.AsSpan(21, 12); RandomNumberGenerator.Fill(nonce);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(49, 4), plaintext.Length);
        using var aes = new AesGcm(key, 16);
        aes.Encrypt(nonce, plaintext, bytes.AsSpan(HeaderBytes), bytes.AsSpan(33, 16), bytes.AsSpan(0, 21));
        return bytes;
    }
    private byte[] Decrypt(Guid id, byte[] bytes)
    {
        if (!bytes.AsSpan(0, 4).SequenceEqual(Magic) || bytes[4] != 1 || new Guid(bytes.AsSpan(5, 16)) != id
            || System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(49, 4)) != bytes.Length - HeaderBytes)
            throw new InvalidDataException("Archive journal envelope identity or format differs.");
        var plaintext = new byte[bytes.Length - HeaderBytes];
        try
        {
            using var aes = new AesGcm(key, 16);
            aes.Decrypt(bytes.AsSpan(21, 12), bytes.AsSpan(HeaderBytes), bytes.AsSpan(33, 16), plaintext, bytes.AsSpan(0, 21));
            return plaintext;
        }
        catch (CryptographicException)
        {
            CryptographicOperations.ZeroMemory(plaintext);
            throw new InvalidDataException("Archive journal authentication failed; retain the original root for repair.");
        }
    }
    private static void ValidateMetadata(ArchiveBusinessCall call)
    {
        ArgumentNullException.ThrowIfNull(call);
        if (call.OperationId == Guid.Empty || !Enum.IsDefined(call.Store) || !Enum.IsDefined(call.Operation)
            || !Enum.IsDefined(call.Mode)
            || call.AccountId < 0 || call.CharacterId < 0 || call.Participants is null || call.Baselines is null
            || call.Participants.Length > 128 || call.Baselines.Length > 128
            || call.PayloadSchemaVersion != ArchiveProtocol.CurrentPayloadSchemaVersion)
            throw new InvalidDataException("Archive journal has invalid typed operation metadata.");
        ArchiveValidation.RequireSha256(call.CanonicalPayloadHash);
    }
    private static void ValidateHash(ArchiveBusinessCall call)
    {
        if (!StringComparer.Ordinal.Equals(ArchiveBusinessPolicy.Hash(call), call.CanonicalPayloadHash))
            throw new InvalidDataException("Archive journal canonical operation hash differs.");
    }
    private static void RequireReady(Entry entry)
    {
        if (entry.Writing || entry.Faulted)
            throw new CharacterAssetUnavailableException("This fixed Archive root is writing or requires journal recovery; unrelated scopes may continue.");
    }

    // Count a conservative encoded bound before allowing any full serialization.
    // Walks allocate only bounded individual strings/numeric lexemes, outside
    // the metadata gate. Canonical serializers retain their independent 32MiB cap.
    private static long EstimateRetainedBytes(ArchiveBusinessCall call)
    {
        ArchiveJson.ValidateValue(call.Arguments);
        long bytes = HeaderBytes + 4096L + (call.Participants.Length + call.Baselines.Length) * 2048L;
        Count(call.Arguments);
        foreach (var owner in call.Participants) bytes = checked(bytes + owner.OwnerToken.Length * 6L);
        foreach (var baseline in call.Baselines) bytes = checked(bytes + baseline.Owner.OwnerToken.Length * 6L);
        if (bytes > MaximumRetainedBytes) throw new CharacterAssetUnavailableException("Archive journal request exceeds the conservative bounded reservation.");
        return bytes;
        void Count(JsonElement value)
        {
            bytes = checked(bytes + 2);
            switch (value.ValueKind)
            {
                case JsonValueKind.Object:
                    foreach (var property in value.EnumerateObject())
                    { bytes = checked(bytes + property.Name.Length * 6L + 4); Count(property.Value); }
                    break;
                case JsonValueKind.Array:
                    foreach (var child in value.EnumerateArray()) { bytes++; Count(child); }
                    break;
                case JsonValueKind.String: bytes = checked(bytes + value.GetString()!.Length * 6L); break;
                case JsonValueKind.Number:
                    var raw = value.GetRawText(); bytes = checked(bytes + raw.Length + (raw.IndexOfAny(['e', 'E']) >= 0 ? 132 : 2)); break;
                case JsonValueKind.True or JsonValueKind.False or JsonValueKind.Null: bytes += 5; break;
            }
            if (bytes > MaximumRetainedBytes) throw new CharacterAssetUnavailableException("Archive journal request exceeds the conservative bounded reservation.");
        }
    }
    private static void RequireSame(ArchiveBusinessCall original, ArchiveBusinessCall supplied)
    {
        if (original.OperationId != supplied.OperationId || original.CanonicalPayloadHash != supplied.CanonicalPayloadHash)
            throw new InvalidDataException("Archive journal operation identity cannot change its retained fixed payload.");
    }
    private void RequireFreeScope(ArchiveBusinessCall call)
    {
        if (retained.Values.Any(v => v.Call.Store == call.Store && v.Call.AccountId == call.AccountId
                && v.Call.CharacterId == call.CharacterId
                || v.Call.Participants.Any(owner => call.Participants.Any(next => owner.CharacterId > 0
                    && owner.CharacterId == next.CharacterId && owner.AccountId == next.AccountId))))
            throw new CharacterAssetUnavailableException("An unresolved Archive operation already owns this scope; its fixed root cannot be overwritten.");
    }
    private string FilePath(Guid operationId) => Path.Combine(directory, operationId.ToString("N") + ".pending");
}
