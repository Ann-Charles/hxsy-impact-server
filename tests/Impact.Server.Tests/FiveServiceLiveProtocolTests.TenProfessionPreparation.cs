using System.Text.Json;
using Impact.Server.Persistence.ClientData;

internal static partial class FiveServiceLiveProtocolTests
{
    internal static async Task PrepareTenProfessionRoster()
    {
        var workspace = Directory.GetCurrentDirectory();
        var evidence = Path.GetFullPath(Environment.GetEnvironmentVariable("HXSY_TEN_PROFESSION_EVIDENCE")
            ?? "work/logs/20261018/ten-profession-roster-preparation-" + DateTimeOffset.UtcNow.ToString("HHmmss"));
        Directory.CreateDirectory(evidence);
        var resources = Resources();
        var skills = new ClientSkillCatalog(resources);
        // Names are the user's requested professions. Masks come exclusively
        // from the current C_WeaponSkill/T_TextIndex-backed catalog.
        (string Name, string Key)[] requested =
            [("剑盾", "shield"), ("小竖琴", "harp"), ("双手杖", "staff"),
             ("法书", "book"), ("魔枪", "lance"), ("圣剑", "holy")];
        var selected = requested.Select(request =>
        {
            var matches = skills.Classes.Where(current => current.Name == request.Name).ToArray();
            Require(matches.Length == 1, "Requested profession has no unique current canonical label: " + request.Name);
            return (Mask: matches[0].ClassMask, request.Key, Name: "组测" + matches[0].Name);
        }).ToArray();
        var items = new ClientItemCatalog(new(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256), resources);
        var weapons = new ClientMainWeaponCatalog(resources);
        var strengthening = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new(resources));
        await using var retained = new PersistentCombatRoster(workspace, 1, readExistingOnly: true);
        var existing = retained.LoadExisting();
        await using var added = new PersistentCombatRoster(workspace, 1, selected, "six-profession-party-experts60");
        try
        {
            var members = await added.PrepareAsync(resources, items, skills, weapons, strengthening,
                character => WaitReleased(added.Target, character), prepareBothBranches: true);
            var all = existing.Concat(members).ToArray();
            Require(all.Length == 10 && all.Select(member => member.Character.AccountId).Distinct().Count() == 10
                && all.Select(member => member.Character.Id).Distinct().Count() == 10
                && all.Select(member => member.Character.ClassId).Distinct().Count() == 10,
                "Ten-profession preparation did not retain ten distinct real accounts, characters and professions.");
            await Write("prepared.json", new
            {
                Prepared = true, Retained = true, CombatTested = false,
                ExistingRosterPath = retained.Path, NewRosterPath = added.Path,
                Members = all.Select(member => new { member.Account, member.Character.AccountId, member.Character.Id,
                    member.Character.Name, member.Character.ClassId }),
                Preparation = added.Preparation,
                Source = resources.GetSourceInfo("C_WeaponSkill.ini"),
                resources.GameSha256, resources.PackageIndexSha256,
                Boundary = "Persistent real data preparation only. Existing four identities were loaded without reset. "
                    + "Six new identities are reused on subsequent runs; no fixture, deletion, online owner edit, native combat, party or Eidolon success is asserted."
            });
            Console.WriteLine("TEN PROFESSIONS prepared and retained: " + string.Join(',', all.Select(member =>
                member.Account + "/" + member.Character.Id + "/" + member.Character.ClassId)));
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            await Write("failure.json", new { Error = error.ToString(), Preparation = added.Preparation,
                ExistingRosterPath = retained.Path, NewRosterPath = added.Path, Retained = true });
            throw;
        }

        Task Write(string name, object value) => File.WriteAllTextAsync(Path.Combine(evidence, name),
            JsonSerializer.Serialize(value, new JsonSerializerOptions { WriteIndented = true }));
    }
}
