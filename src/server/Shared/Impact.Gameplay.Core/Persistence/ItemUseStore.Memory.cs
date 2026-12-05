using System.Collections.ObjectModel;
using Impact.Server.Domain;

namespace Impact.Server.Persistence;

public sealed record ItemRecoverySchedule(long InstanceId, uint TemplateId, uint EffectId, uint HpPerTick,
    int RemainingTicks, int IntervalMilliseconds, long NextTickUtcMs);
public sealed record ItemRecoveryState(IReadOnlyList<ItemRecoverySchedule> Effects, IReadOnlyDictionary<uint, long> Cooldowns)
{
    public static ItemRecoveryState Empty { get; } = new([], new ReadOnlyDictionary<uint, long>(new Dictionary<uint, long>()));
    internal ItemRecoveryState Freeze() => new(Array.AsReadOnly(Effects.ToArray()),
        new ReadOnlyDictionary<uint, long>(new Dictionary<uint, long>(Cooldowns)));
}

public sealed partial class ItemUseStore
{
    public bool SupportsMemoryRecovery(uint template, ItemUseRequestKind request) => request == ItemUseRequestKind.Normal
        && definitions(template) is not null && (plans is null || plans(template, request).Route == ItemUseRoute.HpRecovery);

    private sealed record RecoveryUsePlan(ItemUseResult Receipt, ItemRecoveryState State);

    private RecoveryUsePlan PlanRecoveryUse(long character, InventorySnapshot before, CharacterInitialProfile profile,
        ItemRecoveryState state, InventorySlot source, uint template, uint quantity, long now, PlayerRuntimeHealth? health,
        bool memoryOnly = false)
    {
        RequireTime(now);
        if (quantity != 1) Reject(ItemUseError.InvalidQuantity);
        var container = before.Containers.SingleOrDefault(c => c.Id == source.ContainerId)
            ?? throw new ItemUseOperationException(ItemUseError.UnknownContainer);
        if (container.Kind != InventoryContainerKind.Bag) Reject(ItemUseError.NotBag);
        if (source.Slot >= container.Capacity) Reject(ItemUseError.InvalidSlot);
        var item = before.Items.SingleOrDefault(i => i.ContainerId == source.ContainerId && i.Slot == source.Slot)
            ?? throw new ItemUseOperationException(ItemUseError.EmptySource);
        if (item.TemplateId != template) Reject(ItemUseError.TemplateMismatch);
        var definition = definitions(template) ?? throw new ItemUseOperationException(ItemUseError.UnsupportedDefinition);
        var effects = ValidateDefinition(definition, template);
        var itemDefinition = inventory.GetDefinition(template) ?? throw new ItemUseOperationException(ItemUseError.UnsupportedDefinition);
        RequireItemLifetime(item, itemDefinition, now);
        if (itemDefinition.Id != template || itemDefinition.WireUsesDurability || itemDefinition.MaxStack < 1
            || item.Quantity < 1 || item.Quantity > Math.Min(ushort.MaxValue, itemDefinition.MaxStack)) Reject(ItemUseError.MalformedDefinition);
        if (profile.Level < definition.RequiredLevel || profile.Level < itemDefinition.RequiredLevel
            || !ClassAllowed(profile.ClassMask, definition.ClassMask) || !ClassAllowed(profile.ClassMask, itemDefinition.ClassMask))
            Reject(ItemUseError.RequirementNotMet);
        if (health is not null) profile = memoryOnly ? ProjectMemoryHealth(profile, health) : health.Project(profile);
        if (profile.CurrentHp == 0) Reject(ItemUseError.Dead);
        if (profile.CurrentHp >= profile.MaxHp) Reject(ItemUseError.FullHealth);
        if (state.Cooldowns.TryGetValue(definition.CooldownGroup, out var ready) && now < ready) Reject(ItemUseError.Cooldown);
        long cooldownReady;
        ItemRecoverySchedule[] scheduled;
        try
        {
            cooldownReady = checked(now + definition.CooldownMilliseconds);
            scheduled = effects.Select(e =>
            {
                _ = checked(now + (long)e.TickIntervalMilliseconds * e.TickCount);
                var old = state.Effects.SingleOrDefault(s => s.EffectId == e.EffectId);
                // Display identity is scoped to this character/effect. PG owns its independent row ID.
                return new ItemRecoverySchedule(old?.InstanceId ?? e.EffectId, template, e.EffectId, e.HpPerTick,
                    e.TickCount, e.TickIntervalMilliseconds, checked(now + e.TickIntervalMilliseconds));
            }).ToArray();
        }
        catch (OverflowException) { throw new ItemUseOperationException(ItemUseError.InvalidTime); }
        var after = before;
        if (definition.Consumption == ItemUseConsumption.ConsumeOne)
        {
            var consume = InventoryConsumptionStore.PlanInstance(character, item, 1);
            after = new(before.Containers, before.Items.Where(i => i.InstanceId != item.InstanceId)
                .Concat(consume.Remaining == 0 ? [] : new[] { item with { Quantity = consume.Remaining } }).ToArray());
        }
        var cooldowns = state.Cooldowns.Where(c => c.Value > now).ToDictionary(c => c.Key, c => c.Value);
        cooldowns[definition.CooldownGroup] = cooldownReady;
        var next = new ItemRecoveryState(state.Effects.Where(e => effects.All(s => s.EffectId != e.EffectId)).Concat(scheduled).ToArray(), cooldowns).Freeze();
        return new(new(before, after, profile, template, definition.CooldownGroup, cooldownReady, effects.Length)
            { AppliedBuffs = scheduled.Select(Display).ToArray() }, next);
    }

