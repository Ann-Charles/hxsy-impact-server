namespace Impact.Server.Persistence.ClientData;

internal static class ClientSkillFieldEvidence
{
    // Confirmed fields receive semantic names via ClientSemanticFieldNames; source bytes never change.
    internal static string? For(string source, int ordinal) => source switch
    {
        "C_Spell.ini" => ordinal switch
        {
            28 => "kind / definition+356; SkillMainWnd selects kinds2/18",
            30 => "flags / u64 definition+368; skill and panel gates",
            33 => "weapon class mask / definition+384; compared with main/sub weapon mask",
            69 => "main-weapon required level / u16 definition+604; compared with character level",
            70 => "sub-weapon required level / u16 definition+606; compared with character level",
            72 => "registration value ceiling / u16 definition+610; UI displays mastery at this value",
            _ => null
        },
        "T_Spell_cn.ini" when ordinal == 1 => "localized skill name",
        _ => null
    };
}
