namespace Impact.Server.Persistence.ClientData;

internal static class ClientSpellRootFieldEvidence
{
    internal const string GameSha256 = ClientResourceIdentity.GameSha256;
    internal const string PackageIndexSha256 = ClientResourceIdentity.PackageIndexSha256;
    internal const string SourceSha256 = "11c66df91b764c3d85a9e29ce805c3f13219c4fd64a06516c962bd2406d2d8ce";

    internal const int SkillActionIndex = 3;
    internal const int BaseCooldownIndex = 37;
    internal const int BaseMaxCastDistanceIndex = 39;
    internal const int AttackCoefficientIndex = 55;
    internal const int FormulaCoefficientIndex = 58;
    internal const int RootEffectIdsIndex = 62;

    // Zero-based ordinals. A confirmed layout alone does not confirm runtime probability semantics.
    internal static (string Status, string Evidence)? For(string source, string sourceSha256,
        string gameSha256, string packageIndexSha256, int ordinal)
    {
        if (source != "C_Spell.ini" || sourceSha256 != SourceSha256 || gameSha256 != GameSha256 ||
            packageIndexSha256 != PackageIndexSha256) return null;
        var field = ordinal switch
        {
            SkillActionIndex => ("confirmed", "original4 -> DWORD definition+36; parser1411EC750; " +
                "current own-player S16863 action selection140436E50/140473880/1404D8380, " +
                "current KFM/Motion matching; docs/history/implementation/combat/targeted-skill-current-inputs-b23-20261009.md"),
            BaseCooldownIndex => ("confirmed", "original38 -> DWORD definition+400; parser1411EC750; " +
                "CoolDownInfo140C42DD0 reads at140C42F62, category3 base multiplied by0.1; " +
                "base only, final cooldown and overrides separate; docs/history/implementation/combat/skill-combat-data.md"),
            BaseMaxCastDistanceIndex => ("confirmed", "original40 -> float definition+408; " +
                "current1404EBCF1 movss xmm7,[skill+198h], maximum passed at1404EBEAF/EB2 " +
                "to actor distance comparison1403C1950 at1404EBEBB; " +
                "base maximum input only, not area radius or final server range; docs/history/implementation/combat/ordinary-skill-target-distance-20261009.md"),
            AttackCoefficientIndex => ("confirmed", "original56 -> WORD definition+516; parser1411EE1CB; " +
                "current1407B0240 assembly multiplies low16 coefficient by attack input and0.01; " +
                "docs/history/implementation/combat/targeted-skill-current-inputs-b23-20261009.md"),
            FormulaCoefficientIndex => ("confirmed", "original59 -> WORD definition+522; parser1411EE1F8; " +
                "current1407B0240 assembly multiplies unsigned coefficient by selected SpellFormula+4 and0.01; " +
                "formula selection separate; docs/history/implementation/combat/targeted-skill-current-inputs-b23-20261009.md"),
            RootEffectIdsIndex => ("confirmed", "original63 -> definition+536 vector of semicolon-separated effect IDs; " +
                "parser1411EC750, current C_Enchant client-key references and complete root vector consumers; " +
                "root IDs are not macro IDs or flattened child buff IDs; " +
                "docs/history/implementation/combat/skill-generic-executor-field-map-20261010.md; " +
                "work/exports/skill-field-names-20261011/current-field-consumers-scoped-v2.json"),
            74 => ("confirmed", "docs/history/implementation/character/adventure-road-central-attributes-20261011.md; " +
                "original75 -> WORD definition+616; Impact parser1411EC750; " +
                "skill tooltip1407E14F0 reads definition word308 and selects skill group kind14 bonus " +
                "at1407E1835; current2210 raw group/effect pairs independently match C_Spell original75"),
            63 => ("unverified", "layout confirmed: original64 -> BYTE definition+560; " +
                "parser VA0x1411EC750, calls0x1411EE364..0x1411EE36E via0x1411E55C0; " +
                "runtime probability/signed comparison unverified for Impact, V15 candidate only; " +
                "current180 exact global-Spell-getter sites, bounded100-instruction return-pointer scan " +
                "finds no qualified560 consumer; excludes neither cached/stack/indirect readers nor later instructions; " +
                "docs/history/implementation/combat/skill-fields-remaining27-20261014.md"),
            64 => ("confirmed", "original65 -> DWORD definition+564; parser calls0x1411EE373..0x1411EE37D via0x1411E5680; " +
                "positive effect time in tenths of a second: tooltip0x14079EDF0 token49 branch0x1407A0522 reads+564, " +
                "multiplies by0.1 loaded at0x14079FD65 from0x14144AD64 and displays %.1f; " +
                "T_Spell_cn client_id52333 uses #49# seconds, raw50 displays5.0; " +
                "negative/permanent/direct-command runtime semantics remain unverified for Impact"),
            _ => ((string, string)?)null
        };
        return field is null ? null : (field.Value.Item1,
            "docs/history/implementation/combat/all-profession-skill-combat-repair-20261010.md#根效果概率持续时间与当前列映射10日追加; " +
            "Impact game.bin SHA256=" + GameSha256 + "; base=0x140000000; MCP13336; " + field.Value.Item2);
    }
}
