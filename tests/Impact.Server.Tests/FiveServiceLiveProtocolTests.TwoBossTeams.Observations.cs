using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class FiveServiceLiveProtocolTests
{
    private static BossNativeFrame[] ObserveBossActionFrames(BossNativeFrame[] frames, uint boss, IReadOnlySet<uint> players)
        => frames.Where(frame => players.Contains(checked((uint)frame.Observer))
                && frame.Opcode == MonsterSkillEventPackets.ActionMessage
                && Convert.FromHexString(frame.Hex) is { Length: >= 28 } packet
                && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(8)) == boss)
            .GroupBy(frame => BinaryPrimitives.ReadUInt32LittleEndian(Convert.FromHexString(frame.Hex).AsSpan(2)))
            .Select(cast => cast.MinBy(frame => frame.At)!).OrderBy(frame => frame.At).ToArray();

    private static BossEidolonHealth[] ObserveBossRecipientRecovery(BossNativeFrame[] frames, uint[] targets, long start, long end)
        => frames.Where(frame => frame.At >= start && frame.At <= end && targets.Contains(checked((uint)frame.Observer))
                && frame.Opcode is ActorStatePackets.PropertyDeltaMessage or MeleeAttributeResultPackets.Message)
            .Select(ReadBossEidolonHealth).OfType<BossEidolonHealth>()
            .Where(hp => hp.Observer == hp.Target && targets.Contains(hp.Target) && hp.Delta > 0).ToArray();

    private static BossRecoveryFrame[] ObserveBossRecipientRecoveryPresentations(BossNativeFrame[] frames, uint[] targets, long start, long end)
        => frames.Where(frame => frame.At >= start && frame.At <= end && targets.Contains(checked((uint)frame.Observer))
                && frame.Opcode == HealingPackets.RecoveryPresentationMessage)
            .Select(frame => (frame.Observer, Recovery: ReadBossRecovery(frame)))
            .Where(value => value.Observer == value.Recovery.Target && targets.Contains(value.Recovery.Target)
                && value.Recovery.Amount > 0 && (value.Recovery.Flags & HealingPackets.RecoveryFlag) != 0)
            .Select(value => value.Recovery).ToArray();

    // Selection of a pause tactic only, never permission to execute a skill.
    // Native registration/cooldown, real targets and production admission still
    // apply. A generic element7 friendly modifier is not necessarily recovery.
    private sealed partial class BossRecoveryGraphs(CurrentSkillEffectCatalog effects)
    {
        private CandidateCombatEffectProgramLookup LookupControlledProgram(uint id) => effects.Programs.Get(id);
        private enum Recipient { Player, OwnedSummon, EnemyBiology, Unknown }
        private sealed record RecoveryProof(bool PlayerHealth, string[] PlayerPaths, string[] Diagnostics);
        private readonly ConcurrentDictionary<ushort, RecoveryProof> cache = new();
        internal bool HasPositiveHealth(PlayerSkillDefinition skill) => cache.GetOrAdd(skill.SkillId, _ =>
        {
            var proof = Read(skill);
            if (IsBossRecovery(skill)) Console.WriteLine("BOSS RECOVERY GRAPH " + JsonSerializer.Serialize(new
            {
                skill.SkillId, Proof = proof,
                Boundary = "Only a current positive HP path whose actual command selectors can reach a player is a pause-heal candidate. Pet-only, enemy and unknown paths are not player healing; this grants no admission or source attribution."
            }));
            return proof;
        }).PlayerHealth;

        private RecoveryProof Read(PlayerSkillDefinition skill)
        {
            if (!IsBossRecoveryShape(skill) || skill.Source?.RawFields is not { Count: 87 } fields) return new(false, [], ["not-current-friendly-health-source"]);
            var visited = new HashSet<(uint Effect, Recipient Caster, Recipient Target)>();
            var paths = new List<string>();
            var diagnostics = new List<string>();
            var qualified = true;
            // The public top-level recovery producer uses these current mapped
            // coefficients independently of the Buff graph. This classifies a
            // capability only, without inventing a registered Formula or HP.
            if (!Coefficient(ClientSpellRootFieldEvidence.AttackCoefficientIndex, out var attack)
                || !Coefficient(ClientSpellRootFieldEvidence.FormulaCoefficientIndex, out var formula)
                || attack < 0 || formula < 0)
            { qualified = false; diagnostics.Add("top-level-health-coefficients-unqualified"); }
            else if (attack > 0 || formula > 0)
                paths.Add("top-level/element7/friendly-player/current-positive-coefficients");
            bool Coefficient(int index, out short value)
            {
                value = 0;
                return fields[index].Length == 0 || short.TryParse(fields[index], NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
            }
            void Health(uint id, Recipient target, string path)
            {
                if (target == Recipient.Player) paths.Add(path);
                else diagnostics.Add($"effect{id}:positive-HP-recipient-{target}; not-player-recovery");
            }
            void Visit(uint id, Recipient caster, Recipient target, string path)
            {
                if (id == 0 || !visited.Add((id, caster, target))) return;
                if (visited.Count > 128 || effects.Programs.Get(id).Program is not { Gaps.Count: 0 } program)
                { qualified = false; diagnostics.Add($"effect{id}:incomplete-program-or-discovery-budget"); return; }
                path += $"/effect{id}[{caster}->{target}]";
                if (program.Definition.Kind == 1 && program.PeriodicHealth.Any(value => value.MinimumRate >= 0
                    && value.MinimumAttackRate >= 0 && (value.MaximumRate > 0 || value.MaximumAttackRate > 0)))
                    Health(id, target, path + "/periodic-positive-HP");
                // Event-only/on-expiry healing is not an immediate pause heal.
                foreach (var command in program.Once.Concat(program.PeriodicCommands))
                    switch (command)
                    {
                        case CandidateEffectFormulaHealthCommand value when value.EffectKind == 1
                            && value.MinimumRate >= 0 && value.MinimumAttackRate >= 0
                            && (value.MaximumRate > 0 || value.MaximumAttackRate > 0): Health(id, target, path + "/formula-positive-HP"); break;
                        case CandidateEffectPeriodicHealthAction value when value.EffectKind == 1
                            && value.MinimumRate >= 0 && value.MinimumAttackRate >= 0
                            && (value.MaximumRate > 0 || value.MaximumAttackRate > 0 || value.FixedHealthAmount > 0): Health(id, target, path + "/action-positive-HP"); break;
                        case CandidateEffectChildCommand child:
                            foreach (var next in child.ChildIds)
                                Visit(next, child.SwapParticipants ? target : caster,
                                    child.AtCaster ? caster : child.SwapParticipants ? caster : target, path + "/child");
                            break;
                        case CandidateEffectChildByTypeCommand child:
                            Visit(child.ChildId, caster, child.AtCaster ? caster : target, path + "/conditional-type-child"); break;
                        case CandidateEffectConditionalChildrenCommand child:
                            foreach (var next in child.ChildIds) Visit(next, caster, target, path + "/conditional-child"); break;
                        case CandidateEffectTargetChildCommand child:
                            TargetChild(id, child, caster, target, path); break;
                        case CandidateEffectAreaChildCommand:
                            diagnostics.Add($"effect{id}:resolved-area-application-needs-actual-recipient-identity; not-inferred-player-HP"); break;
                        case CandidateEffectGroundFieldCommand:
                            diagnostics.Add($"effect{id}:world-field-recipient-not-proven-as-immediate-player-recovery"); break;
                    }
            }
            void TargetChild(uint id, CandidateEffectTargetChildCommand child, Recipient caster, Recipient target, string path)
            {
                var next = path + $"/selector{child.TargetMode}-friend{child.Friendship}";
                switch (child.TargetMode)
                {
                    case 1: Visit(child.ChildId, child.OriginalCaster ? caster : target, target, next); break;
                    case 6 or 13: Visit(child.ChildId, caster, caster, next); break;
                    case 3 when child.Friendship == 1 && target is Recipient.Player or Recipient.OwnedSummon:
                        Visit(child.ChildId, child.OriginalCaster ? caster : target, Recipient.Player, next); break;
                    case 4 when caster is Recipient.Player or Recipient.OwnedSummon:
                        if (child.Friendship is 1 or 2) Visit(child.ChildId, caster, Recipient.Player, next);
                        if (child.Friendship is 0 or 2) Visit(child.ChildId, caster, Recipient.EnemyBiology, next);
                        break;
                    case 7 when caster == Recipient.OwnedSummon || target == Recipient.OwnedSummon:
                        // The public selector retains the actual pet emitter as
                        // caster and applies to that exact pet's living owner.
                        Visit(child.ChildId, Recipient.OwnedSummon, Recipient.Player, next); break;
                    case 8 when caster == Recipient.Player:
                        Visit(child.ChildId, caster, Recipient.OwnedSummon, next); break;
                    default:
                        diagnostics.Add($"effect{id}:selector{child.TargetMode}/friend{child.Friendship}/[{caster}->{target}]-recipient-unavailable; not-inferred-player-HP"); break;
                }
            }
            foreach (var raw in fields[ClientSpellRootFieldEvidence.RootEffectIdsIndex].Split(';', StringSplitOptions.RemoveEmptyEntries))
                if (uint.TryParse(raw, out var id)) Visit(id, Recipient.Player, Recipient.Player, "friendly-root");
                else { qualified = false; diagnostics.Add("invalid-current-root-effect-ID"); }
            return new(qualified && paths.Count > 0, paths.Distinct().ToArray(), diagnostics.Distinct().ToArray());
        }
    }
}
