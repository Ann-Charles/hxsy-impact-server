namespace Impact.Server.Persistence.ClientData;

// Current .58 item/combo/effect readers and the already recorded consumer evidence.
// Macro arguments are raw command inputs, not inferred stat meanings or execution support.
internal static class ClientItemFieldEvidence
{
    private const string Evidence = "docs/history/implementation/tools/gm-item-equipment-reference-20261010.md";
    internal static IReadOnlyList<ConfirmedResourceFieldName> Names { get; } = Build();

    private static IReadOnlyList<ConfirmedResourceFieldName> Build()
    {
        var result = new List<ConfirmedResourceFieldName>();
        void Add(string source, string hash, params (int Column, string Name)[] fields)
        {
            result.AddRange(fields.Select(f => new ConfirmedResourceFieldName(source, hash, f.Column, f.Name)));
        }
        (int, string)[] itemFields =
        [
            (2, "icon_reference_raw"),
            (3, "equipped_model_reference_raw"), (4, "ground_model_reference_raw"),
            (8, "name_base"), (9, "item_type_raw"), (10, "equipment_part_raw"),
            (11, "static_flags_raw"), (13, "body_type_mask_raw"), (14, "required_level_raw"),
            (12, "use_target_mode_raw"), (19, "use_cast_time_raw"),
            (20, "use_cooldown_unit_raw"), (21, "use_cooldown_value_raw"), (22, "use_cooldown_group_raw"),
            (15, "maximum_level_raw"), (16, "score_qualification_reference_raw"),
            (17, "required_qualification_score_raw"), (18, "quality_code_raw"), (23, "effect_ids_raw"),
            (26, "lifetime_unit_raw"), (27, "lifetime_value_raw"),
            (28, "stack_limit_raw"), (29, "price_type_raw"), (30, "base_price_raw"),
            (32, "combo_group_raw"), (33, "description_base"),
            (34, "type_parameter_0_values_raw"), (35, "type_parameter_1_values_raw"),
            (36, "type_parameter_2_values_raw"), (37, "type_parameter_3_values_raw"),
            (39, "maximum_target_distance_raw"), (40, "attack_speed_tenths_raw"),
            (41, "base_attack_raw"), (42, "base_critical_raw"), (43, "base_speed_raw"),
            (44, "base_max_hp_raw"), (45, "base_defence_raw"), (46, "base_dodge_raw"),
            (47, "base_critical_damage_raw"), (48, "base_hit_chance_raw"),
            (49, "base_healing_ratio_raw"), (50, "base_move_speed_raw"),
            (51, "attack_attribute_raw"), (54, "initial_durability_raw"),
            (55, "repair_price_per_durability_hundredths_raw"),
            (57, "sacred_energy_1_effect_id_raw"), (58, "sacred_energy_2_effect_id_raw"),
            (59, "sacred_energy_3_effect_id_raw"),
            (60, "rank_requirement_type_raw"), (61, "required_rank_raw"),
            (63, "tooltip_text_id_raw"), (64, "tooltip_argument_1_raw"),
            (65, "tooltip_argument_2_raw"), (66, "tooltip_argument_3_raw"),
            (68, "chat_link_policy_raw"), (69, "class_mask_raw")
        ];
        Add("C_Item.ini", "b0e4d02ebec315a7e7be6c46248681aff31b05cdc77fa1225afc70083fe494fa", itemFields);
        Add("C_ItemMall.ini", "10e51760523777816f3f11e9375aea939242b6d38e4bea940927503c910789ba", itemFields);
        for (var slot = 0; slot < 40; slot++)
            Add("C_Store.ini", "e754ca1f4d32d2d7a5736bebd4be117ec1da83ce7a92adee01df19335e0003e7",
                (4 + slot * 3, $"goods_{slot + 1}_item_id_raw"),
                (6 + slot * 3, $"goods_{slot + 1}_quantity_raw"));
        Add("C_Parameter.ini", "6013d971fe4310af761288dc54af56c84d255d7d0c310a35f9643f27a9d3d8d7",
            (2, "numeric_value_raw"));
        Add("C_SpellFormula.ini", ClientAccessoryStrengtheningCatalog.FormulaSourceSha256,
            (21, "accessory_strengthening_attack_basis_raw"), (22, "accessory_strengthening_max_hp_basis_raw"));
        for (var i = 0; i < 35; i++)
        {
            var column = i < 30 ? 10 + i * 4 : 130 + (i - 30) * 4;
            var group = i < 30 ? $"normal_{i + 1}" : $"extra_{i - 29}";
            Add("C_DropItem.ini", ClientDropRewardCatalog.SourceHash,
                (column, $"{group}_reward_reference_raw"),
                (column + 2, $"{group}_quantity_raw"), (column + 3, $"{group}_weight_raw"));
        }
        Add("C_ItemCombo.ini", "c5348b20a78c3186789a4d78bd276d8a46b6eb2d35a77be185f04ef7136cf46a",
            (3, "name_base"), (4, "applicable_item_types_raw"), (5, "combo_category_raw"),
            (6, "minimum_level_raw"), (7, "maximum_level_raw"), (8, "unique_key_raw"), (9, "weight_raw"),
            (11, "attack_raw"), (12, "critical_raw"), (13, "speed_raw"), (14, "max_hp_raw"),
            (15, "defence_raw"), (16, "dodge_raw"), (21, "attack_attribute_raw"), (22, "effect_id_raw"),
            (23, "locale_limit_raw"), (24, "combo_group_raw"));
        Add("T_ItemCombo_cn.ini", "028a4d3d4e85bc4e2b607de5abfbd1a9ceb241caadc41780270513eace05ca83", (2, "name"));
        Add("T_Enchant_cn.ini", "7e13b15d6c84e547d5bd1f74b40d53d5f451fc3b561c5ce8c139840710469fc6",
            (2, "name"), (3, "description"));
        Add("T_ItemMall_cn.ini", "687ffb302348b78842d4f6cabcb84a47e477f78412b2b21e718be5608b35329b",
            (2, "name"), (3, "description"));
        const string enchantHash = "2afca672ce663032a45be65d16305d2e2f23cebd96dabbd328e1e1eef697f7ac";
        const string mallEnchantHash = "45400339fa3962759bf14ec7b3aeaff865b22a5394d7684f56b930fc80bcc381";
        Add("C_Enchant.ini", enchantHash, (2, "icon_reference_raw"), (47, "event_icon_reference_raw"));
        Add("C_ItemMallEnchant.ini", mallEnchantHash, (2, "icon_reference_raw"), (47, "event_icon_reference_raw"));
        for (var slot = 0; slot < 4; slot++)
        {
            Add("C_Enchant.ini", enchantHash, (10 + slot * 7, $"macro_{slot + 1}_id_raw"));
            Add("C_ItemMallEnchant.ini", mallEnchantHash, (10 + slot * 7, $"macro_{slot + 1}_id_raw"));
            for (var arg = 1; arg <= 6; arg++)
            {
                Add("C_Enchant.ini", enchantHash, (10 + slot * 7 + arg, $"macro_{slot + 1}_arg_{arg}_raw"));
                Add("C_ItemMallEnchant.ini", mallEnchantHash, (10 + slot * 7 + arg, $"macro_{slot + 1}_arg_{arg}_raw"));
            }
        }
        Add("C_Enchant.ini", enchantHash, (42, "event_macro_slots_raw"));
        Add("C_ItemMallEnchant.ini", mallEnchantHash, (42, "event_macro_slots_raw"));
        return result.AsReadOnly();
    }

