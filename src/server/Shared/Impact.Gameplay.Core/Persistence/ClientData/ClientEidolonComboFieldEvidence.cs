namespace Impact.Server.Persistence.ClientData;

internal static class ClientEidolonComboFieldEvidence
{
    internal const string Source = "C_PartnerCombo.ini";
    internal const string Sha256 = "d613dad40985c95fb3a4dbb548340bc5cabfb54e4d5fec417d4d2fad24822c06";
    internal static IReadOnlyList<ConfirmedResourceFieldName> Names { get; } =
    [
        new(Source, Sha256, 2, "weapon_class_mask_raw"),
        new(Source, Sha256, 3, "partner_client_id_raw"),
        new(Source, Sha256, 4, "base_combo_skill_ids_raw")
    ];
    internal static string? For(string source, string sha, string game, string index, int ordinal)
        => game == ClientLevelFieldEvidence.GameSha256 && index == ClientLevelFieldEvidence.PackageIndexSha256
            && source == Source && sha == Sha256 && ordinal is >= 1 and <= 3
            ? "docs/history/implementation/character/eidolon-combo-20261018.md; Impact .58 base140000000; "
                + "parser141202340 reads original1/2/3 to DWORD+0/+4/+8, original4 to vector<DWORD>+16 and first member+12; "
                + "indexes141F5FC60[partner+8][weapon+4]=record key; consumers140410E10/1405CCE20 use current active partner+16 "
                + "and main/sub weapon getter14034AA60, catalog+1376, selector1404F3830; original4 is base vector, not request-supplied IDs"
            : null;
}
