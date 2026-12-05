using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Impact.Server.Domain;
using Impact.Server.Protocol;

internal static partial class FiveServiceLiveProtocolTests
{
    private sealed record BossSiphonRequirement(ushort Skill, uint Effect, int SourceSlot,
        ushort MinimumRate, ushort MaximumRate, string[] Paths);
    private sealed record BossSiphonPlan(BossSiphonRequirement[] Required, string[] Gaps)
    {
        public bool Applicable => Required.Length > 0;
    }
    private enum BossSiphonActor { Boss, Player, Unknown }
    private sealed record BossMapLogLine(string LogPath, long ByteStart, long ByteEnd, string Text);
    private sealed record BossSiphonCommit(BossMapLogLine Line, DateTimeOffset Utc, uint Effect, int SourceSlot,
        uint Source, Guid SourceIncarnation, uint Victim, Guid VictimIncarnation, ushort? Skill, uint? Cast, int? Slice,
        uint ActualDamage, uint Budget, uint VictimAfter, uint SourceBefore, uint SourceAfter, uint ActualHealing);
    private sealed record BossSiphonProof(BossSiphonRequirement Requirement, BossSiphonCommit Commit,
        BossNativeFrame Action, BossNativeFrame PositiveVictimResult, BossNativeFrame NegativeOwnHp,
        BossNativeFrame[] AnonymousPositiveBossHp, string Boundary);
    private sealed record BossSiphonObservation(BossSiphonPlan Plan, bool Complete, bool MapCaptureAvailable, BossSiphonProof[] Proofs,
        string[] Missing, BossMapLogLine[] ScopedMapFaults, string Boundary);
    private sealed record BossSiphonWait(BossSiphonObservation Observation, long StartedAt, long EndedAt,
        int MaximumWaitMilliseconds, bool TimedOut);

    // Uses the exact program source attached to this qualified monster profile.
    // It is discovery, never runtime admission or proof of a successful heal.
    private static BossSiphonPlan DiscoverRequiredSiphons(SceneMonsterSkillProfile profile)
    {
        var found = new List<(ushort Skill, CandidateEffectSiphonCommand Command, string Path)>();
        var gaps = new List<string>();
        foreach (var action in profile.Actions.Values)
        {
            var visited = new HashSet<(uint Effect, BossSiphonActor Caster, BossSiphonActor Target, string Stage)>();
            void Visit(uint id, BossSiphonActor caster, BossSiphonActor target, string path, string stage = "hit")
            {
                if (id == 0 || !visited.Add((id, caster, target, stage))) return;
                var lookup = profile.Effects?.Programs(id);
                if (visited.Count > 256 || lookup?.Program is not { Gaps.Count: 0 } program)
                { gaps.Add($"skill{action.Definition.SkillId}/effect{id}:incomplete-siphon-discovery-program"); return; }
                path += $"/effect{id}";
                void Commands(IEnumerable<CandidateEffectOnceCommand> commands, string phase)
                {
                    foreach (var command in commands)
                        switch (command)
                        {
                            case CandidateEffectSiphonCommand siphon:
                                if (phase == "hit" && caster == BossSiphonActor.Boss && target == BossSiphonActor.Player
                                    && action.Hits.Count > 0)
                                    found.Add((action.Definition.SkillId, siphon, path));
                                else gaps.Add($"{path}/slot{siphon.SourceSlot}:siphon-{phase}-or-participants-not-actual-Boss-hit");
                                break;
                            case CandidateEffectChildCommand child:
                                foreach (var next in child.ChildIds)
                                    Visit(next, child.SwapParticipants ? target : caster,
                                        child.AtCaster ? caster : child.SwapParticipants ? caster : target, path, phase);
                                break;
                            case CandidateEffectChildByTypeCommand child:
                                Visit(child.ChildId, caster, child.AtCaster ? caster : target, path, phase); break;
                            case CandidateEffectConditionalChildrenCommand child:
                                foreach (var next in child.ChildIds) Visit(next, caster, target, path, phase);
                                break;
                            case CandidateEffectTargetChildCommand child when child.TargetMode == 1:
                                Visit(child.ChildId, child.OriginalCaster ? caster : target, target, path, phase); break;
                            case CandidateEffectTargetChildCommand child when child.TargetMode is 6 or 13:
                                Visit(child.ChildId, caster, caster, path, phase); break;
                            case CandidateEffectTargetChildCommand child:
                                Visit(child.ChildId, BossSiphonActor.Unknown, BossSiphonActor.Unknown,
                                    path + $"/scene-selector{child.TargetMode}", phase); break;
                            case CandidateEffectTriggeredSpellCommand or CandidateEffectGroundFieldCommand or CandidateEffectAreaChildCommand:
                                gaps.Add($"{path}:siphon-discovery-needs-actual-linked-or-world-hit-context"); break;
                        }
                }
                Commands(program.Once, stage);
                Commands(program.PeriodicCommands, "periodic");
                Commands(program.End, "end");
                if (program.EventProgram is { } evt)
                    Commands(evt.Program.Once.Concat(evt.Program.PeriodicCommands).Concat(evt.Program.End), "event");
            }
            foreach (var root in action.Definition.EffectIds) Visit(root, BossSiphonActor.Boss, BossSiphonActor.Player, $"skill{action.Definition.SkillId}");
            if (action.Definition.AdditionalRootEffects is { } additional)
                Visit(additional.EffectId, BossSiphonActor.Boss, BossSiphonActor.Boss, $"skill{action.Definition.SkillId}/additional-self");
        }
        return new(found.GroupBy(value => (value.Skill, value.Command.EffectId, value.Command.SourceSlot,
                value.Command.MinimumRate, value.Command.MaximumRate))
            .Select(group => new BossSiphonRequirement(group.Key.Skill, group.Key.EffectId, group.Key.SourceSlot,
                group.Key.MinimumRate, group.Key.MaximumRate, group.Select(value => value.Path).Distinct().ToArray())).ToArray(),
            gaps.Distinct().ToArray());
    }

