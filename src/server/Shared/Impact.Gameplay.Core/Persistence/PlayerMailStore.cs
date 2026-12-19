using System.Text;
using Impact.Persistence.Contracts;
using Impact.Server.Domain;
using Impact.Server.Protocol;
using System.Text.Json;

namespace Impact.Server.Persistence;

public sealed record PlayerMailSend(string Recipient, string Subject, string Body, long NowUtcMs)
{
    public InventoryAddress? Source { get; init; }
    public InventoryItem? ExpectedAttachment { get; init; }
    public ulong Gold { get; init; }
    public bool Payment { get; init; }
}
public sealed record PlayerMailSent(long Id, string Recipient)
{
    public InventorySnapshot? Before { get; init; }
    public InventorySnapshot? After { get; init; }
    public ulong Gold { get; init; }
}
public sealed record PlayerMailClaim(IReadOnlyList<uint> Ids,bool Items,bool Gold,bool DeleteAfterClaim,long NowUtcMs,bool Return=false);
public sealed record PlayerMailClaimed(InventorySnapshot Before,InventorySnapshot After,
    IReadOnlyList<CharacterMail> Updated,IReadOnlyList<uint> Deleted,ulong Gold);
public enum PlayerMailError { InvalidText, RecipientMissing, QueueFullOrBusy, InvalidAttachment, BoundAttachment, TradeForbidden, MailForbidden, InvalidPayment, InsufficientGold, GoldLimit, ReturnUnavailable }
public sealed class PlayerMailOperationException(PlayerMailError error) : Exception("Player mail operation rejected: " + error)
{
    public PlayerMailError Error { get; } = error;
}

// Cross-character delivery is an Archive queue, never a write into another
// online Game owner's profile. Recipient import owns its normal strict fence.
public sealed class PlayerMailStore(BusinessDatabaseTarget target,Func<uint,ItemDefinition?>? items=null)
{
    public int Pending(long account, long character)
    {
        if (target.Archive is {} remote)
            return remote.Invoke<int>(ArchiveBusinessOperation.PlayerMailPending, new {}, account, character);
        using var db=BusinessDatabase.Open(target,readOnly:true);using var tx=db.BeginTransaction(deferred:true,readOnly:true);
        BusinessDatabase.RequireOwner(db,tx,account,character);
        using var query=db.CreateCommand();query.Transaction=tx;
        query.CommandText="SELECT count(*) FROM player_mail_queue WHERE recipient_id=@character;";
        query.Parameters.AddWithValue("@character",character);
        var count=checked((int)(long)query.ExecuteScalar()!);tx.Commit();return count;
    }

