namespace Impact.Server.Domain;

// A state-map key is an instance namespace, never a C_Enchant client_id.
// Current native Buffs expose ordinary positive and event negative identities.
// Keep that distinction in shared read views without rewriting canonical IDs.
public readonly record struct SceneEnchantIdentity
{
    public uint EffectId { get; }
    public bool IsEventProjection { get; }
    public uint StateKey => IsEventProjection ? unchecked((uint)-(int)EffectId) : EffectId;

    public SceneEnchantIdentity(uint effectId, bool isEventProjection)
    {
        if (effectId is 0 or > int.MaxValue) throw new ArgumentOutOfRangeException(nameof(effectId));
        EffectId = effectId; IsEventProjection = isEventProjection;
    }

    public static bool TryFromStateKey(uint key, out SceneEnchantIdentity identity)
    {
        identity = default;
        var signed = unchecked((int)key);
        if (signed is 0 or int.MinValue) return false;
        identity = new(checked((uint)Math.Abs((long)signed)), signed < 0);
        return true;
    }

    public static SceneEnchantIdentity FromDefinition(CurrentCombatEffectDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        return new(definition.EffectId, definition.IsEventProjection);
    }

    internal static uint Key(CurrentCombatEffectDefinition definition) => FromDefinition(definition).StateKey;

    public override string ToString() => $"{(IsEventProjection ? "event" : "ordinary")}/{EffectId}";
}