    // Exact append bytes, rather than a mutable whole-log hash. Root supplies
    // the current deployed Map stdout explicitly and starts before any inputs.
    private sealed class BossMapLogCapture : IDisposable
    {
        private readonly string? path;
        private readonly DateTime creation;
        private readonly long start;
        private long cursor, lineStart;
        private readonly MemoryStream captured = new();
        private byte[] partial = [];
        private bool excludeLeadingPartial;
        private readonly List<BossMapLogLine> lines = [];
        private readonly List<BossSiphonCommit> commits = [];
        private readonly List<BossMapLogLine> unparsed = [];
        private readonly BossMapLogCapture? errorLog;
        internal bool Available => path is not null;
        private static readonly UTF8Encoding strictUtf8 = new(false, true);
        private static readonly Regex committed = new(@"^\[(?<utc>[^\]]+)\] siphon recovery committed: effect=(?<effect>\d+), slot=(?<slot>\d+), source=0x(?<source>[0-9A-Fa-f]{8})/(?<sourceGuid>[0-9A-Fa-f]{32}), victim=0x(?<victim>[0-9A-Fa-f]{8})/(?<victimGuid>[0-9A-Fa-f]{32}), skill=(?<skill>\d+|unknown), cast=(?<cast>\d+|unknown), slice=(?<slice>\d+|unknown), actualDamage=(?<damage>\d+), budget=(?<budget>\d+), victimAfter=(?<victimAfter>\d+), sourceBefore=(?<before>\d+), sourceAfter=(?<after>\d+), actualHealing=(?<healing>\d+)$", RegexOptions.CultureInvariant);

