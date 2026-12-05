namespace Impact.Server.Domain;

public sealed partial class SharedSceneInstance
{
    private void TraceLinkedGroundField(LinkedField field, string phase, string? reason = null,
        IReadOnlyList<LinkedDamageCut>? cuts = null, IReadOnlyList<SceneHealthChange>? changes = null)
    {
        if (field.Profile.Definition.AreaShapeMode != 14 || field.Profile.FieldPeriod <= TimeSpan.Zero) return;
        var sourceAlive = TryPlayer(field.Parent.Source, out var source) && source.Actor.IsAlive;
        var payload = new
        {
            Phase = phase, Reason = reason, Source = field.Parent.Source.ActorId,
            SourceIncarnation = field.Parent.Source.Token, SourceAlive = sourceAlive,
            ParentSkill = field.Parent.Profile.Definition.SkillId, ParentCast = field.Parent.CastId,
            ChildSkill = field.Profile.Definition.SkillId, FieldKey = field.VisualKey,
            Elapsed = elapsed.TotalSeconds,
            BornAt = (field.ExpiresAt - field.Profile.FieldLifetime).TotalSeconds,
            ExpiresAt = field.ExpiresAt.TotalSeconds, NextAt = field.NextAt.TotalSeconds,
            Period = field.Profile.FieldPeriod.TotalSeconds, Lifetime = field.Profile.FieldLifetime.TotalSeconds,
            field.Position, StopwatchAt = System.Diagnostics.Stopwatch.GetTimestamp(),
            StopwatchFrequency = System.Diagnostics.Stopwatch.Frequency,
            Cuts = cuts?.Select((cut, index) => new
            {
                Target = cut.Target.Actor.ActorId, TargetIncarnation = cut.Target.Token ?? cut.Target.Incarnation,
                cut.Damage, Outcome = cut.Plan.Result?.Outcome.ToString(),
                BeforeHp = changes is not null ? (uint?)changes[index].BeforeHp : null,
                AfterHp = changes is not null ? (uint?)changes[index].AfterHp : null,
                ChildRootEffects = field.Profile.Definition.EffectIds
            }).ToArray()
        };
        Console.WriteLine($"[{DateTimeOffset.Now:O}] linked ground field lifecycle: "
            + System.Text.Json.JsonSerializer.Serialize(payload));
    }
}
