using Impact.Persistence.Contracts;
using Impact.Server.Persistence.Archive;
using Impact.Server.Persistence.ClientData;

namespace Impact.Server.Persistence;

public sealed record GuardianPeer(uint CharacterId, string Name, uint Bond);
public sealed record GuardianInvitation(uint CharacterId, string Name);
public sealed record GuardianRoster(IReadOnlyList<GuardianPeer> Peers)
{
    public IReadOnlyList<GuardianInvitation> Invitations { get; init; } = [];
}
public sealed record GuardianAction(long Peer, bool Invite, bool Accept, long NowUtcMs);
public sealed record GuardianCommit(long CharacterId, long Peer, bool Invitation, bool Accepted);

// Relations are not copied into either character profile. The original actor
// supplies the authenticated action; both relation endpoints share one Archive
// transaction and ordered member rows, including simultaneous first invitations.
public sealed class GuardianStore(BusinessDatabaseTarget target, ClientResourceCatalog resources)
{
    public GuardianRoster Read(long account, long character)
    {
        if (target.Archive is { } remote)
            return remote.Invoke<GuardianRoster>(ArchiveBusinessOperation.GuardianRead, new { }, account, character);
        using var db = BusinessDatabase.Open(target, readOnly: true); using var tx = db.BeginTransaction(deferred: true, readOnly: true);
        BusinessDatabase.RequireOwner(db, tx, account, character);
        using var command = db.CreateCommand(); command.Transaction = tx;
        command.CommandText = """
            SELECT c.id,c.name,g.bond FROM guardian_links g JOIN characters c
              ON c.id=CASE WHEN g.character_low=@character THEN g.character_high ELSE g.character_low END
            WHERE g.accepted AND (g.character_low=@character OR g.character_high=@character) ORDER BY c.id;
            """;
        command.Parameters.AddWithValue("@character", character); using var read = command.ExecuteReader();
        var rows = new List<GuardianPeer>();
        while (read.Read()) rows.Add(new(checked((uint)read.GetInt64(0)), read.GetString(1), checked((uint)read.GetInt64(2))));
        read.Close();
        using var pending = db.CreateCommand(); pending.Transaction = tx;
        pending.CommandText = """
            SELECT c.id,c.name FROM guardian_links g JOIN characters c ON c.id=g.inviter
            WHERE NOT g.accepted AND g.inviter<>@character AND g.expires_utc_ms>@now
              AND (g.character_low=@character OR g.character_high=@character)
            ORDER BY g.expires_utc_ms DESC,c.id LIMIT 1;
            """;
        pending.Parameters.AddWithValue("@character", character);
        pending.Parameters.AddWithValue("@now", DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        using var invitations = pending.ExecuteReader(); var offers = new List<GuardianInvitation>();
        while (invitations.Read()) offers.Add(new(checked((uint)invitations.GetInt64(0)), invitations.GetString(1)));
        invitations.Close(); tx.Commit(); return new(rows.AsReadOnly()) { Invitations = offers.AsReadOnly() };
    }

    public GuardianCommit Change(long account, long character, GuardianAction action)
    {
        if (target.Archive is { } remote)
            return remote.Invoke<GuardianCommit>(ArchiveBusinessOperation.GuardianChange, action, account, character);
        if (action.Peer <= 0 || action.Peer > uint.MaxValue || character == action.Peer || character > uint.MaxValue || action.NowUtcMs <= 0)
            throw new InvalidDataException("guardian-peer-invalid");
        var policy = new ClientGuardianCatalog(resources).Policy();
        using var db = BusinessDatabase.OpenForCharacter(target, character); using var tx = db.BeginTransaction();
        BusinessDatabase.RequireOwner(db, tx, account, character);
        var low = Math.Min(character, action.Peer); var high = Math.Max(character, action.Peer);
        using (var ensure = db.CreateCommand())
        {
            ensure.Transaction = tx; ensure.CommandText = """
                INSERT INTO guardian_members(character_id) SELECT id FROM characters WHERE id IN (@low,@high) ORDER BY id ON CONFLICT DO NOTHING;
                """;
            ensure.Parameters.AddWithValue("@low", low); ensure.Parameters.AddWithValue("@high", high); ensure.ExecuteNonQuery();
        }
        using (var serial = db.CreateCommand())
        {
            serial.Transaction = tx; serial.CommandText = "SELECT character_id FROM guardian_members WHERE character_id IN (@low,@high) ORDER BY character_id FOR UPDATE;";
            serial.Parameters.AddWithValue("@low", low); serial.Parameters.AddWithValue("@high", high);
            using var r = serial.ExecuteReader(); var count = 0; while (r.Read()) count++;
            if (count != 2) throw new InvalidDataException("guardian-peer-missing");
        }
        if (action.Invite || action.Accept)
        {
            using var levels = db.CreateCommand();
            levels.Transaction = tx; levels.CommandText = """
                SELECT COALESCE(profile_json->>'Level',profile_json->>'level')::integer FROM character_profile_snapshots
                  WHERE character_id IN (@low,@high);
                """;
            levels.Parameters.AddWithValue("@low", low); levels.Parameters.AddWithValue("@high", high);
            using var r = levels.ExecuteReader(); var count = 0;
            while (r.Read()) { count++; if (r.IsDBNull(0) || r.GetInt32(0) < policy.MinimumLevel) throw new InvalidDataException("guardian-level-required"); }
            if (count != 2) throw new InvalidDataException("guardian-profile-missing");
        }
        bool exists = false, accepted = false; long inviter = 0, expires = 0;
        using (var current = db.CreateCommand())
        {
            current.Transaction = tx; current.CommandText = "SELECT inviter,accepted,expires_utc_ms FROM guardian_links WHERE character_low=@low AND character_high=@high;";
            current.Parameters.AddWithValue("@low", low); current.Parameters.AddWithValue("@high", high);
            using var r = current.ExecuteReader(); if (r.Read()) { exists = true; inviter = r.GetInt64(0); accepted = r.GetBoolean(1); expires = r.GetInt64(2); }
        }
        if (accepted) { tx.Commit(); return new(character, action.Peer, false, true); }
        if (!action.Invite && (!exists || inviter != action.Peer || expires <= action.NowUtcMs))
            throw new InvalidDataException("guardian-invitation-missing-or-expired");
        if (action.Invite && exists && expires > action.NowUtcMs && inviter != character)
            throw new InvalidDataException("guardian-incoming-invitation-already-pending");
        if (action.Invite || action.Accept)
        {
            using var capacity = db.CreateCommand(); capacity.Transaction = tx;
            capacity.CommandText = """
                SELECT character_id,(SELECT count(*) FROM guardian_links WHERE accepted
                    AND (character_low=character_id OR character_high=character_id)) FROM guardian_members WHERE character_id IN (@low,@high);
                """;
            capacity.Parameters.AddWithValue("@low", low); capacity.Parameters.AddWithValue("@high", high);
            using var r = capacity.ExecuteReader();
            while (r.Read()) if (r.GetInt64(1) >= policy.BaseCapacity) throw new InvalidDataException("guardian-capacity-full");
        }
        using var save = db.CreateCommand(); save.Transaction = tx;
        save.CommandText = !action.Invite && !action.Accept
            ? "DELETE FROM guardian_links WHERE character_low=@low AND character_high=@high;"
            : """
                INSERT INTO guardian_links(character_low,character_high,inviter,accepted,expires_utc_ms,bond)
                VALUES(@low,@high,@inviter,@accepted,@expires,@bond)
                ON CONFLICT(character_low,character_high) DO UPDATE SET inviter=excluded.inviter,accepted=excluded.accepted,
                  expires_utc_ms=excluded.expires_utc_ms,bond=excluded.bond;
                """;
        save.Parameters.AddWithValue("@low", low); save.Parameters.AddWithValue("@high", high);
        save.Parameters.AddWithValue("@inviter", action.Invite ? character : action.Peer);
        save.Parameters.AddWithValue("@accepted", !action.Invite && action.Accept);
        save.Parameters.AddWithValue("@expires", action.Invite ? checked(action.NowUtcMs + 300000) : 0L);
        save.Parameters.AddWithValue("@bond", action.Invite ? 0L : policy.InitialBond);
        save.ExecuteNonQuery(); tx.Commit(); return new(character, action.Peer, action.Invite, !action.Invite && action.Accept);
    }
}
