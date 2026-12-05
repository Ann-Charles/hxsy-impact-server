using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Domain.Quests;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;

internal static partial class FiveServiceLiveProtocolTests
{
    internal static async Task PlayerReviveGeometryProposal()
    {
        var accountId = RequiredIdentity("HXSY_REVIVE_EXPECT_ACCOUNT");
        var characterId = RequiredIdentity("HXSY_REVIVE_EXPECT_CHARACTER");
        var evidence = Path.GetFullPath(Environment.GetEnvironmentVariable("HXSY_EXISTING_QUEST_EVIDENCE")
            ?? throw new InvalidDataException("Select the revive geometry evidence directory."));
        Directory.CreateDirectory(evidence);
        CharacterInitialProfile profile;
        CharacterLocation location;
        await using (var settings = BusinessRuntimeSettings.Load(Directory.GetCurrentDirectory()))
        {
            Require(settings.Business.IsPostgres && !settings.Business.IsArchive, "The detached replay requires the selected development PG target.");
            var character = new CharacterStore(settings.Business).List(accountId).Single(value => value.Id == characterId);
            Require(HasConfirmedArchiveRelease(settings.Business, character), "Revive replay requires the actual Confirmed offline checkpoint.");
            using (var db = BusinessDatabase.Open(settings.Business, readOnly: true))
            using (var tx = db.BeginTransaction(deferred: true, readOnly: true))
            {
                profile = new CharacterAssetReadContext(db, tx, accountId, characterId).Profile;
                using var command = db.CreateCommand(); command.Transaction = tx;
                command.CommandText = "SELECT map_client_id,scene_key,instance_id,position_x,position_y,updated_utc_ms FROM character_locations WHERE character_id=@id;";
                command.Parameters.AddWithValue("@id", characterId);
                using (var reader = command.ExecuteReader())
                {
                    Require(reader.Read(), "The retained character has no actual location checkpoint.");
                    location = new(checked((ushort)reader.GetInt32(0)), reader.GetString(1), reader.GetInt64(2),
                        new((float)reader.GetDouble(3), (float)reader.GetDouble(4)), reader.GetInt64(5));
                }
                tx.Commit();
            }
            Require(HasConfirmedArchiveRelease(settings.Business, character), "A new owner appeared during the read; no detached replay was started.");
        }
        var baseline = new { AccountId = accountId, CharacterId = characterId, profile.CurrentHp,
            profile.QuestRevivePoint, Location = location, CapturedUtc = DateTimeOffset.UtcNow };
        var options = new JsonSerializerOptions { WriteIndented = true };
        await File.WriteAllTextAsync(Path.Combine(evidence, "actual-revive-baseline.json"), JsonSerializer.Serialize(baseline, options));
        Require(profile.CurrentHp == 0 && location.MapClientId == 11074 && location.SceneKey == "S11074",
            "The actual retained checkpoint no longer reproduces the reported dead-login map; no profile/location was manufactured.");

        var resources = Resources();
        var catalog = new ClientPlayerReviveCatalog(resources);
        var scene = new SceneInstanceKey(location.SceneKey, location.InstanceId);
        var selected = catalog.Resolve(profile, location.MapClientId, scene);
        Require(selected.NodeId == 11 && selected.Position == new ScenePoint(138.055f, 93.7764f),
            "The actual dead-login input did not select its canonical REVIVE geometry4.");
        Require(resources.GetSceneSection(location.SceneKey, "position").Count == 0,
            "The canonical regression case unexpectedly gained a position fallback.");
        var areas = resources.GetSceneSection(location.SceneKey, "revive_area");
        var geometry = resources.GetSceneSection(location.SceneKey, "event_area");
        var originalArea = areas.Single();
        var originalGeometry = geometry.Single(row => row.ClientId == 4 && row.Fields[6] == "REVIVE");
        var saved = profile with { QuestRevivePoint = new QuestRevivePoint(location.MapClientId, 11) };
        var unsaved = profile with { QuestRevivePoint = null };
        Require(ClientPlayerReviveCatalog.ResolveSources(saved, location.MapClientId, location.SceneKey, areas, geometry) == selected,
            "A saved logical revive key was mistaken for the geometry/editor key.");
        var rejections = new List<object>();
        Reject("wrong-current-scene", () => catalog.Resolve(profile, location.MapClientId, new("S609", location.InstanceId)));
        Reject("missing-revive-reference", () => Resolve(unsaved, [], geometry));
        Reject("unknown-saved-logical-key-does-not-switch", () => Resolve(profile with { QuestRevivePoint = new(location.MapClientId, uint.MaxValue) }, areas, geometry));
        Reject("missing-revive-geometry", () => Resolve(saved, areas, geometry.Where(row => row != originalGeometry).ToArray()));
        Reject("duplicate-revive-geometry", () => Resolve(saved, areas, geometry.Append(originalGeometry).ToArray()));
        Reject("wrong-kind-same-key", () => Resolve(saved, areas, geometry.Select(row => row == originalGeometry ? Field(row, 6, "NORMAL") : row).ToArray()));
        Reject("invalid-XY", () => Resolve(saved, areas, geometry.Select(row => row == originalGeometry ? Field(row, 1, "NaN") : row).ToArray()));
        Reject("out-of-wire-XY", () => Resolve(saved, areas, geometry.Select(row => row == originalGeometry ? Field(row, 2, "65535") : row).ToArray()));
        Reject("duplicate-logical-reference", () => Resolve(saved, areas.Append(originalArea).ToArray(), geometry));
        Reject("unsupported-reference-layout", () => Resolve(unsaved, [originalArea with { Fields = originalArea.Fields.Take(2).ToArray() }], geometry));
        Reject("invalid-geometry-layout", () => Resolve(saved, areas, geometry.Select(row => row == originalGeometry
            ? row with { Fields = row.Fields.Take(8).ToArray() } : row).ToArray()));
        var badFirst = Field(Field(originalArea, 1, "12"), 2, "4294967295") with { SourceRow = originalArea.SourceRow - 1 };
        var mixed = new[] { badFirst, originalArea };
        Require(Resolve(unsaved, mixed, geometry).Position == selected.Position,
            "Source-order default stopped on a structurally valid but broken first geometry.");
        Reject("explicit-saved-broken-point-does-not-switch", () => Resolve(profile with { QuestRevivePoint = new(location.MapClientId, 12) }, mixed, geometry));
        Reject("explicit-saved-invalid-reference-does-not-switch", () => Resolve(profile with { QuestRevivePoint = new(location.MapClientId, 12) },
            [Field(badFirst, 2, "not-an-id"), originalArea], geometry));
        Require(Resolve(saved, areas, geometry.Append(Field(originalGeometry, 6, "NORMAL"))
            .Append(Field(originalGeometry, 6, "GATEWAY")).ToArray()) == selected,
            "Separate kind-specific geometry maps became a false ambiguity.");

        var sameFamily = new List<object>();
        foreach (var map in new ushort[] { 2, 609, 613 })
        {
            var key = resources.GetSceneForMap(map)!;
            var point = catalog.Resolve(unsaved, map, new(key));
            sameFamily.Add(new { Map = map, Point = point });
        }
        var oldPosition = new ClientScenePositionCatalog(resources).Get("S002").Positions.Single(row => row.Id == 11);
        var actualRevive = catalog.Resolve(unsaved, 2, new("S002"));
        Require(oldPosition.KindCode == 830 && oldPosition.Position != actualRevive.Position,
            "The regression did not distinguish the unrelated position11 from REVIVE geometry13.");
        await File.WriteAllTextAsync(Path.Combine(evidence, "revive-geometry-proposal.json"), JsonSerializer.Serialize(new
        {
            Baseline = baseline, Selected = selected, SameFamily = sameFamily, Rejections = rejections,
            S002UnrelatedPosition = oldPosition, S002ActualRevive = actualRevive,
            Boundary = "Actual retained released dead profile/location read only, then detached canonical resolver and malformed-source checks. No login, PG write, HP/location change, revive transaction or client acceptance claim."
        }, options));
        Console.WriteLine($"PASS actual released dead-login revive geometry; 4 canonical maps, {rejections.Count} diagnosed negative cases; no persistent change.");

        PlayerRevivePoint Resolve(CharacterInitialProfile input, IReadOnlyList<ClientResourceRow> source, IReadOnlyList<ClientResourceRow> shapes)
            => ClientPlayerReviveCatalog.ResolveSources(input, location.MapClientId, location.SceneKey, source, shapes);
        static ClientResourceRow Field(ClientResourceRow row, int index, string value)
        {
            var fields = row.Fields.ToArray(); fields[index] = value; return row with { Fields = fields };
        }
        void Reject(string name, Action action)
        {
            try { action(); }
            catch (InvalidDataException error) { rejections.Add(new { Name = name, Diagnostic = error.Message }); return; }
            throw new InvalidOperationException("Malformed revive source accepted: " + name);
        }
    }
}
