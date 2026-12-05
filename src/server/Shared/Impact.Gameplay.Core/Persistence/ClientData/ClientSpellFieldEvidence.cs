#if HXSY_SQLITE_COMPATIBILITY
using Microsoft.Data.Sqlite;
#endif

namespace Impact.Server.Persistence.ClientData;

// Impact .58 only. Layout evidence is recorded for every source column; only
// fields with a qualified current-client consumer receive semantic SQL names.
internal static class ClientSpellFieldEvidence
{
    internal const int IconResourceNamesIndex = 1;
    internal const int PreparationActionIndex = 2;
    internal const int ExecutionVisualVariantsIndex = 8;
    internal const int ClientCastIntervalIndex = 9;
    internal const int ExecutionImpactVisualIndex = 10;
    internal const int ExecutionImpactDelayIndex = 11;
    internal const int ExecutionSourceSecondaryVisualIndex = 12;
    internal const int ExecutionImpactSecondaryVisualIndex = 13;
    internal const int ExecutionProjectileVisualIndex = 14;
    internal const int TargetHitActionIndex = 17;
    internal const int TargetHitVisualIndex = 19;
    internal const int TargetHitSecondaryVisualIndex = 20;
    internal const int TargetHitSoundIndex = 22;
    internal const int CastPreparationColorIdsIndex = 24;
    internal const int SkillCutsceneKeyIndex = 25;
    internal const int NameIndex = 26;
    internal const int CombatEffectCategoryIndex = 29;
    internal const int SpecialExecutionSelectorIndex = 31;
    internal const int TargetModeIndex = 32;
    internal const int RequiredFormMaskIndex = 34;
    internal const int RequiredCastItemIndex = 35;
    internal const int ShapeModeIndex = 38;
    internal const int ShapeExtentIndex = 40;
    internal const int ElementIndex = 54;
    internal const int ClientDependencySkillIndex = 68;
    internal const int SpecialParametersIndex = 79;

    internal static IReadOnlyList<ConfirmedResourceFieldName> Names { get; } = Array.AsReadOnly(new[]
    {
        Name(2, "icon_resource_names_raw"), Name(30, "combat_effect_category_raw"),
        Name(69, "client_dependency_skill_id_raw"),
        Name(54, "skill_text_macro_12_raw"),
        Name(3, "cast_preparation_action_id_raw"), Name(7, "cast_preparation_visual_raw"),
        Name(9, "execution_visual_variants_raw"), Name(15, "execution_projectile_visual_raw"),
        Name(10, "client_cast_interval_tenths_raw"),
        Name(11, "execution_impact_visual_raw"), Name(12, "execution_impact_delay_tenths_raw"),
        Name(14, "execution_impact_secondary_visual_raw"),
        Name(13, "execution_source_secondary_visual_raw"), Name(18, "target_hit_action_id_raw"),
        Name(16, "execution_source_attachment_points_raw"), Name(17, "execution_visual_speed_raw"),
        Name(22, "execution_target_attachment_point_raw"), Name(27, "name_raw"), Name(28, "name_color_code_raw"),
        Name(20, "target_hit_visual_raw"), Name(21, "target_hit_secondary_visual_raw"),
        Name(23, "target_hit_sound_raw"), Name(25, "cast_preparation_color_ids_raw"),
        Name(26, "skill_cutscene_key_raw"),
        Name(32, "special_execution_selector_raw"), Name(33, "target_mode_raw"),
        Name(35, "required_form_mask_raw"), Name(36, "required_cast_item_id_raw"), Name(37, "cast_warning_base_tenths_raw"),
        Name(39, "area_shape_mode_raw"), Name(41, "area_shape_extent_raw"),
        Name(43, "projectile_repeat_spacing_raw"), Name(44, "action_hold_duration_tenths_raw"),
        Name(45, "action_hold_action_id_raw"),
        Name(46, "target_visual_repeat_window_tenths_raw"),
        Name(55, "element_code_raw"), Name(77, "description_raw"), Name(78, "effect_description_raw"),
        Name(79, "death_hint_text_raw"),
        Name(80, "special_parameter_0_raw"), Name(81, "special_parameter_1_raw"),
        Name(82, "special_parameter_2_raw"), Name(83, "special_parameter_3_raw"),
        Name(85, "cast_warning_visual_raw"), Name(86, "cast_warning_offset_tenths_raw"),
        Name(87, "tooltip_tier_code_raw")
    });

