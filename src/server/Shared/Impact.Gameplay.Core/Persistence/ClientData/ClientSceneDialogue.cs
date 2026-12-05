namespace Impact.Server.Persistence.ClientData;

// Current C_Dialogue/T_Dialogue key and text layout. The caller owns the
// reference trigger; unsupported substitutions are diagnosed, never guessed.
internal static class ClientSceneDialogue
{
    internal static string? Read(ClientResourceCatalog resources, uint id)
    {
        var rows = resources.GetByClientId("T_Dialogue_cn.ini", id);
        if (rows.Count != 1 || rows[0].Fields.Length != 2) rows = resources.GetByClientId("C_Dialogue.ini", id);
        return rows.Count == 1 && rows[0].Fields.Length == 2
            && rows[0].Fields[1] is { Length: > 0 and <= 1024 } text
            && !text.Contains('\0') && !text.Contains('%') ? text : null;
    }
}
