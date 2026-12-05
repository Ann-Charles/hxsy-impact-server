using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;

internal static partial class FiveServiceLiveProtocolTests
{
    internal static async Task SceneGatewayBoundaryProposal()
    {
        var resources = Resources();
        var catalog = new ClientSceneGatewayCatalog(resources);
        var gates = catalog.Get(609);
        var rawLeaves = resources.GetSceneSection("S609", "gateway_area").Where(row => row.Fields.Length == 13 && row.Fields[3] == "1").ToArray();
        var qualified = gates.Gateways.Where(gateway => gateway.FiresOnLeave).ToArray();
        Require(qualified.Length > 0 && qualified.All(gateway => !gateway.RequiresNativeActivation), "Canonical exit/stop gateway family was not admitted independently of native confirmations.");
        var results = new List<object>();
        foreach (var gateway in qualified)
        {
            var row = rawLeaves.Single(value => value.ClientKey == gateway.Id.ToString(System.Globalization.CultureInfo.InvariantCulture));
            var outside = new ScenePoint(gateway.Center.X + gateway.Radius + 1, gateway.Center.Y);
            Require(!gateway.Contains(outside) && gateway.Contains(gateway.Center), "Canonical boundary geometry was relaxed.");
            var initial = SceneGatewayBoundaryPolicy.Observe(true, false, gateway.Contains(outside));
            Require(!initial.Fires && !initial.Occupied, "A first observation outside fabricated a leave source.");
            var inside = SceneGatewayBoundaryPolicy.Observe(true, initial.Occupied, gateway.Contains(gateway.Center));
            Require(inside.Occupied && !inside.Fires, "A leave family fired on entry.");
            var pending = SceneGatewayBoundaryPolicy.Observe(true, inside.Occupied, gateway.Contains(outside));
            Require(pending.Occupied && pending.Fires, "A real exit was dropped before capture.");
            Require(SceneGatewayBoundaryPolicy.Observe(true, pending.Occupied, false).Fires,
                "An aborted/uncommitted original boundary was consumed before joint completion.");
            var committed = SceneGatewayBoundaryPolicy.CommittedOccupancy(true);
            Require(!committed && !SceneGatewayBoundaryPolicy.Observe(true, committed, false).Fires,
                "A confirmed leave produced duplicate roots on the unchanged outside position.");
            var reentry = SceneGatewayBoundaryPolicy.Observe(true, committed, true);
            Require(!reentry.Fires && SceneGatewayBoundaryPolicy.Observe(true, reentry.Occupied, false).Fires,
                "A second genuine visit could not produce its own exit.");
            results.Add(new { gateway.Id, gateway.EventId, gateway.Center, gateway.Radius, RawMode = row.Fields[3] });
        }
        var enter = gates.Gateways.First(gateway => !gateway.FiresOnLeave && !gateway.RequiresNativeActivation);
        var firstEnter = SceneGatewayBoundaryPolicy.Observe(false, false, enter.Contains(enter.Center));
        Require(firstEnter.Fires && !firstEnter.Occupied && SceneGatewayBoundaryPolicy.CommittedOccupancy(false),
            "Original enter qualification or joint-completion baseline changed.");
        Require(!SceneGatewayBoundaryPolicy.Observe(false, true, true).Fires
            && !SceneGatewayBoundaryPolicy.Observe(false, true, false).Occupied,
            "Entry repeated without leaving, or failed to re-arm outside.");
        var native = catalog.Get(2).Gateways.Single(gateway => gateway.Id == 11);
        Require(native.RequiresNativeActivation && !native.FiresOnLeave, "Native confirmation was silently changed to an automatic boundary.");
        var evidence = Path.GetFullPath(Environment.GetEnvironmentVariable("HXSY_EXISTING_QUEST_EVIDENCE")
            ?? throw new InvalidDataException("Select a gateway boundary evidence directory."));
        Directory.CreateDirectory(evidence);
        await File.WriteAllTextAsync(Path.Combine(evidence, "scene-gateway-boundary.json"), JsonSerializer.Serialize(new
        {
            Map = 609, RawLeaveCount = rawLeaves.Length, QualifiedLeaveCount = qualified.Length, Leaves = results,
            Diagnostics = gates.Diagnostics,
            Boundary = "Canonical geometry and production-policy replay only; no account, persistent write, live movement or native callback claim."
        }, new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine($"PASS canonical enter/leave boundary policy; {qualified.Length}/{rawLeaves.Length} exit definitions qualified; unknown flags preserved.");
    }
}