    public PlayerMailSent Send(long account,long character,PlayerMailSend request)
    {
        if(target.Archive is {} remote)
            return remote.Invoke<PlayerMailSent>(ArchiveBusinessOperation.PlayerMailSend,request,account,character);
        static bool Text(string value,int bytes) => !string.IsNullOrWhiteSpace(value)
            && !value.Contains('\0') && Encoding.UTF8.GetByteCount(value)<=bytes;
        if(!Text(request.Recipient,96)||!Text(request.Subject,256)||!Text(request.Body,4096)||request.NowUtcMs<=0)
            throw new PlayerMailOperationException(PlayerMailError.InvalidText);
        using var db=BusinessDatabase.OpenForCharacter(target,character);using var tx=db.BeginTransaction();
        BusinessDatabase.RequireOwner(db,tx,account,character);
        using var names=db.CreateCommand();names.Transaction=tx;
        names.CommandText="SELECT id,name FROM characters WHERE id=@sender OR name=@recipient;";
        names.Parameters.AddWithValue("@sender",character);names.Parameters.AddWithValue("@recipient",request.Recipient);
        long recipient=0;string senderName="",recipientName="";
        using(var rows=names.ExecuteReader())while(rows.Read())
        {
            var id=rows.GetInt64(0);var name=rows.GetString(1);
            if(id==character)senderName=name;
            if(name.Equals(request.Recipient,StringComparison.Ordinal)){recipient=id;recipientName=name;}
        }
        if(recipient==0)throw new PlayerMailOperationException(PlayerMailError.RecipientMissing);
        if(senderName.Length==0)throw new InvalidDataException("mailbox-player-sender-missing");
        tx.LockCharacter(character);
        var before=InventoryStore.ReadSnapshot(db,tx,character);var after=before;
        InventoryItem? attachment=null;
        if(request.Source is {} address)
        {
            var bag=before.Containers.SingleOrDefault(c=>c.Kind==InventoryContainerKind.Bag && c.GroupId==address.Group);
            var physical=bag is null?null:before.Items.SingleOrDefault(i=>i.ContainerId==bag.Id && i.Slot==address.Slot);
            if(address.Kind!=0 || physical is null || physical!=request.ExpectedAttachment || physical.CharacterId!=character)
                throw new PlayerMailOperationException(PlayerMailError.InvalidAttachment);
            var definition=items?.Invoke(physical.TemplateId)??throw new PlayerMailOperationException(PlayerMailError.InvalidAttachment);
            if((physical.BindFlags&0x10)!=0)throw new PlayerMailOperationException(PlayerMailError.BoundAttachment);
            if((physical.BindFlags&0xc0)!=0 || ItemLifetime.UseIssue(physical,definition,request.NowUtcMs) is not null)
                throw new PlayerMailOperationException(PlayerMailError.InvalidAttachment);
            if((definition.StaticFlags&8)!=0)throw new PlayerMailOperationException(PlayerMailError.TradeForbidden);
            if((definition.StaticFlags&0x10000)!=0)throw new PlayerMailOperationException(PlayerMailError.MailForbidden);
            InventoryConsumptionStore.ConsumeInstance(db,tx,character,physical,physical.Quantity);
            after=ItemUseStore.PlanItemConsumption(before,character,physical,physical.Quantity);
            attachment=physical with {InstanceId=0,CharacterId=recipient,ContainerId=0,Slot=0};
        }
        else if(request.ExpectedAttachment is not null)throw new PlayerMailOperationException(PlayerMailError.InvalidAttachment);
        if(request.Gold>int.MaxValue || request.Payment && (request.Gold==0 || attachment is null))
            throw new PlayerMailOperationException(PlayerMailError.InvalidPayment);
        var gold=CharacterCurrencyStore.Read(db,tx,character,1);
        if(!request.Payment && request.Gold>0)gold=Debit(db,tx,character,request.Gold);
        var idValue=Enqueue(db,tx,recipient,character,senderName,request.Subject,request.Body,attachment,request.Gold,request.Payment,true,request.NowUtcMs);
        tx.Commit();return new(idValue,recipientName) {Before=before,After=after,Gold=gold};
    }

    public int Import(long account,long character,long nowUtcMs)
    {
        if(target.Archive is {} remote)
            return remote.Invoke<int>(ArchiveBusinessOperation.PlayerMailImport,new {NowUtcMs=nowUtcMs},account,character);
        using var db=BusinessDatabase.OpenForCharacter(target,character);using var tx=db.BeginTransaction();
        BusinessDatabase.RequireOwner(db,tx,account,character);tx.LockCharacter(character);
        var profile=CharacterProfilePersistence.Read(db,tx,character)??throw new InvalidDataException("mailbox-player-profile-missing");
        var mailbox=profile.Mailbox;mailbox.RequireOwner(character);
        var policy=new MailboxPolicy();var free=Math.Max(0,policy.MaximumMessages-mailbox.Messages.Count);
        using var query=db.CreateCommand();query.Transaction=tx;
        query.CommandText="SELECT id,sender_id,sender_name,subject,body,created_utc_ms,attachment_json::text,gold,payment,returnable FROM player_mail_queue WHERE recipient_id=@character ORDER BY id LIMIT @free FOR UPDATE;";
        query.Parameters.AddWithValue("@character",character);query.Parameters.AddWithValue("@free",free);
        var imported=new List<long>();
        using(var rows=query.ExecuteReader())while(rows.Read())
        {
            var id=rows.GetInt64(0);
            var attachment=JsonSerializer.Deserialize<InventoryItem>(rows.GetString(6));
            mailbox=SystemMailDelivery.Add(mailbox,character,"player-mail:"+id,rows.GetString(2),rows.GetString(3),rows.GetString(4),attachment,rows.GetInt64(5),policy);
            mailbox=mailbox with {Messages=mailbox.Messages.Select(m=>m.SourceKey=="player-mail:"+id
                ?m with {SenderCharacterId=checked((uint)rows.GetInt64(1)),Gold=checked((ulong)rows.GetInt64(7)),Payment=rows.GetBoolean(8),Returnable=rows.GetBoolean(9)}:m).ToArray()};
            imported.Add(id);
        }
        if(imported.Count>0)
        {
            CharacterProfilePersistence.Patch(db,tx,character,new Dictionary<string,object?> { [nameof(CharacterInitialProfile.Mailbox)]=mailbox.Freeze() });
            using var remove=db.CreateCommand();remove.Transaction=tx;
            remove.CommandText="DELETE FROM player_mail_queue WHERE recipient_id=@character AND id=ANY(@ids);";
            remove.Parameters.AddWithValue("@character",character);remove.Parameters.AddWithValue("@ids",imported.ToArray());remove.ExecuteNonQuery();
        }
        tx.Commit();return imported.Count;
    }

