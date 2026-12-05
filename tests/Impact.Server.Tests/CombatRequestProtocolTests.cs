using System.Buffers.Binary;
using Impact.Server.Protocol;

internal static class CombatRequestProtocolTests
{
    public static Task Run()
    {
        // Independent .58 layout fixture. Keep the full signed-negative biology runtime ID
        // and retain the opaque value instead of treating it as damage or a server result.
        byte[] body = [0x2D, 0xC9, 0xDD, 0xCC, 0xBB, 0xAA, 0x34, 0x12];
        var request = CombatRequests.ParseTargeted(body);
        Require(request.SkillId == 51501 && request.TargetActorId == 0xAABBCCDD && request.Field24 == 0x1234,
            "Targeted skill field widths or opaque-field handling differ from the current client.");
        var rejection = RequestFailurePackets.Failure(CombatRequests.TargetedSkillMessage);
        Require(rejection.Length == 10 && BinaryPrimitives.ReadUInt16LittleEndian(rejection) == 1978
            && BinaryPrimitives.ReadUInt32LittleEndian(rejection.AsSpan(2)) == 59811
            && BinaryPrimitives.ReadUInt32LittleEndian(rejection.AsSpan(6)) == 0,
            "General failure no longer matches its verified short-skill waiting-bit format.");
        Require(TargetedSkillFailurePackets.Refused(51502).SequenceEqual(new byte[]
            { 0x22, 0xA0, 0x2E, 0xC9, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }),
            "Native skill refusal must select UI54/pending cleanup, with no successful start/action or cooldown.");
        for (var length = 0; length < body.Length; length++) ExpectInvalid(body[..length]);
        ExpectInvalid([.. body, 0]);
        byte[] ordinary = [0xDD, 0xCC, 0xBB, 0xAA, 1];
        Require(CombatRequests.OrdinaryAttackMessage == 31053
            && CombatRequests.ParseOrdinary(ordinary) == new OrdinaryAttackRequest(0xAABBCCDD, 1)
            && CombatRequests.ParseOrdinary([0, 0, 0, 0, 2]) == new OrdinaryAttackRequest(0, 2)
            && CombatRequests.ParseOrdinary([0, 0, 0, 192, 255]) == new OrdinaryAttackRequest(0xC0000000, 255),
            "Ordinary attack framing lost unsigned target IDs, cancellation or opaque modes.");
        for (var length = 0; length < ordinary.Length; length++) ExpectInvalidOrdinary(ordinary[..length]);
        ExpectInvalidOrdinary([.. ordinary, 0]);
        return Task.CompletedTask;
    }

    private static void ExpectInvalid(byte[] body)
    {
        try { CombatRequests.ParseTargeted(body); }
        catch (InvalidDataException) { return; }
        throw new InvalidOperationException("A malformed targeted-skill body was accepted.");
    }

    private static void ExpectInvalidOrdinary(byte[] body)
    {
        try { CombatRequests.ParseOrdinary(body); }
        catch (InvalidDataException) { return; }
        throw new InvalidOperationException("A malformed ordinary-attack body was accepted.");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
