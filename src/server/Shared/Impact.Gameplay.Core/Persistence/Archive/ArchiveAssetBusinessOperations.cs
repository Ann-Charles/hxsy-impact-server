using System.Text.Json;
using Impact.Persistence.Contracts;
using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

namespace Impact.Server.Persistence.Archive;

// Closed local operation handlers. The outer Archive executor owns the one PG
// root, participant fences, semantic result receipt and final physical commit.
public static class ArchiveAssetBusinessOperations
{
    private sealed record Services(ClientItemCatalog Items, ClientEidolonCatalog Eidolons,
        ClientGmItemGrantCatalog Grants, Func<BusinessDatabaseTarget, ItemMallStore> Mall, ClientResourceCatalog Resources,
        Func<uint, byte, uint, bool>? GuardianQualification);
    private static Services? services;

    public static void Configure(ClientResourceCatalog resources, ClientItemCatalog items,
        Func<BusinessDatabaseTarget, ItemMallStore> mallFactory,
        Func<uint, byte, uint, bool>? guardianQualification = null)
    {
        ArgumentNullException.ThrowIfNull(resources); ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(mallFactory);
        Volatile.Write(ref services, new(items, new(resources), new(items, resources), mallFactory, resources, guardianQualification));
    }

    public static bool TryExecute(ArchiveBusinessOperation operation, BusinessDatabaseTarget target,
        JsonElement arguments, long account, long character, out object? result)
    {
        result = null;
        if (operation is not (ArchiveBusinessOperation.EidolonRead or ArchiveBusinessOperation.EidolonAcquirePrepared
            or ArchiveBusinessOperation.EidolonTeam or ArchiveBusinessOperation.EidolonSummon
            or ArchiveBusinessOperation.EidolonRecall or ArchiveBusinessOperation.EidolonRenew
            or ArchiveBusinessOperation.EidolonWashPrepared or ArchiveBusinessOperation.EidolonFinishWash
            or ArchiveBusinessOperation.EidolonRelease or ArchiveBusinessOperation.MallBalance
            or ArchiveBusinessOperation.MallPending or ArchiveBusinessOperation.MallPurchase
            or ArchiveBusinessOperation.MallClaimPrepared or ArchiveBusinessOperation.MallAccountCatalog
            or ArchiveBusinessOperation.GmGrantReplay or ArchiveBusinessOperation.GmGrantHistory
            or ArchiveBusinessOperation.GmGrantPrepared or ArchiveBusinessOperation.GmQuestRetestPreview
            or ArchiveBusinessOperation.GmQuestRetestApply or ArchiveBusinessOperation.GmOfflineMapMovePreview
            or ArchiveBusinessOperation.GmOfflineMapMoveApply or ArchiveBusinessOperation.AccountBankRead
            or ArchiveBusinessOperation.AccountBankTransferPrepared or ArchiveBusinessOperation.AccountCardRead
            or ArchiveBusinessOperation.AccountCardLearn or ArchiveBusinessOperation.AccountCardEdit
            or ArchiveBusinessOperation.GuardianRead or ArchiveBusinessOperation.GuardianChange
            or ArchiveBusinessOperation.GuildRead or ArchiveBusinessOperation.GuildCreate
            or ArchiveBusinessOperation.PlayerMailPending or ArchiveBusinessOperation.PlayerMailSend or ArchiveBusinessOperation.PlayerMailImport
            or ArchiveBusinessOperation.GuildUpdate or ArchiveBusinessOperation.PlayerMailClaim)) return false;
        var configured = Volatile.Read(ref services)
            ?? throw new InvalidOperationException("Archive asset operations require the canonical catalog composition.");
        if (!target.IsPostgres || target.RuntimePublicationEnabled || target.IsArchive)
            throw new InvalidOperationException("Archive asset operations require the local persistence-only PG target.");
        var inventory = new InventoryStore(target, configured.Items.GetItem);
        var eidolons = new EidolonStore(target, inventory, configured.Eidolons.GetEidolon,
            configured.Eidolons.GetKey, configured.Eidolons.GetWash);
        var grants = new GmItemGrantStore(target, inventory, configured.Grants.Resolve);
        switch (operation)
        {
            case ArchiveBusinessOperation.GuildUpdate:
                result = new GuildStore(target).Update(account,character,Decode<GuildUpdate>(arguments)); return true;
            case ArchiveBusinessOperation.PlayerMailPending:
                result = new PlayerMailStore(target).Pending(account,character); return true;
            case ArchiveBusinessOperation.PlayerMailSend:
                result = new PlayerMailStore(target,configured.Items.GetItem).Send(account,character,Decode<PlayerMailSend>(arguments)); return true;
            case ArchiveBusinessOperation.PlayerMailClaim:
                result = new PlayerMailStore(target,configured.Items.GetItem).Claim(account,character,Decode<PlayerMailClaim>(arguments)); return true;
            case ArchiveBusinessOperation.PlayerMailImport:
                result = new PlayerMailStore(target).Import(account,character,Decode<Time>(arguments).NowUtcMs); return true;
            case ArchiveBusinessOperation.GuildRead:
                result = new GuildStore(target).Read(account,character); return true;
            case ArchiveBusinessOperation.GuildCreate:
                result = new GuildStore(target).Create(account,character,Decode<GuildCreate>(arguments)); return true;
            case ArchiveBusinessOperation.GuardianRead:
                result = new GuardianStore(target, configured.Resources).Read(account, character); break;
            case ArchiveBusinessOperation.GuardianChange:
                result = new GuardianStore(target, configured.Resources).Change(account, character, Decode<GuardianAction>(arguments)); break;
            case ArchiveBusinessOperation.AccountCardRead:
                result = new AccountCardStore(target, configured.Resources, configured.Items.GetItem).Read(account, character); break;
            case ArchiveBusinessOperation.AccountCardLearn:
                result = new AccountCardStore(target, configured.Resources, configured.Items.GetItem).Learn(account, character, Decode<CardItemUse>(arguments)); break;
            case ArchiveBusinessOperation.AccountCardEdit:
                result = new AccountCardStore(target, configured.Resources, configured.Items.GetItem).Edit(account, character, Decode<CardDeckEdit>(arguments)); break;
            case ArchiveBusinessOperation.AccountBankRead:
                result = new AccountBankStore(target).Read(account, character); break;
            case ArchiveBusinessOperation.AccountBankTransferPrepared:
                var bankPlan = Decode<AccountBankPrepared>(arguments);
                AccountBankInventory.Validate(bankPlan.AfterAccount, configured.Items.GetItem);
                result = new AccountBankStore(target).Commit(account, character, bankPlan); break;
            case ArchiveBusinessOperation.GmOfflineMapMovePreview:
                var moveSelection = Decode<GmOfflineMapMoveSelection>(arguments);
                GmOfflineMapMoveStore.Validate(moveSelection);
                if (moveSelection.AccountId != account || moveSelection.CharacterId != character)
                    throw new InvalidDataException("Offline move target differs from its closed Archive role.");
                result = new GmOfflineMapMoveStore(target, configured.Resources).Preview(moveSelection); break;
            case ArchiveBusinessOperation.GmOfflineMapMoveApply:
                var moveRequest = Decode<GmOfflineMapMoveApply>(arguments);
                ArgumentNullException.ThrowIfNull(moveRequest);
                GmOfflineMapMoveStore.Validate(moveRequest.Selection);
                if (moveRequest.Selection.AccountId != account || moveRequest.Selection.CharacterId != character)
                    throw new InvalidDataException("Offline move target differs from its closed Archive role.");
                result = new GmOfflineMapMoveStore(target, configured.Resources).Apply(moveRequest); break;
            case ArchiveBusinessOperation.GmQuestRetestPreview:
                var selection = Decode<GmQuestRetestSelection>(arguments);
                if (selection.AccountId != account || selection.CharacterId != character) throw new InvalidDataException("重测目标与Archive归属不一致。");
                result = new GmQuestRetestStore(target, configured.Resources).Preview(selection); break;
            case ArchiveBusinessOperation.GmQuestRetestApply:
                var retest = Decode<GmQuestRetestApply>(arguments);
                if (retest.Selection.AccountId != account || retest.Selection.CharacterId != character) throw new InvalidDataException("重测目标与Archive归属不一致。");
                result = new GmQuestRetestStore(target, configured.Resources).Apply(retest); break;
            case ArchiveBusinessOperation.EidolonRead:
                result = eidolons.Get(account, character, Decode<Time>(arguments).NowUtcMs); break;
            case ArchiveBusinessOperation.EidolonAcquirePrepared:
                var acquire = Decode<Acquire>(arguments);
                result = eidolons.Acquire(account, character, acquire.Source, acquire.ExpectedItemId, acquire.NowUtcMs); break;
            case ArchiveBusinessOperation.EidolonTeam:
                var team = Decode<Team>(arguments);
                result = eidolons.SetTeam(account, character, team.Slot, team.PartnerClientId, team.NowUtcMs); break;
            case ArchiveBusinessOperation.EidolonSummon:
                var summon = Decode<Summon>(arguments);
                result = eidolons.Summon(account, character, summon.Slot, summon.SessionId, summon.NowUtcMs); break;
            case ArchiveBusinessOperation.EidolonRecall:
                var recall = Decode<Session>(arguments);
                result = eidolons.Recall(account, character, recall.SessionId, recall.NowUtcMs); break;
            case ArchiveBusinessOperation.EidolonRenew:
                var renew = Decode<Session>(arguments);
                eidolons.RenewSession(account, character, renew.SessionId, renew.NowUtcMs); result = true; break;
            case ArchiveBusinessOperation.EidolonRelease:
                var release = Decode<Session>(arguments);
                eidolons.ReleaseSession(account, character, release.SessionId, release.NowUtcMs); result = true; break;
            case ArchiveBusinessOperation.EidolonWashPrepared:
                var wash = Decode<Wash>(arguments);
                var definition = configured.Eidolons.GetWash(wash.ExpectedItemId)
                    ?? throw new EidolonOperationException(EidolonError.UnsupportedDefinition);
                if (configured.GuardianQualification is not { } qualify)
                    throw new EidolonOperationException(EidolonError.UnsupportedGuardianPool);
                if (!qualify(wash.PartnerClientId, definition.Star, wash.Candidate))
                    throw new EidolonOperationException(EidolonError.InvalidCandidate);
                result = eidolons.BeginWashPrepared(account, character, wash.PartnerClientId, wash.Source,
                    wash.ExpectedItemId, wash.SessionId, wash.NowUtcMs, wash.Candidate, wash.OperationId); break;
            case ArchiveBusinessOperation.EidolonFinishWash:
                var finish = Decode<FinishWash>(arguments);
                result = eidolons.FinishWash(account, character, finish.OperationId, finish.Accept, finish.SessionId, finish.NowUtcMs); break;
            case ArchiveBusinessOperation.MallBalance:
                result = configured.Mall(target).GetBalance(account); break;
            case ArchiveBusinessOperation.MallPending:
                result = configured.Mall(target).Pending(account); break;
            case ArchiveBusinessOperation.MallAccountCatalog:
                result = configured.Mall(target).GetAccountCatalog(account); break;
            case ArchiveBusinessOperation.MallPurchase:
                result = configured.Mall(target).Purchase(account, character, Decode<Purchase>(arguments).Request); break;
            case ArchiveBusinessOperation.MallClaimPrepared:
                var claim = Decode<Claim>(arguments);
                result = configured.Mall(target).ClaimPrepared(account, character, claim.DeliveryId,
                    claim.ExpectedItemId, claim.ExpectedQuantity, claim.Prototype); break;
            case ArchiveBusinessOperation.GmGrantReplay:
                result = grants.FindReplay(Decode<GrantReplay>(arguments).Request); break;
            case ArchiveBusinessOperation.GmGrantHistory:
                result = grants.History(); break;
            case ArchiveBusinessOperation.GmGrantPrepared:
                var prepared = Decode<GmItemGrantPreparedRequest>(arguments);
                if (prepared.Request.CharacterId != character)
                    throw new InvalidDataException("Prepared GM grant differs from its ordered character participant.");
                configured.Grants.ValidatePrepared(prepared);
                result = grants.GrantPrepared(account, prepared); break;
            default: return false;
        }
        return true;
    }

    private static T Decode<T>(JsonElement arguments) => ArchiveDomainJson.Decode<T>(arguments);
    private sealed record Time(long NowUtcMs);
    private sealed record Session(Guid SessionId, long NowUtcMs);
    private sealed record Acquire(InventorySlot Source, uint ExpectedItemId, long NowUtcMs);
    private sealed record Team(byte Slot, uint PartnerClientId, long NowUtcMs);
    private sealed record Summon(byte Slot, Guid SessionId, long NowUtcMs);
    private sealed record Wash(uint PartnerClientId, InventorySlot Source, uint ExpectedItemId, Guid SessionId,
        long NowUtcMs, uint Candidate, Guid OperationId);
    private sealed record FinishWash(Guid OperationId, bool Accept, Guid SessionId, long NowUtcMs);
    private sealed record Purchase(ItemMallPurchaseRequest Request);
    private sealed record Claim(uint DeliveryId, uint ExpectedItemId, ushort ExpectedQuantity, InventoryItem Prototype);
    private sealed record GrantReplay(GmItemGrantRequest Request);
}
