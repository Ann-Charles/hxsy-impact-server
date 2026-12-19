namespace Impact.Server.Protocol;

public static class GlobalPropertyPackets
{
    // .58 final-init follow-up 0x1410832B4 sends this empty request on the World socket.
    // Responding with S63789 follows the observed official post-init sequence; the reader
    // does not carry an explicit request/response correlation ID.
    public const ushort PropertiesRequest = 22971;
    public const ushort PropertiesMessage = 63789;
    // .58 EquipmentWnd init (0x140C721B7) checks key 133; .63 (0x140C71217) shifted
    // the same Dress/Slot6..10 wrapper gate to key 129 (0x81), and slots 9..10 visibility
    // at 0x140C85CDA from 134 to 130 (0x82). Retain both 129 and 133 across S60647/S63789.
    public const ushort DressSlotsCapabilityV63 = 129;
    public const ushort DressSlotsCapability = 133;
    public const ushort MainItemMallCapability = 2;
    // .58 140605DEE/140605DFD show the normal/mall selection tabs only when key21 > 0.
    public const ushort CharacterSelectionTabsCapability = 21;
    // .58 SkillWnd 140826080 adds native tab3 only with key51. InventoryWnd
    // 140C57570/type119 -> WeaponExpertWnd event1361 selects it without this check.
    public const ushort WeaponExpertCapability = 51;
    // .58 WeaponExpertWnd checks keys 170/171 for /Page2 (源神注魂) and /Page3 (武器宝玉);
    // .63 (0x140CAE64B / 0x140CAE66F in 0x140CABFB0) shifted them by -4 to 166/167.
    // Retain both .58 and .63 keys across S60647/S63789.
    public const ushort WeaponInfusionCapabilityV63 = 166;
    public const ushort WeaponGemCapabilityV63 = 167;
    public const ushort WeaponInfusionCapability = 170;
    // Global UI availability only; the character unlock is a durable quest reward.
    public const ushort WeaponGemCapability = 171;
    // .58 StatusSupporterWnd 0x140827E50 / 0x140828A40 require a nonzero key156.
    public const ushort OriginHelperCapability = 156;
    public const ushort NewbieBenefitCapability = 211;
    public const ushort AdventureContentThresholdCapability = 1;
    public const ushort AdventureSpecialCurrencyCapability = 66;
    // .58 EquipmentWnd FaceChangeBtn140C7AFD0 and panel submit140893D20 require key65.
    public const ushort CharacterAppearanceCapability = 65;
    // .58 bottom toolbar14077D1D0 -> global getter14107A030(key200)
    // controls the FateTower button; independent of mission-gated dungeon UI.
    public const ushort FateTowerCapability = 200;
    // .63 EquipmentWnd (0x140C6B000..0x140C98000) boolean (>0 / ==1) capability gates:
    // 32/78/100/106/107/108 show extra equipment slots [rsi+0x258..0x280] (mount/emblem/soul/crystal);
    // 27/41 enable Archeology/Crystal/Soul/Booty bases; 16/127/130/168/187 enable equip/dress presets & slots 9..10;
    // 54/82/173 enable durability/status display, BreakDressPointText, and /GemStorageBtn.
    public const ushort EquipmentSubTabsCapability = 16;
    public const ushort EquipmentSpecialSlotBaseCapability = 27;
    public const ushort EquipmentSlot12Capability = 32;
    public const ushort EquipmentBootySoulSlotCapability = 41;
    public const ushort EquipmentSlot13Capability = 78;
    public const ushort BreakDressPointCapability = 82;
    public const ushort EquipmentSlot14Capability = 100;
    public const ushort EquipmentSlot15Capability = 106;
    public const ushort EquipmentSlot16Capability = 107;
    public const ushort EquipmentSlot17Capability = 108;
    public const ushort EquipmentPresetFeatureCapability = 127;
    public const ushort DressExtendedSlotsVisibilityCapabilityV63 = 130;
    public const ushort EquipmentCharacterExtensionCapability = 168;
    public const ushort GemStorageCapability = 173;
    public const ushort DressPresetTabsCapability = 187;
    // .63 1404BD680 checks48 for production groups30..35 and46 for
    // special groups40..45, independently from account bank cache presence.
    public const ushort ProductionBankCapability = 48;
    public const ushort SpecialBankCapability = 46;

