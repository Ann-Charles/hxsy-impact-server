using Impact.Server.Domain;
using Impact.Server.Protocol;

namespace Impact.Server.Hosting;

public sealed partial class ZoneSceneRuntime
{
    private async Task PublishPlayerSkillCooldownsAsync(IGameConnection connection, SharedSceneObservation observation,
        CancellationToken cancellationToken)
    {
        foreach (var cooldown in observation.Scene.PlayerSkillCooldownPublications.Where(value => value.Owner == observerLease))
        {
            if (sentPlayerSkillCooldownPublications.GetValueOrDefault(cooldown.Skill) == cooldown.Revision) continue;
            var left = checked((uint)Math.Ceiling(Math.Max(0, (cooldown.EndsAt - observation.Scene.Elapsed).TotalMilliseconds) / 100));
            var packet = SkillCooldownPackets.Update(cooldown.Skill, left);
            var startedAt = System.Diagnostics.Stopwatch.GetTimestamp();
            await connection.SendAsync(packet, cancellationToken);
            var completedAt = System.Diagnostics.Stopwatch.GetTimestamp();
            sentPlayerSkillCooldownPublications[cooldown.Skill] = cooldown.Revision;
            // A failed send never reaches this line or advances the baseline.
            // Client receipt may precede SendAsync completion; keep both ends.
            Console.WriteLine($"[{DateTimeOffset.Now:O}] skill cooldown publication sent: "
                + System.Text.Json.JsonSerializer.Serialize(new
                {
                    Observer = observerLease, Skill = cooldown.Skill, Revision = cooldown.Revision,
                    RemainingTenths = left, EndsAtSeconds = cooldown.EndsAt.TotalSeconds,
                    SceneElapsedSeconds = observation.Scene.Elapsed.TotalSeconds,
                    SendStartedAt = startedAt, SendCompletedAt = completedAt,
                    StopwatchFrequency = System.Diagnostics.Stopwatch.Frequency,
                    Hex = Convert.ToHexString(packet), ResetDiagnostics = cooldown.ResetDiagnostics,
                    ResetDiagnosticsOmitted = cooldown.ResetDiagnosticsOmitted
                }));
        }
    }

    private readonly Dictionary<ushort, uint> sentZeroCooldowns = new();
    private async Task PublishZeroCooldownsAsync(IGameConnection connection, SharedSceneObservation observation,
        CancellationToken cancellationToken)
    {
        if (observation.Player.Attributes is not { CanCalculateCombat: true } attributes) return;
        var modifiers = attributes.Modifiers;
        var plans = (observation.Scene.PlayerSkillEvents ?? []).Where(e => e.Plan.Source == observerLease)
            .GroupBy(e => e.Plan.Profile.Definition.SkillId).Select(g => g.Last().Plan).ToArray();
        foreach (var plan in plans)
        {
            var skill = plan.Profile.Definition.SkillId;
            // A qualified group reduction of at least100 guarantees zero
            // after the independent recovery-rate clamp. Do not infer zero
            // from a marker or a partially compiled contribution.
            // A qualified computation that truncated a nonzero Spell col38 to
            // zero is the same published fact. S16863 cooldown0 only makes the
            // client recompute its own truncated value, so the explicit S3857
            // clear remains the authoritative "no cooldown" statement.
            var zero = modifiers.SpellModifier(10, plan.Profile.Definition.SpellGroup) <= -100
                || plan.Profile.CooldownTenths == 0 && plan.Profile.Definition.CooldownTenths != 0;
            if (zero)
            {
                if (sentZeroCooldowns.GetValueOrDefault(skill) == plan.CastId) continue;
                await connection.SendAsync(SkillCooldownPackets.Update(skill, 0), cancellationToken);
                sentZeroCooldowns[skill] = plan.CastId;
                Console.WriteLine($"[{DateTimeOffset.Now:O}] skill cooldown synchronized: actor={observerLease.ActorId}, skill={skill}, cast={plan.CastId}, remainingTenths=0");
            }
            else if (sentZeroCooldowns.Remove(skill))
            {
                var remaining = scene.World.ReadPlayerSkillRemainingCooldown(observerLease,
                    plan.Profile.CooldownOwnerSkillId ?? skill);
                await connection.SendAsync(SkillCooldownPackets.Update(skill, remaining), cancellationToken);
                Console.WriteLine($"[{DateTimeOffset.Now:O}] skill cooldown synchronized: actor={observerLease.ActorId}, skill={skill}, remainingTenths={remaining}");
            }
        }
    }
}