    private static ConfirmedResourceFieldName Name(int column, string name) =>
        new("C_Spell.ini", ClientSpellRootFieldEvidence.SourceSha256, column, name);

    // Evidence expanded from the auto-use list to an independent known-skill
    // UI dependency consumer. Accept only this exact, same-source earlier name.
    internal static string? PreviousSemanticName(ConfirmedResourceFieldName field) =>
        field.Source == "C_Spell.ini" && field.SourceSha256 == ClientSpellRootFieldEvidence.SourceSha256
            && field.SourceColumn == 69 && field.Name == "client_dependency_skill_id_raw"
                ? "client_auto_use_replaced_skill_id_raw" : null;

    internal static (string Status, string Evidence)? For(string source, string sourceSha256,
        string gameSha256, string packageIndexSha256, int ordinal)
    {
        if (source != "C_Spell.ini" || sourceSha256 != ClientSpellRootFieldEvidence.SourceSha256 ||
            gameSha256 != ClientSpellRootFieldEvidence.GameSha256 ||
            packageIndexSha256 != ClientSpellRootFieldEvidence.PackageIndexSha256 || ordinal is < 0 or >= 87) return null;
        if (ClientSpellRootFieldEvidence.For(source, sourceSha256, gameSha256, packageIndexSha256, ordinal) is { } root)
            return root;
        var column = ordinal + 1;
        var consumer = column switch
        {
            2 => "parser ordered semicolon vector<string>+8;1405CE4B0 ->1405CA270 shortcuts6/7/8 " +
                "qualified Spell virtual832, replacement definition can override; reads first string at vector+8, " +
                "appends .dds ->14058A980 family skillicon ->1405761A0/140F7EA40 image loader " +
                "->140F8DE90 GUI graphic+96 and rendering refresh; second-item selection remains unqualified; " +
                "docs/history/implementation/combat/skill-fields-remaining30-20261014.md",
            3 => "parser1411EC750 writes DWORD+32; own-player S40994 byte45 passes play-preparation gate via " +
                "140437D50/140475E20/1403C5880/140348C10 to1404D95E0; " +
                "1404D97D4..1404D980C selects character component virtual224/1404E6BC0 reading+32; " +
                "same gate requires visual+48 or action+32 != -1; source action, distinct from original4 execution action; " +
                "docs/history/implementation/quests/quest-gather-motion-20261011.md",
            7 => "14045C7C0 obtains Spell via catalog virtual+832, reads packed resource+48 and scale+52; " +
                "passes both to actor visual1404E2C20 during cast preparation; raw $ compound retained",
            9 => "1404D8380 obtains Spell via catalog virtual832; vectors+64/+88 select execution visual and scale " +
                "using source body bits36..37: index1 for body2/3 when present, otherwise index0; " +
                "passes resource/scale to1404E2C20, which resolves the visual definition into actor+184 alongside model action; " +
                "group/effect overrides remain independent; docs/history/implementation/combat/skill-field-followup-20261013.md",
            10 => "parser1411EC750 calls141291A30(a2,a4+28), float+112; " +
                "1404366DC qualified Spell getter832 ->1404366E7 loads+112 intoXMM2; zero uses parameter99 " +
                "via virtual1064;14043671A ->1403D1F70 stores raw*0.1 duration/now+duration deadline " +
                "and skill ID in current player slot0, only extends deadlines;1404374B0/140473880/14052F2F0 share route; " +
                "client cast interval input only, not skill cooldown or confirmed server gate algorithm; " +
                "docs/history/implementation/combat/skill-fields-next-batch-20261014.md",
            11 => "1404D8380 Spell+116/+120 ->actor+380/+496; current1404DDDF0 execution state+228==0 " +
                "and first visual event+208==1 ->1404DF230 expands primary resource at target actor/location with shape; " +
                "group/effect overrides and multiple target points remain independent; visual expansion, not damage; " +
                "docs/history/implementation/combat/skill-fields-continued-20261014.md",
            12 => "parser float+124=unsigned raw<=9999 ? raw*0.1 :999.9 seconds; " +
                "1404D8380 ->actor+384;1404DDDF0 execution first visual event calls1404DF230 directly if zero, " +
                "otherwise1404DE232 loads seconds for seconds*1000 scheduling via141022730/vt1414CB598; " +
                "visual expansion delay, not cast gate or damage time; docs/history/implementation/combat/skill-fields-continued-20261014.md",
            13 => "qualified1404D8380 Spell+128/+132 ->1404E2C20 a5/a8 ->actor+464/+488; " +
                "first execution event1404DDDF0 ->1404DEA30; source model+428 via14047A150; " +
                "event257 combines action visual with supplementary world event1025 ->actor virtual128/1404E0660; " +
                "source placement/shape gates and scale apply; not original14 delayed target impact or damage count; " +
                "docs/history/implementation/combat/skill-fields-next-batch-20261014.md",
            14 => "1404D8380 Spell+136/+140 ->actor+468/+492;1404DDDF0 passes secondary resource/scale " +
                "alongside original11 into1404DF230; native actor virtual472 and shape/placement eligibility control " +
                "compound expansion; distinct from original13 source-action branch; docs/history/implementation/combat/skill-fields-continued-20261014.md",
            15 => "1404D8380 copies packed resource+144/scale+148 to actor+336/+500; " +
                "1404D9950 emits target-directed events9/33 or shape delivery events17/65 from actor+336; " +
                "1404E0660 resolves source/target attachment and visual component; includes shape-specific delivery, " +
                "not a Buff ID or universal damage timer; docs/history/implementation/combat/skill-field-followup-20261013.md",
            16 => "vector<string>+152 ->actor+272 in1404D8380;1403EC3F0 also resolves group-specific overrides; " +
                "1404D9950 creates visual events9/17/65 using each source anchor; qualified actor virtual128 " +
                "is1404E0660, which resolves the anchor on the source model virtual80; not a damage target list",
            17 => "float+176 ->actor+340 ->1404D9950 visual event17 DWORD9 ->1404E0660 " +
                "component virtual72/141370920 arg6 ->1413707E0 ->141378950 arg4 or141378B10 arg6; " +
                "14137C1C0 and141378B10 compute horizontal travel time=distance/speed; zero defaults to40 " +
                "in these native visual branches, not a server damage timer or a stored zero replacement",
            18 => "1404D7830 qualified Spell+180 fills hit payload DWORD+16 only if incoming action override is0; " +
                "receiving1404D45C0 ->140471440 fourth argument; positive qualified action ->140457A80 " +
                "model action-table lookup and pending model+120 ->140456920 ->140EC20E0 playback; " +
                "nonpositive/actor-kind gates use virtual192 default, missing model action rejects, hit flags/state gates remain; " +
                "1404763A0 registers action state1024, not direct playback; current same-hash MCP archive reused; " +
                "docs/history/implementation/combat/skill-fields-next-batch-20261014.md",
            20 => "1404D7830 resolves Spell via virtual832 and supplies hit payload+24 to receiving actor1404D3C40; " +
                "1404D4015/1404D40C5 read Spell+192/+196 ->event5 channel0 with target model attachment; " +
                "1404E0660 ->visual component virtual24; hit flags/1404DD7A0 and source cached visual may override/gate; " +
                "docs/history/implementation/combat/skill-fields-continued-20261014.md",
            21 => "same qualified hit Spell;1404D41C8/1404D41E5 read+200/+204 ->receiving actor event5 channel2; " +
                "1404DD220 computes source-to-target direction; shares target attachment and native primary/gating " +
                "conditions, not proven a critical-hit visual or extra damage; docs/history/implementation/combat/skill-fields-continued-20261014.md",
            22 => "string+208 normalized to L%02d ->actor+304 in1404D8380;1404D9950 visual events9/33 " +
                "carry it alongside target entity ID;1404E0660 resolves it on that target's model virtual80; " +
                "distinct from the source anchor vector original16",
            23 => "parser appends .ogg to string+240; qualified hit consumer1404D3C40 reads+240/+256/+264 " +
                "and1404D4513 calls1402F5660 at receiving actor coordinates;1404D7830 direct path also calls it; " +
                "1402F5660 prefixes sound\\ and invokes spatial140546CB0, all-zero position selects global; " +
                "empty/no-custom sound retains native eligibility; docs/history/implementation/combat/skill-fields-continued-20261014.md",
            25 => "1404D95E0 qualified Spell+276/+280 are two color catalog IDs via virtual1080; both nonzero; " +
                "1404D9816/1404D9855 lookup color DWORD+4 and normalize RGB by255;1404D992E calls1403EA020 " +
                "with fixed0.25/0.0625-second transitions, independent of original24+272; raw comma order preserved; " +
                "docs/history/implementation/combat/skill-fields-continued-20261014.md",
            26 => "1403C5880/1403C5730 qualified Spell string+288; client configuration+318 bit1 required; " +
                "preparation action+32 !=-1 plays at preparation, ==-1 plays at execution; key containing New " +
                "calls1412A00F0 NewCutSceneManager::Play, otherwise141341F20 ->141357C80 CutScene\\ resource " +
                "load ->1413413A0 starts playback; not original24 enable flag; " +
                "docs/history/implementation/combat/skill-fields-next-batch-20261014.md",
            27 => "1407E3060 reads string+320 into the skill tooltip title, localization override remains separate",
            28 => "1407E3060 reads DWORD+352, converts through140557510 and sets TextColours on the title; palette code, not raw RGBA",
            30 => "1404D7830 qualified Spell virtual832 ->DWORD+360 ->hit payload+24 ->1404D3C40/1404E1DD0; " +
                "1404D7830 keeps result value for3..6, negates for other categories when constructing notification; " +
                "3/4 and7/8 separately suppress floating result branches; category2 participates in1403DB050/1404EBA60 " +
                "offensive target qualification and1404D45C0 receiving action; tooltip1/2 attack,3..6 heal; " +
                "combat effect category, not V15 generator or proof of HP/SP calculation/full enum; " +
                "docs/history/implementation/combat/skill-fields-remaining30-20261014.md",
            32 => "DWORD+376 selects special execution/precheck branches in1403C1AE0/1403DB050; " +
                "selectors27/28 qualify effect-stack or ordered-token conditions and select replacement skills; " +
                "1405CDF20 selectors30/32 index variants/base skills; distinct from target mode+380 and weapon mask+384; " +
                "individual enum lifecycle/units remain separately qualified",
            33 => "parser normalizes original7->4/8->5 at DWORD+380; " +
                "14052F2F0 dispatches location/self modes0..3 and actor modes4/6; runtime overrides remain separate",
            35 => "1403C1AE0 reads Spell DWORD+388 (a2[97]); nonzero value must intersect actorData+60, " +
                "otherwise rejects with TextIndex1467; current self attribute key13 owns actorData+60, " +
                "as independently traced in tachi-live-followup-20261012.md; required form bit mask, not mana cost; " +
                "docs/history/implementation/combat/skill-field-followup-20261013.md",
            36 => "1403C1AE0 reads Spell DWORD+392 (a2[98]), resolves item via catalog virtual776, " +
                "then1404B3AB0 counts matching item ID in player inventory and requires a nonzero count; " +
                "missing item shows TextIndex1468 with item name+344; required item identity, not consumption quantity; " +
                "docs/history/implementation/combat/skill-field-followup-20261013.md",
            37 => "14045C7C0 reads DWORD+396 as the base for warning time; (base-original86)*0.1 seconds; " +
                "parser may default0 to7 for flag0x800000000000; not final actor cast duration",
            39 => "14045C7C0 switches DWORD+404 to construct distinct area warning geometries; " +
                "14052F2F0 also selects request behavior with+404; complete shape enum/target inclusion still unverified",
            41 => "14045C7C0 reads float+412 plus contextual a6; geometry branches use extent+1.2 " +
                "or extent*pi/180+0.034906588 (mode16); shape-dependent extent, not universal radius or cast distance",
            43 => "float+440 ->actor+296 ->1404D9950 event17 DWORD11 ->1404E0660 " +
                "component virtual72/141370920 arg8 ->1413707E0 ->141378B10 arg8; repeated visual path " +
                "uses distance/spacing+0.5 to choose samples and increments path distance by spacing; " +
                "zero defaults to visual speed*0.1 in this branch; single visual14137C1C0 does not use it; " +
                "not radius, projectile speed or damage hit count",
            44 => "parser1411EC750 writes raw*0.1 at float+444;1404D8380 ASM1404D94DA..1404D9591 " +
                "adds action marker sh when not -FLT_MAX, passes duration+marker in xmm1 and marker in xmm3 " +
                "to actor virtual592/1404E2320; valid marker gives start=now+marker,end=start+duration; " +
                "missing marker gives start=now,end=now+duration; " +
                "1404E4790 starts the hold action and resets it at deadline;1404DE5B0 uses _holdup sound variants; " +
                "not cast warning time or camera shake",
            45 => "DWORD+448 ->r8d in1404D9578 ->actor virtual592/1404E2320 stores actor+628; " +
                "1404E4790 triggers component140471AC0 with this action ID at hold start, then clears it; " +
                "140471AC0 validates the model action and schedules playback; not a visual resource ID",
            46 => "DWORD+452 ->actor+480 in1404D8380;1404D9950 events9/33 payload+48; " +
                "1404E0660 ASM1404E0F30/1404E0F70 passes payload+48 as arg10 to component virtual64; " +
                "vtable1415A26D0 points slot64 to14136FDA0; this uses arg10*0.1 seconds " +
                "and delay=index/(repeatCount-1)*window, then14136FC80 schedules each target visual; " +
                "single/no-repeat branches bypass this window; visual timing, not a damage count; " +
                "docs/history/implementation/combat/skill-field-followup-20261013.md",
            54 => "1411E01E0/main virtual920 and1411E0C40/virtual944 parse #<type>$<id>#; " +
                "case12 gets actual Spell via Size_43 virtual832, reads string+480/+496/+504 " +
                "and appends it to expanded text; case9 independently reads name+320; " +
                "skill reference text for text macro12, not a proven boss cast-notice publication channel; " +
                "docs/history/implementation/combat/skill-fields-remaining27-20261014.md",
            55 => "1407E3060 switches DWORD+512 to Physic/Wind/Fire/Thunder/Snow/Light/Dark for0..6; " +
                "code7 has no label in this consumer, meaning remains unverified",
            69 => "AutoSpell virtual40/140332210 ->true Spell virtual832 (140332242), reads+600 at140332285; " +
                "nonzero old ID found by virtual56/140332AB0 in8-byte-record auto-use list is removed via " +
                "virtual48/140332810 before inserting current skill; virtual24/1403325C0 loading validation " +
                "requires owned/auto-use flags and performs same removal with dependent log; " +
                "140DD92AB accurate manager virtual8 ->CSpellQuery map+56 node+40 ->original Spell; " +
                "140DD9336 reads lowWORD+600, known-skill definition ID match gates candidate UI entry " +
                "under kind7..12/weapon/current-unlearned conditions; client dependency used for known-skill UI " +
                "and auto-use replacement, not confirmed server learning/cast prerequisite or Buff ID; " +
                "does not remove learned skills; docs/history/implementation/combat/skill-fields-remaining27-20261014.md",
            77 => "1407E3060 reads string+624 into the primary skill description panel; damage caption calculated separately",
            78 => "14079EDF0 reads string+656 and expands placeholders including token49; " +
                "1407E3060 places the result into effect description panel; not a list of effect IDs",
            79 => "140410640 forwards message WORD+32/DWORD+36 to ReviveMenuUI event1059; " +
                "140629BF0 dispatches to1406298A0, type0 obtains Spell via catalog virtual+832 " +
                "and reads string+696/length+712/capacity+720 into ReviveMenuUI+344; " +
                "1406290D0 binds that widget to /Background/Embed/InfoBG/content; death response advice, " +
                "not a confirmed pre-cast warning or boss-only field",
            >= 80 and <= 83 => SpecialParameterEvidence(column - 80),
            85 => "parser packs resource string with14041C570 into DWORD+736; " +
                "14045C7C0 passes+736 into warning visual events according to target mode+380; raw text retained",
            86 => "14045C7C0 reads DWORD+740; warning duration=(original37-original86)*0.1; " +
                "some branches schedule using100*offset; offset, not independent duration",
            87 => "1407E3060 switches DWORD+744:1/2/3 select T_TextIndex keys11915/11916/11917 " +
                "in the tooltip tier label; not hit count, animation count or combat rank",
            _ => ClientSkillFieldEvidence.For(source, ordinal)
        };
        var status = column == 1 ? "source_key" : consumer is null ? "unverified" : "confirmed";
        return (status, "docs/history/implementation/combat/skill-generic-executor-field-map-20261010.md#2026-10-11全87列复核; " +
            "Impact game.bin SHA256=" + gameSha256 + "; source SHA256=" + sourceSha256 +
            "; MCP13336; parser VA0x1411EC750/RVA0x11EC750; original" + column + " -> " + Layouts[ordinal] +
            "; " + (column == 1 ? "original client key, not SQLite row id" : consumer ?? "GAP: " + Gap(column)));
    }