    // Current .58 compatibility policy: both observed official S63789 maps carry
    // 1=[120],66=[1]. TreasureIndex applies these to whole definition families.
    // Evidence: docs/history/implementation/character/adventure-encyclopedia-data-20261011.md.
    private static readonly IReadOnlyDictionary<ushort, IReadOnlyList<uint>> InitializationProperties =
        new Dictionary<ushort, IReadOnlyList<uint>>
        {
            [AdventureContentThresholdCapability] = new uint[] { 120 },
            [MainItemMallCapability] = new uint[] { 1 },
            [EquipmentSubTabsCapability] = new uint[] { 1 },
            [ProductionBankCapability] = new uint[] { 1 },
            [SpecialBankCapability] = new uint[] { 1 },
            [CharacterSelectionTabsCapability] = new uint[] { 1 },
            [EquipmentSpecialSlotBaseCapability] = new uint[] { 1 },
            [EquipmentSlot12Capability] = new uint[] { 1 },
            [EquipmentBootySoulSlotCapability] = new uint[] { 1 },
            [WeaponExpertCapability] = new uint[] { 1 },
            [CharacterAppearanceCapability] = new uint[] { 1 },
            [AdventureSpecialCurrencyCapability] = new uint[] { 1 },
            [EquipmentSlot13Capability] = new uint[] { 1 },
            [BreakDressPointCapability] = new uint[] { 1 },
            [EquipmentSlot14Capability] = new uint[] { 1 },
            [EquipmentSlot15Capability] = new uint[] { 1 },
            [EquipmentSlot16Capability] = new uint[] { 1 },
            [EquipmentSlot17Capability] = new uint[] { 1 },
            [EquipmentPresetFeatureCapability] = new uint[] { 1 },
            [DressSlotsCapabilityV63] = new uint[] { 1 },
            [DressExtendedSlotsVisibilityCapabilityV63] = new uint[] { 1 },
            [DressSlotsCapability] = new uint[] { 1 },
            [OriginHelperCapability] = new uint[] { 1 },
            [WeaponInfusionCapabilityV63] = new uint[] { 1 },
            [WeaponGemCapabilityV63] = new uint[] { 1 },
            [EquipmentCharacterExtensionCapability] = new uint[] { 1 },
            [WeaponInfusionCapability] = new uint[] { 1 },
            [WeaponGemCapability] = new uint[] { 1 },
            [GemStorageCapability] = new uint[] { 1 },
            [DressPresetTabsCapability] = new uint[] { 1 },
            [FateTowerCapability] = new uint[] { 1 },
            [NewbieBenefitCapability] = new uint[] { 1 }
        };

    // .58 reader 0x141192350: u32 count, then u16 key/u16 count/u32 values.
    // Handler 0x1411A28C0 -> 0x14040CDA0 replaces the same global map as S60647 stage 2,
    // then emits MiniInfoCharacter event 1004. This is a complete replacement, not a delta.
    public static uint InitialCapability(ushort key) => InitializationProperties.TryGetValue(key, out var values)
        && values.Count != 0 ? values[0] : 0;

    public static byte[] InitialCapabilities() => WriteInitialCapabilities(new PacketWriter(PropertiesMessage)).Build();

    // Both complete-map publications share the policy and codec; a later refresh
    // cannot accidentally reset flags supplied during character-list completion.
    internal static PacketWriter WriteInitialCapabilities(PacketWriter packet) => WriteProperties(packet, InitializationProperties);

    public static byte[] Properties(IReadOnlyDictionary<ushort, IReadOnlyList<uint>> properties)
        => WriteProperties(new PacketWriter(PropertiesMessage), properties).Build();

    private static PacketWriter WriteProperties(PacketWriter packet, IReadOnlyDictionary<ushort, IReadOnlyList<uint>> properties)
    {
        ArgumentNullException.ThrowIfNull(properties);
        // Local policy: every replacement retains the Dress wrappers already enabled by S60647.
        // Omitting 133 makes its getter insert zero and reintroduces the observed null-wrapper crash.
        if (!properties.TryGetValue(DressSlotsCapability, out var dress) || dress is null
            || dress.Count == 0 || dress[0] != 1)
            throw new InvalidDataException("Capability replacement must preserve Dress slots capability 133=1.");
        // Removing the root tab makes forced selection throw in CEGUI 140FA8780.
        // This is separate from the soul/jade inner-page capabilities 170/171.
        if (!properties.TryGetValue(WeaponExpertCapability, out var expert) || expert is null
            || expert.Count == 0 || expert[0] != 1)
            throw new InvalidDataException("Capability replacement must preserve Weapon Expert root capability 51=1.");

        packet.U32(checked((uint)properties.Count));
        foreach (var entry in properties.OrderBy(entry => entry.Key))
        {
            if (entry.Value is null || entry.Value.Count > ushort.MaxValue)
                throw new InvalidDataException("Capability value count must fit its u16 wire field.");
            packet.U16(entry.Key).U16(checked((ushort)entry.Value.Count));
            foreach (var value in entry.Value) packet.U32(value);
        }
        return packet;
    }
}
