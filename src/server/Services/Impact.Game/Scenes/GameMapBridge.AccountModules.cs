using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using Impact.Map.Runtime;
using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;
using Impact.Service.Contracts;

namespace Impact.Game;

internal sealed partial class GameMapBridge
{
    private sealed class CardPresentation
    {
        internal long Selection = -1;
        internal AccountCardCollection? Shown;
    }
    private readonly ConditionalWeakTable<GameWorldConnectionState, CardPresentation> cardPresentations = new();
    private readonly ConcurrentDictionary<CharacterOwnerIdentity, GameWorldConnectionState> moduleWorlds = new();

    // The native collection adds points. Its lifetime belongs to the selected
    // World character, not to a map connection or repeated UI query.
    private byte[][] PresentCards(GameWorldConnectionState world, AccountCardCollection value)
    {
        var state = cardPresentations.GetOrCreateValue(world);
        lock (state)
        {
            if (world.Closed || world.SelectedCharacter is null || world.AccountId != value.AccountId)
                throw new InvalidDataException("card-presentation-owner-retired");
            var initial = state.Selection != world.SelectionVersion || state.Shown is null;
            if (!initial && state.Shown!.Version > value.Version) return [];
            var locations = value.Locations();
            var frames = new List<byte[]>();
            if (initial) frames.AddRange(CardCollectionPackets.InitialFrames(value));
            else
            {
                var before = state.Shown!; var oldLocations = before.Locations();
                foreach (var card in value.Cards.OrderBy(card => card.InstanceId))
                {
                    var old = before.Cards.SingleOrDefault(old => old.TemplateId == card.TemplateId);
                    if (old is null) frames.Add(CardCollectionPackets.Update(card, locations[card.TemplateId], acquired: true));
                    else if (old != card) throw new InvalidDataException("card-growth-presentation-not-connected");
                    else if (oldLocations[card.TemplateId] != locations[card.TemplateId])
                        frames.Add(CardCollectionPackets.Update(card, locations[card.TemplateId], acquired: false));
                }
                if (before.Cards.Any(old => !value.Cards.Any(card => card.TemplateId == old.TemplateId)))
                    throw new InvalidDataException("card-removal-presentation-not-connected");
            }
            state.Shown = value.Freeze(); state.Selection = world.SelectionVersion;
            return frames.ToArray();
        }
    }

    private MapRouteBinding? ModuleBinding(CharacterOwnerIdentity owner)
    {
        if (!moduleWorlds.TryGetValue(owner, out var world) || world.Closed || world.SelectedCharacter != owner.Key.CharacterId) return null;
        return routes.Values.Where(route => route.Admission.IsCompletedSuccessfully && route.Retirement is null)
            .Select(route => route.Admission.Result.Binding).SingleOrDefault(binding => binding.Owner == owner);
    }

