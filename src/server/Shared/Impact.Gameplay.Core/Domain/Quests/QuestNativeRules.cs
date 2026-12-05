using System.Globalization;

namespace Impact.Server.Domain.Quests;

// Detached authoritative facts read inside the owning SQLite transaction. No client progress claims.
public sealed record QuestNativeFacts(uint MissionId, ushort Level, uint? MainWeaponMask,
    IReadOnlyDictionary<uint, QuestStatus> MissionStates, IReadOnlyDictionary<uint, long> OwnedItems,
    IReadOnlySet<uint> EquippedItems, IReadOnlyDictionary<int, long> ObjectiveCounts)
{
    public bool? CreationBoosted { get; init; }
    public IReadOnlySet<uint> DisabledMissions { get; init; } = new HashSet<uint>();
    public SceneKnownEnchantState? Enchants { get; init; }
}

public sealed record QuestRevivePoint(uint MapClientId, uint NodeId);

public enum QuestObjectiveEventKind { MonsterKilled, NpcTalk }

// The producer must qualify ownership/party eligibility before creating a credit. SourceId is a
// biology incarnation for death, or a unique verified conversation identity for NPC talk.
// There is deliberately no wire decoder for this server-side credit.
public sealed record QuestObjectiveCredit(QuestObjectiveEventKind Kind, Guid SourceId, uint TemplateId);

public static class QuestNativeEffects
{
    public const string GrantItem = "quest.grant-item";
    public const string ConsumeItem = "quest.consume-item";
    public const string RecycleItem = "quest.recycle-item-up-to";
    public const string Gold = "quest.reward-gold";
    public const string Currency = "quest.reward-currency";
    public const string InitializeObjective = "quest.initialize-objective";
    public const string RecycleBuff = "quest.recycle-buff";
    public const string Experience = "quest.reward-exp";
    public const string SetRevive = "quest.set-revive";
    public const string CloseMissions = "quest.close-missions";
    public const string Buff = "quest.reward-buff";
    public const string SceneEvent = "quest.scene-event";
    public const string CharacterStateFlag = "quest.character-state-flag";
    public const string UnlockFeature = "quest.unlock-feature";
    public const string Transport = "quest.transport";
    public const string EudemonStage = "quest.eudemon-stage";
    public const string AddEidolon = "quest.add-eidolon";
    public const string LearnSkill = "quest.learn-skill";
}

