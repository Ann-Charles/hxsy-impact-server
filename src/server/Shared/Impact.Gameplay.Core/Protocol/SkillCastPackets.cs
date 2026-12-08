using Impact.Server.Domain;

namespace Impact.Server.Protocol;

// Impact .58: readers 14113DFD0/14113DC80, consumers 140437D50/
// 140436E50. Current fields are independent of V15 business timing.
public static class SkillCastPackets
{
    public const ushort StartMessage = 40994;
    public const ushort ActionMessage = 16863;
    public const ushort ChainTargetsMessage = 42606;
    public const ushort CancellationMessage = 63186;

    // Current own-player bridge140437D50 passes field36 to castingbar222,
    // or Holy Sword's dedicated bar223 for special selector8. 14097FB70
    // converts the latter tenths to seconds. Byte45 enables source col3 action.
    // field40 is the actor context. V15 preparation tenths are a candidate.
    public static byte[] Preparation(ushort skillId, uint tenths, uint actorId, bool playPreparationAction = false) => new PacketWriter(StartMessage)
        .U16(skillId).U32(tenths).U32(actorId).Byte(1).Byte(playPreparationAction ? (byte)1 : (byte)0).Build();

    // Built-in collection has a preparation action, an empty action definition
    // and no cooldown. Native S16863 releases actor+1354 and the preparation
    // channel (1403C5730 -> 1404D8380), using its native default selector.
    public static byte[] BuiltInActionEnd(uint castId, uint targetActorId, ushort skillId, ScenePoint sourcePosition)
    {
        if (castId == 0 || targetActorId == 0 || skillId == 0 || !float.IsFinite(sourcePosition.X)
            || !float.IsFinite(sourcePosition.Y)) throw new ArgumentOutOfRangeException(nameof(castId));
        return Action(castId, targetActorId, skillId, 0, sourcePosition, uint.MaxValue);
    }

    public static byte[] BuiltInActionEndWithCooldown(uint castId, uint targetActorId, ushort skillId,
        uint cooldownTenths, ScenePoint sourcePosition)
    {
        if (castId == 0 || targetActorId == 0 || skillId == 0 || !float.IsFinite(sourcePosition.X)
            || !float.IsFinite(sourcePosition.Y)) throw new ArgumentOutOfRangeException(nameof(castId));
        return Action(castId, targetActorId, skillId, cooldownTenths, sourcePosition, uint.MaxValue);
    }

    // Current1404374B0 handles the local player and clears castingbar226 and
    // Holy Sword223. Its 140475DB0 -> 14052C040 -> ACTOR232/1403CF3B0
    // also clears actor+1354 and stops the preparing action, without a new cast.
    public static byte[] ClearPreparation(uint actorId, ushort skillId) => new PacketWriter(CancellationMessage)
        .U32(actorId).U16(skillId).Byte(0).Build();

    // Current S63186/1404374B0 reason10 qualifies active bit36 actor+229
    // before the same model/context cleanup. ACTOR start1404D8807 sets
    // bytes228/229 to1. Castingbar226/140642530 routes10 through its default
    // cleanup without reason0's TextIndex155 cancellation notification.
    public static byte[] KeepingEnd(ScenePlayerTargetSkillPlan plan)
    {
        if (plan.Source.ActorId == 0 || plan.Profile.KeepingInterval is null
            || (plan.Profile.Definition.DefinitionFlags & (1UL << 36)) == 0
            || plan.Profile.Definition.AnimationSelector is 0 or uint.MaxValue)
            throw new ArgumentException("Keeping completion requires its admitted native bit36 action.", nameof(plan));
        return new PacketWriter(CancellationMessage).U32(plan.Source.ActorId)
            .U16(plan.Profile.Definition.SkillId).Byte(10).Build();
    }

    // The local start has no preparatory cast bar. For current normal learned
    // weapon skills >=0x930D, 140475E20 calls ACTOR slot208 (1403C5880)
    // and passes field40 as the target context. Bridge140437D50 separately clears the
    // component's short-skill wait through virtual416 before returning.
    public static byte[] InstantStart(ushort skillId)
    {
        if (skillId < 0x930D) throw new ArgumentOutOfRangeException(nameof(skillId));
        return new PacketWriter(StartMessage).U16(skillId).U32(0).U32(0).Byte(1).Byte(0).Build();
    }

