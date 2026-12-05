namespace Impact.Server.Domain;

public sealed record CandidatePlayerSkillRepeatWindow(ushort SourceSkill, ushort CooldownGroup,
    byte AdditionalCasts, int WindowTenths, int ReentryTenths, int FullCooldownTenths, string Provenance);
public sealed record ScenePlayerSkillCooldownPublication(ScenePlayerLease Owner, ushort Skill,
    TimeSpan EndsAt, long Revision)
{
    public IReadOnlyList<ScenePlayerSkillCooldownResetDiagnostic> ResetDiagnostics { get; init; } = [];
    public long ResetDiagnosticsOmitted { get; init; }
}

public sealed partial class SharedSceneInstance
{
    private sealed record PlayerSkillRepeatWindow(CandidatePlayerSkillRepeatWindow Policy, int Remaining,
        TimeSpan Until, TimeSpan FullCooldownUntil);
    private sealed record PreparedPlayerSkillRepeatWindow(PlayerSkillRepeatWindow? Next,
        TimeSpan CooldownUntil, int PublishedCooldownTenths);
    private readonly Dictionary<(ScenePlayerLease Owner, ushort Group), PlayerSkillRepeatWindow> playerSkillRepeatWindows = new();
    private readonly Dictionary<(ScenePlayerLease Owner, ushort Skill), ushort> playerSkillRepeatAliases = new();
    private readonly Dictionary<(ScenePlayerLease Owner, ushort Skill), ScenePlayerSkillCooldownPublication> playerSkillCooldownPublications = new();
    private long playerSkillCooldownPublicationRevision;
    private const int MaximumCooldownResetDiagnostics = 256;

    private ushort ResolvePlayerSkillCooldownOwner(ScenePlayerLease owner, ushort skill)
        => playerSkillRepeatAliases.GetValueOrDefault((owner, skill), skill);

    private bool CanUsePlayerSkillRepeatWindow(ScenePlayerLease owner, ScenePlayerTargetSkillProfile profile)
    {
        var group = profile.RepeatWindow?.CooldownGroup
            ?? ResolvePlayerSkillCooldownOwner(owner, profile.CooldownOwnerSkillId ?? profile.Definition.SkillId);
        return !playerSkillRepeatWindows.TryGetValue((owner, group), out var window)
            || profile.RepeatWindow is { } policy && SamePlayerSkillRepeatPolicy(window.Policy, policy);
    }

    private static bool SamePlayerSkillRepeatPolicy(CandidatePlayerSkillRepeatWindow first, CandidatePlayerSkillRepeatWindow second)
        => first.SourceSkill == second.SourceSkill && first.CooldownGroup == second.CooldownGroup
            && first.AdditionalCasts == second.AdditionalCasts && first.WindowTenths == second.WindowTenths
            && first.ReentryTenths == second.ReentryTenths;

    private PreparedPlayerSkillRepeatWindow? PreparePlayerSkillRepeatWindow(ScenePlayerLease owner,
        ScenePlayerTargetSkillProfile profile)
    {
        if (profile.RepeatWindow is not { } policy) return null;
        if (policy.SourceSkill == 0 || policy.CooldownGroup == 0 || policy.AdditionalCasts == 0
            || policy.WindowTenths <= 0 || policy.ReentryTenths <= 0 || policy.ReentryTenths > policy.WindowTenths
            || policy.FullCooldownTenths < 0 || string.IsNullOrWhiteSpace(policy.Provenance))
            throw new InvalidDataException("repeat-window-policy-unavailable");
        PlayerSkillRepeatWindow? next;
        TimeSpan cooldown;
        if (playerSkillRepeatWindows.TryGetValue((owner, policy.CooldownGroup), out var current))
        {
            if (!SamePlayerSkillRepeatPolicy(current.Policy, policy) || current.Remaining <= 0 || current.Until <= elapsed)
                throw new InvalidDataException("repeat-window-source-state-stale");
            next = current.Remaining == 1 ? null : current with { Remaining = current.Remaining - 1 };
            cooldown = next is null ? current.FullCooldownUntil : elapsed + TimeSpan.FromMilliseconds(policy.ReentryTenths * 100L);
        }
        else
        {
            next = new(policy, policy.AdditionalCasts, elapsed + TimeSpan.FromMilliseconds(policy.WindowTenths * 100L),
                elapsed + TimeSpan.FromMilliseconds(policy.FullCooldownTenths * 100L));
            cooldown = elapsed + TimeSpan.FromMilliseconds(policy.ReentryTenths * 100L);
        }
        cooldown = cooldown > elapsed ? cooldown : elapsed;
        return new(next, cooldown, checked((int)Math.Ceiling((cooldown - elapsed).TotalMilliseconds / 100)));
    }

    private void CommitPlayerSkillRepeatWindow(ScenePlayerLease owner, ScenePlayerTargetSkillProfile profile,
        PreparedPlayerSkillRepeatWindow? prepared)
    {
        if (prepared is null || profile.RepeatWindow is not { } policy) return;
        var key = (owner, policy.CooldownGroup);
        if (prepared.Next is null) playerSkillRepeatWindows.Remove(key);
        else playerSkillRepeatWindows[key] = prepared.Next;
        playerSkillRepeatAliases[(owner, profile.Definition.SkillId)] = policy.CooldownGroup;
        playerSkillRepeatAliases[(owner, policy.CooldownGroup)] = policy.CooldownGroup;
        PublishPlayerSkillCooldown(owner, policy.CooldownGroup, prepared.CooldownUntil);
    }

