using System.Buffers.Binary;
using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class FiveServiceLiveProtocolTests
{
    private sealed record PairedUtilityRootSelection(CurrentTargetedSkillDefinition Original,
        CurrentTargetedSkillDefinition Effective, object Evidence);

    private sealed partial class PairedUtilityRun
    {
        // Mirrors Map's public effective-definition ordering for root matching:
        // actual selected Expert swap, then compiled group effect replacement.
        // This read-only projection neither grants a registration nor claims to
        // be the authoritative live Map attribute/owner snapshot.
        private PairedUtilityRootSelection EffectiveRoots(Role owner, PlayerSkillDefinition skill)
        {
            var selected = selectedProfiles[owner.Character.Id];
            var currentEquipment = RootInventory(owner);
            var rebuilt = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new(resources))
                .Rebuild(selected, currentEquipment).Profile;
            var plan = rebuilt.AttributeBuildPlan ?? throw new InvalidDataException("Current complete source build plan absent.");
            var factory = plan.CreateFactory(checked((uint)owner.Character.Id));
            var attributes = factory.ReadSnapshot(DateTimeOffset.UtcNow);
            Require(attributes.CanCalculateCombat, "The complete retained profile/Road/Expert/equipment projection has a diagnostic gap.");
            var expert = new ClientWeaponExpertEffectCatalog(resources).Project(rebuilt,
                new PlayerAttributeFactory(checked((uint)owner.Character.Id), PlayerAttributeMacroFactory.QualifiedDefinitions));
            var actualNative = owner.partyLearned.Where(pair => pair.Value > 0).ToDictionary();
            var temporaryTail = !actualNative.ContainsKey(skill.SkillId);
            ushort? control = null;
            if (temporaryTail)
            {
                Require(mode == "book" && owner == caster && variables.BookVoid.Definition.GeneratedSkills.Contains(skill.SkillId)
                    && owner.CurrentBookNative is { Queue.Count: > 0 } state && state.Queue[^1] == skill.SkillId,
                    "Missing registration is not an exact current book-tail entitlement.");
                var controls = variables.BookVoid.Definition.ReleaseControls.Where(actualNative.ContainsKey).ToArray();
                Require(controls.Length == 1, "No unique actually registered release controller for this exact tail.");
                control = controls[0]; actualNative[skill.SkillId] = actualNative[control.Value];
            }
            var learning = skills.AssessLearning(skill.SkillId, new(rebuilt.Level, rebuilt.ClassMask, rebuilt.SecondaryClassMask, actualNative));
            Require(learning.MeetsKnownConditions, "Actual native registration/weapon/level conditions do not qualify the requested root definition.");
            var original = targeted.Get(skill.SkillId, actualNative[skill.SkillId], out var reason)
                ?? throw new InvalidDataException(reason);
            var effective = original;
            ushort? swapped = null;
            if (expert.SwappedSkills.TryGetValue(skill.SkillId, out var replacementSkill))
            {
                Require(owner.partyLearned.GetValueOrDefault(replacementSkill) > 0,
                    "Current Expert swap lacks its actual positive native replacement registration.");
                var replacement = targeted.GetTriggered(replacementSkill, original.FormulaKey, out reason)
                    ?? throw new InvalidDataException(reason);
                effective = replacement with { SkillId = original.SkillId, RegisteredFormulaSelection = original.RegisteredFormulaSelection };
                swapped = replacementSkill;
            }
            var channel = PlayerPassiveAttributeChannels.ReplacementId(effective.SharedCooldownKey);
            var rows = attributes.Channels.GetValueOrDefault(channel)?.Sources.ToArray() ?? [];
            uint? mapped = null;
            if (attributes.Skills.EffectReplacements.TryGetValue(effective.SharedCooldownKey, out var replacementEffect))
            {
                Require(rows.Length > 0 && rows.All(row => row.Definition.Id == channel && row.MacroKind == 2210
                    && row.Source.Kind is AttributeSourceKind.Passive or AttributeSourceKind.Equipment),
                    "The compiled replacement has no complete canonical permanent2210 source rows.");
                effective = effective with { EnchantId = replacementEffect, EffectIds = Array.AsReadOnly(new[] { replacementEffect }) };
                mapped = replacementEffect;
            }
            effective = effective with { MaximumRange = Math.Max(0, effective.MaximumRange
                + attributes.Modifiers.SpellModifier(11, effective.SpellGroup)) };
            // Native Buffs identify effect/source/stack, but do not carry the
            // runtime's applied command ledger. A live dynamic2210 modifier
            // cannot silently be replaced with this permanent-only projection.
            var live = owner.CaptureCasterNative().Buffs.Where(b => !b.AdvertisedExpired).ToArray();
            var dynamicReplacements = live.Where(b => effects.Programs.GetDefinition(b.Effect).Definition?.OrdinaryMacros
                .Any(m => m.Kind == 2210) == true).ToArray();
            Require(dynamicReplacements.Length == 0, "A live dynamic replacement needs its runtime command ledger; permanent-only root inference is unavailable.");
            Require(effective.EffectIds.Count > 0 && effective.EffectIds.All(id => effects.Programs.Get(id).Program is { Gaps.Count: 0 }),
                "The complete current effective root graph is unavailable.");
            var evidence = new
            {
                Kind = "canonical-effective-root-selection", owner.Character.Id, Requested = skill.SkillId,
                Profile = new { rebuilt.ClassMask, rebuilt.Level, rebuilt.AdventureRoadNodes, rebuilt.WeaponExpert.SelectedBranch },
                NativeRegisteredValue = actualNative[skill.SkillId], NativeReleaseController = control, TemporaryTail = temporaryTail,
                Learning = learning, OriginalRootIds = original.EffectIds, ExpertSwappedInput = swapped,
                CompiledGroup = effective.SharedCooldownKey, ReplacementChannel = channel, MappedRoot = mapped,
                EffectiveRootIds = effective.EffectIds, SourceRows = rows,
                CanonicalSourceDefinitions = rows.Select(row => row.EffectId).Distinct()
                    .Select(id => effects.Programs.GetDefinition(id).Definition).ToArray(),
                ExpertSwapSources = expert.Sources.Where(source => source.Contributions.Any(row => row.MacroKind == 2304)).ToArray(),
                LiveNativeBuffs = live, RebuildDiagnostics = attributes.Diagnostics,
                Boundary = "Root identity/shape matching only: current real profile, selected native branch, retained inventory and full common compiled permanent sources. Actual native values qualify known registration/weapon/level gates; they are client effective views, not a claim about authoritative base FormulaKey or isolated numbers. Unknown live dynamic replacement is rejected. Runtime still independently admits/executes the actual input; sourceKey is opaque."
            };
            observations.Add(new { Phase = phase, Selection = evidence });
            return new(original, effective, evidence);
        }

        private InventorySnapshot RootInventory(Role owner)
        {
            var retained = stock[owner.Character.Id]; var projected = retained.Items.ToDictionary(item => item.InstanceId);
            var updates = wire.Where(frame => frame.Observer == owner.Character.Id && frame.Opcode == InventoryPackets.SlotUpdateMessage)
                .Select(frame => (Frame: frame, Packet: Convert.FromHexString(frame.Hex)))
                .Where(value => value.Packet.Length >= 12
                    && (BinaryPrimitives.ReadUInt16LittleEndian(value.Packet.AsSpan(2)) == (ushort)InventoryContainerKind.Equipment
                        || BinaryPrimitives.ReadUInt16LittleEndian(value.Packet.AsSpan(2)) == (ushort)InventoryContainerKind.WeaponGem))
                .GroupBy(value => (Kind: BinaryPrimitives.ReadUInt16LittleEndian(value.Packet.AsSpan(2)),
                    Group: BinaryPrimitives.ReadUInt16LittleEndian(value.Packet.AsSpan(4)), Slot: BinaryPrimitives.ReadUInt16LittleEndian(value.Packet.AsSpan(6))))
                .Select(group => (group.Key, Value: group.MaxBy(value => value.Frame.At))).ToArray();
            var proof = new List<object>();
            foreach (var update in updates)
            {
                var address = new InventoryAddress(update.Key.Kind, update.Key.Group, update.Key.Slot);
                var container = retained.Containers.SingleOrDefault(c => (ushort)c.Kind == address.Kind && c.GroupId == address.Group)
                    ?? throw new InvalidDataException("Native equipment update names an uncaptured container.");
                var original = retained.Items.SingleOrDefault(item => item.ContainerId == container.Id && item.Slot == address.Slot)
                    ?? throw new InvalidDataException("Native equipment update names an uncaptured instance/slot; root inference stops.");
                var packet = update.Value.Packet; var definition = items.GetItem(original.TemplateId)
                    ?? throw new InvalidDataException("Current retained equipment definition absent.");
                Require(BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(8)) == original.TemplateId && packet.Length >= 14,
                    "Native equipment changed/removed instead of only wearing; no stale source projection is substituted.");
                var current = definition.WireUsesDurability
                    ? original with { Durability = BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(12)) } : original;
                Require(current.Durability <= original.Durability && update.Value.Frame.Hex == Convert.ToHexString(InventoryPackets.SlotUpdate(address, current, items.GetItem)),
                    "The complete native equipment update is not the retained instance's canonical wear-only state.");
                projected[original.InstanceId] = current;
                proof.Add(new { address.Kind, address.Group, address.Slot, original.InstanceId, original.TemplateId,
                    CapturedDurability = original.Durability, CurrentDurability = current.Durability, Native = update.Value.Frame });
            }
            observations.Add(new { Phase = phase, Kind = "root-selection-native-equipment-wear", owner.Character.Id, Updates = proof,
                Boundary = "Retained authoritative inventory plus full canonical native slot-update equality; only observed durability decline is applied for source activation. Changed equipment/unknown instance rejects the inference. This is not an online PG read or a Map-authoritative asset version claim." });
            return new(retained.Containers, retained.Items.Select(item => projected[item.InstanceId]).ToArray());
        }
    }
}