    public PlayerMailClaimed Claim(long account,long character,PlayerMailClaim request)
    {
        if(target.Archive is {} remote)
            return remote.Invoke<PlayerMailClaimed>(ArchiveBusinessOperation.PlayerMailClaim,request,account,character);
        if(request.NowUtcMs<=0 || request.Ids.Count is <1 or >100 || request.Ids.Any(id=>id==0)
            || request.Ids.Distinct().Count()!=request.Ids.Count || request.Return && request.Ids.Count!=1
            || !request.Return && !request.Items && !request.Gold)
            throw new InvalidDataException("mailbox-selection-invalid");
        using var db=BusinessDatabase.OpenForCharacter(target,character);using var tx=db.BeginTransaction();
        BusinessDatabase.RequireOwner(db,tx,account,character);tx.LockCharacter(character);
        var state=new CharacterAssetReadContext(db,tx,account,character);
        var mailbox=state.Profile.Mailbox;mailbox.RequireOwner(character);
        var before=state.Inventory;var after=before;var gold=CharacterCurrencyStore.Read(db,tx,character,1);
        var store=new InventoryStore(target,items??(_=>null));
        var updated=new List<CharacterMail>();var deleted=new List<uint>();
        foreach(var id in request.Ids)
        {
            var mail=mailbox.Messages.SingleOrDefault(m=>m.Id==id);
            if(mail is null)
            {
                if(id>=mailbox.NextId)throw new InvalidDataException("mailbox-letter-not-found");
                deleted.Add(id);continue; // Native item/gold requests may follow the same deleted COD letter.
            }
            if(CharacterMailbox.Expired(mail,request.NowUtcMs))throw new InvalidDataException("mailbox-letter-expired");
            if(request.Return)
            {
                if(!mail.Returnable || mail.SenderCharacterId==0)throw new PlayerMailOperationException(PlayerMailError.ReturnUnavailable);
                var prototype=mail.Attachment is {} original?original with {CharacterId=mail.SenderCharacterId}:null;
                Enqueue(db,tx,mail.SenderCharacterId,character,Name(db,tx,character),"退回的信件",mail.Body,prototype,
                    mail.Payment?0:mail.Gold,false,false,request.NowUtcMs);
                deleted.Add(id);continue;
            }
            var next=mail with {Read=true};
            if(request.Items && mail.Attachment is {} attachment)
            {
                var definition=items?.Invoke(attachment.TemplateId)??throw new PlayerMailOperationException(PlayerMailError.InvalidAttachment);
                if(attachment.ExpiresUtcSeconds!=0 && attachment.ExpiresUtcSeconds<=request.NowUtcMs/1000)
                    throw new PlayerMailOperationException(PlayerMailError.InvalidAttachment);
                var acquired=ItemLifetime.Acquire(attachment,definition,request.NowUtcMs);
                // Preflight before payment; the entire batch still owns one physical transaction.
                _=InventoryDeliveryPlanner.Plan(after,definition,attachment.Quantity,acquired,items!,nowUtcMs:request.NowUtcMs);
                if(mail.Payment && mail.Gold!=0)
                {
                    if(mail.SenderCharacterId==0)throw new PlayerMailOperationException(PlayerMailError.InvalidPayment);
                    gold=Debit(db,tx,character,mail.Gold);
                    Enqueue(db,tx,mail.SenderCharacterId,character,Name(db,tx,character),"付款邮件货款到账",
                        "对方已支付邮件货款。领取金币后到账。",null,mail.Gold,false,false,request.NowUtcMs);
                    next=next with {Gold=0,Returnable=false};
                }
                after=store.AddItems(db,tx,character,attachment.Quantity,acquired,after);
                next=next with {Attachment=null};
            }
            if(request.Gold && !mail.Payment && mail.Gold!=0)
            {
                try{gold=CharacterCurrencyStore.Credit(db,tx,character,1,mail.Gold,int.MaxValue);}
                catch(InvalidDataException error)when(error.Message=="Currency limit exceeded.")
                {throw new PlayerMailOperationException(PlayerMailError.GoldLimit);}
                next=next with {Gold=0};
            }
            if(request.Gold && mail.Payment && next.Gold!=0)
                throw new PlayerMailOperationException(PlayerMailError.InvalidPayment);
            if(request.DeleteAfterClaim && !next.HasUnclaimedAssets)deleted.Add(id);
            else updated.Add(next);
        }
        var changes=updated.ToDictionary(m=>m.Id);var removed=deleted.ToHashSet();
        var result=(mailbox with {Messages=mailbox.Messages.Where(m=>!removed.Contains(m.Id)).Select(m=>changes.GetValueOrDefault(m.Id)??m).ToArray()}).Freeze();
        CharacterProfilePersistence.Patch(db,tx,character,new Dictionary<string,object?> {[nameof(CharacterInitialProfile.Mailbox)]=result});
        tx.Commit();return new(before,after,updated.AsReadOnly(),deleted.AsReadOnly(),gold);
    }