    // S16863's current own-player bridge obtains the source actor itself.
    // Nonzero UI ticks explicitly update current shared cooldown key+616;
    // zero would invoke the client's default calculation, not clear cooldown.
    // With an explicit selector, ACTOR224 ->1403C5730 ->1404D8380 also
    // installs flag41 at actor+508, suppressing ordinary-hit stop for keeping.
    public static byte[] TargetAction(uint castId, uint targetActorId, ushort skillId,
        uint cooldownTenths, ScenePoint sourcePosition, uint animationSelector, bool skipCooldown = false)
    {
        if (castId == 0 || targetActorId == 0 || skillId == 0
            || animationSelector is 0 or uint.MaxValue
            || !float.IsFinite(sourcePosition.X) || !float.IsFinite(sourcePosition.Y))
            throw new ArgumentOutOfRangeException(nameof(castId));
        return Action(castId, targetActorId, skillId, cooldownTenths, sourcePosition, animationSelector, skipCooldown);
    }

    // S16863 calls140473880, a presentation component. With action=-1 it
    // emits projectile events but does not start the actor's full skill.
    // S42606 instead calls140476110/14052CD30/1404DC2D0, owning both the
    // action and resource timeline. A single target0 carries a line endpoint.
    public static byte[] DirectionalAction(ScenePlayerTargetSkillPlan plan)
    {
        if (plan.DirectionalVisualEnd is not { } end || !float.IsFinite(end.X) || !float.IsFinite(end.Y)
            || plan.CastId == 0 || plan.Profile.Definition.SkillId == 0)
            throw new ArgumentException("A directional action requires its admitted finite visual endpoint.", nameof(plan));
        return new PacketWriter(ChainTargetsMessage).U32(plan.CastId).U16(1).U32(0)
            .U16(plan.Profile.Definition.SkillId).U32(checked((uint)plan.Profile.CooldownTenths))
            .U16(1).U32(BitConverter.SingleToUInt32Bits(end.X))
            .U16(1).U32(BitConverter.SingleToUInt32Bits(end.Y))
            .U16(0).U32(uint.MaxValue).Byte(0).Build();
    }

    // Current S47988 ->1404371B0 ->140473880, action=-1 and shape1
    // take the projectile event17 path without queuing a full actor action.
    public static byte[] TriggeredProjectile(ScenePlayerTargetSkillPlan plan)
    {
        if (!plan.TriggeredProjectile || plan.DirectionalVisualEnd is not { } end
            || plan.CastId == 0 || !float.IsFinite(end.X) || !float.IsFinite(end.Y))
            throw new ArgumentException("A triggered projectile requires its admitted finite endpoint.", nameof(plan));
        return new PacketWriter(MonsterSkillEventPackets.ActionMessage).U32(plan.CastId).U16(plan.Profile.Definition.SkillId)
            .U32(plan.Source.ActorId).U32(BitConverter.SingleToUInt32Bits(plan.SourcePosition.X))
            .U32(BitConverter.SingleToUInt32Bits(plan.SourcePosition.Y)).U32(0).U32(0)
            .U32(BitConverter.SingleToUInt32Bits(end.X)).U32(BitConverter.SingleToUInt32Bits(end.Y))
            .U32(0).U32(uint.MaxValue).Byte(0).Build();
    }

    // Current14113DC80 reads two u16/DWORD vectors;140436E50 rebuilds
    // XY endpoints and passes them to140473880. Its action=-1 shape13
    // branch emits each projectile without starting another full actor cast.
    public static byte[] RadialAction(ScenePlayerTargetSkillPlan plan)
    {
        if (!plan.TriggeredAction || plan.RadialPresentation is not { } radial
            || plan.Profile.Definition is not { Kind: 2 or 18, TargetMode: 4, AreaShapeMode: 13, AnimationSelector: 0 }
            || plan.CastId == 0 || plan.TargetActorId == 0 || radial.Pattern.RayCount is < 2 or > 64
            || radial.Endpoints.Count != radial.Pattern.RayCount
            || radial.Endpoints.Any(point => !float.IsFinite(point.X) || !float.IsFinite(point.Y))
            || !float.IsFinite(plan.SourcePosition.X) || !float.IsFinite(plan.SourcePosition.Y))
            throw new ArgumentException("A radial action requires its admitted complete finite endpoint vector.", nameof(plan));
        return Action(plan.CastId, plan.TargetActorId, plan.Profile.Definition.SkillId, 0,
            plan.SourcePosition, uint.MaxValue, skipCooldown: true, endpoints: radial.Endpoints);
    }

