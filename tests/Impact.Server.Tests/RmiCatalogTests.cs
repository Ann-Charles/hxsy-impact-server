using System.Text.Json.Nodes;
using Impact.Server.Protocol;

internal static class RmiCatalogTests
{
    private const string MapHash = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";

    public static Task Run()
    {
        var directory = Path.Combine("work", "tmp", "tests", "rmi-catalog-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "synthetic.json");
        var fixture = Fixture();
        RmiCatalog Load(JsonObject document)
        {
            File.WriteAllText(path, document.ToJsonString());
            return RmiCatalog.Load(path, RmiCatalog.SupportedGameSha256, MapHash);
        }
        var catalog = Load(fixture);
        var world = catalog.Find(RmiChannel.World, 12767, RmiDirection.C2S)!;
        var zone = catalog.Find(RmiChannel.Zone, 12767, RmiDirection.C2S)!;
        Require(world.AnalysisName == "WorldReport" && zone.AnalysisName == "ZoneInitialization",
            "An equal wire ID from different registries must remain distinct.");
        Require(catalog.Find(RmiChannel.World, 12767, RmiDirection.S2C) is null &&
            catalog.Find(RmiChannel.Login, 12767) is null && catalog.Find(RmiChannel.Zone, 65000) is null,
            "A missing direction or annotation must not acquire an invented meaning.");
        Require(world.WireStatus == RmiKnowledgeStatus.Confirmed && world.SemanticStatus == RmiKnowledgeStatus.Partial &&
            world.Implementation.Handling == RmiHandlingStatus.ParsedOnly &&
            world.ClientValidation.Status == RmiClientValidationStatus.Pending,
            "Wire, semantics, handling and real-client validation must remain independent.");
        Require(world.Fields[0].Name == "Field32" && world.Fields[0].ObjectOffset == 32 &&
            world.Fields[0].MeaningStatus == RmiKnowledgeStatus.Unknown &&
            world.Implementation.LocalPolicies.Single() == "Synthetic local policy",
            "Unknown offsets and local policies must survive a round trip.");
        Expect<NotSupportedException>(() => ((IList<RmiFieldAnnotation>)world.Fields).Add(world.Fields[0]));
        Expect<NotSupportedException>(() => ((IList<RmiAnnotation>)catalog.Entries).Clear());

        void Reject(Action<JsonObject> change)
        {
            var modified = (JsonObject)fixture.DeepClone();
            change(modified);
            Expect<InvalidDataException>(() => Load(modified));
        }
        Reject(document => document["annotations"]!.AsArray().Add(document["annotations"]![0]!.DeepClone()));
        Reject(document => document["annotations"]![1]!["channel"] = "world");
        Reject(document => document["gameSha256"] = new string('b', 64));
        Reject(document => document["registryMapSha256"] = new string('b', 64));
        Reject(document => document["version"] = "18.0.1.57");
        Reject(document => document["registryCounts"]!["Zone"] = 991);
        Reject(document => document["annotations"]![0]!["ordinal"] = 139);
        Reject(document => document["annotations"]![0]!["factoryRva"] = "0x0");
        Reject(document => document["annotations"]![0]!["nameOrigin"] = "originalClientName");
        Reject(document => document["annotations"]![0]!["direction"] = 0);
        Reject(document => document["annotations"]![0]!["unexpected"] = true);
        Reject(document => document["annotations"]![0]!["fields"]![0]!["name"] = "GuessedGameplayName");
        Reject(document => document["annotations"]![0]!["fields"]![0]!["bodyOffset"] = -1);
        Reject(document => document["annotations"]![0]!["evidence"]!["documents"]![0] = "../secret.txt");
        Reject(document => document["annotations"]![0]!["evidence"]!["documents"]![0] = "F:/secret.txt");
        Reject(document => document["annotations"]![0]!["clientValidation"]!["scope"] = "");

        var productionPath = Path.Combine("docs", "protocols", "rmi-semantics.18.0.1.58.json");
        var production = RmiCatalog.Load(productionPath);
        var classWindow = production.Find(RmiChannel.Zone, WeaponClassPackets.OpenSelectionMessage, RmiDirection.S2C)!;
        Require(classWindow.Ordinal == 756 && classWindow.FactoryRva == "0x10e5200"
            && classWindow.WireStatus == RmiKnowledgeStatus.Confirmed
            && classWindow.Fields.Single(field => field.Name == "Mode").BodyOffset == 0
            && classWindow.Fields.Single(field => field.Name == "Mode").WireType == "u16le"
            && classWindow.ClientValidation.Status == RmiClientValidationStatus.Pending,
            "Class reset window lost its current wire identity or overclaimed real-client validation.");
        Require(production.Entries.Count >= 96, "The version-bound annotation table lost documented protocols.");
        foreach (var message in new ushort[] { BuffPackets.AddMessage, BuffPackets.RemoveMessage, BuffPackets.RemovalRefreshMessage,
            HealingPackets.RecoveryPresentationMessage })
        {
            var annotation = production.Find(RmiChannel.Zone, message, RmiDirection.S2C)!;
            Require(annotation.WireStatus == RmiKnowledgeStatus.Confirmed &&
                annotation.SemanticStatus == RmiKnowledgeStatus.Partial &&
                annotation.ClientValidation.Status == RmiClientValidationStatus.Pending,
                "Native buff/healing layouts do not imply full gameplay or UI validation.");
        }
        Require(production.Find(RmiChannel.World, 12767) != production.Find(RmiChannel.Zone, 12767),
            "The production overlay must distinguish both 12767 registrations.");
        var classes = production.Find(RmiChannel.Zone, WeaponClassPackets.ChangedMessage, RmiDirection.S2C)!;
        Require(classes.Ordinal == 727 && classes.FactoryRva == "0x10d24d0" && classes.WireStatus == RmiKnowledgeStatus.Confirmed
            && classes.Implementation.Handling == RmiHandlingStatus.Partial && classes.ClientValidation.Status == RmiClientValidationStatus.Pending
            && classes.Fields.Single(field => field.Name == "Mode").BodyOffset == 0
            && classes.Fields.Single(field => field.Name == "ClassMask").BodyOffset == 8,
            "Secondary class notification lost its current native identity or overclaimed player selection support.");
        var levelUp = production.Find(RmiChannel.Zone, CharacterExperiencePackets.LevelUpMessage, RmiDirection.S2C)!;
        Require(levelUp.Ordinal == 435 && levelUp.FactoryRva == "0x10def10"
            && levelUp.WireStatus == RmiKnowledgeStatus.Confirmed
            && levelUp.ClientValidation.Status == RmiClientValidationStatus.Pending
            && levelUp.Fields.Single(field => field.Name == "CurrentHp").BodyOffset == 7
            && levelUp.Fields.Single(field => field.Name == "Field44").MeaningStatus == RmiKnowledgeStatus.Unknown,
            "Native level-up lost its current sample identity, absolute HP offset or unresolved final field.");
        var skillRegistration = production.Find(RmiChannel.Zone, PlayerSkillRegistrationPackets.Message, RmiDirection.S2C)!;
        Require(skillRegistration.Ordinal == 437 && skillRegistration.FactoryRva == "0x10dcc80"
            && skillRegistration.WireStatus == RmiKnowledgeStatus.Confirmed
            && skillRegistration.ClientValidation.Status == RmiClientValidationStatus.Pending
            && skillRegistration.Fields.Single(field => field.Name == "RawValue").WireType == "u16le"
            && skillRegistration.Fields.Single(field => field.Name == "Field40").BodyOffset == 6
            && skillRegistration.Fields.Single(field => field.Name == "Field40").MeaningStatus == RmiKnowledgeStatus.Unknown,
            "Native skill registration lost the current factory, WORD value or unresolved final DWORD.");
        var removalRefresh = production.Find(RmiChannel.Zone, BuffPackets.RemovalRefreshMessage, RmiDirection.S2C)!;
        var skillValues = production.Find(RmiChannel.Zone, PlayerSkillRegistrationPackets.ValuesMessage, RmiDirection.S2C)!;
        Require(skillValues.Ordinal == 738 && skillValues.FactoryRva == "0x10f6590"
            && skillValues.WireStatus == RmiKnowledgeStatus.Confirmed
            && skillValues.Fields.Single(field => field.Name == "Entries").BodyOffset == 2
            && skillValues.ClientValidation.Status == RmiClientValidationStatus.Pending,
            "Current existing skill value batch lost its native identity or interleaved pair layout.");
        Require(removalRefresh.Ordinal == 580 && removalRefresh.FactoryRva == "0x10d6f60" &&
            removalRefresh.Fields.Single(field => field.Name == "Field40").MeaningStatus == RmiKnowledgeStatus.Unknown &&
            removalRefresh.Fields.Single(field => field.Name == "Field44").MeaningStatus == RmiKnowledgeStatus.Unknown,
            "The native empty-window refresh must retain its verified identity and unresolved trailing field semantics.");
        var gmText = production.Find(RmiChannel.Zone, GmChatPackets.RequestMessage, RmiDirection.C2S)!;
        var gmReply = production.Find(RmiChannel.Zone, GmChatPackets.ReplyMessage, RmiDirection.S2C)!;
        Require(gmText.Ordinal == 3 && gmText.FactoryRva == "0x10ca830" && gmReply.Ordinal == 417
            && gmReply.FactoryRva == "0x10eff60" && gmText.WireStatus == RmiKnowledgeStatus.Confirmed
            && gmReply.WireStatus == RmiKnowledgeStatus.Confirmed
            && gmText.ClientValidation.Status == RmiClientValidationStatus.Pending
            && gmReply.ClientValidation.Status == RmiClientValidationStatus.Pending,
            "Local GM chat must retain current native identities and pending real-client validation.");
        var gmEffect = production.Find(RmiChannel.Zone, GmPresentationPackets.EffectMessage, RmiDirection.S2C)!;
        var gmSound = production.Find(RmiChannel.Zone, GmPresentationPackets.SoundMessage, RmiDirection.S2C)!;
        Require(gmEffect.Ordinal == 527 && gmEffect.FactoryRva == "0x10e5e50"
            && gmSound.Ordinal == 619 && gmSound.FactoryRva == "0x10e62f0"
            && gmEffect.Fields.Single(field => field.ObjectOffset == 36).WireType == "f32le"
            && gmSound.Fields.Single(field => field.ObjectOffset == 76).MeaningStatus == RmiKnowledgeStatus.Unknown
            && gmEffect.ClientValidation.Status == RmiClientValidationStatus.Pending
            && gmSound.ClientValidation.Status == RmiClientValidationStatus.Pending,
            "GM preview must retain the current registration identities, float action field, unresolved sound parameter and pending live validation.");
        return Task.CompletedTask;
    }

    private static JsonObject Fixture()
    {
        JsonObject Entry(string channel, string name, string factory) => new()
        {
            ["channel"] = channel,
            ["ordinal"] = 0,
            ["wireId"] = 12767,
            ["factoryRva"] = factory,
            ["direction"] = "c2s",
            ["analysisName"] = name,
            ["nameOrigin"] = "analysis",
            ["wireStatus"] = "confirmed",
            ["semanticStatus"] = "partial",
            ["layout"] = "u32 Field32",
            ["fields"] = new JsonArray(new JsonObject
            {
                ["name"] = "Field32",
                ["wireType"] = "u32",
                ["meaningStatus"] = "unknown",
                ["meaning"] = "Unknown original semantics",
                ["bodyOffset"] = 0,
                ["objectOffset"] = 32
            }),
            ["implementation"] = new JsonObject
            {
                ["codecImplemented"] = true,
                ["handling"] = "parsedOnly",
                ["scope"] = "Only reads the report",
                ["localPolicies"] = new JsonArray("Synthetic local policy")
            },
            ["clientValidation"] = new JsonObject { ["status"] = "pending", ["scope"] = "No real-client test" },
            ["evidence"] = new JsonObject
            {
                ["documents"] = new JsonArray("docs/protocols/rmi-catalog.md"),
                ["sourceFiles"] = new JsonArray(),
                ["addresses"] = new JsonArray("0x140001000")
            }
        };
        return new JsonObject
        {
            ["schemaVersion"] = 1,
            ["module"] = "game.bin",
            ["version"] = RmiCatalog.SupportedVersion,
            ["gameSha256"] = RmiCatalog.SupportedGameSha256,
            ["imageBase"] = "0x140000000",
            ["registryMapSha256"] = MapHash,
            ["registryMapPath"] = "work/exports/synthetic-map.json",
            ["registryCounts"] = new JsonObject { ["Login"] = 9, ["World"] = 139, ["Zone"] = 992 },
            ["annotations"] = new JsonArray(Entry("world", "WorldReport", "0x1000"),
                Entry("zone", "ZoneInitialization", "0x2000"))
        };
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void Expect<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new InvalidOperationException($"Expected {typeof(T).Name}.");
    }
}