    private static ulong Debit(BusinessConnection db,BusinessTransaction tx,long character,ulong amount)
    {
        try{return CharacterCurrencyStore.Debit(db,tx,character,1,amount);}
        catch(InvalidDataException error)when(error.Message=="Insufficient currency balance.")
        {throw new PlayerMailOperationException(PlayerMailError.InsufficientGold);}
    }
    private static string Name(BusinessConnection db,BusinessTransaction tx,long character)
    {
        using var query=db.CreateCommand();query.Transaction=tx;query.CommandText="SELECT name FROM characters WHERE id=@character;";
        query.Parameters.AddWithValue("@character",character);
        return query.ExecuteScalar() as string??throw new PlayerMailOperationException(PlayerMailError.RecipientMissing);
    }
    private static long Enqueue(BusinessConnection db,BusinessTransaction tx,long recipient,long sender,string senderName,
        string subject,string body,InventoryItem? attachment,ulong gold,bool payment,bool returnable,long now)
    {
        _=Name(db,tx,recipient);
        using var insert=db.CreateCommand();insert.Transaction=tx;
        insert.CommandText="""
            INSERT INTO player_mail_queue(recipient_id,queue_slot,sender_id,sender_name,subject,body,created_utc_ms,attachment_json,gold,payment,returnable)
            SELECT @recipient,s.slot,@sender,@name,@subject,@body,@now,@attachment,@gold,(@payment<>0),(@returnable<>0)
            FROM generate_series(1,1000) s(slot)
            WHERE NOT EXISTS(SELECT 1 FROM player_mail_queue q WHERE q.recipient_id=@recipient AND q.queue_slot=s.slot)
            ORDER BY s.slot LIMIT 1 ON CONFLICT(recipient_id,queue_slot) DO NOTHING RETURNING id;
            """;
        insert.Parameters.AddWithValue("@recipient",recipient);insert.Parameters.AddWithValue("@sender",sender);
        insert.Parameters.AddWithValue("@name",senderName);insert.Parameters.AddWithValue("@subject",subject);
        insert.Parameters.AddWithValue("@body",body);insert.Parameters.AddWithValue("@now",now);
        insert.Parameters.AddJson("@attachment",JsonSerializer.Serialize(attachment));insert.Parameters.AddWithValue("@gold",checked((long)gold));
        insert.Parameters.AddWithValue("@payment",payment);insert.Parameters.AddWithValue("@returnable",returnable);
        return insert.ExecuteScalar() is long id?id:throw new PlayerMailOperationException(PlayerMailError.QueueFullOrBusy);
    }
}
