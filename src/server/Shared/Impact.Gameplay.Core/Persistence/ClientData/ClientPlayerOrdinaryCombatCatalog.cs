using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

// Current input bridge for the actually implemented level-one starter state.
// V15 empty-effects damage/timing remains a candidate business policy. Equipped
// main weapons require a separate C_Item range/EQWave/durability qualification.
public sealed class ClientPlayerOrdinaryCombatCatalog
{
    private readonly ClientMotionCatalog motions;
    private readonly ClientModelActionCatalog actions;
    private readonly float? defaultRange;
    private readonly string? rangeFailure;
    private readonly string rangeEvidence;

    public ClientPlayerOrdinaryCombatCatalog(ClientResourceCatalog resources)
    {
        ArgumentNullException.ThrowIfNull(resources);
        motions = new(resources);
        actions = new(resources);
        var source = resources.GetSourceInfo("C_Parameter.ini");
        var rows = resources.GetByClientId("C_Parameter.ini", 85);
        rangeEvidence = source is null ? "" : $"C_Parameter.ini/85; SHA256={source.Sha256}";
        if (source is null || source.ColumnCount != 3 || source.Sha256.Length != 64
            || rows.Count != 1 || rows[0].ClientId != 85 || rows[0].Fields.Length != 3
            || !float.TryParse(rows[0].Fields[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var range)
            || !float.IsFinite(range) || range < 0)
            rangeFailure = "Current C_Parameter original key85 does not supply the default ordinary range.";
        else defaultRange = range;
    }

    public bool TryCreate(CharacterInitialProfile profile, ReadOnlySpan<byte> appearance,
        InventorySnapshot inventory, float playerRadius, float targetRadius,
        [NotNullWhen(true)] out ScenePlayerOrdinaryAttackProfile? result, out string? reason)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(inventory);
        result = null;
        if (!TryQualifyNoMainWeaponInventory(inventory, out reason)) return false;
        if (defaultRange is null) { reason = rangeFailure; return false; }
        if (!TryGetStarterAttacker(profile, out var cache, out var attacker, out reason)) return false;
        return TryCreateQualified(profile, appearance, attacker, cache, 1020, defaultRange.Value,
            playerRadius, targetRadius, out result, out reason);
    }

    // The weapon adapter supplies its independently qualified current family
    // action, range and attacker. This method only resolves the actual canonical
    // model/timeline and verifies its source cache; it grants no equipment/effect
    // capability. A known action with an empty hit vector follows V15's player
    // default-action branch; unknown actions/families never reach that branch.
    public bool TryCreateQualified(CharacterInitialProfile profile, ReadOnlySpan<byte> appearance,
        CandidatePlayerMeleeAttacker attacker, PlayerOffensiveCacheSnapshot cache,
        int actionId, float baseRange, float playerRadius, float targetRadius,
        [NotNullWhen(true)] out ScenePlayerOrdinaryAttackProfile? result, out string? reason)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(attacker);
        ArgumentNullException.ThrowIfNull(cache);
        result = null;
        if (!PlayerOffensiveCacheSnapshot.TryCreate(profile, out var observedCache) || observedCache != cache
            || attacker.Level != profile.Level || profile.DerivedField60 is < 5 or > 32767
            || actionId is <= 0 or > short.MaxValue || !float.IsFinite(baseRange) || baseRange < 0)
        {
            reason = "Explicit current cache, selected action, attack clock and range are required.";
            return false;
        }
        if (appearance.Length < 32 || !float.IsFinite(playerRadius) || playerRadius < 0
            || !float.IsFinite(targetRadius) || targetRadius < 0)
        {
            reason = "Current appearance body bits and explicit finite actor radii are required.";
            return false;
        }
        var body = (BinaryPrimitives.ReadUInt64LittleEndian(appearance.Slice(24, 8)) >> 36) & 3;
        var path = body switch { 0 => "char/g.kfm", 1 => "char/b.kfm", 2 => "char/l.kfm", _ => "char/s.kfm" };
        var model = actions.Get(path);
        if (model.Definition is null || model.Definition.FindAction(actionId) is null)
        {
            reason = model.Detail ?? $"Current {path} has no action{actionId} registry entry.";
            return false;
        }
        var motion = motions.Get(model.Definition.Source.Prefix.ModelKey, actionId);
        if (motion.Definition is null) { reason = $"Current {path} action{actionId}: {motion.Detail}"; return false; }
        var selectedActionId = actionId;
        var selectionEvidence = "selected action has current hit keys";
        // V15 CCharKfm::GetAttackIDCut@56A2D0 tests the selected hit vector,
        // then changes BOTH motion_id and its keys/end to Integration@56A510's
        // default attack. Impact family0/default is action1020 (1404E6230 /
        // 1414CBCE0[0]); its actual same-body registry/timeline are still required.
        // This never fabricates a hit at end or borrows a different body's keys.
        if (actionId != 1020 && !motion.Definition.Keys.Any(key =>
            key.Name is "hit" or "hit_l" or "hit_r" or "fhit"))
        {
            selectionEvidence = $"V15 empty-hit default selection: requested action{actionId}, "
                + $"Motion {motion.Definition.InfoClientKey}/row{motion.Definition.InfoSourceRow}, "
                + $"keys=[{string.Join(',', motion.Definition.Keys.Select(key => key.Name))}]";
            if (model.Definition.FindAction(1020) is null)
            {
                reason = $"Current {path} action{actionId} has no supported hit; default action1020 registry is missing.";
                return false;
            }
            var defaultMotion = motions.Get(model.Definition.Source.Prefix.ModelKey, 1020);
            if (defaultMotion.Definition is null)
            {
                reason = $"Current {path} action{actionId} has no supported hit; default action1020: {defaultMotion.Detail}";
                return false;
            }
            selectedActionId = 1020;
            motion = defaultMotion;
        }
        var interval = new CandidateOrdinaryAttackInterval(0, 0, 0,
            profile.DerivedField60, checked((short)profile.DerivedField60));
        try
        {
            var slices = CandidateOrdinaryAttackTiming.CreateSlices(interval, motion.Definition,
                TimeSpan.Zero, CandidateMotionTimeQuantization.TruncateCurrentSecondsToV15Tenths);
            var maximumRange = baseRange + playerRadius + targetRadius + 1.5f;
            if (!float.IsFinite(maximumRange)) throw new ArgumentOutOfRangeException(nameof(targetRadius));
            result = new(attacker, slices, profile.DerivedField60, maximumRange,
                $"Impact58 explicit qualified S8825 cache; +60 attack clock; {path} action{selectedActionId}; {selectionEvidence}; "
                + $"SHA256={model.Definition.Source.Sha256}; Motion SHA256={motion.Definition.SourceSha256}; "
                + $"baseRange={baseRange.ToString(CultureInfo.InvariantCulture)}; {rangeEvidence}; "
                + $"explicit local actor radii; V15 empty-effects/padding candidate", cache);
            reason = null;
            return true;
        }
        catch (ArgumentException error) { reason = TimelineFailure(error); return false; }
        catch (InvalidOperationException error) { reason = TimelineFailure(error); return false; }