    public ItemUseExecutionResult UseMemory(long account, long character, InventorySlot source, uint template, long now, PlayerRuntimeHealth health)
    {
        if (!SupportsMemoryRecovery(template, ItemUseRequestKind.Normal)) Reject(ItemUseError.UnsupportedDefinition);
        return ExecuteMemory(account, character, source, template, 1, now, ItemUseRequestKind.Normal, health);
    }

    private static ItemBuffState Display(ItemRecoverySchedule s) => new(s.EffectId, s.EffectId,
        checked(s.NextTickUtcMs + (long)(s.RemainingTicks - 1) * s.IntervalMilliseconds)) { HpRecoveryOnly = true };

    public static IReadOnlyList<ItemBuffState> RecoveryBuffs(ItemRecoveryState state)
        => state.Effects.Select(Display).ToArray();

    private static (ItemRecoveryAdvanceResult Receipt, ItemRecoveryState State) PlanRecoveryAdvance(
        CharacterInitialProfile profile, ItemRecoveryState state, long now)
    {
        RequireTime(now);
        var hp = profile.CurrentHp;
        var pending = new List<ItemRecoverySchedule>(); var removed = new List<uint>(); var ticks = new List<ItemRecoveryTick>();
        var processed = 0;
        foreach (var s in state.Effects.OrderBy(s => s.NextTickUtcMs).ThenBy(s => s.InstanceId))
        {
            var intervals = now < s.NextTickUtcMs ? -1 : (now - s.NextTickUtcMs) / s.IntervalMilliseconds;
            var due = intervals < 0 ? 0 : intervals >= s.RemainingTicks - 1 ? s.RemainingTicks : checked((int)intervals + 1);
            processed = checked(processed + due);
            var before = hp;
            if (due > 0 && hp > 0 && hp < profile.MaxHp)
                hp += (uint)Math.Min((ulong)profile.MaxHp - hp, (ulong)s.HpPerTick * (uint)due);
            if (due > 0) ticks.Add(new(s.EffectId, due, hp - before));
            if (s.RemainingTicks == due) removed.Add(s.EffectId);
            else pending.Add(s with { RemainingTicks = s.RemainingTicks - due,
                NextTickUtcMs = checked(s.NextTickUtcMs + (long)due * s.IntervalMilliseconds) });
        }
        return (new(profile with { CurrentHp = hp }, profile.CurrentHp, processed, pending.Count,
            pending.Count == 0 ? null : pending.Min(s => s.NextTickUtcMs))
        { ActiveBuffs = pending.Select(Display).ToArray(), RemovedEffectIds = removed.ToArray(), Ticks = ticks.ToArray() },
            new ItemRecoveryState(pending.ToArray(), state.Cooldowns).Freeze());
    }

    public ItemRecoveryAdvanceResult AdvanceMemory(long account, long character, long now, PlayerRuntimeHealth health) =>
        databasePath.Assets!.Mutate(account, character, context =>
        {
            var plan = PlanRecoveryAdvance(ProjectMemoryHealth(context.State.Profile, health), context.State.Recovery, now);
            return new CharacterAssetMutation<ItemRecoveryAdvanceResult>(context.State.Inventory,
                context.State.Profile with { CurrentHp = plan.Receipt.Profile.CurrentHp }, plan.Receipt)
            { Recovery = plan.State, Changed = plan.Receipt.ProcessedTicks != 0 };
        });

    // Map supplies the current live health. The asset proposal advances only
    // lasting recovery schedules; online HP remains outside the asset batch.
    public CharacterAssetMutation<ItemRecoveryAdvanceResult> PlanRecoveryAdvanceMemory(
        CharacterAssetMutationContext context, long now, PlayerRuntimeHealth health)
    {
        var plan = PlanRecoveryAdvance(ProjectMemoryHealth(context.State.Profile, health), context.State.Recovery, now);
        return new(context.State.Inventory, context.State.Profile, plan.Receipt)
        { Recovery = plan.State, Changed = plan.Receipt.ProcessedTicks != 0 };
    }

