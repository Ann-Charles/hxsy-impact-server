using System.Globalization;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

// Impact .58 only. Source col34 associations are a documented draft interpretation,
// not a confirmed native reader offset. Definitions always come from the hash-checked SQLite catalog.
public sealed partial class ClientEidolonCatalog(ClientResourceCatalog resources)
{
    private readonly ClientDefinitionCache<uint, EidolonSceneAppearance> appearances = new();
    private readonly Lazy<ClientSceneCatalog> sceneDefinitions = new(() => new(resources));

    public EidolonSceneAppearance GetSceneAppearance(uint id) => appearances.Get(id, key =>
    {
        var definition = GetEidolon(key) ?? throw new InvalidDataException($"C_Partner.ini/{key}: missing unique 137-column definition.");
        if (resources.GetSourceInfo("C_Partner.ini")?.Sha256 != "b78f0aab54698202f61e33dad43bb8670c9d9a812be073666e0e4055b1eb2629")
            throw new InvalidDataException("C_Partner.ini: current summon source hash differs.");
        // Candidate model association from current original3; not a confirmed field rename.
        var picture = LocalSceneAppearance.PictureId(new(key, "", null, "", ["", definition.SceneModelRaw]))
            ?? throw new InvalidDataException($"C_Partner.ini/{key}/original3: unsupported scene model '{definition.SceneModelRaw}'.");
        var biology = sceneDefinitions.Value.GetBiologyDefinition(Impact.Server.Protocol.EidolonPackets.ActorTemplate);
        if (biology.TemplateMaxHp is not > 0 || biology.TemplateAiClientId is not > 0)
            throw new InvalidDataException($"C_Biology.ini/{biology.ClientId}: summon template HP/AI mapping unavailable.");
        var aiSource = resources.GetSourceInfo("C_Ai.ini");
        var aiRows = resources.GetByClientId("C_Ai.ini", biology.TemplateAiClientId.Value);
        if (aiSource?.Sha256 != ClientAiFieldEvidence.SourceSha256 || aiRows.Count != 1 || aiRows[0].Fields.Length != 48)
            throw new InvalidDataException($"C_Ai.ini/{biology.TemplateAiClientId}: unique current summon movement row unavailable.");
        // Current special-template AI explicitly has run=0 and walk>0. A
        // friendly summon moves at the sourced walking pace in that branch;
        // it is not an ordinary hostile AI requiring both speeds positive.
        var ai = aiRows[0].Fields;
        if (!float.TryParse(ai[3], NumberStyles.Float, CultureInfo.InvariantCulture, out var walk) || !float.IsFinite(walk) || walk <= 0
            || !float.TryParse(ai[6].Length == 0 ? "0" : ai[6], NumberStyles.Float, CultureInfo.InvariantCulture, out var run)
            || !float.IsFinite(run) || run < 0)
            throw new InvalidDataException($"C_Ai.ini/{biology.TemplateAiClientId}/original4,7: summon movement pace unavailable.");
        // Template HP is a non-offensive scene baseline candidate, not the official
        // level/star/guardian formula. No attack or guardian contribution is granted here.
        var greeting = GetGreeting(picture, out var greetingIssue);
        return new(key, picture, run > 0 ? run : walk, biology.TemplateMaxHp.Value)
            { Greeting = greeting, GreetingIssue = greetingIssue };
    });

    public uint GetSummonCooldownTenths()
    {
        var rows = resources.GetByClientId("C_Spell.ini", Impact.Server.Protocol.EidolonPackets.SummonSkill);
        if (rows.Count != 1 || rows[0].Fields.Length != 87
            || !uint.TryParse(rows[0].Fields[ClientSpellRootFieldEvidence.BaseCooldownIndex],
                NumberStyles.None, CultureInfo.InvariantCulture, out var value) || value > short.MaxValue)
            throw new InvalidDataException("C_Spell.ini/62029/base_cooldown: current summon timing unavailable.");
        return value;
    }

    public EidolonDefinition? GetEidolon(uint clientId)
    {
        var rows = resources.GetByClientId("C_Partner.ini", clientId);
        if (clientId == 0 || rows.Count != 1 || rows[0].Fields.Length != 137) return null;
        var fields = rows[0].Fields;
        return new(clientId, fields[3], fields[4]) { SceneModelRaw = fields[2] };
    }

    public EidolonKeyDefinition? GetKey(uint itemId)
    {
        var fields = Item(itemId);
        if (fields is null) return null;
        try
        {
            if (Unsigned(fields[8]) != 70 || (Unsigned(fields[10]) & 1) == 0 ||
                Unsigned(fields[11]) is not (1 or 2) || Unsigned(fields[18]) != 0) return null;
            var target = checked((uint)Unsigned(fields[33]));
            if (GetEidolon(target) is null) return null;
            return new(itemId, target, checked((ushort)Unsigned(fields[13])), checked((uint)Unsigned(fields[68])));
        }
        catch (Exception error) when (error is FormatException or OverflowException) { return null; }
    }

    public EidolonWashDefinition? GetWash(uint itemId)
    {
        var fields = Item(itemId);
        if (fields is null) return null;
        try
        {
            if (Unsigned(fields[8]) != 83) return null;
            var star = checked((byte)Unsigned(fields[33]));
            if (star is < 1 or > 4) return null;
            return new(itemId, star, checked((ushort)Unsigned(fields[13])), checked((uint)Unsigned(fields[68])));
        }
        catch (Exception error) when (error is FormatException or OverflowException) { return null; }
    }

    private string[]? Item(uint itemId)
    {
        var rows = resources.GetByClientId("C_ItemMall.ini", itemId);
        if (rows.Count == 0) rows = resources.GetByClientId("C_Item.ini", itemId);
        return itemId != 0 && rows.Count == 1 && rows[0].Fields.Length == 69 ? rows[0].Fields : null;
    }

    private static ulong Unsigned(string value) => string.IsNullOrWhiteSpace(value) ? 0 :
        ulong.Parse(value, NumberStyles.None, CultureInfo.InvariantCulture);
}
