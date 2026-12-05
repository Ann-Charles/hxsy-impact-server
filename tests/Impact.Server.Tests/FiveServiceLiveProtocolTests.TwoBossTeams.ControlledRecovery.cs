using System.Collections.Concurrent;
using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;

internal static partial class FiveServiceLiveProtocolTests
{
    private sealed partial class BossRecoveryGraphs
    {
        private sealed record ControlledRecoveryProof(bool Qualified, string[] Paths, string[] Diagnostics);
        private readonly ConcurrentDictionary<ushort, ControlledRecoveryProof> controlledCache = new();

        internal bool IsControlledFriendlyRecovery(PlayerSkillDefinition skill) => controlledCache.GetOrAdd(skill.SkillId, _ =>
        {
            var proof = ReadControlledRecovery(skill);
            Console.WriteLine("BOSS CONTROLLED RECOVERY GRAPH " + JsonSerializer.Serialize(new
            {
                skill.SkillId, Proof = proof,
                Boundary = "Pause tactic qualification only. All current roots, children, periodic and End commands must retain friendly recipients and no autonomous damage. Unknown/deferred participants, summons and enemy-capable commands reject the whole candidate. Registration, resource, real cooldown, recipients, original deadlines and actual HP/source evidence remain independent."
            }));
            return proof;
        }).Qualified;

