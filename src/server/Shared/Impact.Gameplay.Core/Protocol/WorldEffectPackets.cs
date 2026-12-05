using Impact.Server.Domain;

namespace Impact.Server.Protocol;

public static class WorldEffectPackets
{
    public static byte[] FromEvent(SceneWorldEffectEvent item, TimeSpan now, uint movementEpoch = 0)
    {
        if (item.AuthoritativeRelocation)
            return SceneEntityPackets.Stop(item.Owner.ActorId, item.Position.X, item.Position.Y, movementEpoch);
        if (item.ScriptPresentation is { } script) return SceneScriptPackets.Presentation(script);
        if (item.ActorDialogue is { } dialogue) return SceneScriptPackets.MonsterSay(item.Owner.ActorId, dialogue);
        if (item.SpellPresentation is { } spell)
            return new PacketWriter(23983).U16(spell.Skill).U32(spell.First).U32(spell.Second)
                .U32(spell.Third).U32(spell.Fourth).U32(spell.Enabled ? 1u : 0u).Build();
        if (item.ActorPresentation is { } presentation)
            return ActorPresentationPackets.AttachedEffect(item.Owner.ActorId, presentation.EffectId, bone: presentation.Bone);
        if (item.ScreenMessage is { } message)
            return SceneScriptPackets.EffectScreenMessage(message.Text, message.Duration);
        if (item.VictimFloatTrajectory is { } trajectory)
        {
            // A journal launch is the original initialization of this exact
            // generation, not a rebased claim about the network receive time.
            // Late observer snapshots use TryProject and can be deferred when
            // the current clipped segment cannot be represented by S47983.
            var initial = now < trajectory.Until ? trajectory.InitialMotion : new JumpMotion(0, 0, 0, 0);
            return JumpPackets.Jump(item.Owner.ActorId, initial);
        }
        if (item.ActiveAirMotion is { } flight)
        {
            var current = flight.MotionAt(now);
            return JumpPackets.AirMotion(item.Owner.ActorId, current.RelativeHeight,
                current.VelocityParameter, current.ActivationParameter, current.Mode);
        }
        if (item.AirMotion is { } motion)
            return JumpPackets.AirMotion(item.Owner.ActorId, motion.RelativeHeight,
                motion.VelocityParameter, motion.ActivationParameter, motion.Mode);
        if (item.FloatDuration is { } duration)
        {
            // Untyped legacy events preserve only their original startup.
            // Duration-dt is not current velocity and supplies no trajectory
            // or shared support qualification for a trace.
            var initial = duration > TimeSpan.Zero && now >= item.At && now - item.At < duration
                ? new JumpMotion(0, (float)duration.TotalSeconds, (float)duration.TotalSeconds, 0)
                : new JumpMotion(0, 0, 0, 0);
            return JumpPackets.Jump(item.Owner.ActorId, initial);
        }
        return SceneEntityPackets.ForcedMove(item.Owner.ActorId, item.Position.X, item.Position.Y, item.Action, item.Speed,
            item.MovementStartAction ?? 0, item.MovementEndAction ?? 0, item.MovementActionVisual ?? 0, movementEpoch);
    }
}
