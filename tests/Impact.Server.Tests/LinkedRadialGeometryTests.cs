using System.Buffers.Binary;
using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static class LinkedRadialGeometryTests
{
    // Pure geometry/wire contracts only. These are not retained-account combat
    // acceptance and do not synthesize learning, owner state or live damage.
    public static void Run(ClientResourceCatalog resources)
    {
        var catalog = new ClientTargetedSkillCatalog(resources);
        var parent = catalog.Get(52789, 1) ?? throw new InvalidOperationException("Current radial parent missing.");
        var child = catalog.GetTriggered(52790, 1, out var reason)
            ?? throw new InvalidOperationException("Current radial child missing: " + reason);
        var pattern = CandidateLinkedRadialSpell.Read(parent, child, ClientSpellFieldEvidence.ExecutionProjectileVisualIndex);
        Require(pattern.RayCount == 5 && pattern.CircularDistribution && pattern.SpreadDegrees == 0
            && pattern.Original49Raw == "15", "Current shape13 controls were conflated with hits or lifetime.");
        var center = new ScenePoint(100, 100);
        var heading = new ScenePoint(2, 0);
        var ends = pattern.Endpoints(center, heading);
        Require(ends.Count == 5 && Near(ends[0], new(135, 100))
            && ends.All(point => Math.Abs(Distance(point, center) - 35) < .001f)
            && !Near(ends[0], ends[^1]), "Full circle duplicated an endpoint or lost range/heading.");
        var fan = (pattern with { RayCount = 3, CircularDistribution = false }).Endpoints(center, heading);
        var diagonal = 35 / MathF.Sqrt(2);
        Require(Near(fan[0], new(100 - diagonal, 100 - diagonal)) && Near(fan[1], new(135, 100))
            && Near(fan[2], new(100 - diagonal, 100 + diagonal)), "Zero original48 lost the current 270-degree fan.");
        var spread = (pattern with { RayCount = 3, SpreadDegrees = 90 }).Endpoints(center, new(0, 1));
        Require(Near(spread[0], new(100 + diagonal, 100 + diagonal)) && Near(spread[1], new(100, 135))
            && Near(spread[2], new(100 - diagonal, 100 + diagonal)), "Explicit spread lost its centered heading rotation.");
        Reject(() => pattern.Endpoints(center, new(0, 0)), "Zero direction accepted.");
        Reject(() => CandidateLinkedRadialSpell.Read(parent, child with { Kind = 6 },
            ClientSpellFieldEvidence.ExecutionProjectileVisualIndex), "NPC child entered the player linked family.");
        var unknown = child.RawFields.ToArray(); unknown[49] = "1";
        Reject(() => CandidateLinkedRadialSpell.Read(parent, child with { RawFields = unknown },
            ClientSpellFieldEvidence.ExecutionProjectileVisualIndex), "Unqualified controls were ignored.");

        var initial = CharacterInitialProfile.Create(4);
        Require(PlayerOffensiveCacheSnapshot.TryCreate(initial, out var cache), "Geometry test source cache missing.");
        var profile = new ScenePlayerTargetSkillProfile(child, new(1, 1, 1, 0, 100, 100, 0), cache!, [], 0, 0,
            child.MaximumRange, "Pure current radial codec contract");
        var plan = new ScenePlayerTargetSkillPlan(new(1, Guid.NewGuid()), 2, Guid.NewGuid(), 0, 3,
            center, profile, null, [], TimeSpan.Zero) { TriggeredAction = true, RadialPresentation = new(pattern, ends) };
        var bytes = SkillCastPackets.RadialAction(plan);
        Require(BinaryPrimitives.ReadUInt16LittleEndian(bytes) == SkillCastPackets.ActionMessage
            && BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(28)) == uint.MaxValue
            && BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(32)) == ends.Count,
            "Radial presentation queued a full actor action or lost its X count.");
        var offset = 34;
        foreach (var point in ends)
        {
            Require(BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(offset)) == BitConverter.SingleToUInt32Bits(point.X),
                "Radial X endpoint changed on the wire.");
            offset += 4;
        }
        Require(BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(offset)) == ends.Count, "Radial Y count differs.");
        offset += 2;
        foreach (var point in ends)
        {
            Require(BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(offset)) == BitConverter.SingleToUInt32Bits(point.Y),
                "Radial Y endpoint changed on the wire.");
            offset += 4;
        }
        Require(bytes.Length == offset + 3 && bytes[offset] == 0 && bytes[offset + 1] == 0 && bytes[offset + 2] == 1,
            "Radial message tail restarted native cooldown or changed layout.");
        Reject(() => SkillCastPackets.RadialAction(plan with { RadialPresentation = new(pattern, ends.Take(4).ToArray()) }),
            "A partial radial presentation vector was published.");
        var scalar = SkillCastPackets.TargetAction(3, 2, parent.SkillId, 10, center, parent.AnimationSelector);
        Require(scalar.Length == 39 && BinaryPrimitives.ReadUInt16LittleEndian(scalar.AsSpan(32)) == 0
            && BinaryPrimitives.ReadUInt16LittleEndian(scalar.AsSpan(34)) == 0 && scalar[^1] == 0,
            "Optional radial endpoints changed the ordinary scalar wire contract.");
    }

    private static float Distance(ScenePoint a, ScenePoint b)
        => MathF.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
    private static bool Near(ScenePoint a, ScenePoint b) => Distance(a, b) < .001f;
    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    private static void Reject(Action action, string message)
    {
        try { action(); }
        catch (Exception error) when (error is ArgumentException or InvalidDataException) { return; }
        throw new InvalidOperationException(message);
    }
}
