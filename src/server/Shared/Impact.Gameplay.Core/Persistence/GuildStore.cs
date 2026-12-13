using System.Text;
using Impact.Persistence.Contracts;
using Impact.Server.Persistence.Archive;
using Impact.Server.Domain;
using System.Text.Json;

namespace Impact.Server.Persistence;

public sealed record GuildMember(uint Id, string Name, ushort Level, byte Rank);
public sealed record GuildSnapshot(uint Id, string Name, uint CreatedUtcSeconds, IReadOnlyList<GuildMember> Members)
{
    public GuildMetadata Metadata { get; init; } = new();
}
public sealed record GuildMetadata
{
    public string Notice { get; init; } = "";
    public string Info { get; init; } = "";
    public IReadOnlyList<string> RankTitles { get; init; } = Array.AsReadOnly(new[] { "会长", "会员" });
    public IReadOnlyList<uint> Privileges { get; init; } = Array.AsReadOnly(Enumerable.Repeat(1u,14).ToArray());
    public GuildMetadata Freeze()
    {
        if (Notice.Contains('\0') || Info.Contains('\0') || Encoding.UTF8.GetByteCount(Notice)>1024
            || Encoding.UTF8.GetByteCount(Info)>1024 || RankTitles.Count!=2 || Privileges.Count!=14
            || RankTitles.Any(s=>string.IsNullOrWhiteSpace(s)||s.Contains('\0')||Encoding.UTF8.GetByteCount(s)>64)
            || Privileges.Any(p=>(p&~415u)!=0 || (p&1)==0))
            throw new GuildOperationException(GuildError.InvalidUpdate);
        return this with {RankTitles=Array.AsReadOnly(RankTitles.ToArray()),Privileges=Array.AsReadOnly(Privileges.ToArray())};
    }
}
public sealed record GuildUpdate(byte Kind,uint Index,uint Value,string Text,string Extra,long NowUtcMs);
public sealed record GuildCreate(string Name, long NowUtcMs);
public sealed record GuildCreation(GuildSnapshot Guild, ulong Gold);
public enum GuildError { InvalidName, AlreadyMember, LevelRequired, InsufficientFunds, NameOrMembershipExists, NotMember, LeaderRequired, InvalidUpdate }
public sealed class GuildOperationException(GuildError error) : Exception("Guild operation rejected: " + error)
{
    public GuildError Error { get; } = error;
}

