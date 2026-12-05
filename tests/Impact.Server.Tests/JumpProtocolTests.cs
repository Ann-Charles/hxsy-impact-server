using System.Buffers.Binary;
using Impact.Server.Domain;
using Impact.Server.Protocol;

internal static class JumpProtocolTests
{
    internal static Task Run()
    {
        // Independent fixed offsets from C41097 writer 0x1404EB160, not a round-trip through the builder.
        var body = new byte[8];
        BinaryPrimitives.WriteUInt16LittleEndian(body, 62005);
        WriteFloat(body, 2, -1.25f);
        BinaryPrimitives.WriteUInt16LittleEndian(body.AsSpan(6), 0x1234);
        var request = JumpRequests.ParseAction(body);
        Require(request.SkillId == 62005 && request.Heading == -1.25f && request.Field16 == 0x1234,
            "Short skill-action offsets differ");
        for (var end = 0; end < body.Length; end++)
            Expect<InvalidDataException>(() => JumpRequests.ParseAction(body[..end]));
        Expect<InvalidDataException>(() => JumpRequests.ParseAction([.. body, 0]));

        // Reader 0x141134390 and the XMM1/2/3 bridge loads establish these fields, not XYZ coordinates.
        var packet = JumpPackets.AirMotion(0x10203040, 2.5f, 1.25f, 1, 7);
        Require(packet.Length == 20 && BinaryPrimitives.ReadUInt16LittleEndian(packet) == 47983,
            "Air-motion message ID or width differs");
        Require(BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)) == 0x10203040,
            "Air-motion actor offset differs");
        Require(ReadFloat(packet, 6) == 2.5f && ReadFloat(packet, 10) == 1.25f && ReadFloat(packet, 14) == 1,
            "Air-motion float offsets differ");
        Require(BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(18)) == 7,
            "Air-motion mode offset differs");

        var ground = JumpPackets.GroundJump(0x10203040);
        Require(ReadFloat(ground, 6) == 0 && ReadFloat(ground, 10) == 0.88f && ReadFloat(ground, 14) == 0.88f
            && BinaryPrimitives.ReadUInt16LittleEndian(ground.AsSpan(18)) == 4,
            "Observed ground-jump baseline differs");

        // C36684 is a single relative-height float, not coordinates or a jump response.
        var heightBody = new byte[4];
        WriteFloat(heightBody, 0, 3.25f);
        Require(JumpRequests.ParseRelativeHeight(heightBody).RelativeHeight == 3.25f,
            "Jump preflight relative-height width differs");
        WriteFloat(heightBody, 0, -0.5f);
        Require(JumpRequests.ParseRelativeHeight(heightBody).RelativeHeight == -0.5f,
            "The wire codec rewrote a finite relative-height report");
        for (var end = 0; end < heightBody.Length; end++)
            Expect<InvalidDataException>(() => JumpRequests.ParseRelativeHeight(heightBody[..end]));
        Expect<InvalidDataException>(() => JumpRequests.ParseRelativeHeight([.. heightBody, 0]));

        foreach (var invalid in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
        {
            var badRequest = (byte[])body.Clone();
            WriteFloat(badRequest, 2, invalid);
            Expect<InvalidDataException>(() => JumpRequests.ParseAction(badRequest));
            WriteFloat(heightBody, 0, invalid);
            Expect<InvalidDataException>(() => JumpRequests.ParseRelativeHeight(heightBody));
            Expect<ArgumentOutOfRangeException>(() => JumpPackets.AirMotion(1, invalid, 1, 1, 1));
            Expect<ArgumentOutOfRangeException>(() => JumpPackets.AirMotion(1, 1, invalid, 1, 1));
            Expect<ArgumentOutOfRangeException>(() => JumpPackets.AirMotion(1, 1, 1, invalid, 1));
        }
        Require(JumpRequests.ActionMessage == 41097 && JumpRequests.GroundJumpSkill == 62005
            && JumpRequests.AirJumpSkill == 62006 && JumpRequests.RelativeHeightMessage == 36684,
            "Jump request constants differ");
        VerifySkillAnimationPackets();
        VerifyLocalFlightPolicy();
        VerifyElevatedSurfacePolicy();
        return Task.CompletedTask;
    }

    private static void VerifySkillAnimationPackets()
    {
        // Independent offsets from readers 0x14113DFD0/0x14113DC80/0x14113E100.
        foreach (var skill in new ushort[] { 62005, 62006 })
        {
            var start = JumpPackets.SkillStart(skill);
            Require(start.Length == 14 && BinaryPrimitives.ReadUInt16LittleEndian(start) == 40994
                && BinaryPrimitives.ReadUInt16LittleEndian(start.AsSpan(2)) == skill,
                "Jump skill-start ID/width differs");
            Require(BinaryPrimitives.ReadUInt32LittleEndian(start.AsSpan(4)) == 0
                && BinaryPrimitives.ReadUInt32LittleEndian(start.AsSpan(8)) == 0
                && start[12] == 1 && start[13] == 0, "Jump skill-start fields differ");

            var action = JumpPackets.SkillAction(0x10203040, skill, 12.5f, -3.25f, 2.75f);
            Require(action.Length == 39 && BinaryPrimitives.ReadUInt16LittleEndian(action) == 16863
                && BinaryPrimitives.ReadUInt32LittleEndian(action.AsSpan(2)) == 0x10203040
                && BinaryPrimitives.ReadUInt32LittleEndian(action.AsSpan(6)) == 0
                && BinaryPrimitives.ReadUInt16LittleEndian(action.AsSpan(10)) == skill,
                "Jump skill-action cast/target/skill offsets differ");
            Require(BinaryPrimitives.ReadUInt32LittleEndian(action.AsSpan(12)) == 0
                && ReadFloat(action, 16) == 12.5f && ReadFloat(action, 20) == -3.25f
                && ReadFloat(action, 24) == 2.75f
                && BinaryPrimitives.ReadUInt32LittleEndian(action.AsSpan(28)) == (skill == 62005 ? 602u : 603u),
                "Jump skill-action UI/position/animation offsets differ");
            Require(BinaryPrimitives.ReadUInt16LittleEndian(action.AsSpan(32)) == 0
                && BinaryPrimitives.ReadUInt16LittleEndian(action.AsSpan(34)) == 0
                && action[36] == 0 && action[37] == 0 && action[38] == 0,
                "Jump skill-action vectors/tail differ");

            var result = JumpPackets.SkillResult(0xA0B0C0D0, skill);
            Require(result.Length == 26 && BinaryPrimitives.ReadUInt16LittleEndian(result) == 8941
                && BinaryPrimitives.ReadUInt16LittleEndian(result.AsSpan(2)) == skill
                && BinaryPrimitives.ReadUInt32LittleEndian(result.AsSpan(4)) == 0xA0B0C0D0
                && BinaryPrimitives.ReadUInt32LittleEndian(result.AsSpan(8)) == 0xA0B0C0D0,
                "Jump skill-result actor offsets differ");
            Require(BinaryPrimitives.ReadUInt32LittleEndian(result.AsSpan(12)) == 0
                && BinaryPrimitives.ReadUInt32LittleEndian(result.AsSpan(16)) == 1
                && BinaryPrimitives.ReadUInt32LittleEndian(result.AsSpan(20)) == 0
                && result[24] == 0 && result[25] == 1, "Jump skill-result fields differ");
        }
        Expect<ArgumentOutOfRangeException>(() => JumpPackets.SkillAction(0, 62006, 0, 0, 0));
        Expect<ArgumentOutOfRangeException>(() => JumpPackets.SkillResult(0, 62006));
        foreach (var invalidSkill in new ushort[] { 0, 62007, 62009, ushort.MaxValue })
        {
            Expect<ArgumentOutOfRangeException>(() => JumpPackets.SkillStart(invalidSkill));
            Expect<ArgumentOutOfRangeException>(() => JumpPackets.SkillAction(1, invalidSkill, 0, 0, 0));
            Expect<ArgumentOutOfRangeException>(() => JumpPackets.SkillResult(1, invalidSkill));
        }
        foreach (var invalid in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
        {
            Expect<ArgumentOutOfRangeException>(() => JumpPackets.SkillAction(1, 62006, invalid, 0, 0));
            Expect<ArgumentOutOfRangeException>(() => JumpPackets.SkillAction(1, 62006, 0, invalid, 0));
            Expect<ArgumentOutOfRangeException>(() => JumpPackets.SkillAction(1, 62006, 0, 0, invalid));
        }
    }

    private static void VerifyLocalFlightPolicy()
    {
        var zero = TimeSpan.Zero;
        var flight = new LocalJumpState();
        Require(!flight.TryJump(62006, 0, zero, out _), "Air jump without ground flight was accepted");
        Require(flight.ReportRelativeHeight(0, zero), "Ground preflight was rejected");
        Require(!flight.ReportRelativeHeight(3, zero), "Unconsumed preflight was overwritten");
        Require(flight.TryJump(62005, 0, zero, out var ground) && ground == new JumpMotion(0, .88f, .88f, 4),
            "Ground flight did not use its original one-use report");
        Require(!flight.TryJump(62005, 0, zero, out _), "Preflight was reused");

        // Independent parabola: at .2 seconds, h=15.4*.2-17.5*.2^2=2.38, v=8.4.
        // One local impulse gives v=23.8, so the client's parameter is 2*23.8/35=1.36.
        var ascending = TimeSpan.FromSeconds(.2);
        Require(flight.ReportRelativeHeight(2.38f, ascending), "Ascending report was rejected");
        Require(flight.TryJump(62006, 0, ascending, out var air), "First ascending air jump was rejected");
        Near(air.RelativeHeight, 2.38f);
        Near(air.VelocityParameter, 1.36f);
        Require(air.ActivationParameter == air.VelocityParameter && air.Mode == 4 && flight.AirJumpUsed,
            "Local air motion activation/mode or quota differs");
        var packet = JumpPackets.Jump(0x10203040, air);
        Require(packet.Length == 20 && ReadFloat(packet, 6) == 2.38f
            && ReadFloat(packet, 10) == air.VelocityParameter && ReadFloat(packet, 14) == air.ActivationParameter
            && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(18)) == 4,
            "Dynamic jump did not retain S47983 offsets");

        var duringAir = TimeSpan.FromSeconds(.3);
        Require(flight.ReportRelativeHeight(4.585f, duringAir)
            && !flight.TryJump(62006, 0, duringAir, out _), "A third jump was accepted");
        Require(flight.ReportRelativeHeight(0, duringAir)
            && !flight.TryJump(62005, 0, duringAir, out _), "Spoofed zero height reset the flight quota");
        Require(flight.HasActiveFlight && flight.AirJumpUsed, "Rejected action cleared the active flight");
        // Positive landing root is ~1.453 seconds after the second jump, not .88 seconds.
        var beforeLanding = TimeSpan.FromSeconds(1.5);
        Require(flight.ReportRelativeHeight(0, beforeLanding)
            && !flight.TryJump(62005, 0, beforeLanding, out _), "Second jump expired using ground duration");
        var afterLanding = TimeSpan.FromSeconds(2);
        Require(flight.ReportRelativeHeight(0, afterLanding) && !flight.AirJumpUsed
            && flight.TryJump(62005, 0, afterLanding, out _), "Landing did not restore ground jump quota");
        Require(flight.ReportRelativeHeight(2.38f, afterLanding + ascending)
            && flight.TryJump(62006, 0, afterLanding + ascending, out _), "Next flight lost its air jump");

        // Descent must still allow the first air jump: v(.675)=-8.225; local reset uses +15.4.
        var descendingFlight = new LocalJumpState();
        StartGround(descendingFlight, zero);
        var descending = TimeSpan.FromSeconds(.675);
        var fallingAir = default(JumpMotion);
        Require(descendingFlight.ReportRelativeHeight(2.4215625f, descending)
            && descendingFlight.TryJump(62006, 0, descending, out fallingAir),
            "First air jump during descent was rejected");
        Near(fallingAir.VelocityParameter, .88f);
        Require(fallingAir.RelativeHeight > 0 && fallingAir.Mode == 4, "Descent jump has no positive origin");

        // A late/lost preflight cannot be reused; unknown fields also consume their report.
        var stale = new LocalJumpState();
        Require(stale.ReportRelativeHeight(0, zero)
            && !stale.TryJump(62005, 0, TimeSpan.FromMilliseconds(251), out _), "Stale report was accepted");
        Require(!stale.TryJump(62005, 0, TimeSpan.FromMilliseconds(251), out _), "Stale report survived rejection");
        var atOne = TimeSpan.FromSeconds(1);
        Require(stale.ReportRelativeHeight(0, atOne) && !stale.TryJump(62005, 1, atOne, out _)
            && !stale.TryJump(62005, 0, atOne, out _), "Invalid action retained a reusable preflight");
        Require(stale.ReportRelativeHeight(0, atOne) && !stale.TryJump(62009, 0, atOne, out _),
            "Unsupported skill was accepted");
        Require(!stale.ReportRelativeHeight(0, zero), "Reversed session clock was accepted");

        var forged = new LocalJumpState();
        StartGround(forged, zero);
        Require(forged.ReportRelativeHeight(8, ascending) && !forged.TryJump(62006, 0, ascending, out _)
            && !forged.AirJumpUsed, "Inconsistent height changed flight state");
        Require(forged.ReportRelativeHeight(2.38f, ascending)
            && forged.TryJump(62006, 0, ascending, out _), "Rejected height spent the air quota");
        foreach (var invalid in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
            Require(!new LocalJumpState().ReportRelativeHeight(invalid, zero), "Invalid height was retained");
        var atApex = new LocalJumpState();
        StartGround(atApex, zero);
        var apex = TimeSpan.FromSeconds(.44);
        var apexAir = default(JumpMotion);
        Require(atApex.ReportRelativeHeight(3.388f, apex) && atApex.TryJump(62006, 0, apex, out apexAir),
            "Air jump at apex was rejected");
        Near(apexAir.VelocityParameter, .88f);
        Require(air.VelocityParameter > apexAir.VelocityParameter, "Air velocity ignored flight phase");
    }

    private static void VerifyElevatedSurfacePolicy()
    {
        // C36684 measures height above terrain, not distance from the supporting roof.
        // Include roofs, the logged water offset and a deeper signed origin whose
        // airborne height remains negative; none are per-map policy exceptions.
        foreach (var roof in new[] { 7.915f, 24f, -1.8f, -8f })
        {
            var flight = new LocalJumpState();
            Require(flight.ReportRelativeHeight(roof, TimeSpan.Zero)
                && flight.TryJump(62005, 0, TimeSpan.Zero, out var ground)
                && ground == new JumpMotion(roof, .88f, .88f, 4),
                "Grounded roof jump lost its terrain-relative origin");
            var ascent = TimeSpan.FromSeconds(.2);
            var air = default(JumpMotion);
            Require(flight.ReportRelativeHeight(roof + 2.38f, ascent)
                && flight.TryJump(62006, 0, ascent, out air)
                && air.RelativeHeight == roof + 2.38f,
                "Roof air jump compared its height with terrain zero");
            Near(air.VelocityParameter, 1.36f);
            var wire = JumpPackets.Jump(1, air);
            Require(ReadFloat(wire, 6) == roof + 2.38f,
                "Roof origin was not retained in S47983");
            var duringAir = TimeSpan.FromSeconds(.3);
            Require(flight.ReportRelativeHeight(roof, duringAir)
                && !flight.TryJump(62005, 0, duringAir, out _)
                && flight.AirJumpUsed, "Roof height reset the active double-jump quota");
            var beforeLanding = TimeSpan.FromSeconds(1.65);
            Require(flight.ReportRelativeHeight(roof, beforeLanding)
                && !flight.TryJump(62005, 0, beforeLanding, out _),
                "Roof double jump expired before returning to its support surface");
            var landed = TimeSpan.FromSeconds(1.66);
            Require(flight.ReportRelativeHeight(roof, landed)
                && flight.TryJump(62005, 0, landed, out _) && !flight.AirJumpUsed,
                "Roof elevation incorrectly extended double-jump airtime");

            var single = new LocalJumpState();
            Require(single.ReportRelativeHeight(roof, TimeSpan.Zero)
                && single.TryJump(62005, 0, TimeSpan.Zero, out _), "Roof first jump failed");
            Require(single.ReportRelativeHeight(roof, TimeSpan.FromSeconds(.879))
                && !single.TryJump(62005, 0, TimeSpan.FromSeconds(.879), out _),
                "Roof first jump expired early");
            Require(single.ReportRelativeHeight(roof + 1, TimeSpan.FromSeconds(.881))
                && single.TryJump(62005, 0, TimeSpan.FromSeconds(.881), out var next)
                && next.RelativeHeight == roof + 1,
                "Landing failed to permit a new supporting surface origin");
        }
    }

    private static void StartGround(LocalJumpState state, TimeSpan now)
    {
        Require(state.ReportRelativeHeight(0, now) && state.TryJump(62005, 0, now, out _),
            "Could not start a synthetic ground flight");
    }

    private static void Near(float actual, float expected)
    {
        Require(Math.Abs(actual - expected) < .00001f, "Local analytical jump parameter differs");
    }

    private static void WriteFloat(byte[] bytes, int offset, float value) =>
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(offset), BitConverter.SingleToInt32Bits(value));

    private static float ReadFloat(byte[] bytes, int offset) =>
        BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(offset)));

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void Expect<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new InvalidOperationException($"Expected {typeof(T).Name}.");
    }
}