        private ControlledRecoveryProof ReadControlledRecovery(PlayerSkillDefinition skill)
        {
            if (!HasPositiveHealth(skill) || !IsBossRecoveryShape(skill)
                || skill.Source?.RawFields is not { Count: 87 } fields)
                return new(false, [], ["no-current-friendly-positive-player-health-path"]);

            var paths = new List<string>();
            var diagnostics = new List<string>();
            // The second current vector has a separate stage/recipient owner.
            // This tactic does not expand that owner; never silently drop it.
            if (fields[65].Split(';', StringSplitOptions.RemoveEmptyEntries).Any(raw => !uint.TryParse(raw, out var id) || id != 0))
                diagnostics.Add("additional-root:separate-stage-or-recipient-not-expanded");
            var visited = new HashSet<(uint Effect, Recipient Caster, Recipient Target)>();
            var active = new HashSet<(uint Effect, Recipient Caster, Recipient Target)>();
            bool Friendly(Recipient value) => value is Recipient.Player or Recipient.OwnedSummon;
            void Reject(string path, string reason) => diagnostics.Add(path + ":" + reason);
            bool Rates(short minimum, short maximum, short minimumAttack, short maximumAttack)
                => minimum >= 0 && maximum >= minimum && minimumAttack >= 0 && maximumAttack >= minimumAttack;

            void Visit(uint id, Recipient caster, Recipient target, string path)
            {
                if (id == 0) return;
                var key = (id, caster, target);
                path += $"/effect{id}[{caster}->{target}]";
                if (!Friendly(caster) || !Friendly(target)) { Reject(path, "non-friendly-or-unknown-participant"); return; }
                if (active.Contains(key)) { Reject(path, "cyclic-child-or-removal-graph"); return; }
                if (!visited.Add(key)) return;
                if (visited.Count > 128) { Reject(path, "complete-discovery-budget-exceeded"); return; }
                if (LookupControlledProgram(id).Program is not { Gaps.Count: 0 } program
                    || program.DirectGaps is { Count: > 0 })
                { Reject(path, "incomplete-current-program"); return; }
                if (program.Definition.Kind is not (0 or 1)) { Reject(path, "non-friendly-effect-kind"); return; }
                active.Add(key);
                paths.Add(path);

                // These channels can acquire a future attacker/victim or an
                // additional action source. No guessed recipient or unresolved
                // callback is treated as a harmless healing-side modifier.
                if (program.EventProgram is not null || program.SpellHits.Count != 0)
                    Reject(path, "future-event-or-hit-recipient-not-proven-friendly");
                if (program.OwnedSummonControlPhases is not null || program.PassiveSourceLifecycle is not null)
                    Reject(path, "additional-owner-or-passive-lifecycle-not-expanded");
                if (program.Forms.Count != 0 || program.Rides.Count != 0 || program.PetModifiers.Count != 0
                    || program.Movement.Count != 0 || program.DamageTransfers.Count != 0 || program.Controls.Count != 0)
                    Reject(path, "movement-control-transfer-or-entity-change-not-controlled-recovery");
                if (program.GrantedSkills.Count != 0 || program.SwappedSkills.Count != 0 || program.LimitedSkillGrants.Count != 0)
                    Reject(path, "additional-skill-source-not-expanded");
                if (program.Shields.Any(value => value.BreakEffectId != 0 || value.ExpireEffectId != 0)
                    || program.DeathProtections.Any(value => value.ChildId != 0)
                    || program.HealthFloors.Any(value => value.ChildId != 0))
                    Reject(path, "deferred-protection-child-recipient-not-proven-friendly");
                if (program.GeneratedStart.Any(value => value.Kind != CandidateGeneratedSystemEffectKind.AntiStun))
                    Reject(path, "unknown-generated-system-capability");
                if (program.PeriodicHealth.Any(value => program.Definition.Kind != 1
                    || !Rates(value.MinimumRate, value.MaximumRate, value.MinimumAttackRate, value.MaximumAttackRate)))
                    Reject(path, "periodic-negative-or-unqualified-health");

                foreach (var command in program.Once.Concat(program.PeriodicCommands).Concat(program.End))
                {
                    var commandPath = path + $"/slot{command.SourceSlot}/{command.GetType().Name}";
                    switch (command)
                    {
                        case CandidateEffectFormulaHealthCommand value when value.EffectKind == 1
                            && Rates(value.MinimumRate, value.MaximumRate, value.MinimumAttackRate, value.MaximumAttackRate):
                            break;
                        case CandidateEffectPeriodicHealthAction value when value.EffectKind == 1
                            && Rates(value.MinimumRate, value.MaximumRate, value.MinimumAttackRate, value.MaximumAttackRate)
                            && value.FixedHealthAmount is not < 0 && (value.FixedDamageAmount is null or 0)
                            && value.SiphonBudget is null && value.SiphonHit is null:
                            break;
                        case CandidateEffectResolvedHealthChange value when value.Change >= 0 && value.CommittedAttack is null:
                            break;
                        case CandidateEffectChildCommand child:
                            foreach (var next in child.ChildIds)
                                Visit(next, child.SwapParticipants ? target : caster,
                                    child.AtCaster ? caster : child.SwapParticipants ? caster : target, commandPath);
                            break;
                        case CandidateEffectChildByTypeCommand child when !child.ConsumeGroup:
                            Visit(child.ChildId, caster, child.AtCaster ? caster : target, commandPath);
                            break;
                        case CandidateEffectConditionalChildrenCommand child:
                            foreach (var next in child.ChildIds) Visit(next, caster, target, commandPath);
                            break;
                        case CandidateEffectTargetChildCommand child:
                            TargetChild(child, caster, target, commandPath);
                            break;
                        case CandidateEffectRemoveCommand removal:
                            // Removing a source may run its End. Inspect the
                            // complete named source rather than skipping it.
                            foreach (var removed in removal.EffectIds)
                                Visit(removed, caster, removal.AtCaster ? caster : target, commandPath + "/removed-source");
                            break;
                        case CandidateEffectSpellPresentationCommand:
                        case CandidateEffectActorPresentationCommand:
                        case CandidateEffectSayCommand:
                        case CandidateEffectScreenMessageCommand:
                            break;
                        default:
                            // Includes summons, fields, damage/multistrokes,
                            // siphon, triggered/forced spells, pet attacks and
                            // future typed commands not yet classified here.
                            Reject(commandPath, "unqualified-command-capability");
                            break;
                    }
                }
                active.Remove(key);
            }

            void TargetChild(CandidateEffectTargetChildCommand child, Recipient caster, Recipient target, string path)
            {
                switch (child.TargetMode)
                {
                    case 1:
                        Visit(child.ChildId, child.OriginalCaster ? caster : target, target, path); break;
                    case 6 or 13:
                        Visit(child.ChildId, caster, caster, path); break;
                    case 3 when child.Friendship == 1:
                        Visit(child.ChildId, child.OriginalCaster ? caster : target, Recipient.Player, path); break;
                    case 4 when child.Friendship == 1:
                        Visit(child.ChildId, caster, Recipient.Player, path); break;
                    case 7 when caster == Recipient.OwnedSummon || target == Recipient.OwnedSummon:
                        Visit(child.ChildId, Recipient.OwnedSummon, Recipient.Player, path); break;
                    case 8 when caster == Recipient.Player:
                        Visit(child.ChildId, caster, Recipient.OwnedSummon, path); break;
                    default:
                        Reject(path, $"selector{child.TargetMode}/friend{child.Friendship}-enemy-or-unresolved-recipient"); break;
                }
            }

            foreach (var raw in fields[ClientSpellRootFieldEvidence.RootEffectIdsIndex].Split(';', StringSplitOptions.RemoveEmptyEntries))
                if (uint.TryParse(raw, out var id)) Visit(id, Recipient.Player, Recipient.Player, "friendly-root");
                else Reject("friendly-root", "invalid-current-root-ID");
            return new(diagnostics.Count == 0, paths.Distinct().ToArray(), diagnostics.Distinct().ToArray());
        }
    }
}
