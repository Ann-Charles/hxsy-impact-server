using System.Text.Json;
using System.Text.Json.Serialization;
using Impact.Persistence.Contracts;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.Archive;

// Archive-local closed dispatch. Existing stores qualify whole business actions
// inside the host root/savepoints; no caller-supplied SQL, callback or file path.
public static class ArchiveManagementOperations
{
    private sealed record Credentials([property: JsonRequired] string Account, [property: JsonRequired] string Password);
    private sealed record PasswordReset([property: JsonRequired] long AccountId, [property: JsonRequired] string Password);
    private sealed record AccountQuery([property: JsonRequired] string Keyword, [property: JsonRequired] int Page,
        [property: JsonRequired] int PageSize);
    private sealed record CharacterQuery([property: JsonRequired] string Keyword, [property: JsonRequired] long? AccountId,
        [property: JsonRequired] int Page, [property: JsonRequired] int PageSize);
    private sealed record CharacterDetail([property: JsonRequired] long CharacterId);
    private sealed record RuntimeEdit([property: JsonRequired] ServerConfigurationEdit Edit);
    private sealed record LegacyPolicy([property: JsonRequired] ItemMallLocalPolicy Legacy);
    private sealed record StrengtheningEdit([property: JsonRequired] string[] Args);
    private sealed record TreeEdit([property: JsonRequired] MallTreeConfiguration Tree,
        [property: JsonRequired] long ExpectedRevision, [property: JsonRequired] string Reason);
    private sealed record ActivitiesEdit([property: JsonRequired] MallActivityConfiguration Activities,
        [property: JsonRequired] long ExpectedRevision, [property: JsonRequired] string Reason);
    private sealed record ProductSave([property: JsonRequired] ManagedMallProduct Row,
        [property: JsonRequired] ushort? OriginalCategory, [property: JsonRequired] ushort? OriginalPosition,
        [property: JsonRequired] long ExpectedRevision, [property: JsonRequired] string Reason,
        [property: JsonRequired] bool ClearPurchaseLimit);
    private sealed record ProductDelete([property: JsonRequired] ushort Category, [property: JsonRequired] ushort Position,
        [property: JsonRequired] long ExpectedRevision, [property: JsonRequired] string Reason);
    private sealed record CatalogImport([property: JsonRequired] byte[] Payload, [property: JsonRequired] string Source,
        [property: JsonRequired] long ExpectedRevision, [property: JsonRequired] string Reason);
    private sealed record PacketArchive([property: JsonRequired] byte[] Payload, [property: JsonRequired] string Section,
        [property: JsonRequired] string Source);
    private sealed record ActivityImport([property: JsonRequired] long ExpectedRevision, [property: JsonRequired] string Reason);