    // Family packets are registered in the native World registry (CA0), not
    // the Zone registry (CB8). A correct body on the Map socket is discarded.
    // This is presentation only; transport failure cannot repeat a guild fee.
    private async Task PresentGuildAsync(GameWorldConnectionState world, long character, ushort map)
    {
        if (world.Closed || world.SelectedCharacter != character) return;
        try
        {
            var guild = server.MapGuilds.Read(world.AccountId, character);
            await world.Connection.SendAsync(guild is null ? GuildPackets.None()
                : GuildPackets.Initial(guild, checked((uint)character), map), CancellationToken.None).ConfigureAwait(false);
            await world.Connection.FlushAsync(CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception error) when (error is IOException or InvalidOperationException or ObjectDisposedException)
        { Console.Error.WriteLine($"Guild World presentation requires reentry: character={character}; {error.Message}"); }
    }

    internal async Task UpdateGuildAsync(GameWorldConnectionState world, byte[] payload, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var binding=moduleWorlds.Where(pair=>ReferenceEquals(pair.Value,world)).Select(pair=>ModuleBinding(pair.Key))
            .SingleOrDefault(value=>value is not null);
        if(binding is null)return;
        var owner=binding.Owner;var character=owner.Key.CharacterId;
        try
        {
            var reader=new PacketReader(payload);
            if(reader.U16()!=GuildPackets.UpdateMessage)throw new InvalidDataException("guild-world-message-mismatch");
            var update=GuildPackets.ReadUpdate(reader,DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            var root=Guid.NewGuid();
            await StrictInventoryAsync(binding,"guild-update",new("guild-update",root.ToString("N")),update,
                ()=>server.MapGuilds.Update(owner.Key.AccountId,character,update),_ => (null,null),
                ()=>server.MapCharacters.OwnsZoneRoute(world,binding.Connection.ConnectionId,binding.Connection.ConnectionGeneration),
                publishInventory:false).ConfigureAwait(false);
            await PresentGuildAsync(world,character,server.ResolveMapClientId(binding.Actor.Scene.MapKey)).ConfigureAwait(false);
            Console.WriteLine($"Guild settings committed: character={character}; kind={update.Kind}; index={update.Index}.");
        }
        catch(Exception error) when(error is GuildOperationException or InvalidDataException or ArgumentException or IOException)
        {
            Console.Error.WriteLine($"Guild settings rejected: character={character}; {error.Message}");
            await QueueBusinessMessageAsync(binding,[ChannelTextPackets.Literal(GuildPackets.Failure(error))],CancellationToken.None).ConfigureAwait(false);
        }
    }

    private async Task<byte[][]?> AccountModuleBusinessAsync(MapGameBusinessRequest source, ushort message)
    {
        if (!moduleWorlds.TryGetValue(source.Binding.Owner, out var world)) return null;
        var owner = source.Binding.Owner; var account = owner.Key.AccountId; var character = owner.Key.CharacterId;
        if(message==MailboxPackets.SendRequest)
        {
            try
            {
                if(!source.Facts.CharacterProgressAllowed || source.Facts.CurrentHp==0)
                    throw new InvalidDataException("mailbox-player-actor-unavailable");
                var send=MailboxPackets.ReadPlayerSend(Body(source),source.Facts.CapturedUtcMs);
                if(send.Source is {} address)
                {
                    if(!server.MapAssets.TryRead(account,character,out var observed))throw new PlayerMailOperationException(PlayerMailError.InvalidAttachment);
                    var bag=observed!.Inventory.Containers.SingleOrDefault(c=>c.Kind==InventoryContainerKind.Bag && c.GroupId==address.Group);
                    var physical=bag is null?null:observed.Inventory.Items.SingleOrDefault(i=>i.ContainerId==bag.Id && i.Slot==address.Slot);
                    if(physical is null)throw new PlayerMailOperationException(PlayerMailError.InvalidAttachment);
                    send=send with {ExpectedAttachment=physical};
                }
                var sent=(await StrictInventoryAsync(source.Binding,"player-mail-send",
                    new("player-mail-send",source.OperationId.ToString("N")),send,
                    ()=>server.MapPlayerMail.Send(account,character,send),r => (r.Before,r.After),publishInventory:false).ConfigureAwait(false)).Receipt;
                return [.. InventoryStatePublisher.Prepare(sent.Before!,sent.After!,server.MapInventory.GetDefinition),
                    .. CurrencyStatePublisher.PrepareBalance(1,sent.Gold),
                    MailboxPackets.Upsert([],server.MapInventory.GetDefinition),
                    ChannelTextPackets.Literal(send.Payment?$"付款邮件已寄给「{sent.Recipient}」。对方付款后，货款将通过邮件到账。":$"信件已寄送给「{sent.Recipient}」。")];
            }
            catch(Exception error) when(error is InvalidDataException or ArgumentException or IOException or PlayerMailOperationException)
            {
                Console.WriteLine($"Player mail rejected: character={character}; reason={error.Message}");
                return MailboxPackets.Rejected(message,error);
            }
        }
        if(message is MailboxPackets.OpenRequest or MailboxPackets.ListRequest && server.MapPlayerMail.Pending(account,character)>0)
            await StrictInventoryAsync(source.Binding,"player-mail-import",
                new("player-mail-import",source.OperationId.ToString("N")),new {NowUtcMs=source.Facts.CapturedUtcMs},
                ()=>server.MapPlayerMail.Import(account,character,source.Facts.CapturedUtcMs),_ => (null,null),publishInventory:false).ConfigureAwait(false);
        if(message is MailboxPackets.ItemClaimRequest or MailboxPackets.GoldClaimRequest or MailboxPackets.BatchClaimRequest or MailboxPackets.ReturnRequest)
        {
            try
            {
                if(!source.Facts.CharacterProgressAllowed || source.Facts.CurrentHp==0)
                    throw new InvalidDataException("mailbox-player-actor-unavailable");
                var request=MailboxPackets.Parse(message,Body(source));
                if(request.AccountMailbox)throw new InvalidDataException("mailbox-account-category-unavailable");
                var command=new PlayerMailClaim(request.Ids,
                    message==MailboxPackets.ItemClaimRequest || message==MailboxPackets.BatchClaimRequest && !request.GoldOnly,
                    message==MailboxPackets.GoldClaimRequest || message==MailboxPackets.BatchClaimRequest && request.GoldOnly,
                    request.DeleteAfterClaim,source.Facts.CapturedUtcMs,message==MailboxPackets.ReturnRequest);
                var result=(await StrictInventoryAsync(source.Binding,"player-mail-claim",new("player-mail-claim",source.OperationId.ToString("N")),command,
                    ()=>server.MapPlayerMail.Claim(account,character,command),r=>(r.Before,r.After),publishInventory:false).ConfigureAwait(false)).Receipt;
                var frames=new List<byte[]>(InventoryStatePublisher.Prepare(result.Before,result.After,server.MapInventory.GetDefinition));
                frames.AddRange(CurrencyStatePublisher.PrepareBalance(1,result.Gold));
                if(command.Gold)frames.Add(MailboxPackets.GoldClaimed(result.Updated));
                if(command.Items)foreach(var mail in result.Updated.Where(m=>m.Attachment is null))frames.Add(MailboxPackets.Claimed(mail));
                foreach(var category in result.Updated.GroupBy(m=>m.Payment))
                    foreach(var chunk in category.Chunk(MailboxPackets.PageSize))
                        frames.Add(MailboxPackets.Upsert(chunk,server.MapInventory.GetDefinition,completeQuery:false,payment:category.Key));
                if(result.Deleted.Count>0)frames.Add(MailboxPackets.Deleted(result.Deleted));
                if(server.MapAssets.TryRead(account,character,out var after))frames.Add(MailboxPackets.Counts(after!.Profile.Mailbox,source.Facts.CapturedUtcMs));
                if(command.Return)frames.Add(ChannelTextPackets.Literal("邮件已退回原发件人。"));
                return frames.ToArray();
            }
            catch(Exception error)when(error is InvalidDataException or ArgumentException or IOException or PlayerMailOperationException or InventoryOperationException)
            {
                Console.Error.WriteLine($"Player mail claim rejected: character={character}; {error.Message}");
                return MailboxPackets.Rejected(message,error);
            }
        }
        if(message==GuildPackets.CreateMessage)
        {
            try
            {
                var name=GuildPackets.ReadCreate(Body(source));
                if(!source.Facts.CharacterProgressAllowed || source.Facts.InCombat || source.Facts.CurrentHp==0)
                    return [ChannelTextPackets.Literal("请在存活、脱离战斗且动作结束后创建公会。")];
                var command=new GuildCreate(name,source.Facts.CapturedUtcMs);
                var receipt=(await StrictInventoryAsync(source.Binding,"guild-create",
                    new("guild-create",source.OperationId.ToString("N")),command,
                    ()=>server.MapGuilds.Create(account,character,command),_ => (null,null),publishInventory:false).ConfigureAwait(false)).Receipt;
                await PresentGuildAsync(world, character, server.ResolveMapClientId(source.Binding.Actor.Scene.MapKey)).ConfigureAwait(false);
                return [.. CurrencyStatePublisher.PrepareBalance(1,receipt.Gold),
                    ChannelTextPackets.Literal("公会创建成功。")];
            }
            catch(Exception error) when(error is InvalidDataException or ArgumentException or IOException or GuildOperationException)
            {
                Console.WriteLine($"Guild creation rejected: character={character}; reason={error.Message}");
                if(error is GuildOperationException {Error:GuildError.AlreadyMember}
                    && server.MapGuilds.Read(account,character) is {} existing)
                {
                    await PresentGuildAsync(world, character, server.ResolveMapClientId(source.Binding.Actor.Scene.MapKey)).ConfigureAwait(false);
                    return [ChannelTextPackets.Literal($"你已加入公会「{existing.Name}」，无需再次创建。")];
                }
                return [ChannelTextPackets.Literal(GuildPackets.Failure(error))];
            }
        }
        var cardEdit = message == CardCollectionPackets.EditMessage;
        var guardian = GuardianPackets.Handles(message);
        ItemUseRequest? use = null;
        var stored = false;
        try
        {
            if (message == ItemUseRequests.NormalMessage)
            {
                use = ItemUseRequests.ParseNormal(Body(source));
                if (server.MapInventory.GetDefinition(use.TemplateId)?.ItemType != 81) return null;
            }
            if (!cardEdit && !guardian && use is null) return null;
            if (message == GuardianPackets.QueryMessage)
            {
                Body(source).End();
                return GuardianPackets.State(server.MapGuardians.Read(account, character));
            }
            if (source.Facts.CurrentHp == 0 || source.Facts.InCombat || !source.Facts.CharacterProgressAllowed)
                return [ChannelTextPackets.Literal("请在角色存活、脱离战斗且动作结束后操作卡牌或守护关系。")];
            if (guardian)
            {
                Character? peer;
                long peerId;
                bool invite = message == GuardianPackets.InviteMessage, accept = false;
                if (invite)
                {
                    var name = GuardianPackets.ReadInvite(Body(source));
                    peer = businessCharacters.Values.SingleOrDefault(value => value.Name.Equals(name, StringComparison.Ordinal));
                    peerId = peer?.Id ?? 0;
                }
                else
                {
                    var response = GuardianPackets.ReadResponse(Body(source)); accept = response.Accepted;
                    peer = businessCharacters.Values.SingleOrDefault(value => value.Id == response.Peer);
                    peerId = response.Peer;
                }
                if (peerId == 0 || peerId == character || invite && !moduleWorlds.Keys.Any(key => key.Key.CharacterId == peerId && ModuleBinding(key) is not null))
                    return [ChannelTextPackets.Literal("守护对象需要在线，且不能选择自己。")];
                var action = new GuardianAction(peerId, invite, accept, source.Facts.CapturedUtcMs);
                var committed = await StrictInventoryAsync(source.Binding, "guardian-change",
                    new("guardian-change", source.OperationId.ToString("N")), action,
                    () => server.MapGuardians.Change(account, character, action), _ => (null, null), publishInventory: false).ConfigureAwait(false);
                stored = true;
                foreach (var other in moduleWorlds.Where(value => value.Key.Key.CharacterId == peerId).ToArray())
                {
                    var binding = ModuleBinding(other.Key); if (binding is null) continue;
                    var frames = committed.Receipt.Invitation
                        ? new[] { GuardianPackets.Invitation(checked((uint)character), businessCharacters[owner].Name) }
                        : new[] { ChannelTextPackets.Literal("守护关系已更新，请重新打开守护名册查看。") };
                    if (!await QueueBusinessMessageAsync(binding, frames, CancellationToken.None).ConfigureAwait(false))
                        Console.Error.WriteLine("Guardian relation committed; peer notification needs a fresh roster query.");
                }
                return [GuardianPackets.Snapshot(server.MapGuardians.Read(account, character)),
                    ChannelTextPackets.Literal(committed.Receipt.Invitation ? "守护邀请已发送。"
                        : committed.Receipt.Accepted ? "守护关系已建立。" : "已拒绝守护邀请。")];
            }
            AccountCardCommit receipt;
            if (cardEdit)
            {
                var edit = CardCollectionPackets.ReadEdit(Body(source));
                receipt = (await StrictInventoryAsync(source.Binding, "card-deck-edit",
                    new("card-deck-edit", source.OperationId.ToString("N")), edit,
                    () => server.MapCards.Edit(account, character, edit), result => (result.Before, result.After), publishInventory: false).ConfigureAwait(false)).Receipt;
            }
            else
            {
                if (!source.Facts.ItemsAllowed || use!.Source.Kind != 0 || use.Parameter.Length != 0
                    || use.TargetActorId != 0 || use.Field56 != 0 || use.Field58 != 0 || use.Field60 != 0)
                    throw new InvalidDataException("card-item-context-invalid");
                if (!server.MapAssets.TryRead(account, character, out var observed)) throw new InvalidDataException("card-original-assets-unavailable");
                var physical = server.MapInventory.GetDefinition(use.TemplateId) ?? throw new InvalidDataException("card-item-definition-missing");
                if (new ClientCardCatalog(server.BenefitResources).ForItem(physical).IsExperienceMaterial)
                    return [ChannelTextPackets.Literal("经验材料卡用于卡牌强化，本批暂未开放，道具未消耗。")];
                var command = new CardItemUse(use.Source, use.TemplateId, source.Facts.Level, observed!.Profile.ClassMask, source.Facts.CapturedUtcMs);
                receipt = (await StrictInventoryAsync(source.Binding, "card-item-learn",
                    new("card-item-learn", source.OperationId.ToString("N")), command,
                    () => server.MapCards.Learn(account, character, command), result => (result.Before, result.After), publishInventory: false).ConfigureAwait(false)).Receipt;
            }
            var output = new List<byte[]>();
            stored = true;
            if (receipt.Before is not null && receipt.After is not null)
                output.AddRange(InventoryStatePublisher.Prepare(receipt.Before, receipt.After, server.MapInventory.GetDefinition));
            output.AddRange(PresentCards(world, receipt.AfterCards));
            // Another actor's best-effort notification is not an asset publication
            // source. Keep additive collection updates on that actor's own entry
            // or business turn; a cross-role notice contains text only.
            foreach (var other in moduleWorlds.Where(value => value.Key != owner && value.Key.Key.AccountId == account).ToArray())
            {
                var binding = ModuleBinding(other.Key); if (binding is null) continue;
                if (!await QueueBusinessMessageAsync(binding,
                    [ChannelTextPackets.Literal("同账号卡库已更新，请切图或重新登录刷新。")], CancellationToken.None).ConfigureAwait(false))
                    Console.Error.WriteLine("Account card change committed; peer notice was not queued.");
            }
            return output.ToArray();
        }
        catch (Exception error) when (error is InvalidDataException or InvalidOperationException or ArgumentException or InventoryOperationException or OverflowException)
        {
            Console.Error.WriteLine($"Account module refused: character={character}; message={message}; {error.Message}");
            if (stored) return [ChannelTextPackets.Literal("本次变更已经保存，但界面同步未完成，请重新登录刷新。")];
            var refused = new List<byte[]> { RequestFailurePackets.Failure(message), ChannelTextPackets.Literal(guardian
                ? "守护操作未完成，请确认双方等级、守护名额与邀请有效期。"
                : "卡牌操作未完成，请确认账号是否已拥有、使用等级和牌组空位。") };
            if (!guardian && (cardEdit || use is not null))
            {
                try { refused.AddRange(PresentCards(world, server.MapCards.Read(account, character))); }
                catch (Exception refreshError) when (refreshError is InvalidDataException or InvalidOperationException or IOException)
                { Console.Error.WriteLine($"Card refusal refresh requires a fresh entry: {refreshError.Message}"); }
            }
            return refused.ToArray();
        }
    }
}
