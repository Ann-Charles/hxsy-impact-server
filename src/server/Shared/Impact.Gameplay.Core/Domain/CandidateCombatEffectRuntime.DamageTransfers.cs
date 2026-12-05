namespace Impact.Server.Domain;

// Only actual incoming damage supplies this context. HP costs, recovery and
// explicit assignments do not acquire a damage-transfer capability by sign.
public sealed record CandidateIncomingDamageContext(CombatEffectEntity Attacker, uint EffectId = 0, int SourceSlot = 0,
    bool TriggerEquipment = true)
{
    [System.Text.Json.Serialization.JsonIgnore]
    internal CandidateRetiredOwnedPeriodicSource? RetiredOwnedSource { get; init; }
}
public sealed record CandidateDamageTransferState(CandidateCombatEffectInstance Instance,
    CandidateEffectDamageTransferCommand Command);
internal sealed record CandidatePreparedHealthCut(CombatEffectEntity Target, uint BaselineHp, uint Maximum,
    CandidateEffectHealthResolution Resolution, CandidateIncomingDamageContext? Incoming);

public sealed record CandidateEffectTransferredHealthChange : CandidateEffectOnceCommand
{
    internal CandidateEffectTransferredHealthChange(CandidateDamageTransferState relation, CombatEffectEntity protectedTarget,
        CandidateIncomingDamageContext incoming, uint input, uint share, uint baseline, uint maximum,
        CandidateEffectHealthResolution resolution) : base(relation.Command.SourceSlot)
    {
        InstanceId = relation.Instance.InstanceId; EffectId = relation.Instance.Definition.EffectId;
        Protected = protectedTarget; Protector = relation.Instance.Caster; Incoming = incoming;
        InputDamage = input; Share = share; BaselineHp = baseline; Maximum = maximum; Resolution = resolution;
    }
    public Guid InstanceId { get; }
    public uint EffectId { get; }
    public CombatEffectEntity Protected { get; }
    public CombatEffectEntity Protector { get; }
    public CandidateIncomingDamageContext Incoming { get; }
    public uint InputDamage { get; }
    public uint Share { get; }
    public uint BaselineHp { get; }
    public uint Maximum { get; }
    public CandidateEffectHealthResolution Resolution { get; }
}

internal sealed class DamageTransferDeferredException(string message) : InvalidOperationException(message);

public sealed partial class CandidateCombatEffectRuntime
{
    private IEnumerable<CandidateDamageTransferState> Transfers(Owner owner, TimeSpan now)
        => owner.Effects.Snapshot.Where(instance => owner.DamageTransferInstances.Contains(instance.InstanceId)
            && (instance.ExpiresAt is null || instance.ExpiresAt > now))
            .SelectMany(instance => (instance.Definition.RuntimeProgram ?? programs(instance.Definition.EffectId).Program)
                ?.DamageTransfers.Select(command => new CandidateDamageTransferState(instance, command)) ?? [])
            .OrderByDescending(value => value.Command.Percentage).ThenBy(value => value.Instance.AppliedAt)
            .ThenBy(value => value.Instance.Caster.ActorId).ThenBy(value => value.Instance.Definition.EffectId)
            .ThenBy(value => value.Command.SourceSlot);

    internal IReadOnlyList<CandidateDamageTransferState> DamageTransferSnapshot(CombatEffectEntity target, TimeSpan now)
        => owners.TryGetValue(target, out var owner) ? Transfers(owner, now).ToArray() : [];

    internal bool HasDamageTransfer(CombatEffectEntity target)
        => owners.TryGetValue(target, out var owner) && owner.DamageTransferInstances.Count != 0;
    internal bool HasDamageTransferParticipants => owners.Values.Any(owner => owner.DamageTransferInstances.Count != 0);

    internal uint PreviewTransferredDamage(CombatEffectEntity target, uint damage, TimeSpan now)
    {
        if (damage == 0 || publishingScene is not SharedSceneInstance scene) return damage;
        foreach (var relation in DamageTransferSnapshot(target, now))
            if (relation.Instance.Caster != target
                && scene.TryReadDamageTransferReceiver(target, relation.Instance.Caster, this, out _))
                return damage - CandidateDamageTransferMath.Share(damage, relation.Command.Percentage);
        return damage;
    }

    private static CandidateEffectHealthResolution RecordHealthCut(Work work, CombatEffectEntity target, uint current,
        uint maximum, CandidateEffectHealthResolution result, CandidateIncomingDamageContext? incoming)
    {
        result = result with { StepId = Guid.NewGuid() };
        work.HealthCuts.Add(new(target, current, maximum, result, incoming));
        return result;
    }

    private CandidateEffectHealthResolution ResolveIncomingDamage(Work work, CombatEffectEntity target, uint current,
        uint maximum, uint damage, CandidateIncomingDamageContext incoming)
    {
        if (!work.Owners.TryGetValue(target, out var owner)) throw new Gap("damage-transfer-target-owner-unavailable");
        if (damage == 0 || work.PreparedHealth.GetValueOrDefault(target, current) == 0)
            return RecordHealthCut(work, target, current, maximum,
                ResolveHealthChangeCore(work, target, current, maximum, -(long)damage), incoming);
        foreach (var external in owner.External.Stacks.Where(pair => pair.Value != 0))
            if (owner.External.Program(external.Key, programs) is { DamageTransfers.Count: > 0 })
                throw new Gap($"damage-transfer-original-caster-unavailable/{external.Key}");
        CandidateDamageTransferState? chosen = null;
        (uint Hp, uint Maximum, bool ReceivesDamage) receiver = default;
        foreach (var relation in Transfers(owner, work.Now))
        {
            var protector = relation.Instance.Caster;
            if (protector == target) continue; // Party/self admission is legal; a self relation redirects nothing.
            if (publishingScene is not SharedSceneInstance scene) throw new Gap("damage-transfer-scene-owner-unavailable");
            if (!scene.TryReadDamageTransferReceiver(target, protector, this, out receiver)) continue;
            if (!work.Owners.ContainsKey(protector)) throw new Gap("damage-transfer-protector-runtime-owner-unavailable");
            if (work.PreparedHealth.GetValueOrDefault(protector, receiver.Hp) == 0) continue;
            chosen = relation; break;
        }
        var share = chosen is null || damage == 0 ? 0u
            : CandidateDamageTransferMath.Share(damage, chosen.Command.Percentage);
        var primary = RecordHealthCut(work, target, current, maximum,
            ResolveHealthChangeCore(work, target, current, maximum, -(long)(damage - share)), incoming);
        if (share == 0 || chosen is null) return primary;
        var source = chosen.Instance.Caster;
        // NoChain: call the protection core directly, never ResolveIncomingDamage.
        var sourceHealth = RecordHealthCut(work, source, receiver.Hp, receiver.Maximum,
            ResolveHealthChangeCore(work, source, receiver.Hp, receiver.Maximum,
                receiver.ReceivesDamage ? -(long)share : 0), incoming with { TriggerEquipment = true });
        var transferred = new CandidateEffectTransferredHealthChange(chosen, target, incoming, damage, share,
            receiver.Hp, receiver.Maximum, sourceHealth);
        work.TransferredHealth.Add(transferred);
        // The original protected actor is already an owner of this runtime.
        // The actual enemy remains in Incoming for kill/threat/publication.
        work.WorldActions.Add(new(target, source, transferred));
        return primary;
    }
}