        internal BossMapLogCapture(string? configured, bool captureErrorLog = true)
        {
            if (string.IsNullOrWhiteSpace(configured)) return;
            path = Path.GetFullPath(configured!);
            Require(File.Exists(path), "Actual Boss Map stdout is absent.");
            creation = File.GetCreationTimeUtc(path);
            using var input = Open();
            start = cursor = lineStart = input.Length;
            if (start > 0) { input.Position = start - 1; excludeLeadingPartial = input.ReadByte() != 10; }
            if (captureErrorLog)
                errorLog = new BossMapLogCapture(Path.Combine(Path.GetDirectoryName(path)!, "stderr.log"), captureErrorLog: false);
        }
        private FileStream Open() => new(path!, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        internal void Refresh()
        {
            RefreshOwn();
            errorLog?.Refresh();
        }
        private void RefreshOwn()
        {
            if (path is not { } actualPath) return;
            Require(File.GetCreationTimeUtc(actualPath) == creation, "Map log identity changed; no replacement log proves the old encounter.");
            using var input = Open();
            Require(input.Length >= cursor, "Map log truncated/rotated during the actual encounter.");
            var count = input.Length - cursor;
            Require(captured.Length + count <= 64 * 1024 * 1024, "Boss Map append exceeded the explicit64MiB evidence budget.");
            if (count == 0) return;
            input.Position = cursor;
            var batch = new byte[checked((int)count)]; input.ReadExactly(batch); cursor += count; captured.Write(batch);
            var combined = new byte[partial.Length + batch.Length]; partial.CopyTo(combined, 0); batch.CopyTo(combined, partial.Length);
            var offset = 0;
            for (var i = 0; i < combined.Length; i++)
            {
                if (combined[i] != 10) continue;
                var length = i - offset;
                var raw = excludeLeadingPartial ? "" : strictUtf8.GetString(combined, offset, length).TrimEnd('\r');
                var row = new BossMapLogLine(actualPath, lineStart, lineStart + length + 1, raw);
                lineStart = row.ByteEnd; offset = i + 1;
                if (excludeLeadingPartial) { excludeLeadingPartial = false; continue; }
                lines.Add(row);
                if (!raw.Contains("siphon recovery committed:", StringComparison.Ordinal)) continue;
                var match = committed.Match(raw);
                try
                {
                    if (!match.Success) { unparsed.Add(row); continue; }
                    uint U(string key) => uint.Parse(match.Groups[key].Value, CultureInfo.InvariantCulture);
                    uint H(string key) => uint.Parse(match.Groups[key].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                    uint? Optional(string key) => match.Groups[key].Value == "unknown" ? null : U(key);
                    commits.Add(new(row, DateTimeOffset.Parse(match.Groups["utc"].Value, CultureInfo.InvariantCulture),
                        U("effect"), checked((int)U("slot")), H("source"), Guid.ParseExact(match.Groups["sourceGuid"].Value, "N"),
                        H("victim"), Guid.ParseExact(match.Groups["victimGuid"].Value, "N"), checked((ushort?)Optional("skill")),
                        Optional("cast"), checked((int?)Optional("slice")), U("damage"), U("budget"), U("victimAfter"),
                        U("before"), U("after"), U("healing")));
                }
                catch (Exception error) when (error is FormatException or OverflowException) { unparsed.Add(row); }
            }
            partial = combined[offset..];
            Require(partial.Length <= 1024 * 1024, "Map log partial line exceeded the explicit1MiB line budget.");
        }
        internal BossSiphonCommit[] Commits => commits.ToArray();
        private static bool Mentions(string line, uint actor) => line.Contains("0x" + actor.ToString("X8", CultureInfo.InvariantCulture), StringComparison.OrdinalIgnoreCase)
            || Regex.IsMatch(line, @"\b(?:actor|owner|source|target|victim|character|ActorId)\s*[=:]\s*" + actor.ToString(CultureInfo.InvariantCulture) + @"\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        internal BossMapLogLine[] FaultLines(IReadOnlySet<uint> actors) => lines.Where(row => actors.Any(actor => Mentions(row.Text, actor))
            && (row.Text.Contains("effect-clock-admission", StringComparison.OrdinalIgnoreCase)
                || row.Text.Contains("ClockFault", StringComparison.OrdinalIgnoreCase)
                || row.Text.Contains("clock fault", StringComparison.OrdinalIgnoreCase)
                || row.Text.Contains("faulted=True", StringComparison.OrdinalIgnoreCase)
                || row.Text.Contains("local scene observer failed", StringComparison.OrdinalIgnoreCase)
                || row.Text.Contains("Buff native identity collision", StringComparison.OrdinalIgnoreCase)
                || row.Text.Contains("Combat Buff native collision instance", StringComparison.OrdinalIgnoreCase)))
            .Concat(errorLog?.FaultLines(actors) ?? []).ToArray();
        internal BossMapLogLine[] UnparsedFor(IReadOnlySet<uint> actors) => unparsed.Where(row => actors.Any(actor => Mentions(row.Text, actor))).ToArray();
        internal object Snapshot() => new { CaptureAvailable = Available, Path = path, InitialByteOffset = start, FinalByteOffset = cursor, CapturedBytes = captured.Length,
            CapturedWindowSha256 = Convert.ToHexString(SHA256.HashData(captured.ToArray())), Commits = Commits,
            ErrorLog = errorLog?.Snapshot(),
            UnparsedSiphonLines = unparsed.ToArray(), TrailingPartialHex = Convert.ToHexString(partial),
            LeadingPartialStillExcluded = excludeLeadingPartial,
            Boundary = "Fixed captured byte intervals only; the explicit stdout's same-directory stderr is captured separately, saved to destination+.stderr, and each diagnostic carries its exact LogPath/byte interval. Save writes the same bytes without another refresh. Source/victim GUID and cast/slice are typed server commit context, never invented native fields." };
        internal async Task Save(string destination)
        {
            await File.WriteAllBytesAsync(destination, captured.ToArray());
            if (errorLog is not null) await errorLog.Save(destination + ".stderr");
        }
        public void Dispose() { captured.Dispose(); errorLog?.Dispose(); }
    }

    private static BossSiphonObservation ObserveBossSiphons(BossSiphonPlan plan, SceneMonsterSkillProfile profile,
        IReadOnlyList<Role> roles, ConcurrentQueue<BossNativeFrame> wire, uint boss, long encounterAt, BossMapLogCapture log)
    {
        log.Refresh();
        var players = roles.Select(role => checked((uint)role.Character.Id)).ToHashSet();
        var scope = players.Append(boss).ToHashSet();
        var faults = log.FaultLines(scope);
        var missing = plan.Gaps.ToList();
        if (plan.Applicable && !log.Available) missing.Add("required-siphon-explicit-Map-log-capture-unavailable");
        missing.AddRange(log.UnparsedFor(scope).Select(row => $"unparsed-scoped-siphon-trace/byte{row.ByteStart}"));
        var frames = wire.Where(frame => frame.At >= encounterAt && players.Contains(checked((uint)frame.Observer))).ToArray();
        var actions = ObserveBossActionFrames(frames, boss, players);
        var typed = log.Commits.Where(value => value.Source == boss && players.Contains(value.Victim)).ToArray();
        var sourceGuids = typed.Select(value => value.SourceIncarnation).Distinct().ToArray();
        if (sourceGuids.Length > 1 || sourceGuids.Contains(Guid.Empty)) missing.Add("Boss-siphon-source-incarnation-ambiguous");
        if (typed.GroupBy(value => value.Victim).Any(group => group.Select(value => value.VictimIncarnation).Distinct().Count() != 1
            || group.Any(value => value.VictimIncarnation == Guid.Empty))) missing.Add("victim-siphon-incarnation-ambiguous");
        var proofs = new List<BossSiphonProof>();
        foreach (var required in plan.Required)
        {
            var missingBossHpCuts = new HashSet<string>(StringComparer.Ordinal);
            foreach (var value in typed.Where(value => value.Skill == required.Skill && value.Effect == required.Effect && value.SourceSlot == required.SourceSlot))
            {
                if (value.Cast is not { } cast || value.Slice is not { } slice || cast == 0 || slice < 0
                    || !profile.Actions.TryGetValue(required.Skill, out var definition) || slice >= definition.Hits.Count
                    || value.ActualDamage == 0 || value.Budget == 0 || value.VictimAfter == 0 || value.ActualHealing == 0
                    || value.SourceBefore == 0 || value.SourceAfter <= value.SourceBefore
                    || (ulong)value.SourceAfter - value.SourceBefore != value.ActualHealing
                    || value.ActualHealing > value.Budget || value.ActualHealing > value.VictimAfter) continue;
                var minimum = (ulong)value.ActualDamage * required.MinimumRate / 100;
                var maximum = (ulong)value.ActualDamage * required.MaximumRate / 100;
                if (value.Budget < minimum || value.Budget > maximum) continue;
                var action = actions.SingleOrDefault(frame => BinaryPrimitives.ReadUInt32LittleEndian(Convert.FromHexString(frame.Hex).AsSpan(2)) == cast
                    && BinaryPrimitives.ReadUInt16LittleEndian(Convert.FromHexString(frame.Hex).AsSpan(6)) == required.Skill);
                if (action is null) continue;
                var previous = actions.Where(frame => frame.At < action.At
                    && BinaryPrimitives.ReadUInt16LittleEndian(Convert.FromHexString(frame.Hex).AsSpan(6)) == required.Skill).MaxBy(frame => frame.At);
                var next = actions.Where(frame => frame.At > action.At
                    && BinaryPrimitives.ReadUInt16LittleEndian(Convert.FromHexString(frame.Hex).AsSpan(6)) == required.Skill).MinBy(frame => frame.At);
                bool InCut(long at) => (next is null || at < next.At)
                    && (previous is null || Stopwatch.GetElapsedTime(previous.At, at).TotalMilliseconds > definition.End.TotalMilliseconds + 500)
                    && Stopwatch.GetElapsedTime(action.At, at).TotalMilliseconds <= definition.End.TotalMilliseconds + 500
                    && Math.Abs(Stopwatch.GetElapsedTime(action.At, at).TotalMilliseconds - definition.Hits[slice].TotalMilliseconds) <= 500;
                var results = frames.Where(frame => frame.Observer == value.Victim && frame.Opcode == SkillResultPackets.Message
                    && Convert.FromHexString(frame.Hex) is { Length: >= 20 } packet
                    && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(2)) == required.Skill
                    && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(4)) == value.Victim
                    && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(8)) == boss
                    && BinaryPrimitives.ReadInt32LittleEndian(packet.AsSpan(12)) > 0
                    && (BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(16)) & (SkillResultPackets.MissPresentation | SkillResultPackets.HealingPresentation)) == 0
                    && InCut(frame.At)).ToArray();
                foreach (var result in results)
                {
                    var hp = frames.FirstOrDefault(frame => frame.Observer == value.Victim
                        && frame.Opcode is ActorStatePackets.PropertyDeltaMessage or MeleeAttributeResultPackets.Message
                        && InCut(frame.At) && Math.Abs(Stopwatch.GetElapsedTime(result.At, frame.At).TotalMilliseconds) <= 500
                        && NativeProbeHpDelta([Convert.FromHexString(frame.Hex)], value.Victim) < 0);
                    if (hp is null) continue;
                    var bossHp = frames.Where(frame => frame.Observer == value.Victim
                        && frame.Opcode is ActorStatePackets.PropertyDeltaMessage or MeleeAttributeResultPackets.Message
                        && InCut(frame.At)
                        && Math.Abs(Stopwatch.GetElapsedTime(result.At, frame.At).TotalMilliseconds) <= 500
                        && NativeProbeHpDelta([Convert.FromHexString(frame.Hex)], boss) > 0).ToArray();
                    if (bossHp.Length == 0)
                    {
                        missingBossHpCuts.Add($"cast{cast}/slice{slice}:native-positive-Boss-hp-unobserved-in-qualified-cut");
                        continue;
                    }
                    proofs.Add(new(required, value, action, result, hp, bossHp,
                        "Actual committed typed source/victim incarnation + cast/slice/effect and budget equation, paired with victim-own exact Boss/skill positive native result, negative victim HP and required positive Boss HP inside the same qualified cut. Native Boss positive HP remains anonymous correlation; no return/full-HP jump, overheal0, Miss or lethal skip is promoted. The exact maximum-HP cap at this earlier commit was not independently measured; a later native maximum is not substituted. Coalesced HP need not equal displayed or typed actual damage/healing; variable-rate intervals do not reconstruct an unseen roll."));
                    break;
                }
            }
            if (!proofs.Any(value => value.Requirement == required))
            {
                var prefix = $"skill{required.Skill}/effect{required.Effect}/slot{required.SourceSlot}:";
                missing.Add(prefix + "no-qualified-positive-siphon-commit-native-victim-hit-hp-and-positive-Boss-hp");
                missing.AddRange(missingBossHpCuts.OrderBy(value => value, StringComparer.Ordinal).Select(value => prefix + value));
            }
        }
        if (faults.Length > 0) missing.Add("scope-role-or-Boss-Map-clock-observer-or-native-identity-fault");
        return new(plan, missing.Count == 0, log.Available, proofs.ToArray(), missing.Distinct().ToArray(), faults,
            plan.Applicable ? "Required on-hit Siphon is a separate encounter gate, never phase-action-only acceptance."
                : "No immediate actual-hit Siphon requirement in the completely discovered profile; not a generic healing PASS.");
    }

    // Root calls after phase proofs, before contribution/rotation, and includes
    // Observation.Complete in the encounter result. Existing earlier exact
    // encounter proof remains valid; a later phase must not fabricate an old
    // phase's skill or force an AI selection that is no longer eligible.
    private static async Task<BossSiphonWait> WaitBossSiphons(BossSiphonPlan plan, SceneMonsterSkillProfile profile,
        IReadOnlyList<Role> roles, ConcurrentQueue<BossNativeFrame> wire, uint boss, long encounterAt,
        BossMapLogCapture log, Func<int> remainingEncounterMilliseconds, Func<int, Task>? pauseHealing = null)
    {
        var started = Stopwatch.GetTimestamp();
        var requiredSkills = plan.Required.Select(value => value.Skill).ToHashSet();
        var schedule = profile.Phases
            .Where(phase => phase.TimedSkills.Append(phase.BattleSkillId).Any(requiredSkills.Contains))
            .Select(phase => phase.TimingSeconds * 1000d).DefaultIfEmpty(0).Max();
        // Keep the original finite pause and remaining whole-encounter budget.
        // A zero-damage Miss cannot satisfy the exact Siphon gate, but should
        // not consume the only nominal cast opportunity in the observer.
        var window = checked((int)Math.Ceiling(Math.Clamp(
            BossNominalActionCycleWindow(profile, requiredSkills, schedule), 15000, 90000)));
        var maximumWait = Math.Min(window, Math.Max(0, remainingEncounterMilliseconds()));
        await StopBossTeamDamage(roles);
        BossSiphonObservation result;
        var timedOut = false;
        try
        {
            while (true)
            {
                result = ObserveBossSiphons(plan, profile, roles, wire, boss, encounterAt, log);
                if (result.Complete || result.ScopedMapFaults.Length > 0 || plan.Gaps.Length > 0 || !log.Available) break;
                if (roles.Any(role => role.BossOwnHp <= 0) || roles[0].bossNativeActors.GetValueOrDefault(boss)?.Hp is null or <= 0)
                { result = result with { Missing = result.Missing.Append("actual-player-or-Boss-dead-before-required-siphon").ToArray() }; break; }
                var left = Math.Min(maximumWait - Stopwatch.GetElapsedTime(started).TotalMilliseconds, remainingEncounterMilliseconds());
                if (left <= 0) { timedOut = true; break; }
                if (pauseHealing is not null && roles.Any(role => role.CaptureBossHealth() is { Hp: > 0, Maximum: > 0 } health
                    && health.Hp * 100 < health.Maximum * 65)) await pauseHealing(Math.Max(1, (int)left));
                else await Task.Delay(25);
            }
        }
        finally { await StopBossTeamDamage(roles); }
        var evidence = new BossSiphonWait(result, started, Stopwatch.GetTimestamp(), maximumWait, timedOut);
        Console.WriteLine("BOSS SIPHON WAIT " + JsonSerializer.Serialize(evidence));
        return evidence;
    }
}
