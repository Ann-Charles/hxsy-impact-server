using System.Security.Cryptography;
using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;

internal static class NewbieBenefitPersistenceRegression
{
    public static async Task Run()
    {
        var workspace = Directory.GetCurrentDirectory();
        await using var settings = BusinessRuntimeSettings.Load(workspace);
        if (!settings.Business.IsPostgres) throw new InvalidDataException("Selected development PG required.");
        // This is a retained real account and role, never a disposable fixture.
        var journal = Path.Combine(workspace, "work/runtime/newbie-benefit-persistence-account.local.json");
        if (!File.Exists(journal)) File.WriteAllText(journal, JsonSerializer.Serialize(new Credentials(
            "benefitpersist", Convert.ToHexString(RandomNumberGenerator.GetBytes(16)))));
        var credentials = JsonSerializer.Deserialize<Credentials>(File.ReadAllText(journal))!;
        var accounts = new LocalAccountStore(settings.Business);
        var registration = accounts.Register(credentials.Account, credentials.Password);
        if (registration.Status is not (AccountRegistrationStatus.Success or AccountRegistrationStatus.DuplicateAccount))
            throw new InvalidDataException("Persistent account registration refused.");
        var authentication = accounts.Authenticate(credentials.Account, credentials.Password);
        if (authentication.Status != AccountLoginStatus.Success) throw new InvalidDataException("Persistent authentication failed.");
        var characters = new CharacterStore(settings.Business);
        var account = authentication.AccountId!.Value;
        var existing = characters.List(account);
        var character = existing.SingleOrDefault() ?? characters.Create(account, 0, "豪礼存档验证", 4, new byte[32]);
        if (character.ClassId != 4) throw new InvalidDataException("Persistent profession changed.");
        using var db = BusinessDatabase.Open(settings.Business);
        using (var owner = db.CreateCommand())
        {
            owner.CommandText = "SELECT owner_token FROM character_asset_state WHERE character_id=@id";
            owner.Parameters.AddWithValue("@id", character.Id);
            if (owner.ExecuteScalar() is string) throw new InvalidDataException("Persistent role is online; normal release required.");
        }
        if (long.TryParse(Environment.GetEnvironmentVariable("HXSY_BENEFIT_INSPECT_ROLE"), out var affected))
        {
            var stored = CharacterProfilePersistence.Read(db, null, affected);
            Console.WriteLine(JsonSerializer.Serialize(new { AffectedCharacter = affected, stored?.Level, stored?.NewbieBenefits }));
        }
        var before = new CharacterProgressStore(settings.Business).GetOrCreate(character);
        var resources = new ClientResourceCatalog(Path.Combine(workspace, "work/runtime/sqlite/impact_client_18_0_1_58_idx_f6ca849d0efe.db"),
            ClientPlayerAttributeCatalog.CurrentGameSha256, ClientPlayerAttributeCatalog.CurrentPackageIndexSha256);
        var catalog = new ClientNewbieBenefitCatalog(resources);
        var row = catalog.Definitions.Values.OrderBy(r => r.Id).First();
        var day = DateOnly.FromDateTime(DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(8)).DateTime).DayNumber;
        var groups = before.NewbieBenefits.Groups.ToDictionary();
        var prior = groups.GetValueOrDefault(row.Group);
        groups[row.Group] = new(day, checked((prior?.TotalDays ?? 0) + 1), 1);
        var after = before with { NewbieBenefits = before.NewbieBenefits with { Groups = groups,
            Claimed = before.NewbieBenefits.Claimed.Append(row.Id).Distinct().Order().ToArray() } };
        using (var tx = db.BeginTransaction())
        {
            BusinessDatabase.RequireOwner(db, tx, character.AccountId, character.Id);
            CharacterExperienceStore.SaveProfile(db, tx, character.Id, before, after, preserveHealth: true);
            tx.Commit();
        }
        using var reloadedConnection = BusinessDatabase.Open(settings.Business);
        var reloaded = CharacterProfilePersistence.Read(reloadedConnection, null, character.Id)
            ?? throw new InvalidDataException("Persisted profile missing.");
        var snapshot = new CharacterAssetSnapshot(new([], []), reloaded, 0, 0, 0);
        if (!reloaded.NewbieBenefits.Claimed.SequenceEqual(after.NewbieBenefits.Claimed)
            || reloaded.NewbieBenefits.Groups.GetValueOrDefault(row.Group) != groups[row.Group]
            || catalog.State(snapshot, row) != 3 || catalog.Ready(snapshot, row))
            throw new InvalidDataException("Claim/day state lost after committed SaveProfile and fresh reload.");
        Console.WriteLine($"PASS benefit persistence: character={character.Id}; saved/reloaded claim state=3; ready=false; login counters retained; account and progress preserved.");
    }
    private sealed record Credentials(string Account, string Password);
}
