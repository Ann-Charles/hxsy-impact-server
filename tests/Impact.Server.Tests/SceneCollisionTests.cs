using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;
using Microsoft.Data.Sqlite;

internal static class SceneCollisionTests
{
    internal static SceneCollisionMap OpenMap() => new(new(0, 0, 256, 256, 0x40, new byte[256 * 256]));
    internal static SceneCollisionMap Wall(int halfX, byte mask = 0x40)
    {
        var cells = new byte[256 * 256];
        for (var y = 0; y < 512; y++) cells[(halfX + y * 512) >> 2] |= (byte)(mask >> (2 * (halfX & 3)));
        return mask == 0x40 ? new(new(0, 0, 256, 256, mask, cells))
            : new(new(0, 0, 256, 256, 0x40, new byte[cells.Length]), new(0, 0, 256, 256, mask, cells));
    }
    public static Task Run()
    {
        foreach (var mask in new byte[] { 0x40, 0x80 })
        {
            var map = Wall(20, mask);
            Require(!map.IsBlocked(new(9.9375f, 20)) && map.IsBlocked(new(10, 20)) && !map.IsBlocked(new(10.5f, 20)), "Half-cell mask orientation differs.");
            var clipped = map.ClipMove(new(1, 20), new(200, 20));
            Require(clipped.Blocked && clipped.Position == new ScenePoint(9.9375f, 20), "Long move skipped a thin wall.");
            Require(map.ClipMove(new(20, 20), new(1, 20)).Position == new ScenePoint(10.5625f, 20), "Reverse wire stop entered the wall.");
        }
        var corner = new SceneCollisionMap(new(0, 0, 4, 4, 0x40, new byte[16]), patches: [new(1, 1, 0, 1, 1, [true])]);
        Require(corner.ClipMove(new(.25f, .25f), new(2, 2)).Position == new ScenePoint(.4375f, .4375f), "Diagonal corner cutting ignored a touched neighbour.");
        var open = OpenMap();
        Require(open.ClipMove(new(250, 3), new(300, 3)).Position == new ScenePoint(255.9375f, 3), "Map edge did not truncate displacement.");
        Require(open.ClipMove(new(1, 2), new(1, 255)).Position == new ScenePoint(1, 255), "Unobstructed vertical move changed.");
        Require(open.ClipMove(new(1, 2), new(1, -20)).Position == new ScenePoint(1, .0625f), "Negative map boundary changed.");
        Require(open.ClipMove(new(float.NaN, 0), new(3, 3)).Blocked, "Nonfinite source was admitted.");
        var patch = new SceneCollisionMap(new(0, 0, 8, 8, 0x40, new byte[64]), patches: [new(22, 4, 6, 2, 2, [false, true, false, false])]);
        _ = new SceneCollisionPatch(33, 1, 1, 0, 0, []);
        Require(!patch.IsBlocked(new(2, 3)) && patch.IsBlocked(new(2.5f, 3)) && !patch.IsBlocked(new(2.5f, 3.5f)), "Dynamic row-major patch orientation differs.");
        var payload = Payload("copied.smp", 8, 8);
        var definition = ClientSmpReader.Read(payload);
        Require(definition.HeaderLabelRaw == "copied.smp" && definition.GridLength == 64 && definition.CreateGrid(payload, 0x80).BlockMask == 0x80, "Header label was used as package identity or mask role.");
        Reject(() => ClientSmpReader.Read(payload[..^1]));
        var invalid = payload.ToArray(); invalid[2] = (byte)'X'; Reject(() => ClientSmpReader.Read(invalid));
        VerifyStore(payload);
        VerifyCanonicalMaps();
        return Task.CompletedTask;
    }
    private static void VerifyStore(byte[] payload)
    {
        using var temporary = new SqliteTestDirectory("scene-collision-tests");
        var path = Path.Combine(temporary.Path, "reference.db");
        using (var db = new SqliteConnection($"Data Source={path};Pooling=False"))
        {
            db.Open(); using var q = db.CreateCommand();
            q.CommandText = "ATTACH DATABASE $path AS reference;"; q.Parameters.AddWithValue("$path", Path.GetFullPath("work/runtime/sqlite/impact_client_18_0_1_58.db")); q.ExecuteNonQuery(); q.Parameters.Clear();
            q.CommandText = """
                CREATE TABLE dataset AS SELECT * FROM reference.dataset;
                CREATE TABLE source_tables AS SELECT * FROM reference.source_tables WHERE table_name IN ('S002.ini','S003.ini');
                CREATE TABLE source_payloads AS SELECT * FROM reference.source_payloads WHERE source_id IN (SELECT id FROM source_tables);
                CREATE TABLE source_layouts AS SELECT * FROM reference.source_layouts WHERE source_id IN (SELECT id FROM source_tables);
                CREATE TABLE field_dictionary AS SELECT * FROM reference.field_dictionary WHERE source_id IN (SELECT id FROM source_tables);
                CREATE TABLE scene_globe_data AS SELECT * FROM reference.scene_globe_data WHERE source_id IN (SELECT id FROM source_tables);
                CREATE TABLE scene_dynamic_block AS SELECT * FROM reference.scene_dynamic_block WHERE source_id IN (SELECT id FROM source_tables);
                CREATE TABLE source_extra_fields AS SELECT * FROM reference.source_extra_fields WHERE source_id IN (SELECT id FROM source_tables);
                PRAGMA user_version=5; PRAGMA application_id=1213748036;
                """; q.ExecuteNonQuery();
            q.CommandText = "PRAGMA table_info(scene_globe_data);"; var columns = new List<string>(); using (var r = q.ExecuteReader()) while (r.Read()) columns.Add(r.GetString(1));
            if (columns.Contains(ClientSceneCollisionFieldEvidence.Column))
            {
                q.CommandText = "ALTER TABLE scene_globe_data RENAME COLUMN collision_resource_name_raw TO field_005; UPDATE field_dictionary SET sql_column='field_005',meaning_status='unverified' WHERE sql_table='scene_globe_data' AND source_column=5;"; q.ExecuteNonQuery();
            }
        }
        var before = new ClientResourceCatalog(path, Game, Index).GetSceneSection("S002", "globe_data").Single().Fields.ToArray();
        ClientCollisionResourceInput Input(string name, byte[] bytes) => new(name, ClientPackageResourceIndex.ResourceHash(ClientSceneCollisionResourceStore.VirtualPath(name)).ToString("x16"),
            Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant(), "synthetic-container", new string('a', 64), 0, 1, "00000000", "00000000", bytes);
        var dynamicBefore = new ClientResourceCatalog(path, Game, Index).GetSceneSection("S003", "dynamic_block").Select(r => string.Join('|', r.Fields)).ToArray();
        var one = Input("s002.smp", payload);
        Require(ClientSceneCollisionResourceStore.Append(path, Game, Index, [one]) == 1
            && ClientSceneCollisionResourceStore.Append(path, Game, Index, [one]) == 0, "Collision append was not additive/idempotent.");
        var catalog = new ClientResourceCatalog(path, Game, Index);
        Require(before.SequenceEqual(catalog.GetSceneSection("S002", "globe_data").Single().Fields)
            && catalog.GetSceneCollisionResource("S002.smp")!.Definition.HeaderLabelRaw == "copied.smp", "Field rename changed original scene bytes or copied labels lost valid identity.");
        Require(dynamicBefore.SequenceEqual(catalog.GetSceneSection("S003", "dynamic_block").Select(r => string.Join('|', r.Fields))), "Dynamic semantic migration changed source masks/overflow fields.");
        Reject(() => ClientSceneCollisionResourceStore.Append(path, Game, Index, [one with { ResourceHash = "0000000000000000" }]));
        var changed = payload.ToArray(); changed[^1] = 64;
        Reject(() => ClientSceneCollisionResourceStore.Append(path, Game, Index, [Input("s003.smp", payload), Input("s002.smp", changed)]));
        Require(catalog.GetSceneCollisionResource("s003.smp") is null, "Failed append published half a batch.");
        Require(new ClientSceneCollisionCatalog(catalog).Get("missing") is { Map: null, Reason: not null }, "Unknown scene silently received an open collision map.");
        temporary.Complete();
    }
    private static void VerifyCanonicalMaps()
    {
        var resources = new ClientResourceCatalog("work/runtime/sqlite/impact_client_18_0_1_58.db", Game, Index);
        var catalog = new ClientSceneCollisionCatalog(resources);
        foreach (var key in new[] { "S002", "S003", "S004", "S122", "S9034" })
        {
            var selected = catalog.Get(key);
            Require(selected.Map is not null, $"Current {key} collision failed: {selected.Reason}");
            var map = selected.Map!; var tested = false;
            // Find a real half-cell wall with open cells immediately on both sides.
            for (var y = 0; y < map.Grid.Height * 2 && !tested; y++)
                for (var x = 1; x < map.Grid.Width * 2 - 1; x++)
                {
                    var middle = new ScenePoint(x * .5f, y * .5f + .25f);
                    var from = new ScenePoint(middle.X - .5f, middle.Y); var to = new ScenePoint(middle.X + .5f, middle.Y);
                    if (!map.IsBlocked(middle) || map.IsBlocked(from) || map.IsBlocked(to)) continue;
                    var result = map.ClipMove(from, to);
                    Require(result.Blocked && result.Position.X < middle.X && !map.IsBlocked(result.Position), $"Current {key} swept move crossed a real wall.");
                    tested = true; break;
                }
            Require(tested, $"Current {key} did not provide a real thin-wall case.");
        }
    }
    private static byte[] Payload(string label, ushort width, ushort height)
    {
        using var stream = new MemoryStream(); using var writer = new BinaryWriter(stream, Encoding.ASCII, true);
        foreach (var text in new[] { "SMP2.0", label }) { writer.Write((ushort)text.Length); writer.Write(Encoding.ASCII.GetBytes(text)); }
        writer.Write((short)0); writer.Write((short)0); writer.Write(width); writer.Write(height); writer.Write((uint)(width * height)); writer.Write(new byte[width * height]);
        return stream.ToArray();
    }
    private const string Game = ClientPlayerAttributeCatalog.CurrentGameSha256;
    private const string Index = ClientPlayerAttributeCatalog.CurrentPackageIndexSha256;
    private static void Reject(Action action) { try { action(); } catch (InvalidDataException) { return; } throw new Exception("Invalid collision input was accepted."); }
    private static void Require(bool condition, string reason) { if (!condition) throw new Exception(reason); }
}
