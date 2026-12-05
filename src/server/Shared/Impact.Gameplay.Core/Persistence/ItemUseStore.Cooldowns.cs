namespace Impact.Server.Persistence;

public sealed partial class ItemUseStore
{
    internal static void RequireMemoryItemCooldownReady(ItemRecoveryState state, uint key, long now)
    {
        RequireTime(now);
        if (state.Cooldowns.TryGetValue(key, out var ready) && now < ready) Reject(ItemUseError.Cooldown);
    }

    internal static ItemRecoveryState PlanMemoryItemCooldown(ItemRecoveryState state, uint key, int milliseconds, long now)
    {
        RequireTime(now);
        if (milliseconds < 0 || milliseconds > 0 && key == 0) Reject(ItemUseError.MalformedDefinition);
        if (milliseconds == 0) return state;
        long ready;
        try { ready = checked(now + milliseconds); }
        catch (OverflowException) { throw new ItemUseOperationException(ItemUseError.InvalidTime); }
        var cooldowns = state.Cooldowns.Where(c => c.Value > now).ToDictionary(c => c.Key, c => c.Value);
        cooldowns[key] = ready;
        return (state with { Cooldowns = cooldowns }).Freeze();
    }

    private static void RequireItemCooldownReady(BusinessConnection db, BusinessTransaction tx,
        long character, uint key, long now)
    {
        using var command = Command(db, tx, character,
            "SELECT ready_utc_ms FROM character_item_cooldowns WHERE character_id=@character AND cooldown_group=@group;");
        command.Parameters.AddWithValue("@group", (long)key);
        if (command.ExecuteScalar() is long ready && now < ready) Reject(ItemUseError.Cooldown);
    }

    private static void SaveItemCooldown(BusinessConnection db, BusinessTransaction tx,
        long character, uint key, int milliseconds, long now)
    {
        if (milliseconds == 0) return;
        if (milliseconds < 0 || key == 0) Reject(ItemUseError.MalformedDefinition);
        using var command = Command(db, tx, character, """
            INSERT INTO character_item_cooldowns(character_id,cooldown_group,ready_utc_ms)
            VALUES(@character,@group,@ready)
            ON CONFLICT(character_id,cooldown_group) DO UPDATE SET ready_utc_ms=excluded.ready_utc_ms;
            """);
        command.Parameters.AddWithValue("@group", (long)key);
        command.Parameters.AddWithValue("@ready", checked(now + milliseconds));
        command.ExecuteNonQuery();
    }
}