        string TimelineFailure(Exception error) => $"Current {path} requested action{actionId}, selected action{selectedActionId}, "
            + $"Motion {motion.Definition.InfoClientKey}/row{motion.Definition.InfoSourceRow}: {error.Message}";
    }

    public static bool TryGetStarterAttacker(CharacterInitialProfile profile,
        [NotNullWhen(true)] out PlayerOffensiveCacheSnapshot? cache,
        [NotNullWhen(true)] out CandidatePlayerMeleeAttacker? attacker, out string? reason)
    {
        ArgumentNullException.ThrowIfNull(profile);
        attacker = null;
        if (!PlayerOffensiveCacheSnapshot.TryCreate(profile, out cache)
            || !profile.HasQualifiedEudemonStage || profile.SurvivalGhostMode != ushort.MaxValue
            || profile.DerivedField60 is < 5 or > 32767
            || cache.WeaponDamage1Raw != cache.WeaponDamage2Raw
            || cache.WeaponDamage1Raw > 99999999 || cache.CriticalRaw > 99999
            || !IntegralPercent(cache.CriticalDamagePercent, 0, 300, out var criticalDamage)
            || !IntegralPercent(cache.HitRatePercent, -50, CandidateHitRatePolicy.MaximumFinalHitRate, out var hitRate))
        {
            cache = null;
            reason = "The ordinary bridge requires the normal observed starter profile, equal current damage caches and explicit integral percentages.";
            return false;
        }
        // Currency properties are unrelated to this offensive cache. No main
        // weapon (qualified separately) means no weapon template wave; the
        // implemented starter combat state has no extension/effect subsystem.
        attacker = new(checked((byte)profile.Level), cache.WeaponDamage1,
            cache.Critical, criticalDamage, hitRate, 0, 0);
        reason = null;
        return true;
    }

    // Invoke with a fresh snapshot inside the caller's inventory transaction or
    // lock. This is an explicit V15 no-main-weapon durability no-op capability;
    // neither an unavailable inventory adapter nor an unknown slot is accepted.
    public static ScenePlayerMeleeResourceCommit CommitNoMainWeaponResources(InventorySnapshot inventory) =>
        TryQualifyNoMainWeaponInventory(inventory, out var reason)
            ? new(true, Detail: "Qualified current empty main-weapon slot5: no weapon durability mutation.")
            : new(false, Detail: reason);

    public static bool TryQualifyNoMainWeaponInventory(InventorySnapshot inventory, out string? reason)
    {
        ArgumentNullException.ThrowIfNull(inventory);
        var equipment = inventory.Containers.Where(item => item.Kind == InventoryContainerKind.Equipment
            && item.GroupId == 0).ToArray();
        if (equipment.Length != 1 || equipment[0].Capacity <= 5)
        {
            reason = "A unique current main equipment container including slot5 is required.";
            return false;
        }
        var equipped = inventory.Items.Where(item => item.ContainerId == equipment[0].Id).ToArray();
        if (equipped.Any(item => item.Slot == 5))
        {
            reason = "An equipped main weapon requires the current weapon template, EQWave and durability adapter.";
            return false;
        }
        // These are the existing server's starter equipment cases, not a second
        // definition table. A changed/effect-bearing loadout needs recalculation.
        if (equipped.Any(item => (item.Slot, item.TemplateId) is not ((2, 10067) or (7, 10068) or (8, 10069))
            || item.Quantity != 1 || item.StrengthLevel != 0 || item.StrengthPotential != 0
            || item.StrengthMultiplier != 1f))
        {
            reason = "Only the existing unstrengthened starter equipment state has an empty-effects offensive bridge.";
            return false;
        }
        reason = null;
        return true;
    }

    private static bool IntegralPercent(float value, int minimum, int maximum, out int result)
    {
        result = 0;
        if (!float.IsFinite(value) || value < minimum || value > maximum || MathF.Truncate(value) != value) return false;
        result = (int)value;
        return true;
    }
}