// V15 MissionServer b0b92656...: MC_IfFMS 0x5580B0, FMSCheckApproval 0x470D60,
// MC_IfCharLevel 0x5513A0, MC_IfCheckWeapon 0x550EA0, MC_FinishMonsterKilled 0x554A90,
// MC_FinishEquipItem 0x5515E0, MC_FinishItemCollect 0x5561B0, MC_FinishNPCTalk 0x5549C0.
// Current Impact column12/15/16/20 mapping: game.bin 21b31144..., 0x141215740 -> 0x14120BEA0.
// These are explicitly candidate business semantics. IDs stay uint and progress uses source slots,
// never the V15 ushort IDs or packed PMS key. Unsupported parameter families remain diagnostic.
public static class QuestNativeRules
{
    public static QuestRules Create(Func<QuestEffect, string?> validateEffect,
        Func<QuestDefinition, QuestInstruction, string?>? validateSceneEvent = null,
        Func<uint, string?>? validateObservedBuff = null,
        Func<QuestDefinition, QuestInstruction, string?>? validateItemTransfer = null,
        Func<uint, string?>? validateAreaTravel = null)
    {
        ArgumentNullException.ThrowIfNull(validateEffect);
        var rules = new QuestRules();
        rules.Register(QuestPhase.AcceptAction, "AcceptTPA", new()
        {
            Validate = i => i.Arguments.Count == 2 && Id(i.Arguments[0]) && Id(i.Arguments[1])
                ? validateEffect(Effect(QuestNativeEffects.Transport, i.Arguments)) : "Expected current map and normal-area keys.",
            PlanEffects = (i, _) => [Effect(QuestNativeEffects.Transport, i.Arguments)]
        });
        // V15 GainReward48BE90: stage0 is a character assignment; stages3/4
        // additionally operate on owned Elf containers. Those must not be silently dropped.
        rules.Register(QuestPhase.RewardAction, "RewardEudemonLevel", new()
        {
            Validate = i => i.Arguments.Count == 2 && i.Arguments[0] is "0" or "3" or "4"
                && ushort.TryParse(i.Arguments[1], out _)
                ? validateEffect(Effect(QuestNativeEffects.EudemonStage, i.Arguments))
                : "Eudemon stage requires an owned-partner lifecycle for this parameter family.",
            PlanEffects = (i, _) => [Effect(QuestNativeEffects.EudemonStage, i.Arguments)]
        });
        Action(QuestPhase.RewardAction, "RewardAddElf", QuestNativeEffects.AddEidolon,
            i => i.Arguments.Count == 1 && Id(i.Arguments[0]), i => i.Arguments);
        foreach (var phase in new[] { QuestPhase.AcceptAction, QuestPhase.RewardAction })
            rules.Register(phase, "MC", new()
            {
                Validate = i => i.Arguments.Count == 2 && i.Arguments[0] == "get_spell" && Id(i.Arguments[1])
                    ? validateEffect(Effect(QuestNativeEffects.LearnSkill, [i.Arguments[1]]))
                    : i.Arguments.Count == 4 && i.Arguments[0] == "Event_TriggerEvent"
                    && Id(i.Arguments[1]) && uint.TryParse(i.Arguments[2], NumberStyles.None, CultureInfo.InvariantCulture, out var seconds)
                    && seconds <= 3600 && i.Arguments[3] == "0"
                    ? null : "Only qualified Event_TriggerEvent roots are mapped.",
                ValidateDefinition = (d, i) => i.Arguments[0] == "get_spell" ? null
                    : validateSceneEvent is null ? "Scene event backend is not configured." : validateSceneEvent(d, i),
                PlanEffects = (i, c) => i.Arguments[0] == "get_spell"
                    ? [Effect(QuestNativeEffects.LearnSkill, [i.Arguments[1]])] : [Effect(QuestNativeEffects.SceneEvent,
                    new[] { c.Native!.MissionId.ToString(CultureInfo.InvariantCulture), ((int)phase).ToString(CultureInfo.InvariantCulture),
                        i.Slot.ToString(CultureInfo.InvariantCulture) }.Concat(i.Arguments.Skip(1)))]
            });
        rules.Register(QuestPhase.AcceptCondition, "If_FMS", new()
        {
            Validate = i => i.Arguments.Count == 2 && i.Arguments[1] is "done" or "open"
                && i.Arguments[0].Split(';').All(Id)
                && (i.Arguments[1] != "open" || !i.Arguments[0].Contains(';')) ? null : "Expected an OR mission list and done, or one open mission.",
            Evaluate = (i, c) => c.Native is { } f && i.Arguments[0].Split(';').Any(id =>
                f.MissionStates.TryGetValue(U(id), out var state) && (i.Arguments[1] == "done"
                    ? state == QuestStatus.Completed : state is QuestStatus.Active or QuestStatus.Ready))
        });
        rules.Register(QuestPhase.AcceptCondition, "If_CharLevel", new()
        {
            Validate = i => i.Arguments.Count == 2 && i.Arguments[0] == "1" && Positive(i.Arguments[1], ushort.MaxValue)
                ? null : "Only mode1 acceptance minimum level is mapped.",
            Evaluate = (i, c) => c.Native is { } f && f.Level >= U(i.Arguments[1])
        });
        rules.Register(QuestPhase.AcceptCondition, "If_CheckWeapon", new()
        {
            Validate = i => i.Arguments.Count == 1 && uint.TryParse(i.Arguments[0], out var family) && family <= 20
                ? null : "Expected a current weapon family bit index 0..20.",
            Evaluate = (i, c) => c.Native?.MainWeaponMask == (1u << checked((int)U(i.Arguments[0])))
        });
        rules.Register(QuestPhase.AcceptCondition, "If_CheckCreateLevelUp", new()
        {
            Validate = i => i.Arguments.Count == 1 && i.Arguments[0] is "0" or "1"
                ? null : "Expected normal/boosted creation flag 0 or 1.",
            Evaluate = (i, c) => c.Native?.CreationBoosted is { } boosted && boosted == (i.Arguments[0] == "1")
        });
        rules.Register(QuestPhase.Objective, "MonsterKilled", new()
        {
            Validate = i => i.Arguments.Count == 3 && Id(i.Arguments[0]) && Positive(i.Arguments[1], int.MaxValue)
                && i.Arguments[2] == "0" ? null : "Only monster/count/0 is mapped.",
            Evaluate = (i, c) => c.Native is { } f && f.ObjectiveCounts.GetValueOrDefault(i.Slot) >= U(i.Arguments[1])
        });
        rules.Register(QuestPhase.Objective, "TeachingComplete", new()
        {
            Validate = i => i.Arguments.Count == 2 && Positive(i.Arguments[0], 63) && Id(i.Arguments[1])
                ? i.Arguments[0] is "6" or "26" or "27" ? null : "Teaching action producer is not connected for this current teaching type."
                : "Expected current teaching type1..63 and dialogue reference.",
            Evaluate = (i, c) => c.Native is { } f && f.ObjectiveCounts.GetValueOrDefault(i.Slot) >= 1
        });
        rules.Register(QuestPhase.Objective, "AreaTravel", new()
        {
            Validate = i => i.Arguments.Count == 1 && Id(i.Arguments[0]) && U(i.Arguments[0]) % 100 is >= 51 and <= 59
                ? validateAreaTravel?.Invoke(U(i.Arguments[0])) : "Expected current node/event51..59 travel key.",
            Evaluate = (i, c) => c.Native is { } f && f.ObjectiveCounts.GetValueOrDefault(i.Slot) >= 1
        });
        rules.Register(QuestPhase.Objective, "NPCTalk", new()
        {
            // V15 MC_FinishNPCTalk5549C0 -> GenNPCTalkMission441280
            // derives acceptance PMS+1. It is a report-to target, not an event wait.
            Validate = i => i.Arguments.Count == 0
                ? validateEffect(InitialObjective(1, i.Slot))
                : i.Arguments.Count == 2 && Positive(i.Arguments[0], ushort.MaxValue - 1) && Id(i.Arguments[1])
                    ? null : "Expected report talk or explicit NPC/dialogue.",
            ValidateDefinition = (d, i) => i.Arguments.Count == 0 ? null
                : d.Scripts[QuestPhase.Objective].Instructions.Count(g => g.Name == "NPCTalk"
                    && g.Arguments.Count == 2 && g.Arguments[0] == i.Arguments[0]) != 1
                    ? "Repeated NPC talk objectives share the same native PMS key."
                    : validateItemTransfer?.Invoke(d, i),
            Evaluate = (i, c) => c.Native is { } f && f.ObjectiveCounts.GetValueOrDefault(i.Slot) >= 1,
            PlanAcceptanceEffects = (i, c) => i.Arguments.Count == 0 ? [InitialObjective(c.Native!.MissionId, i.Slot)] : []
        });
        // V15 MC_FinishPlayerLevel 551AA0 stores a signed threshold;
        // FMSCheckReward 480378..4805E6 uses >= for positive and <= for negative.
        rules.Register(QuestPhase.Objective, "PlayerLevel", new()
        {
            Validate = i => i.Arguments.Count == 2 && i.Arguments[0] is "1" or "2"
                && Positive(i.Arguments[1], (uint)short.MaxValue) ? null : "Expected minimum/maximum level mode1/2 and a positive signed threshold.",
            Evaluate = (i, c) => c.Native is { } f && (i.Arguments[0] == "1"
                ? f.Level >= U(i.Arguments[1]) : f.Level <= U(i.Arguments[1]))
        });
        rules.Register(QuestPhase.Objective, "CheckBuff", new()
        {
            Validate = i => i.Arguments.Count == 8 && i.Arguments[0] is "1" or "2" or "3" or "4"
                && Id(i.Arguments[1]) && ushort.TryParse(i.Arguments[2], NumberStyles.None, CultureInfo.InvariantCulture, out _)
                && ushort.TryParse(i.Arguments[3], NumberStyles.None, CultureInfo.InvariantCulture, out _)
                && uint.TryParse(i.Arguments[4], NumberStyles.None, CultureInfo.InvariantCulture, out _)
                && int.TryParse(i.Arguments[5], NumberStyles.Integer, CultureInfo.InvariantCulture, out _)
                && int.TryParse(i.Arguments[6], NumberStyles.Integer, CultureInfo.InvariantCulture, out _)
                && i.Arguments[7] is "0" or "1"
                ? validateObservedBuff?.Invoke(U(i.Arguments[1])) ?? (validateObservedBuff is null ? "Buff observer backend is not configured." : null)
                : "Expected comparator/effect/count/name-reference/node/x/y/recycle.",
            Evaluate = (i, c) => c.Native?.Enchants is { IsComplete: true } state && CompareBuff(
                state.Stacks.GetValueOrDefault(U(i.Arguments[1])), U(i.Arguments[2]), i.Arguments[0]),
            PlanCompletionEffects = (i, _) => i.Arguments[7] == "1"
                ? [Effect(QuestNativeEffects.RecycleBuff, [i.Arguments[1]])] : []
        });
        // V15 556070 -> 441160 generates acceptance InventoryItem and PMS,
        // and registers held/recycled item1. The source slot stays current.
        rules.Register(QuestPhase.Objective, "NPCItem", new()
        {
            Validate = i => i.Arguments.Count == 1 && Id(i.Arguments[0])
                ? validateEffect(Effect(QuestNativeEffects.GrantItem, [i.Arguments[0], "1"]))
                    ?? validateEffect(Effect(QuestNativeEffects.ConsumeItem, [i.Arguments[0], "1"]))
                    ?? validateEffect(Effect(QuestNativeEffects.InitializeObjective, ["1", i.Slot.ToString(CultureInfo.InvariantCulture), "1"]))
                : "Expected one current NPC delivery item.",
            Evaluate = (i, c) => c.Native is { } f && f.ObjectiveCounts.GetValueOrDefault(i.Slot) >= 1
                && f.OwnedItems.GetValueOrDefault(U(i.Arguments[0])) >= 1,
            PlanAcceptanceEffects = (i, c) => [Effect(QuestNativeEffects.GrantItem, [i.Arguments[0], "1"]),
                Effect(QuestNativeEffects.InitializeObjective, [c.Native!.MissionId.ToString(CultureInfo.InvariantCulture),
                    i.Slot.ToString(CultureInfo.InvariantCulture), "1"])],
            PlanCompletionEffects = (i, _) => [Effect(QuestNativeEffects.ConsumeItem, [i.Arguments[0], "1"])]
        });
        // V15 Mission556AA0 -> 441AF0 derives an acceptance grant per delivery
        // and consumes it only when selecting the NPC action. 554FF0 -> 442070
        // receives the item at selection, checks it is still held, then recycles at turn-in.
        // Current .58 141206720/1412064F0 map PMS4/PMS3, keyed by NPC.
        foreach (var name in new[] { "ItemGiven", "ItemGot" })
            rules.Register(QuestPhase.Objective, name, new()
            {
                Validate = i => i.Arguments.Count == 4 && Positive(i.Arguments[0], ushort.MaxValue - 1u)
                    && Id(i.Arguments[1]) && Id(i.Arguments[2]) && Positive(i.Arguments[3], (uint)short.MaxValue)
                    ? validateEffect(Effect(QuestNativeEffects.GrantItem, i.Arguments.Skip(2)))
                        ?? validateEffect(Effect(QuestNativeEffects.ConsumeItem, i.Arguments.Skip(2)))
                    : "Expected current NPC/dialogue/item/positive signed quantity; zero-quantity transfers remain unmapped.",
                ValidateDefinition = (d, i) => d.Scripts[QuestPhase.Objective].Instructions
                    .Count(g => g.Name == i.Name && g.Arguments[0] == i.Arguments[0]) != 1
                    ? "Multiple transfer actions share one native NPC PMS key."
                    : validateItemTransfer?.Invoke(d, i),
                Evaluate = (i, c) => c.Native is { } f && f.ObjectiveCounts.GetValueOrDefault(i.Slot) >= 1
                    && (i.Name == "ItemGiven" || f.OwnedItems.GetValueOrDefault(U(i.Arguments[2])) >= U(i.Arguments[3])),
                PlanAcceptanceEffects = (i, _) => i.Name == "ItemGiven"
                    ? [Effect(QuestNativeEffects.GrantItem, i.Arguments.Skip(2))] : [],
                PlanCompletionEffects = (i, _) => i.Name == "ItemGot"
                    ? [Effect(QuestNativeEffects.ConsumeItem, i.Arguments.Skip(2))] : []
            });
        // V15 555200 -> 445A60 -> 55BE50 -> 487320: an owned death
        // creates one item while held quantity is below the target; Zone91A480
        // first attempts inventory delivery, then scatters on failure.
        // The goal is authoritative inventory, not a monster kill counter.
        rules.Register(QuestPhase.Objective, "MonsterTreasureGot", new()
        {
            ValidateDefinition = (d, i) => RegisteredObjectives(d)
                .Where(g => g.Name == "MonsterTreasureGot" && g.Arguments.Count == 4 && g.Arguments[0] == i.Arguments[0])
                .Select(g => g.Arguments[2]).Distinct().Count() > 1
                ? "Repeated monster has conflicting PMS type2 item identities."
                : d.Scripts[QuestPhase.Objective].Instructions
                .Any(g => g.Name is "ItemCollect" or "ItemGot" or "ItemGiven" or "NPCItem"
                    && g.Arguments.Count > (g.Name is "ItemGot" or "ItemGiven" ? 2 : 0)
                    && g.Arguments[g.Name is "ItemGot" or "ItemGiven" ? 2 : 0] == i.Arguments[2])
                ? "Quest drop and another held-item goal share one item registration; mixed-family semantics remain unmapped." : null,
            Validate = i => i.Arguments.Count == 4 && Id(i.Arguments[0])
                && uint.TryParse(i.Arguments[1], NumberStyles.None, CultureInfo.InvariantCulture, out var rate) && rate <= 100
                && Positive(i.Arguments[2], ushort.MaxValue) && Positive(i.Arguments[3], ushort.MaxValue)
                ? validateEffect(Effect(QuestNativeEffects.GrantItem, [i.Arguments[2], "1"]))
                    ?? validateEffect(Effect(QuestNativeEffects.ConsumeItem, i.Arguments.Skip(2)))
                : "Expected monster/rate0..100/current uint16 ground item/positive quantity.",
            Evaluate = (i, c) => c.Native is { } f && f.OwnedItems.GetValueOrDefault(U(i.Arguments[2])) >= U(i.Arguments[3]),
            PlanCompletionEffects = (i, _) => [Effect(QuestNativeEffects.ConsumeItem, i.Arguments.Skip(2))]
        });
        rules.Register(QuestPhase.Objective, "EquipItem", new()
        {
            Validate = i => i.Arguments.Count == 3 && Id(i.Arguments[0]) && i.Arguments[1] == "1" && i.Arguments[2] == "1"
                ? null : "Only item/1/1 equipment goal is mapped.",
            Evaluate = (i, c) => c.Native is { } f && f.EquippedItems.Contains(U(i.Arguments[0]))
        });
        rules.Register(QuestPhase.Objective, "ItemCollect", new()
        {
            Validate = i => i.Arguments.Count == 5 && Id(i.Arguments[0]) && Positive(i.Arguments[1], ushort.MaxValue)
                && i.Arguments.Skip(2).All(v => int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out _))
                ? validateEffect(Effect(QuestNativeEffects.ConsumeItem, i.Arguments.Take(2))) : "Expected item/count/node/x/y.",
            Evaluate = (i, c) => c.Native is { } f && f.OwnedItems.GetValueOrDefault(U(i.Arguments[0])) >= U(i.Arguments[1]),
            PlanCompletionEffects = (i, _) => [Effect(QuestNativeEffects.ConsumeItem, i.Arguments.Take(2))]
        });
        Action(QuestPhase.AcceptAction, "AcceptInventoryItem", QuestNativeEffects.GrantItem,
            i => i.Arguments.Count == 3 && Id(i.Arguments[0]) && i.Arguments[1] == "9" && Positive(i.Arguments[2], ushort.MaxValue),
            i => [i.Arguments[0], i.Arguments[2]]);
        Action(QuestPhase.AcceptAction, "AcceptSetRevive", QuestNativeEffects.SetRevive,
            i => i.Arguments.Count == 2 && Positive(i.Arguments[0], ushort.MaxValue) && Id(i.Arguments[1]),
            i => i.Arguments);
        Action(QuestPhase.RewardAction, "RewardItem", QuestNativeEffects.GrantItem,
            i => Pair(i), i => i.Arguments);
        Action(QuestPhase.RewardAction, "RecycleItem", QuestNativeEffects.RecycleItem,
            i => Pair(i), i => i.Arguments);
        Action(QuestPhase.RewardAction, "RewardCharacterStateFlags", QuestNativeEffects.CharacterStateFlag,
            i => i.Arguments.Count == 2 && uint.TryParse(i.Arguments[0], NumberStyles.None, CultureInfo.InvariantCulture, out var bit)
                && bit <= 5 && i.Arguments[1] is "0" or "1", i => i.Arguments);
        Action(QuestPhase.AcceptAction, "AcceptCloseMission", QuestNativeEffects.CloseMissions,
            i => i.Arguments.Count > 0 && i.Arguments.All(Id), i => i.Arguments);
        foreach (var (phase, macro) in new[] { (QuestPhase.AcceptAction, "AcceptTime"), (QuestPhase.RewardAction, "RewardBuff") })
            rules.Register(phase, macro, new()
            {
                Validate = i => macro == "RewardBuff" ? Pair(i) ? null : "Expected effect and level."
                    : i.Arguments.Count == 4 && Id(i.Arguments[0]) && i.Arguments[1] == "0"
                        && Positive(i.Arguments[2], int.MaxValue / 10) && i.Arguments[3] == "1"
                        ? null : "Expected timed self effect/0/seconds/1.",
                ValidateDefinition = (d, i) => macro == "RewardBuff" && validateEffect(Effect(QuestNativeEffects.Buff, i.Arguments)) is null
                    ? null : validateSceneEvent?.Invoke(d, i) ?? (validateSceneEvent is null ? "Scene effect backend unavailable." : null),
                PlanEffects = (i, c) => macro == "RewardBuff" && validateEffect(Effect(QuestNativeEffects.Buff, i.Arguments)) is null
                    ? [Effect(QuestNativeEffects.Buff, i.Arguments)]
                    : [Effect(QuestNativeEffects.SceneEvent, [c.Native!.MissionId.ToString(CultureInfo.InvariantCulture),
                        ((int)phase).ToString(CultureInfo.InvariantCulture), i.Slot.ToString(CultureInfo.InvariantCulture),
                        uint.MaxValue.ToString(CultureInfo.InvariantCulture), "0", "0"])]
            });
        rules.Register(QuestPhase.RewardAction, "RewardGold", new()
        {
            Validate = i => i.Arguments.Count == 2 && Positive(i.Arguments[0], ushort.MaxValue)
                && Positive(i.Arguments[1], int.MaxValue) ? validateEffect(CurrencyEffect(i)) : "Expected current currency key and positive amount.",
            PlanEffects = (i, _) => [CurrencyEffect(i)]
        });
        Action(QuestPhase.RewardAction, "RewardExp", QuestNativeEffects.Experience,
            i => i.Arguments.Count == 1 && Positive(i.Arguments[0], int.MaxValue), i => i.Arguments);
        return rules;