    public static bool TryExecute(ArchiveBusinessOperation operation, BusinessDatabaseTarget target,
        JsonElement arguments, long account, long character, out object? result)
    {
        result = null;
        if (target.IsArchive) throw new InvalidOperationException("Archive management execution requires its local database target.");
        switch (operation)
        {
            case ArchiveBusinessOperation.AccountRegister:
            {
                var value = ArchiveDomainJson.Decode<Credentials>(arguments);
                result = new LocalAccountStore(target).Register(value.Account, value.Password); return true;
            }
            case ArchiveBusinessOperation.AccountAuthenticate:
            {
                var value = ArchiveDomainJson.Decode<Credentials>(arguments);
                result = new LocalAccountStore(target).Authenticate(value.Account, value.Password); return true;
            }
            case ArchiveBusinessOperation.AccountResetPassword:
            {
                var value = ArchiveDomainJson.Decode<PasswordReset>(arguments);
                if (value.AccountId != account) throw new ArgumentException("Password reset account differs from its fixed target.");
                result = new LocalAccountStore(target).ResetPassword(value.AccountId, value.Password); return true;
            }
            case ArchiveBusinessOperation.GmAccountList:
            {
                var value = ArchiveDomainJson.Decode<AccountQuery>(arguments);
                result = new GmManagementStore(target).Accounts(value.Keyword, value.Page, value.PageSize); return true;
            }
            case ArchiveBusinessOperation.GmCharacterList:
            {
                var value = ArchiveDomainJson.Decode<CharacterQuery>(arguments);
                if ((value.AccountId ?? 0) != account) throw new ArgumentException("GM list account differs from its fixed target.");
                result = new GmManagementStore(target).Characters(value.Keyword, value.AccountId, value.Page, value.PageSize); return true;
            }
            case ArchiveBusinessOperation.GmCharacterDetail:
            {
                var value = ArchiveDomainJson.Decode<CharacterDetail>(arguments);
                if (value.CharacterId != character) throw new ArgumentException("GM detail character differs from its fixed target.");
                result = new GmManagementStore(target).Character(value.CharacterId); return true;
            }
            case ArchiveBusinessOperation.RuntimeConfigurationRead:
                Empty(arguments); result = ServerRuntimeConfiguration.Read(target); return true;
            case ArchiveBusinessOperation.RuntimeConfigurationUpdate:
            {
                var value = ArchiveDomainJson.Decode<RuntimeEdit>(arguments);
                var configuration = new ServerRuntimeConfiguration(target, startPolling: false);
                try { result = configuration.Update(value.Edit); return true; }
                finally { configuration.DisposeAsync().GetAwaiter().GetResult(); }
            }
            case ArchiveBusinessOperation.RuntimeLegacyMallImport:
            {
                var value = ArchiveDomainJson.Decode<LegacyPolicy>(arguments);
                ServerRuntimeConfiguration.ImportLegacyMall(target, value.Legacy); result = true; return true;
            }
            case ArchiveBusinessOperation.StrengtheningConfigurationUpdate:
            {
                var value = ArchiveDomainJson.Decode<StrengtheningEdit>(arguments);
                if (value.Args is [] or ["show"]) throw new ArgumentException("A strengthening update requires its fixed mutation arguments.");
                result = StrengtheningConfigurationCommand.Execute(target, value.Args); return true;
            }
        }
        if (operation is not (ArchiveBusinessOperation.MallConfigurationRead or ArchiveBusinessOperation.MallTreeUpdate
            or ArchiveBusinessOperation.MallActivitiesUpdate or ArchiveBusinessOperation.MallCatalogRead
            or ArchiveBusinessOperation.MallProductSave or ArchiveBusinessOperation.MallProductDelete
            or ArchiveBusinessOperation.MallCatalogImport or ArchiveBusinessOperation.MallPacketArchive
            or ArchiveBusinessOperation.MallArchiveRead or ArchiveBusinessOperation.MallHistoryRead
            or ArchiveBusinessOperation.MallLimitsRead or ArchiveBusinessOperation.MallArchivedActivitiesImport)) return false;
        var mall = new ItemMallManagementStore(target, startPolling: false);
        try
        {
            switch (operation)
            {
                case ArchiveBusinessOperation.MallConfigurationRead:
                    Empty(arguments); result = mall.Configuration(); break;
                case ArchiveBusinessOperation.MallCatalogRead:
                    Empty(arguments); result = mall.Snapshot(); break;
                case ArchiveBusinessOperation.MallArchiveRead:
                    Empty(arguments); result = mall.Archives(); break;
                case ArchiveBusinessOperation.MallHistoryRead:
                    Empty(arguments); result = mall.History(); break;
                case ArchiveBusinessOperation.MallLimitsRead:
                    Empty(arguments); result = mall.PurchaseLimitRules(); break;
                case ArchiveBusinessOperation.MallTreeUpdate:
                {
                    var value = ArchiveDomainJson.Decode<TreeEdit>(arguments);
                    result = mall.SaveTree(value.Tree, value.ExpectedRevision, value.Reason); break;
                }
                case ArchiveBusinessOperation.MallActivitiesUpdate:
                {
                    var value = ArchiveDomainJson.Decode<ActivitiesEdit>(arguments);
                    result = mall.SaveActivities(value.Activities, value.ExpectedRevision, value.Reason); break;
                }
                case ArchiveBusinessOperation.MallProductSave:
                {
                    var value = ArchiveDomainJson.Decode<ProductSave>(arguments);
                    result = mall.Save(value.Row, value.OriginalCategory, value.OriginalPosition,
                        value.ExpectedRevision, value.Reason, value.ClearPurchaseLimit); break;
                }
                case ArchiveBusinessOperation.MallProductDelete:
                {
                    var value = ArchiveDomainJson.Decode<ProductDelete>(arguments);
                    result = mall.Delete(value.Category, value.Position, value.ExpectedRevision, value.Reason); break;
                }
                case ArchiveBusinessOperation.MallCatalogImport:
                {
                    var value = ArchiveDomainJson.Decode<CatalogImport>(arguments);
                    result = mall.ImportCatalog(value.Payload, value.Source, value.ExpectedRevision, value.Reason); break;
                }
                case ArchiveBusinessOperation.MallPacketArchive:
                {
                    var value = ArchiveDomainJson.Decode<PacketArchive>(arguments);
                    mall.ArchivePacket(value.Payload, value.Section, value.Source); result = true; break;
                }
                case ArchiveBusinessOperation.MallArchivedActivitiesImport:
                {
                    var value = ArchiveDomainJson.Decode<ActivityImport>(arguments);
                    result = mall.ImportArchivedActivities(value.ExpectedRevision, value.Reason); break;
                }
                default: return false;
            }
            return true;
        }
        finally { mall.DisposeAsync().GetAwaiter().GetResult(); }
    }

    private static void Empty(JsonElement arguments)
    {
        if (arguments.ValueKind != JsonValueKind.Object || arguments.EnumerateObject().Any())
            throw new ArgumentException("This closed operation accepts an empty argument object.");
    }
}