    private static string SpecialParameterEvidence(int key) =>
        "1411EC750/1411EC390 original" + (80 + key) + " -> key" + key +
        " in numeric vector map+752 and raw string map+768; " + (key switch
        {
            0 => "1403C1AE0 selector27 checks effect/token; selector28 resolves effect IDs; " +
                "1403DB050 selector28 chooses candidate Spell IDs;1405CDF20 selector30 indexes variants; " +
                "kind19 140353430/14045FC00 turns vector entries into action-mask bits",
            1 => "1403C1AE0 selectors27/28 compare required effect-stack counts; " +
                "selector27 mask0x8000 compares ordered token1; kind19 1404377E0/140437D50 consumes the relative-position vector",
            2 => "1403DB050 selector28 mask0x4000 looks up replacement Spell IDs via catalog virtual832; " +
                "1405CDF20 selector32 reads base Spell ID; selector27 also uses effect/token2; " +
                "kind19 140353430 indexes participant action IDs",
            3 => "1403C1AE0 selector27 mask0x4000 compares the second required effect-stack count; " +
                "kind19 140353430/14045FC00 uses string getter1411EF780 -> component1404768B0",
            _ => throw new ArgumentOutOfRangeException(nameof(key))
        }) + "; contextual special parameter, not universally MP/effect/skill ID; " +
        "1411EF7D0 returns ordered vector,1411EF780 returns raw string;1411EF6E0 can randomly select an entry, not always first";

