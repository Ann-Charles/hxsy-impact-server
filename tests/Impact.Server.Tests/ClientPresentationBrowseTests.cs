using Impact.Server.Persistence.ClientData;

internal static class ClientPresentationBrowseTests
{
    internal static Task Run()
    {
        const string path = "work/runtime/sqlite/impact_client_18_0_1_58.db";
        const string game = "21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2";
        const string index = "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388";
        var resources = new ClientResourceCatalog(path, game, index);
        var browse = new ClientPresentationBrowseCatalog(resources);
        var effects = browse.Search("effect");
        Require(effects.Total > 1000 && effects.Items.Count == 25 && effects.Models.Count == 4,
            "Effect browsing failed to consume the canonical resource registry.");
        var effect = effects.Items.First(item => item.Playable);
        Require(effect.Id == int.Parse(effect.Key[1..]) && effect.References.All(reference => reference.Fields.Contains(effect.Key)),
            "Effect ID was guessed independently of the original native-format resource stem.");
        Require(browse.Search("effect", effect.Key).Items.Any(item => item.Key == effect.Key), "Effect exact-key search failed.");
        Require(browse.Search("effect", "s100131").Items.Any(item => item.Id == 100131 && item.Playable), "Minimum-width native formatting incorrectly discarded six-digit effects.");
        Require(browse.Search("effect", "s000351").Items.Any(item => item.Id is null && !item.Playable), "An extra leading zero was guessed into a different native resource.");
        Require(browse.Search("effect", page: 2).Items.All(item => effects.Items.All(first => item.Key != first.Key)), "Pagination duplicated references.");
        var modelCatalog = new ClientModelActionCatalog(resources);
        foreach (var model in effects.Models)
        {
            var actions = browse.Search("action", model: model.Path, pageSize: 100);
            var definition = modelCatalog.Get(model.Path).Definition!;
            Require(actions.Total == definition.Actions.Count && actions.Items.All(item => item.Model == model.Path
                && definition.FindAction(item.Id!.Value) is { } original && item.Resource == original.KfPath && item.SequenceId == original.SequenceId
                && item.References.Single().ByteOffset == original.SourceByteOffset && item.References.Single().SourceRow is null),
                "Action browsing crossed body models or confused IDs, sequence indices and offsets.");
        }
        var sounds = browse.Search("sound", pageSize: 100);
        Require(sounds.Total > 0 && sounds.Items.All(item => item.Id is null && item.References.Count > 0
            && item.References.All(reference => reference.Fields.Contains(item.Key))), "Sound browsing fabricated IDs or resource names.");
        foreach (var query in new Action[] { () => browse.Search("effect", page: int.MaxValue), () => browse.Search("effect", pageSize: 101),
            () => browse.Search("action", model: "biology/m021.kfm"), () => browse.Search("unknown"), () => browse.Search("effect", new string('x', 101)) })
        {
            try { query(); throw new Exception("Invalid browse query was accepted."); } catch (ArgumentException) { }
        }
        try { new ClientPresentationBrowseCatalog(new(path, new string('0', 64), index)).Search("effect"); throw new Exception("Foreign client sample was accepted."); }
        catch (InvalidDataException) { }
        Console.WriteLine($"PASS canonical presentation browse: {effects.Total} effects, {sounds.Total} scene sound/music references, four isolated player models, provenance, paging and sample rejection.");
        return Task.CompletedTask;
    }
    private static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }
}