    internal static string? For(string source, string hash, string game, string index, int ordinal)
    {
        if (game != ClientLevelFieldEvidence.GameSha256 || index != ClientLevelFieldEvidence.PackageIndexSha256) return null;
        var field = Names.SingleOrDefault(f => f.Source == source && f.SourceSha256 == hash && f.SourceColumn == ordinal + 1);
        if (field is null) return null;
        var reader = source switch
        {
            "C_SpellFormula.ini" => "docs/history/implementation/items/equipment-qualification-class-accessory-20261011.md; current loader14125D830 -> row14125D250 original21/22 -> DWORD+76/+80; GameData virtual1528/1411E27F0 -> accessory consumer1404BE550; basis keyed by normalized item level plus quality offset, not actor level",
            "C_DropItem.ini" => "docs/history/implementation/items/weapon-box-opening-20261010.md; current GameData loader1411D81E0 -> C_DropItem loader14123BC20 -> row14123B340 -> group reader14123B4D0; thirty normal/five extra entries; itemId$propertyId text, following column skipped, quantity uint16 and weight double scaled by1000000+0.5; getter1411DA2E0 queries original key; opaque header and skipped columns remain unverified",
            "C_Parameter.ini" => "docs/history/implementation/items/equipment-generation-rules-20261010.md; current loader141240620 -> row1412405A0, double reader141291A90 writes +8; getter1411DC180 queries original uint32 key and returns numeric parameter value; original3 text layout alone remains unverified",
            "C_Item.ini" or "C_ItemMall.ini" => "current shared item reader1411E6360; type/part +376/+384, body mask +404, limits +406/+407, quality +416, combo group +528, six axes +592..612",
            "C_Store.ini" => "docs/history/implementation/items/item-field-semantics-20261011.md; current reader14123FA00 original4/6 plus stride3 for forty slots -> uint32 item ID and uint16 quantity; nonzero pair appended to native vector after shared-holder filter; middle column skipped14123FA9B and remains unverified",
            "C_ItemCombo.ini" => "current loader141213780 -> reader141212B20, token reader141213850 and getter1412136E0; category/levels/unique key/weight and type scope; additional original17..20 remain unnamed",
            "C_Enchant.ini" => "current reader14121AFC0; four command slots with six raw arguments; original42 identifies 1-based event slots; individual macro semantics and runtime support remain separate",
            "C_ItemMallEnchant.ini" => "docs/history/implementation/items/weapon-class-reset-scroll-20261011.md; current loader1411D81E0 calls shared loader14121CFB0 at1411D8623/1411D8676 for C_Enchant/C_ItemMallEnchant, the same row callback14121AFC0 parses four command slots with six raw arguments and original42 event slots; command roles confirmed, individual macro9002 reset behavior remains a candidate policy",
            _ => "current translated name/description joined by original client ID; displayed text is not algorithm evidence"
        };
        if (source is "C_Item.ini" or "C_ItemMall.ini" && ordinal + 1 is 12 or >= 19 and <= 22)
            reader = "docs/history/implementation/items/item-use-routing-20261010.md; current reader1411E6360 +400/+420/+424/+428/+432; right click1404BFD30 and cooldown140C42DD0; bit1 nonconsumption remains V15 candidate, not a confirmed current algorithm";
        if (source is "C_Item.ini" or "C_ItemMall.ini" && ordinal + 1 == 2)
            reader = "docs/history/implementation/items/item-mall-search-listing-20261011.md; shared reader1411E6360 column2 -> definition+168 string; mall tile735B50 -> vtable104 setter57A9C0 appends .dds and uses itemicon resource group; type36 dynamically resolves another template";
        if (source is "C_Enchant.ini" or "C_ItemMallEnchant.ini" && ordinal + 1 is 2 or 47)
            reader = "docs/history/implementation/combat/event-buff-native-icon-20261018.md; shared reader14121AFC0 original2/47 -> string+8/+264; BuffWnd1407481B0 uses +8 for positive ordinary IDs and +264 for signed IDs<=-1000 with absolute row lookup; storage1404CC4F0 and removal1404CCAC0 preserve this signed event namespace";
        if (source is "C_Item.ini" or "C_ItemMall.ini" && ordinal + 1 is 16 or 17)
            reader = "docs/history/implementation/items/equipment-qualification-class-accessory-20261011.md; current reader1411E6360 -> signed definition+408/+412; 1404ACD60 and14055AE20 reference -1 compares PlayerData+80 equipment score; positive C_Partner ID compares owned record+540 eidolon score; zero disables this condition";
        if (source is "C_Item.ini" or "C_ItemMall.ini" && ordinal + 1 is 29 or 30)
            reader = "docs/history/implementation/items/item-field-semantics-20261011.md; parser1411E68D8/1411E68E9 -> DWORD+484/float32+488; ShopWnd140D90440 reads low16 price type and base price multiplied by native goods quantity and page ratio; complete currency-key semantics remain separate";
        if (source is "C_Item.ini" or "C_ItemMall.ini" && ordinal + 1 is 26 or 27)
            reader = "docs/history/implementation/items/item-field-semantics-20261011.md; parser1411E6826..1411E6890 -> WORD+472/DWORD+476; unit1/4 minutes,2/5 hours,3/6 days; value converted to seconds; lifetime getter140481D70 and tooltip1407D1420 show template lifetime or remaining activated time; activation/1..3 versus4..6 distinction remains unmapped";
        if (source is "C_Item.ini" or "C_ItemMall.ini" && ordinal + 1 == 33)
            reader = "docs/history/implementation/items/item-field-semantics-20261011.md; parser1411E693D..1411E6A65 -> localized item description string+536 using shared translation holder; source description retained independently from T_Item translations";
        if (source is "C_Item.ini" or "C_ItemMall.ini" && ordinal + 1 is >= 34 and <= 37)
            reader = "docs/history/implementation/items/item-field-semantics-20261011.md; parser1411E6A93 ->1411E60E0 stores semicolon int32 vectors under keys0..3 at+568; getter1411E7C10 returns zero when absent, sole value or random member; type31 qualification1404ACD60 consumes keys1/0 and type40 ShopWnd140D90440 consumes key0; type-specific meanings are not universal";
        if (source is "C_Item.ini" or "C_ItemMall.ini" && ordinal + 1 == 51)
            reader = "docs/history/implementation/items/item-field-semantics-20261011.md; parser1411E6360 original51 ->WORD+624; common base1404822C0/1404B4EA0 retains it; tooltip1407D1420 uses template WORD+624 when no instance, selects Wind/Fire/Thunder/Snow/Light/Dark for1..6 and Physic for zero mapped weapons/armor";
        if (source is "C_Item.ini" or "C_ItemMall.ini" && ordinal + 1 is >= 63 and <= 66)
            reader = "docs/history/implementation/items/item-field-semantics-20261011.md; parser1411E6360 original63 ->DWORD+656 and64..66 ->three DWORDs via+664; tooltip1407D1420 gets TextIndex by+656, substitutes three ordered parameters by %si/%sm/%sn/%st tokens; argument types depend on each token and are not universal item IDs";
        if (source is "C_Item.ini" or "C_ItemMall.ini")
            reader = (ordinal + 1) switch
            {
                3 => "docs/history/implementation/items/item-main-fields-remaining-20261011.md; shared reader1411E6360 original3 ->string+208 and encoded DWORD+200; equipment1404B0980 ->1403D0830 ->1403513D0 consumes the definition/model reference; CCharaModel and SetEquip Weapon Mode diagnostic identify equipped model changes",
                4 => "docs/history/implementation/items/item-main-fields-remaining-20261011.md; shared reader1411E6360 original4 ->string+240; CTreasure140504BD0 gets item definition by GameData virtual776 and passes this string into ground model creation virtual24",
                39 => "docs/history/implementation/items/item-main-fields-remaining-20261011.md; shared reader1411E6360 original39 ->WORD+588; item use1404BFD30 compares target/self position distance against it; approach14052EBD0 uses0.8/0.7 of it; common base1404822C0 scales by100",
                40 => "docs/history/implementation/items/item-main-fields-remaining-20261011.md; shared reader1411E6360 original40 ->WORD+590; tooltip1407D30AD multiplies by float0.1 at14144AD64, formats %.1f and substitutes TextIndex4823 attack speed; display meaning confirmed, attack timer policy remains separate",
                47 => "docs/history/implementation/items/item-main-fields-remaining-20261011.md; original47 ->WORD+616; getter1407B3520 returns template value or GrowEquip+68; tooltip1407D1420 selects TextIndex497 critical damage and adds instance/combo values; raw numeric unit remains unconverted",
                48 => "docs/history/implementation/items/item-main-fields-remaining-20261011.md; original48 ->WORD+618; getter1407B49B0 returns template value or GrowEquip+70; tooltip1407D1420 selects TextIndex498 hit chance and adds instance/combo values; raw numeric unit remains unconverted",
                49 => "docs/history/implementation/items/item-main-fields-remaining-20261011.md; original49 ->WORD+620; getter1407B4990 returns template value or GrowEquip+72; tooltip1407D1420 selects TextIndex499 healing ratio and adds instance/combo values; raw numeric unit remains unconverted",
                50 => "docs/history/implementation/items/item-main-fields-remaining-20261011.md; original50 ->WORD+622; getter1407B50F0 returns template value or GrowEquip+74; tooltip1407D1420 selects TextIndex500 move speed and adds instance/combo values; raw numeric unit remains unconverted",
                55 => "docs/history/implementation/items/item-main-fields-remaining-20261011.md; original55 ->WORD+630; repair1404B4C90 assembly1404B4CD8..1404B4D10 multiplies missing durability by this word and double0.01 at1414CAF48; positive truncated result otherwise1; repair request1404B82D0 compares against money key1",
                >= 57 and <= 59 => "docs/history/implementation/items/item-main-fields-remaining-20261011.md; reader1411E6360 original57..59 ->map+720 keys1..3 with int32 effect ID payload+32; all540 nonempty current item values resolve in C_Enchant a3573239eb099f00801f26212613ad35fc53e0eae695b09fc05a11cfed5bffb4 and T_Enchant_cn 757a3c1debe9446e3e436b97df070b439e170594c20ef8ccd685db8300fda6f3 to Sacred Energy Lv1/Lv2/Lv3 respectively; mall shares the reader but all three fields are empty; reference semantics confirmed, unlock/application consumer and strengthening thresholds remain unverified",
                60 or 61 => "docs/history/implementation/items/item-main-fields-remaining-20261011.md; original60/61 ->WORD+642/DWORD+644; ShopWnd140D8EF20 compares required rank with player1404CD830 by rank type and formats TextIndex2833; type1000 uses1404CE790 and TextIndex105 guardian; type label140559F30 distinguishes fishing/archaeology/gathering/cooking/card/housing/sacred cabinet, not a universal production-only condition",
                68 => "docs/history/implementation/items/item-main-fields-remaining-20261011.md; original68 ->DWORD+692; helper1411E7E40 compares exactly0x40000000; chat140599370/1405AF990/ChannelWnd1405ACDA0 and inventory140C5C6E0 suppress item chat links; not evidence for trade/bind restrictions or a general bit mask",
                _ => reader
            };
        return $"{Evidence}; {field.Name}; {reader}; game.bin SHA256={game}; source SHA256={hash}";
    }
}