    // Called in the semantic migration's existing source-qualified transaction.
    // Validate the complete dictionary before publishing names or gap evidence.
#if HXSY_SQLITE_COMPATIBILITY
    internal static void RefreshDictionary(SqliteConnection db, SqliteTransaction transaction,
        string gameSha256, string packageIndexSha256)
    {
        using var query = db.CreateCommand();
        query.Transaction = transaction;
        query.CommandText = "SELECT source_column,sql_table,sql_column FROM field_dictionary WHERE source_table='C_Spell.ini' AND section_name='' ORDER BY source_column;";
        var mappings = new List<(int Column, string SqlColumn)>();
        using (var reader = query.ExecuteReader())
            while (reader.Read())
            {
                var column = reader.GetInt32(0);
                if (column != mappings.Count + 1 || reader.GetString(1) != "data_spell")
                    throw new InvalidDataException("Spell audit dictionary layout differs.");
                var name = reader.GetString(2);
                var semanticField = ClientSemanticFieldNames.Current.SingleOrDefault(f =>
                    f.Source == "C_Spell.ini" && f.SourceColumn == column);
                var semantic = column == 1 ? "client_key" : semanticField?.Name;
                if (name != semantic && name != $"field_{column:000}"
                    && (semanticField is null || name != PreviousSemanticName(semanticField)))
                    throw new InvalidDataException($"Spell audit column mapping differs: {column}.");
                mappings.Add((column, name));
            }
        if (mappings.Count != 87) throw new InvalidDataException("Spell audit requires all 87 dictionary columns.");
        query.CommandText = "PRAGMA table_info(data_spell);";
        var physicalColumns = new HashSet<string>(StringComparer.Ordinal);
        using (var reader = query.ExecuteReader())
            while (reader.Read()) physicalColumns.Add(reader.GetString(1));
        if (mappings.Any(mapping => !physicalColumns.Contains(mapping.SqlColumn)))
            throw new InvalidDataException("Spell audit physical columns differ from the dictionary.");
        query.CommandText = """
            UPDATE field_dictionary SET meaning_status=$status,evidence=$evidence
            WHERE source_table='C_Spell.ini' AND section_name='' AND source_column=$column AND sql_column=$name
                AND (meaning_status<>$status OR evidence<>$evidence);
            """;
        foreach (var mapping in mappings)
        {
            var field = For("C_Spell.ini", ClientSpellRootFieldEvidence.SourceSha256,
                gameSha256, packageIndexSha256, mapping.Column - 1)!.Value;
            query.Parameters.Clear();
            query.Parameters.AddWithValue("$column", mapping.Column);
            query.Parameters.AddWithValue("$name", mapping.SqlColumn);
            query.Parameters.AddWithValue("$status", field.Status);
            query.Parameters.AddWithValue("$evidence", field.Evidence);
            if (query.ExecuteNonQuery() > 1) throw new InvalidDataException("Ambiguous spell audit metadata.");
        }
    }

#endif
    private static string Gap(int column) => column switch
    {
        5 or 6 => "DWORD slots adjacent to action; actual actor consumers and sentinel meanings not yet qualified",
        8 => "packed visual key and scale; identify cast/end/hit attachment stage, not inferred from neighboring original7",
        19 => "packed resource+184/scale+188; visual phase/attachment/owner consumers require proof",
        24 => "DWORD+272; not the confirmed original25 color duration (fixed0.25/0.0625 seconds); " +
            "actual mode/stage consumer still missing; docs/history/implementation/combat/skill-fields-continued-20261014.md",
        42 => "14045C7C0 modes7/13 ->486900+160 ray count; modes10/11 count repeated ring warnings; " +
            "kind19 140353430 instead uses an s%d/L%2d presentation selector; no universal hit count/radius semantic",
        47 => "mode7/13 spread in degrees:486900+164 ->48A4C1 uses pi/360 and distributes rays from -half to +half; " +
            "mode16 uses spatial offset, kind19 motion;1404DF230 impact shape10 adds ring pitch, " +
            "impact shape12 sends value/2 as path velocity via8193+36 ->1413781A0; " +
            "kind/shape/phase/effective parameter source must be distinguished; universal combat role unqualified; " +
            "docs/history/implementation/combat/skill-fields-remaining27-20261014.md",
        48 => "mode3 geometry layout flag; mode7/13 distribution flag; kind19 140353430 formats L%02d attachment selector; " +
            "1404DF230 impact shape10 uses circumference sampling spacing (zero5), impact shape12 " +
            "uses inner endpoint span and path sample spacing (zero speed*0.1); execution shape11 uses boolean; " +
            "shape/phase-dependent role, not universal width/angle; docs/history/implementation/combat/skill-fields-remaining27-20261014.md",
        49 => "kind19 participant-relative motion index2; shape11 radius adds index2 without0.1 scaling via " +
            "1404DD670(actor+128,index) ->actor+512; shape14 multiplies by0.1 for timed node141377910 deadline " +
            "and wrapper status2/manager removal; <=0 uses resource duration; shape15 uses the same0.1 as " +
            "minimum lifetime alongside travel time at14137B820, also impact shape12 via1404DF230; " +
            "not a universal duration/radius; docs/history/implementation/combat/skill-fields-remaining27-20261014.md",
        50 => "mode12 14045C7C0 constructs endpoints at center +/- direction*value/2 (full line span); " +
            "kind19 passes parameter3 to1404767E0 and actor WORD+1388; " +
            "140353A41/140353A5B formats that word as s%d during471E20 post-action transition; " +
            "not a universal length; docs/history/implementation/combat/skill-fields-continued-20261014.md",
        51 => "kind19 copies index4 to actor WORD+1390;140353A97..140353AA6 formats it as L%02d " +
            "for471E20 post-action visual transition; shape11 instead sends index4 via event4097+44 " +
            "->1404E0660 ->component virtual208/14136BC90 ->slot288/14136BAA0 " +
            "->141378510/1413785A0 node+56/+48 ->141379AC0/141379B60 phase*value*2pi/fmod; " +
            "circle-motion cycle multiplier in this shape, not universal hit count; " +
            "docs/history/implementation/combat/skill-fields-remaining30-20261014.md",
        52 => "kind19 1404377E0/140437D50 chooses participants (0 both,2 own,other peer) and140353430 calls140476970 with value==0; " +
            "complete enum/other shape roles unqualified",
        53 => "$ compound ->DWORD+728/WORD+732/WORD+734; static skill-like references observed; runtime selection/condition/dependent rank consumer needed",
        57 or 58 => "WORD+518/+520; current518 direct-displacement scan finds parser only;520 matches not qualified as Spell; " +
            "V15 native294/296 ->SSpell306/308, not the hit/critical revisions; actual current role/consumer unqualified",
        60 => "WORD+524; V15 damage variation candidate; current random distribution and application stage unverified",
        61 => "WORD+526; exact-word and overlapping-wide-load/LEA scans still find parser only at this exact offset, " +
            "not proof of no indirect consumers; " +
            "V15 native302 ->SSpell314 ->CalculateHitRate985B80 signed hit revision; " +
            "current probability consumer/sign/units remain unqualified, V15 does not confirm Impact semantic; " +
            "docs/history/implementation/combat/skill-fields-continued-20261014.md",
        62 => "WORD+528; current140659750 belongs to TransportWnd and1408EAFD0/1408EB160 to UI event1174, not Spell; " +
            "V15 native304 ->SSpell316 ->CalculateMagicCriticalRate984FA0 signed critical revision; " +
            "current probability consumer/sign/stacking remain unqualified;1403C0DB0/1403EAF60 +528 " +
            "MOVUPS are actor movement/collision matrices, not Spell; V15 does not confirm Impact semantic; " +
            "docs/history/implementation/combat/skill-fields-continued-20261014.md",
        66 => "semicolon DWORD vector+568;42/42 static refs match Enchant,8 also collide with Spell; " +
            "target/source and relation to original63 unresolved; docs/history/implementation/combat/skill-fields-continued-20261014.md",
        67 or 68 => "BYTE+592/DWORD+596 follow42 candidate secondary effects (67=100;68 includes-2); " +
            "probability/duration/source lifecycle consumers unresolved; current1404F95C0/1404B9170 " +
            "read Item+712 overrides,1402F57A0 reads client settings from1403023E0; not qualified Spell; " +
            "docs/history/implementation/combat/skill-fields-remaining30-20261014.md",
        72 => "WORD+608; preserve raw; matched UI offset helper1407B3540 reads DWORD on other object, not qualified Spell; not auto-learn or rank",
        74 => "DWORD+612; qualified Spell getter832 ->1407E14F0 showNextLevel branch uses nonzero value " +
            "to gate next-level preview; progression/cost/expenditure meaning still missing; " +
            "docs/history/implementation/combat/skill-fields-continued-20261014.md",
        76 => "1407E9000 _TipDetail_ case9 ->1407E2670 accurate Spell virtual832 " +
            "->1407E2867 reads WORD+618 ->1407E3060 fifth argument; common variadic renderer consumes it " +
            "without qualified rank/level use; retain raw, not learned rank; " +
            "docs/history/implementation/combat/skill-fields-remaining27-20261014.md",
        84 => "current V16 parser consumes text then discards it; 21 nonempty source rows; do not reassign to next field or invent runtime effect",
        _ => throw new InvalidDataException($"Missing spell audit gap for original{column}.")
    };