    private static CharacterInitialProfile ProjectMemoryHealth(CharacterInitialProfile stored, PlayerRuntimeHealth health)
    {
        if (stored.Level != health.Level || stored.MaxHp != health.CommittedMaxHp)
            throw new CharacterAssetUnavailableException("Recovery is waiting for the current growth/equipment projection.");
        // The scene owns current HP and temporary limits. The asset snapshot may
        // predate incoming damage; keep its durable attribute inputs untouched.
        return stored with { CurrentHp = health.CurrentHp, MaxHp = health.MaxHp };
    }

    internal static ItemRecoveryState ReadRecoveryState(BusinessConnection db, BusinessTransaction tx, long character)
    {
        using var read = Command(db, tx, character, "SELECT id,source_template_id,effect_id,hp_per_tick,remaining_ticks,tick_interval_ms,next_tick_utc_ms FROM character_item_recoveries WHERE character_id=@character ORDER BY next_tick_utc_ms,id;");
        var effects = new List<ItemRecoverySchedule>();
        using (var r = read.ExecuteReader())
            while (r.Read())
            {
                var s = new ItemRecoverySchedule(r.GetInt64(0), checked((uint)r.GetInt64(1)), checked((uint)r.GetInt64(2)),
                    checked((uint)r.GetInt64(3)), r.GetInt32(4), r.GetInt32(5), r.GetInt64(6));
                if (s.EffectId is 0 or > int.MaxValue || s.HpPerTick == 0 || s.RemainingTicks is < 1 or > 3600
                    || s.IntervalMilliseconds is < 1 or > 60000 || s.NextTickUtcMs < 0) throw new InvalidDataException("Invalid persisted item recovery.");
                try { _ = Display(s); } catch (OverflowException) { throw new InvalidDataException("Invalid persisted recovery expiry."); }
                effects.Add(s);
            }
        using var cooldown = Command(db, tx, character, "SELECT cooldown_group,ready_utc_ms FROM character_item_cooldowns WHERE character_id=@character;");
        var cooldowns = new Dictionary<uint, long>();
        using (var r = cooldown.ExecuteReader()) while (r.Read()) cooldowns.Add(checked((uint)r.GetInt64(0)), r.GetInt64(1));
        return new ItemRecoveryState(effects.ToArray(), cooldowns).Freeze();
    }

    internal static void SaveRecoveryState(BusinessConnection db, BusinessTransaction tx, long character,
        ItemRecoveryState before, ItemRecoveryState after)
    {
        foreach (var s in before.Effects.Where(s => after.Effects.All(a => a.EffectId != s.EffectId)))
        {
            using var delete = Command(db, tx, character, "DELETE FROM character_item_recoveries WHERE character_id=@character AND effect_id=@effect;");
            delete.Parameters.AddWithValue("@effect", (long)s.EffectId); delete.ExecuteNonQuery();
        }
        foreach (var s in after.Effects.Where(s => !before.Effects.Contains(s)))
        {
            using var save = Command(db, tx, character, """
                INSERT INTO character_item_recoveries(character_id,source_template_id,effect_id,hp_per_tick,remaining_ticks,tick_interval_ms,next_tick_utc_ms)
                VALUES(@character,@template,@effect,@hp,@ticks,@interval,@next)
                ON CONFLICT(character_id,effect_id) DO UPDATE SET source_template_id=excluded.source_template_id,hp_per_tick=excluded.hp_per_tick,
                    remaining_ticks=excluded.remaining_ticks,tick_interval_ms=excluded.tick_interval_ms,next_tick_utc_ms=excluded.next_tick_utc_ms;
                """);
            save.Parameters.AddWithValue("@template", (long)s.TemplateId); save.Parameters.AddWithValue("@effect", (long)s.EffectId);
            save.Parameters.AddWithValue("@hp", (long)s.HpPerTick); save.Parameters.AddWithValue("@ticks", s.RemainingTicks);
            save.Parameters.AddWithValue("@interval", s.IntervalMilliseconds); save.Parameters.AddWithValue("@next", s.NextTickUtcMs); save.ExecuteNonQuery();
        }
        foreach (var c in before.Cooldowns.Where(c => !after.Cooldowns.ContainsKey(c.Key)))
        {
            using var delete = Command(db, tx, character, "DELETE FROM character_item_cooldowns WHERE character_id=@character AND cooldown_group=@group;");
            delete.Parameters.AddWithValue("@group", (long)c.Key); delete.ExecuteNonQuery();
        }
        foreach (var c in after.Cooldowns.Where(c => !before.Cooldowns.TryGetValue(c.Key, out var ready) || ready != c.Value))
        {
            using var save = Command(db, tx, character, "INSERT INTO character_item_cooldowns(character_id,cooldown_group,ready_utc_ms) VALUES(@character,@group,@ready) ON CONFLICT(character_id,cooldown_group) DO UPDATE SET ready_utc_ms=excluded.ready_utc_ms;");
            save.Parameters.AddWithValue("@group", (long)c.Key); save.Parameters.AddWithValue("@ready", c.Value); save.ExecuteNonQuery();
        }
    }
}
