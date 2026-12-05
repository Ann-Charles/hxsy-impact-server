using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;

internal static class AutomaticCombatTestData
{
    internal static readonly SceneOrdinaryAiProfile Ai = new(2, 4, 2, .5f, 45,
        SceneOrdinaryAiGuardDefault.V15Ordinary45, SceneOrdinaryAiReturnPolicy.GroupNoneBirth,
        new(false, true, false, false, false));
    internal static CharacterInitialProfile PlayerProfile => CharacterInitialProfile.Create(4) with
    { CurrentHp = 100, MaxHp = 100, DerivedField36 = 0, DerivedField40 = 0 };
    internal static PlayerCombatCacheSnapshot Cache
    {
        get { PlayerCombatCacheSnapshot.TryCreate(PlayerProfile, out var cache); return cache!; }
    }

    internal static SceneBiologyDefinition Definition()
    {
        var resource = new ClientKfmResource(1, "biology/m021.kfm", "resource", "payload",
            "container", "container-sha", 0, 1, 100, "0", "0",
            new("2.2.0.0b", "M021.nif", "m021", 41, 8));
        var model = new BiologyMotionDefinition(21, "21", "M021.kfm", "m021", 1, [],
            "BiologyList.ini", "V.2", 2, "source", "resource", resource);
        var combat = new CandidateBiologyCombatDefinition(40323, 20, false, 11, false, 0, true,
            "40323", 1, "C_Biology.ini", "V.11", "source", "resource", [], WaveRaw: 0);
        var actions = new ModelActionDefinition(resource, "Bip01",
            Array.AsReadOnly(new[] { new KfmActionDefinition(1020, "attack.kf", 0, 50, 20),
                new KfmActionDefinition(1120, "attack2.kf", 1, 70, 20) }), 100);
        MotionTimelineDefinition Timeline(int id) => new("m021", id, 4, "attack", $"m021,{id}", 1, [],
            Array.AsReadOnly(new[] { new MotionTextKeyDefinition(.2f, "hit", "a", 1, []),
                new MotionTextKeyDefinition(.2f, "hit_l", "b", 2, []),
                new MotionTextKeyDefinition(.4f, "hit_r", "c", 3, []),
                new MotionTextKeyDefinition(1, "end", "d", 4, []) }),
            "Motion.ini", "V.6", 6, "motion-source", "motion-resource");
        var fields = Enumerable.Repeat("", 71).ToArray();
        fields[10] = "5";
        return new(40323, "test", null, "2", Array.AsReadOnly(fields), TemplateMaxHp: 100, TemplateLevel: 3, TemplateCategory: 1,
            CandidateCombat: combat, MotionModel: model, ModelMeleeTimelines: [Timeline(1020), Timeline(1120)],
            ModelActions: actions);
    }

    internal static SceneAutomaticOrdinaryAttackProfile Profile() =>
        SceneAutomaticOrdinaryAttackProfile.Create(Definition(), Ai)
        ?? throw new Exception("The synthetic qualified action profile was rejected.");

    internal static LocalScenePlacement Placement(uint placementId = 1, ScenePoint? position = null)
    {
        var definition = Definition();
        if (!SceneBiologyPlayerCombatProfile.TryCreate(definition, out var core, out var reason))
            throw new InvalidDataException("The automatic combat fixture lacks its common biology attribute core: " + reason);
        var attack = SceneAutomaticOrdinaryAttackProfile.Create(definition, Ai)
            ?? throw new InvalidDataException("The automatic combat fixture lacks qualified melee actions.");
        return new(placementId, definition.ClientId, position ?? new(0, 0), IsOffensiveTarget: true,
            InitialMaxHp: definition.TemplateMaxHp, InitialLevel: checked((byte)definition.TemplateLevel!.Value),
            AiProfile: Ai, AutomaticCombatProfile: attack,
            CombatClassification: SceneBiologyCombatClassification.Create(definition))
        { TargetCombatProfile = core };
    }

    internal sealed class Clock(bool useVirtualUtc = false) : TimeProvider
    {
        private long timestamp;
        private readonly DateTimeOffset utcOrigin = DateTimeOffset.UtcNow;
        public override DateTimeOffset GetUtcNow() => useVirtualUtc
            ? utcOrigin + TimeSpan.FromTicks(GetTimestamp()) : base.GetUtcNow();
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => Interlocked.Read(ref timestamp);
        public void Advance(TimeSpan elapsed) => Interlocked.Add(ref timestamp, elapsed.Ticks);
    }
    internal sealed class Draws(params int[] values) : ICandidateOrdinaryMeleeRandom
    {
        private readonly Queue<int> remaining = new(values);
        public int Calls { get; private set; }
        public int Next(int bound) { Calls++; return remaining.Count > 0 ? remaining.Dequeue() : 1; }
    }
}
