namespace Impact.Server.Domain;

public sealed record CandidateDragonPuppetCastDefinition(ushort SkillId, uint Selector, byte Mode, bool Enhanced,
    ushort BaseSkillId, ushort EnhancedSkillId, uint RequiredEffect, bool RequiresBalancedEnergy, string Provenance)
{
    public bool IsRelease => RequiredEffect != 0;
    public bool GrantsEnhancedWindow { get; init; }
}
public sealed record CurrentDragonPuppetMarkers(uint HammerBoost, uint CannonBoost, uint Full,
    uint HammerFull, uint CannonFull, uint BalancedFull, uint EnhancedCarrier, uint ChargeBlockedEffect, string Provenance)
{
    public IReadOnlyList<uint> All => Array.AsReadOnly(new[] { HammerBoost, CannonBoost, Full, HammerFull, CannonFull, BalancedFull });
}
public sealed record CandidateDragonPuppetPolicy(int MaximumEnergy, int ConversionGainPerWing, string Provenance);
public sealed record CandidateDragonPuppetCast(CandidateDragonPuppetCastDefinition Definition, CandidateDragonPuppetState Expected,
    CurrentDragonPuppetMarkers Markers, CandidateDragonPuppetPolicy Policy);

// The immutable value belongs to the ordinary effect owner/incarnation. Wing
// slots retain the ordered current mode inputs; effect identities remain in
// the common effect graph rather than another independent Buff ledger.
public sealed record CandidateDragonPuppetState(byte FirstWing, byte SecondWing, int HammerEnergy, int CannonEnergy,
    byte Mode, long Revision)
{
    public static CandidateDragonPuppetState Empty { get; } = new(0, 0, 0, 0, 0, 0);
}

public sealed partial class CandidateCombatEffectRuntime
{
    private static bool PuppetHeld(Owner owner, CombatEffectEntity caster, uint effect)
        => owner.Effects.Snapshot.Any(instance => instance.Caster == caster && instance.Definition.EffectId == effect);

    private static bool PuppetCastMatches(Owner owner, CombatEffectEntity caster, CandidateDragonPuppetCast cast)
    {
        var policy = cast.Policy; var state = owner.DragonPuppet; var definition = cast.Definition;
        if ((owner.ProfessionMask & 65536) == 0 || state != cast.Expected || policy.MaximumEnergy != 100
            || policy.ConversionGainPerWing <= 0 || policy.ConversionGainPerWing > policy.MaximumEnergy
            || string.IsNullOrWhiteSpace(policy.Provenance)
            || state.HammerEnergy < 0 || state.CannonEnergy < 0
            || (long)state.HammerEnergy + state.CannonEnergy > policy.MaximumEnergy
            || state.FirstWing > 2 || state.SecondWing > 2 || state.FirstWing == 0 && state.SecondWing != 0
            || cast.Markers.All.Any(id => owner.External.Stacks.GetValueOrDefault(id) != 0
                && !PuppetHeld(owner, caster, id))) return false;
        if (definition.IsRelease)
            return state.HammerEnergy + state.CannonEnergy == policy.MaximumEnergy
                && (!definition.RequiresBalancedEnergy || state.HammerEnergy == state.CannonEnergy)
                && PuppetHeld(owner, caster, definition.RequiredEffect);
        if (definition.Mode is not (1 or 2)) return false;
        var boosted = PuppetHeld(owner, caster, definition.Mode == 1 ? cast.Markers.HammerBoost : cast.Markers.CannonBoost)
            || PuppetHeld(owner, caster, cast.Markers.EnhancedCarrier);
        return definition.Enhanced == boosted;
    }

    internal bool CanCastDragonPuppet(CombatEffectEntity caster, CandidateDragonPuppetCast cast)
        => owners.TryGetValue(caster, out var owner) && !IsOwnerReserved(caster) && PuppetCastMatches(owner, caster, cast);

    internal bool IsDragonPuppetEnhanced(CombatEffectEntity caster, byte mode, CurrentDragonPuppetMarkers markers)
        => owners.TryGetValue(caster, out var owner) && mode is 1 or 2
            && (PuppetHeld(owner, caster, mode == 1 ? markers.HammerBoost : markers.CannonBoost)
                || PuppetHeld(owner, caster, markers.EnhancedCarrier));

