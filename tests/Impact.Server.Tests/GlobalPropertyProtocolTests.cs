using Impact.Server.Protocol;

internal static class GlobalPropertyProtocolTests
{
    internal static Task Run()
    {
        // Independent .58 reader fixture; unlike S60647, S63789 has no stage/discriminator bytes.
        byte[] expected = Convert.FromHexString(
            "2DF909000000" +
            "0100010078000000" +
            "0200010001000000" +
            "1500010001000000" +
            "3300010001000000" +
            "4100010001000000" +
            "4200010001000000" +
            "8500010001000000" +
            "9C00010001000000" +
            "AB00010001000000");
        var baseline = GlobalPropertyPackets.InitialCapabilities();
        Require(baseline.SequenceEqual(expected), "Global capability replacement has the wrong wire shape");
        Require(baseline.AsSpan(2).SequenceEqual(CharacterPackets.Complete().AsSpan(4)),
            "Late capability refresh must retain the same local map as character-list completion");
        var capabilityReader = new PacketReader(baseline);
        capabilityReader.U16();
        var capabilityCount = capabilityReader.U32();
        uint tabs = 0;
        var capabilities = new Dictionary<ushort, uint>();
        for (var index = 0; index < capabilityCount; index++)
        {
            var key = capabilityReader.U16();
            var count = capabilityReader.U16();
            for (var value = 0; value < count; value++)
            {
                var flag = capabilityReader.U32();
                if (value == 0) capabilities.Add(key, flag);
                if (key == 21 && value == 0) tabs = flag;
            }
        }
        capabilityReader.End();
        Require(tabs == 1, "The character tabs disappear after the global capability replacement.");
        // Native SkillWnd 140826080 registers tab3 only for key51; InventoryWnd
        // type119 forces its selection via 1361/1038 irrespective of that flag.
        Require(capabilities.GetValueOrDefault((ushort)51) == 1,
            "Right-clicking any type119 jade selects an absent root tab and throws in CEGUI.");
        Require(GlobalPropertyPackets.InitialCapability(51) == 1,
            "Initial capability lookup differs from the published root-page policy.");
        Require(capabilities.GetValueOrDefault((ushort)65) == 1, "Appearance capability must survive a replacement.");
        Require(!capabilities.ContainsKey(170) && capabilities.GetValueOrDefault((ushort)171) == 1,
            "Weapon jade UI availability must not accidentally enable the separate soul infusion page.");
        // Impact .58 C_Parameter.ini/1374=2; 140600D00's two branches.
        for (var characters = 0; characters <= 8; characters++)
        {
            var allowance = new PacketReader(CharacterPackets.SelectionAllowance(characters));
            Require(allowance.U16() == 13856, "Selection allowance uses the wrong opcode.");
            var granted = allowance.U16();
            var consumed = allowance.U16();
            allowance.End();
            Require((characters < 2 || tabs > 0 && consumed < granted) == (characters < 8),
                "Client creation availability differs from the server's account limit.");
        }
        Expect<InvalidDataException>(() => CharacterPackets.SelectionAllowance(-1));
        Expect<InvalidDataException>(() => CharacterPackets.SelectionAllowance(9));

        var properties = new Dictionary<ushort, IReadOnlyList<uint>>
        {
            [133] = new uint[] { 1 },
            [51] = new uint[] { 1 },
            [7] = new uint[] { 0x10203040, uint.MaxValue },
            [6] = Array.Empty<uint>()
        };
        var packet = GlobalPropertyPackets.Properties(properties);
        var reader = new PacketReader(packet);
        Require(reader.U16() == 63789 && reader.U32() == 4, "Message ID or outer u32 count differs");
        Require(reader.U16() == 6 && reader.U16() == 0, "An empty vector changes the following key offset");
        Require(reader.U16() == 7 && reader.U16() == 2 && reader.U32() == 0x10203040
            && reader.U32() == uint.MaxValue, "Values are truncated or use a different count width");
        Require(reader.U16() == 51 && reader.U16() == 1 && reader.U32() == 1,
            "Replacement loses the required Weapon Expert root tab");
        Require(reader.U16() == 133 && reader.U16() == 1 && reader.U32() == 1,
            "Replacement loses the required Dress capability");
        reader.End();

        Expect<InvalidDataException>(() => GlobalPropertyPackets.Properties(new Dictionary<ushort, IReadOnlyList<uint>>()));
        Expect<InvalidDataException>(() => GlobalPropertyPackets.Properties(new Dictionary<ushort, IReadOnlyList<uint>>
        { [133] = new uint[] { 0 } }));
        Expect<InvalidDataException>(() => GlobalPropertyPackets.Properties(new Dictionary<ushort, IReadOnlyList<uint>>
        { [133] = Array.Empty<uint>() }));
        Expect<InvalidDataException>(() => GlobalPropertyPackets.Properties(new Dictionary<ushort, IReadOnlyList<uint>>
        { [133] = new uint[] { 1 }, [51] = new uint[] { 1 }, [7] = new uint[ushort.MaxValue + 1] }));
        foreach (var missingOrDisabled in new uint[][] { [], [0] })
            Expect<InvalidDataException>(() => GlobalPropertyPackets.Properties(new Dictionary<ushort, IReadOnlyList<uint>>
                { [133] = new uint[] { 1 }, [51] = missingOrDisabled }));
        Expect<InvalidDataException>(() => GlobalPropertyPackets.Properties(new Dictionary<ushort, IReadOnlyList<uint>>
            { [133] = new uint[] { 1 } }));
        return Task.CompletedTask;
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void Expect<T>(Action action) where T : Exception
    {
        try { action(); } catch (T) { return; }
        throw new InvalidOperationException($"Expected {typeof(T).Name}");
    }
}