// Archive owns membership/name uniqueness and the same transaction as the fee.
public sealed class GuildStore(BusinessDatabaseTarget target)
{
    public GuildSnapshot Update(long account,long character,GuildUpdate request)
    {
        if(target.Archive is {} remote)
            return remote.Invoke<GuildSnapshot>(ArchiveBusinessOperation.GuildUpdate,request,account,character);
        if(request.Kind is not (10 or 14 or 27) || request.NowUtcMs<=0 || request.Extra.Length!=0
            || request.Kind==14 && (request.Index>=14 || request.Text.Length!=0 || (request.Value&~415u)!=0 || (request.Value&1)==0)
            || request.Kind!=14 && (request.Index!=0 || request.Value!=0))
            throw new GuildOperationException(GuildError.InvalidUpdate);
        using var db=BusinessDatabase.OpenForCharacter(target,character);using var tx=db.BeginTransaction();
        BusinessDatabase.RequireOwner(db,tx,account,character);
        using var gate=db.CreateCommand();gate.Transaction=tx;
        gate.CommandText="SELECT g.id,m.rank FROM social_guilds g JOIN social_guild_members m ON m.guild_id=g.id WHERE m.character_id=@character FOR UPDATE OF g;";
        gate.Parameters.AddWithValue("@character",character);
        long guildId;
        using(var row=gate.ExecuteReader())
        {
            if(!row.Read())throw new GuildOperationException(GuildError.NotMember);
            guildId=row.GetInt64(0);if(row.GetInt32(1)!=1)throw new GuildOperationException(GuildError.LeaderRequired);
        }
        var before=Load(db,tx,character)??throw new GuildOperationException(GuildError.NotMember);
        var metadata=before.Metadata;
        if(request.Kind==10)metadata=metadata with {Notice=request.Text};
        else if(request.Kind==27)metadata=metadata with {Info=request.Text};
        else
        {
            var privileges=metadata.Privileges.ToArray();privileges[request.Index]=request.Value;
            metadata=metadata with {Privileges=privileges};
        }
        metadata=metadata.Freeze();
        using var save=db.CreateCommand();save.Transaction=tx;
        save.CommandText="UPDATE social_guilds SET metadata_json=@metadata WHERE id=@id;";
        save.Parameters.AddWithValue("@id",guildId);save.Parameters.AddJson("@metadata",JsonSerializer.Serialize(metadata));
        if(save.ExecuteNonQuery()!=1)throw new InvalidDataException("guild-update-membership-changed");
        var result=before with {Metadata=metadata};tx.Commit();return result;
    }
    // Current TextIndex4992: level20 and ten gold. Local coin denomination:1000/gold.
    public const ushort MinimumLevel = 20;
    public const ulong CreationFee = 10000;
    public GuildSnapshot? Read(long account, long character)
    {
        if(target.Archive is {} remote)
            return remote.Invoke<GuildSnapshot?>(ArchiveBusinessOperation.GuildRead,new {},account,character);
        using var db = BusinessDatabase.Open(target,readOnly:true); using var tx = db.BeginTransaction(deferred:true,readOnly:true);
        BusinessDatabase.RequireOwner(db,tx,account,character);
        var value=Load(db,tx,character); tx.Commit(); return value;
    }
    public GuildCreation Create(long account,long character,GuildCreate request)
    {
        if(target.Archive is {} remote)
            return remote.Invoke<GuildCreation>(ArchiveBusinessOperation.GuildCreate,request,account,character);
        var name=request.Name.Trim().Normalize(NormalizationForm.FormKC);
        if(name.Length is <1 or >16 || Encoding.UTF8.GetByteCount(name)>48
            || name.Any(c=>char.IsControl(c)||"<>|{}".Contains(c)) || request.NowUtcMs<=0)
            throw new GuildOperationException(GuildError.InvalidName);
        try
        {
            using var db=BusinessDatabase.OpenForCharacter(target,character); using var tx=db.BeginTransaction();
            BusinessDatabase.RequireOwner(db,tx,account,character); tx.LockCharacter(character);
            if(Load(db,tx,character) is not null) throw new GuildOperationException(GuildError.AlreadyMember);
            var profile=CharacterProfilePersistence.Read(db,tx,character) ?? throw new InvalidDataException("guild-profile-missing");
            if(profile.Level<MinimumLevel) throw new GuildOperationException(GuildError.LevelRequired);
            var gold=CharacterCurrencyStore.Debit(db,tx,character,1,CreationFee);
            using var insert=db.CreateCommand(); insert.Transaction=tx;
            insert.CommandText="INSERT INTO social_guilds(name,name_key,created_utc_seconds) VALUES(@name,@key,@time) RETURNING id;";
            insert.Parameters.AddWithValue("@name",name); insert.Parameters.AddWithValue("@key",name.ToUpperInvariant());
            insert.Parameters.AddWithValue("@time",request.NowUtcMs/1000);
            var id=checked((uint)(long)insert.ExecuteScalar()!);
            using var member=db.CreateCommand(); member.Transaction=tx;
            member.CommandText="INSERT INTO social_guild_members(character_id,guild_id,rank) VALUES(@character,@guild,1);";
            member.Parameters.AddWithValue("@character",character); member.Parameters.AddWithValue("@guild",(long)id); member.ExecuteNonQuery();
            var guild=Load(db,tx,character) ?? throw new InvalidDataException("guild-created-membership-missing");
            tx.Commit(); return new(guild,gold);
        }
        catch(Npgsql.PostgresException error) when(error.SqlState==Npgsql.PostgresErrorCodes.UniqueViolation)
        { throw new GuildOperationException(GuildError.NameOrMembershipExists); }
        catch(InvalidDataException error) when(error.Message=="Insufficient currency balance.")
        { throw new GuildOperationException(GuildError.InsufficientFunds); }
    }
    private static GuildSnapshot? Load(BusinessConnection db,BusinessTransaction tx,long character)
    {
        using var command=db.CreateCommand(); command.Transaction=tx;
        command.CommandText="""
            SELECT g.id,g.name,g.created_utc_seconds,c.id,c.name,
              COALESCE(p.profile_json->>'Level',p.profile_json->>'level')::integer,m.rank,g.metadata_json::text
            FROM social_guild_members own JOIN social_guilds g ON g.id=own.guild_id
              JOIN social_guild_members m ON m.guild_id=g.id JOIN characters c ON c.id=m.character_id
              JOIN character_profile_snapshots p ON p.character_id=c.id
            WHERE own.character_id=@character ORDER BY m.rank,c.id;
            """;
        command.Parameters.AddWithValue("@character",character); using var r=command.ExecuteReader();
        uint id=0,created=0; string name=""; var members=new List<GuildMember>();GuildMetadata metadata=new();
        while(r.Read())
        {
            id=checked((uint)r.GetInt64(0)); name=r.GetString(1); created=checked((uint)r.GetInt64(2));
            members.Add(new(checked((uint)r.GetInt64(3)),r.GetString(4),checked((ushort)r.GetInt32(5)),checked((byte)r.GetInt32(6))));
            metadata=(JsonSerializer.Deserialize<GuildMetadata>(r.GetString(7))??throw new InvalidDataException("guild-metadata-missing")).Freeze();
        }
        return id==0?null:new(id,name,created,members.AsReadOnly()) {Metadata=metadata};
    }
}