    internal CandidateEffectBatchProposal PrepareDragonPuppetCast(IEnumerable<CandidateCombatEffectApplication> applications,
        TimeSpan now, CombatEffectEntity caster, CandidateDragonPuppetCast cast, CurrentTargetedSkillDefinition spell)
        => PrepareBatchCore(applications, now, work =>
        {
            if (!work.Owners.TryGetValue(caster, out var owner) || !PuppetCastMatches(owner, caster, cast))
                throw new Gap("dragon-puppet-cast-resource-or-marker-stale");
            work.SpellSource = spell; work.SkillOrigin = CandidateEffectSkillOrigin.From(spell);
            owner = work.Write(caster);
            var state = owner.DragonPuppet; var markers = cast.Markers; var definition = cast.Definition;
            void Retire(IEnumerable<uint> ids)
            {
                owner = work.Write(caster);
                foreach (var instance in owner.Effects.Snapshot.Where(instance => instance.Caster == caster
                    && ids.Contains(instance.Definition.EffectId)).ToArray())
                    Cleanup(work, caster, owner, owner.Effects.RemoveInstance(instance.InstanceId));
            }
            void Install(uint id)
            {
                var result = Apply(work, id, caster, caster, 1, 1, -2, now);
                if (!result.Accepted || result.Suppressed) throw new Gap(result.Reason ?? "dragon-puppet-marker-installation-unavailable");
                owner = work.Write(caster);
            }
            if (definition.IsRelease)
            {
                // Unseal's own current cleanup child consumes its markers after
                // the main root has read ratio2215. Other releases retire only
                // the energy carriers here; no independent cooldown is guessed.
                if (!definition.GrantsEnhancedWindow)
                    Retire([markers.Full, markers.HammerFull, markers.CannonFull, markers.BalancedFull]);
                owner.DragonPuppet = new(0, 0, 0, 0, state.Mode, checked(state.Revision + 1));
                return;
            }
            var boost = definition.Mode == 1 ? markers.HammerBoost : markers.CannonBoost;
            if (definition.Enhanced && PuppetHeld(owner, caster, boost)) Retire([boost]);
            if (PuppetHeld(owner, caster, markers.EnhancedCarrier) || PuppetHeld(owner, caster, markers.ChargeBlockedEffect))
            {
                owner.DragonPuppet = state with { Mode = definition.Mode, Revision = checked(state.Revision + 1) };
                return;
            }
            var first = state.FirstWing; var second = state.SecondWing;
            var hammer = state.HammerEnergy; var cannon = state.CannonEnergy;
            if (first == 0) first = definition.Mode;
            else if (second == 0)
            {
                second = definition.Mode;
                if (first == second && !PuppetHeld(owner, caster, first == 1 ? markers.HammerBoost : markers.CannonBoost))
                    Install(first == 1 ? markers.HammerBoost : markers.CannonBoost);
            }
            else
            {
                // Current Text9207 fixes the two-wing/next-cast cut. The caller
                // explicitly supplies the local per-wing conversion policy.
                // Proportional clipping keeps a mixed pair balanced at capacity.
                var room = cast.Policy.MaximumEnergy - hammer - cannon;
                var gain = Math.Min(room, checked(2 * cast.Policy.ConversionGainPerWing));
                if (first == second) { if (first == 1) hammer += gain; else cannon += gain; }
                else { hammer += gain / 2; cannon += gain - gain / 2; }
                first = second = 0;
                Retire([markers.Full, markers.HammerFull, markers.CannonFull, markers.BalancedFull]);
                if (hammer + cannon == cast.Policy.MaximumEnergy)
                {
                    Install(markers.Full);
                    Install(hammer == cannon ? markers.BalancedFull : hammer > cannon ? markers.HammerFull : markers.CannonFull);
                }
            }
            owner = work.Write(caster);
            owner.DragonPuppet = new(first, second, hammer, cannon, definition.Mode, checked(state.Revision + 1));
        });
}