    // Impact .58 ordinal821, factory1410E3480, reader141137340,
    // wrapper141175970 ->140435F60 ->140476110 ->14052CD30.
    // The bridge calls the full native skill start, so this replaces the
    // scalar S16863 action and publishes the authoritative actor/XY path.
    // The third vector and terminal byte have no qualified consumer here.
    public static byte[] ChainTargets(ScenePlayerTargetSkillPlan plan)
    {
        var targets = plan.ChainTargets;
        if (plan.CastId == 0 || targets.Count is < 1 or > 129
            || targets.Any(t => t.ActorId == 0 || !float.IsFinite(t.Position.X) || !float.IsFinite(t.Position.Y))
            || targets.Select(t => t.ActorId).Distinct().Count() != targets.Count)
            throw new ArgumentException("Chain action requires a finite, unique, nonempty target path.", nameof(plan));
        var writer = new PacketWriter(ChainTargetsMessage).U32(plan.CastId).U16(checked((ushort)targets.Count));
        foreach (var target in targets) writer.U32(target.ActorId);
        writer.U16(plan.Profile.Definition.SkillId).U32(checked((uint)plan.Profile.CooldownTenths))
            .U16(checked((ushort)targets.Count));
        foreach (var target in targets) writer.U32(BitConverter.SingleToUInt32Bits(target.Position.X));
        writer.U16(checked((ushort)targets.Count));
        foreach (var target in targets) writer.U32(BitConverter.SingleToUInt32Bits(target.Position.Y));
        return writer.U16(0).U32(plan.Profile.Definition.AnimationSelector).Byte(0).Build();
    }

    // Impact .58 S47988 /14113DD50 ->1404371B0. V15's
    // NotifyBlastByChain uses the previous victim as the visual source.
    public static byte[] ChainHop(ScenePlayerTargetSkillPlan plan)
    {
        var previous = plan.ChainPrevious ?? throw new ArgumentException("A hop requires its previous victim.");
        var next = plan.ChainTargets.Single();
        return new PacketWriter(MonsterSkillEventPackets.ActionMessage).U32(plan.CastId).U16(plan.Profile.Definition.SkillId)
            .U32(previous.ActorId).U32(BitConverter.SingleToUInt32Bits(previous.Position.X))
            .U32(BitConverter.SingleToUInt32Bits(previous.Position.Y)).U32(0).U32(next.ActorId)
            .U32(BitConverter.SingleToUInt32Bits(next.Position.X)).U32(BitConverter.SingleToUInt32Bits(next.Position.Y))
            .U32(0).U32(uint.MaxValue).Byte(0).Build();
    }

    private static byte[] Action(uint castId, uint targetActorId, ushort skillId,
        uint cooldownTenths, ScenePoint sourcePosition, uint animationSelector, bool skipCooldown = false,
        IReadOnlyList<ScenePoint>? endpoints = null)
    {
        var writer = new PacketWriter(ActionMessage).U32(castId).U32(targetActorId).U16(skillId)
            .U32(cooldownTenths).U32(BitConverter.SingleToUInt32Bits(sourcePosition.X))
            .U32(BitConverter.SingleToUInt32Bits(sourcePosition.Y)).U32(0).U32(animationSelector);
        writer.U16(checked((ushort)(endpoints?.Count ?? 0)));
        if (endpoints is not null)
            foreach (var endpoint in endpoints) writer.U32(BitConverter.SingleToUInt32Bits(endpoint.X));
        writer.U16(checked((ushort)(endpoints?.Count ?? 0)));
        if (endpoints is not null)
            foreach (var endpoint in endpoints) writer.U32(BitConverter.SingleToUInt32Bits(endpoint.Y));
        return writer.Byte(0).Byte(0).Byte(skipCooldown ? (byte)1 : (byte)0).Build();
    }
}