        void Action(QuestPhase phase, string macro, string kind, Func<QuestInstruction, bool> syntax,
            Func<QuestInstruction, IEnumerable<string>> args) => rules.Register(phase, macro, new()
            {
                Validate = i => syntax(i) ? validateEffect(Effect(kind, args(i))) : "Unsupported or malformed native arguments.",
                PlanEffects = (i, _) => [Effect(kind, args(i))]
            });
    }

    public static bool Matches(QuestDefinition definition, QuestInstruction instruction, QuestObjectiveCredit credit) =>
        credit.Kind switch
        {
            QuestObjectiveEventKind.MonsterKilled => instruction.Name == "MonsterKilled" && U(instruction.Arguments[0]) == credit.TemplateId,
            QuestObjectiveEventKind.NpcTalk => instruction.Name == "NPCTalk" && instruction.Arguments.Count == 0
                && definition.FinishNpcId != 0 && definition.FinishNpcId == credit.TemplateId,
            _ => false
        };

    public static long EventTarget(QuestInstruction instruction) => instruction.Name == "MonsterKilled" ? U(instruction.Arguments[1]) : 1;

    // Reconcile only already-accepted zero-argument talk objectives from the old
    // event-driven implementation. Completed/unaccepted missions are never inputs.
    public static IReadOnlyList<int> MissingAcceptedTalkObjectives(QuestDefinition definition, IReadOnlyDictionary<int, long> counts)
        => definition.Scripts[QuestPhase.Objective].Instructions
            .Where(i => i.Name == "NPCTalk" && i.Arguments.Count == 0 && counts.GetValueOrDefault(i.Slot) == 0)
            .Select(i => i.Slot).ToArray();

    private static QuestEffect InitialObjective(uint mission, int slot) => Effect(QuestNativeEffects.InitializeObjective,
        [mission.ToString(CultureInfo.InvariantCulture), slot.ToString(CultureInfo.InvariantCulture), "1"]);

    // V15 Mission555306..555398 and Impact1412062FE..141206445 retain
    // the first held-item quantity and PMS key per item, while every monster
    // still contributes its own drop producer. Do not invent a PMS for later sources.
    public static IReadOnlyList<QuestInstruction> RegisteredObjectives(QuestDefinition definition)
    {
        var seenDropItems = new HashSet<string>(StringComparer.Ordinal);
        return definition.Scripts[QuestPhase.Objective].Instructions
            .Where(i => i.Name != "MonsterTreasureGot" || i.Arguments.Count != 4 || seenDropItems.Add(i.Arguments[2])).ToArray();
    }
    private static bool CompareBuff(uint actual, uint required, string mode) => mode switch
    { "1" => actual >= required, "2" => actual <= required, "3" => actual == required, "4" => actual != required, _ => false };
    private static QuestEffect Effect(string kind, IEnumerable<string> arguments) => new(kind, Array.AsReadOnly(arguments.ToArray()));
    private static QuestEffect CurrencyEffect(QuestInstruction instruction) => instruction.Arguments[0] == "1"
        ? Effect(QuestNativeEffects.Gold, [instruction.Arguments[1]]) : Effect(QuestNativeEffects.Currency, instruction.Arguments);
    private static bool Pair(QuestInstruction i) => i.Arguments.Count == 2 && Id(i.Arguments[0]) && Positive(i.Arguments[1], ushort.MaxValue);
    private static bool Id(string value) => Positive(value, uint.MaxValue);
    private static bool Positive(string value, uint maximum) => uint.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n > 0 && n <= maximum;
    internal static uint U(string value) => uint.Parse(value, NumberStyles.None, CultureInfo.InvariantCulture);
}