    private void PublishPlayerSkillCooldown(ScenePlayerLease owner, ushort group, TimeSpan until,
        ScenePlayerSkillCooldownResetDiagnostic? resetDiagnostic = null)
    {
        var skills = playerSkillRepeatAliases.Where(pair => pair.Key.Owner == owner && pair.Value == group)
            .Select(pair => pair.Key.Skill).Append(group).Distinct();
        foreach (var skill in skills)
        {
            var revision = checked(++playerSkillCooldownPublicationRevision);
            var current = playerSkillCooldownPublications.GetValueOrDefault((owner, skill));
            var sameResetCut = resetDiagnostic is not null && current is not null && current.EndsAt == until
                && current.ResetDiagnostics.Count != 0;
            ScenePlayerSkillCooldownResetDiagnostic[] diagnostics = resetDiagnostic is null ? []
                : (sameResetCut ? current!.ResetDiagnostics : Array.Empty<ScenePlayerSkillCooldownResetDiagnostic>())
                .Append(resetDiagnostic with { PublicationRevision = revision }).ToArray();
            var omitted = (sameResetCut ? current!.ResetDiagnosticsOmitted : 0)
                + Math.Max(0, diagnostics.Length - MaximumCooldownResetDiagnostics);
            var publication = new ScenePlayerSkillCooldownPublication(owner, skill, until, revision)
            {
                ResetDiagnostics = Array.AsReadOnly(diagnostics.TakeLast(MaximumCooldownResetDiagnostics).ToArray()),
                ResetDiagnosticsOmitted = omitted
            };
            playerSkillCooldownPublications[(owner, skill)] = publication;
            if (resetDiagnostic is not null)
                Console.WriteLine($"[{DateTimeOffset.Now:O}] skill cooldown reset committed: "
                    + System.Text.Json.JsonSerializer.Serialize(new
                    {
                        Owner = owner, Skill = skill, Revision = revision, SceneElapsedSeconds = elapsed.TotalSeconds,
                        EndsAtSeconds = until.TotalSeconds,
                        StopwatchAt = System.Diagnostics.Stopwatch.GetTimestamp(),
                        StopwatchFrequency = System.Diagnostics.Stopwatch.Frequency,
                        Diagnostic = publication.ResetDiagnostics[^1], ResetDiagnosticsOmitted = omitted
                    }));
        }
    }

    private void ResetPlayerSkillCooldown(ScenePlayerLease owner, ushort skill,
        CandidateCooldownResetCommandSource? source = null)
    {
        var group = ResolvePlayerSkillCooldownOwner(owner, skill);
        var previous = playerSkillCooldowns.TryGetValue((owner, group), out var prior) ? prior : (TimeSpan?)null;
        var repeat = playerSkillRepeatWindows.GetValueOrDefault((owner, group));
        playerSkillCooldowns.Remove((owner, group));
        playerSkillRepeatWindows.Remove((owner, group));
        PublishPlayerSkillCooldown(owner, group, elapsed,
            new(source, elapsed, skill, group, previous, repeat?.Until, repeat?.FullCooldownUntil));
    }

    private void ShiftPlayerSkillRepeatWindows(ScenePlayerLease owner, int tenths)
    {
        var shift = TimeSpan.FromMilliseconds(tenths * 100L);
        foreach (var (key, state) in playerSkillRepeatWindows.Where(pair => pair.Key.Owner == owner).ToArray())
            playerSkillRepeatWindows[key] = state with { FullCooldownUntil = state.FullCooldownUntil + shift };
        foreach (var group in playerSkillRepeatAliases.Where(pair => pair.Key.Owner == owner).Select(pair => pair.Value).Distinct())
            PublishPlayerSkillCooldown(owner, group, playerSkillCooldowns.GetValueOrDefault((owner, group), elapsed));
    }

    private void PrunePlayerSkillRepeatWindows()
    {
        foreach (var (key, window) in playerSkillRepeatWindows.ToArray())
        {
            if (TryPlayer(key.Owner, out var player) && player.Actor.IsAlive && window.Until > elapsed) continue;
            playerSkillRepeatWindows.Remove(key);
            if (TryPlayer(key.Owner, out _))
            {
                playerSkillCooldowns[(key.Owner, key.Group)] = window.FullCooldownUntil > elapsed ? window.FullCooldownUntil : elapsed;
                PublishPlayerSkillCooldown(key.Owner, key.Group, playerSkillCooldowns[(key.Owner, key.Group)]);
            }
        }
        foreach (var key in playerSkillRepeatAliases.Keys.Where(key => !TryPlayer(key.Owner, out _)).ToArray()) playerSkillRepeatAliases.Remove(key);
        foreach (var key in playerSkillCooldownPublications.Keys.Where(key => !TryPlayer(key.Owner, out _)).ToArray()) playerSkillCooldownPublications.Remove(key);
    }

    private IReadOnlyList<ScenePlayerSkillCooldownPublication> ReadPlayerSkillCooldownPublications()
        => Array.AsReadOnly(playerSkillCooldownPublications.Values.ToArray());
}