    private static readonly string[] Layouts =
    [
        "DWORD+0", "vector<string>+8", "DWORD+32 (0->FFFFFFFF)", "DWORD+36 (0->FFFFFFFF)", "DWORD+40", "DWORD+44",
        "packed DWORD+48 / scale float+52", "packed DWORD+56 / scale float+60", "packed DWORD vector+64 / scale vector+88",
        "float+112", "packed DWORD+116 / scale float+120", "float+124 (raw*0.1)",
        "packed DWORD+128 / scale float+132", "packed DWORD+136 / scale float+140", "packed DWORD+144 / scale float+148",
        "vector<string>+152", "float+176", "DWORD+180", "packed DWORD+184 / scale float+188",
        "packed DWORD+192 / scale float+196", "packed DWORD+200 / scale float+204", "string+208", "string+240 (.ogg)",
        "DWORD+272", "comma pair DWORD+276/+280", "string+288", "localized string+320", "DWORD+352", "DWORD+356", "DWORD+360",
        "u64+368", "DWORD+376", "DWORD+380 (7->4/8->5)", "DWORD+384", "DWORD+388", "DWORD+392", "DWORD+396", "DWORD+400",
        "DWORD+404", "float+408", "float+412", "vector<int>+416 item0", "float+440", "float+444 (raw*0.1)", "DWORD+448", "DWORD+452",
        "vector<int>+456 item0", "vector<int>+456 item1", "vector<int>+456 item2", "vector<int>+456 item3", "vector<int>+456 item4", "vector<int>+456 item5",
        "compound DWORD+728/WORD+732/+734", "localized string+480", "DWORD+512", "WORD+516", "WORD+518", "WORD+520", "WORD+522",
        "WORD+524", "WORD+526", "WORD+528", "vector<int>+536", "BYTE+560", "DWORD+564", "vector<int>+568", "BYTE+592", "DWORD+596", "DWORD+600",
        "WORD+604", "WORD+606", "WORD+608", "WORD+610", "DWORD+612", "WORD+616", "WORD+618",
        "localized string+624", "localized string+656", "localized string+696", "map+752/+768 key0", "map+752/+768 key1", "map+752/+768 key2", "map+752/+768 key3",
        "text consumed/discarded", "packed DWORD+736", "DWORD+740", "DWORD+744"
    ];
}
