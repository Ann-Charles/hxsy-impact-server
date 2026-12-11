using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Protocol;
using Microsoft.Data.Sqlite;

var workspace = Directory.GetCurrentDirectory();
if (args.SequenceEqual(new[] { "--personal-bank-feedback-repro" }))
{
    try { BankExpansionFeedbackTests.Run(personalOnly: true); return 0; }
    catch (Exception error) when (error is not OutOfMemoryException) { Console.Error.WriteLine(error); return 1; }
}
if (args.SequenceEqual(new[] { "--bank-expansion-repro" }))
{
    try { BankExpansionFeedbackTests.Run(); return 0; }
    catch (Exception error) when (error is not OutOfMemoryException) { Console.Error.WriteLine(error); return 1; }
}
if (args.SequenceEqual(new[] { "--bank-feedback-repro" }))
{
    try { await FiveServicePublicFoundationTests.BankPurePlanningRefusalBaseline(); AccountBankRepairTests.Run(); return 0; }
    catch (Exception error) when (error is not OutOfMemoryException) { Console.Error.WriteLine(error); return 1; }
}
if (args.SequenceEqual(new[] { "--account-bank-repair-repro" }))
{
    try { AccountBankRepairTests.Run(); return 0; }
    catch (Exception error) when (error is not OutOfMemoryException) { Console.Error.WriteLine(error); return 1; }
}
if (args.SequenceEqual(new[] { "--storage-map-repair-repro" }))
{
    try { await StorageMapRepairTests.Run(); return 0; }
    catch (Exception error) when (error is not OutOfMemoryException) { Console.Error.WriteLine(error); return 1; }
}
if (args.SequenceEqual(new[] { "--transport-recovery-repro" }))
{
    try { TransportRecoveryRepairTests.Run(); return 0; }
    catch (Exception error) when (error is not OutOfMemoryException) { Console.Error.WriteLine(error); return 1; }
}
if (args.SequenceEqual(new[] { "--current-gameplay-repairs-repro" }))
{
    try { CurrentGameplayRepairTests.Run(); return 0; }
    catch (Exception error) when (error is not OutOfMemoryException) { Console.Error.WriteLine(error); return 1; }
}
if (args.SequenceEqual(new[] { "--active-air-admission-repro" }))
{
    try { SharedScenePlayerTargetSkillTests.VerifyActiveAirSkillAdmission(); Console.WriteLine("PASS active air admission, glide, descent and landing"); return 0; }
    catch (Exception error) when (error is not OutOfMemoryException) { Console.Error.WriteLine(error); return 1; }
}

if (args.SequenceEqual(new[] { "--remaining-resonance-pure-mechanisms" }))
{
    try { FiveServiceLiveProtocolTests.RunRemainingResonancePureMechanisms(); return 0; }
    catch (Exception error) when (error is not OutOfMemoryException) { Console.Error.WriteLine(error); return 1; }
}
if (args.Length == 2 && args[0] == "--export-linked-self-effect-catalog")
{
    try { await FiveServiceLiveProtocolTests.ExportLinkedSelfEffectAcceptanceCatalog(args[1]); return 0; }
    catch (Exception error) when (error is not OutOfMemoryException) { Console.Error.WriteLine(error); return 1; }
}
if (args.Length == 4 && args[0] == "--prepare-retained-skill-tier-roster")
{
    try
    {
        if (!ushort.TryParse(args[3], out var minimum)) throw new ArgumentException("Explicit expert minimum required.");
        await FiveServiceLiveProtocolTests.PrepareRetainedSkillTierRoster(args[1], args[2], minimum);
        return 0;
    }
    catch (Exception error) when (error is not OutOfMemoryException) { Console.Error.WriteLine(error); return 1; }
}
if (args.SequenceEqual(new[] { "--remaining-book-queue-controller-repro" }))
{
    try { FiveServiceLiveProtocolTests.RemainingBookQueueControllerRepro(); return 0; }
    catch (Exception error) when (error is not OutOfMemoryException) { Console.Error.WriteLine(error); return 1; }
}
if (args.SequenceEqual(new[] { "--fixed-emitter-admission-lifetime" }))
{
    try { await FixedEmitterAdmissionLifetimeTests.Run(); return 0; }
    catch (Exception error) when (error is not OutOfMemoryException) { Console.Error.WriteLine(error); return 1; }
}
if (args.SequenceEqual(new[] { "--inherited-child-refresh-transfer" }))
{
    try { await InheritedChildRefreshTransferTests.Run(); return 0; }
    catch (Exception error) when (error is not OutOfMemoryException) { Console.Error.WriteLine(error); return 1; }
}
if (args.Length >= 1 && args[0] == "--pursuit-public-mechanisms")
{
    try
    {
        if (args.Length > 2 || args.Length == 2 && args[1] is not ("selection" or "trajectory" or "trace"))
            throw new ArgumentException("Choose exactly one public-mechanism group or omit it to run all three.");
        var group = args.Length == 2 ? args[1] : null;
        if (group is null or "selection") { await SceneSelectedTargetIdentityTests.Run(); Console.WriteLine("Public selection identity PASS"); }
        if (group is null or "trajectory") { await VictimFloatTrajectoryTests.Run(); Console.WriteLine("Public victim trajectory PASS"); }
        if (group is null or "trace") { await SharedSceneTraceSkillTests.Run(); Console.WriteLine("Public trace skill PASS"); }
        return 0;
    }
    catch (Exception error) when (error is not OutOfMemoryException) { Console.Error.WriteLine(error); return 1; }
}
if (args.SequenceEqual(new[] { "--keeping-end-boundaries" }))
{
    try { PlayerSkillKeepingEndBoundaryTests.Run(); PlayerSkillKeepingLifecycleTests.Run(); return 0; }
    catch (Exception error) when (error is not OutOfMemoryException) { Console.Error.WriteLine(error); return 1; }
}
if (args.SequenceEqual(new[] { "--retained-skill-acceptance-routing" }))
{
    try
    {
        var resources = new Impact.Server.Persistence.ClientData.ClientResourceCatalog(
            Impact.Server.Persistence.ClientData.ClientResourceIdentity.DatabasePath(workspace),
            Impact.Server.Persistence.ClientData.ClientResourceIdentity.GameSha256,
            Impact.Server.Persistence.ClientData.ClientResourceIdentity.PackageIndexSha256);
        RetainedSkillAcceptanceRoutingTests.Run(resources);
        return 0;
    }
    catch (Exception error) when (error is not OutOfMemoryException) { Console.Error.WriteLine(error); return 1; }
}
if (args.SequenceEqual(new[] { "--triggered-self-root-capability" }))
{
    try
    {
        var resources = new Impact.Server.Persistence.ClientData.ClientResourceCatalog(
            Impact.Server.Persistence.ClientData.ClientResourceIdentity.DatabasePath(workspace),
            Impact.Server.Persistence.ClientData.ClientResourceIdentity.GameSha256,
            Impact.Server.Persistence.ClientData.ClientResourceIdentity.PackageIndexSha256);
        TriggeredSelfRootCapabilityTests.Run(resources);
        return 0;
    }
    catch (Exception error) when (error is not OutOfMemoryException) { Console.Error.WriteLine(error); return 1; }
}
if (args.SequenceEqual(new[] { "--live-remaining-road-sweep" }))
{
    try { await FiveServiceLiveProtocolTests.RemainingRoadSweep(); return 0; }
    catch (Exception error) when (error is not OutOfMemoryException) { Console.Error.WriteLine(error); return 1; }
}
if (args.SequenceEqual(new[] { "--plan-remaining-profession-loadouts" }))
{
    try { await FiveServiceLiveProtocolTests.PlanRemainingProfessionLoadouts(); return 0; }
    catch (Exception error) when (error is not OutOfMemoryException) { Console.Error.WriteLine(error); return 1; }
}
if (args.SequenceEqual(new[] { "--prepare-remaining-profession-loadouts" }))
{
    try { await FiveServiceLiveProtocolTests.PrepareRemainingProfessionLoadouts(); return 0; }
    catch (Exception error) when (error is not OutOfMemoryException) { Console.Error.WriteLine(error); return 1; }
}
if (args.SequenceEqual(new[] { "--prepare-remaining-boss-supplies" }))
{
    try { await FiveServiceLiveProtocolTests.PrepareRemainingBossSupplies(); return 0; }
    catch (Exception error) when (error is not OutOfMemoryException) { Console.Error.WriteLine(error); return 1; }
}
if (args.SequenceEqual(new[] { "--live-remaining-boss-teams" }))
{
    try { await FiveServiceLiveProtocolTests.RemainingBossTeams(); return 0; }
    catch (Exception error) when (error is not OutOfMemoryException) { Console.Error.WriteLine(error); return 1; }
}
if (args.SequenceEqual(new[] { "--remaining-professions-sources" }))
{
    try { await FiveServiceLiveProtocolTests.InspectRemainingProfessionSources(); return 0; }
    catch (Exception error) when (error is not OutOfMemoryException) { Console.Error.WriteLine(error); return 1; }
}
if (args.SequenceEqual(new[] { "--prepare-remaining-profession-roster" }))
{
    try { await FiveServiceLiveProtocolTests.PrepareRemainingProfessionRoster(); return 0; }
    catch (Exception error) when (error is not OutOfMemoryException) { Console.Error.WriteLine(error); return 1; }
}
if (args.SequenceEqual(new[] { "--live-retained-expert-selection" }))
{
    try { await FiveServiceLiveProtocolTests.RetainedExpertSelection(); return 0; }
    catch (Exception error) when (error is not OutOfMemoryException) { Console.Error.WriteLine(error); return 1; }
}
if (args.SequenceEqual(new[] { "--live-retained-expert-experience" }))
{
    try { await FiveServiceLiveProtocolTests.RetainedExpertExperience(); return 0; }
    catch (Exception error) when (error is not OutOfMemoryException) { Console.Error.WriteLine(error); return 1; }
}
if (args.SequenceEqual(new[] { "--live-remaining-professions" }))
{
    try { await FiveServiceLiveProtocolTests.RemainingProfessionBatch(); return 0; }
    catch (Exception error) when (error is not OutOfMemoryException) { Console.Error.WriteLine(error); return 1; }
}
if (args.SequenceEqual(new[] { "--quest-scene-run-lifetime-proposal" }))
{
    try { await QuestSceneRunLifetimeTests.Verify(); return 0; }
    catch (Exception error) when (error is not OutOfMemoryException) { Console.Error.WriteLine(error); return 1; }
}
if (args.SequenceEqual(new[] { "--game-local-source-watermark-proposal" }))
{
    try { await MapRuntimeProductionRetirementTests.GameLocalSourceWatermarkProposal(); return 0; }
    catch (Exception error) when (error is not OutOfMemoryException) { Console.Error.WriteLine(error); return 1; }
}
if (args.SequenceEqual(new[] { "--native-gateway-refusal-proposal" }))
{
    try { await MapRuntimeProductionRetirementTests.NativeGatewayRefusalProposal(); return 0; }
    catch (Exception error) when (error is not OutOfMemoryException) { Console.Error.WriteLine(error); return 1; }
}
if (args.SequenceEqual(new[] { "--monster-initializing-victim-proposal" }))
{
    try { await SharedSceneMonsterSkillTests.InitializingVictimProposal(); return 0; }
    catch (Exception error) when (error is not OutOfMemoryException) { Console.Error.WriteLine(error); return 1; }
}
if (args.SequenceEqual(new[] { "--map-node-effects-proposal" }))
{
    try { await FiveServiceLiveProtocolTests.MapNodeEffectsProposal(); return 0; }
    catch (Exception error) when (error is not OutOfMemoryException) { Console.Error.WriteLine(error); return 1; }
}
if (args.SequenceEqual(new[] { "--player-revive-geometry-proposal" }))
{
    try { await FiveServiceLiveProtocolTests.PlayerReviveGeometryProposal(); return 0; }
    catch (Exception error) when (error is not OutOfMemoryException) { Console.Error.WriteLine(error); return 1; }
}
if (args.SequenceEqual(new[] { "--operating-snapshot-proposal" }))
{
    try { await OperatingSnapshotPublicationTests.Verify(); return 0; }
    catch (Exception error) when (error is not OutOfMemoryException) { Console.Error.WriteLine(error); return 1; }
}
if (args.SequenceEqual(new[] { "--scene-event-formula-repro" }))
{
    try { await FiveServiceLiveProtocolTests.SceneEventFormulaRepro(); return 0; }
    catch (Exception error) when (error is not OutOfMemoryException) { Console.Error.WriteLine(error); return 1; }
}
if (args.SequenceEqual(new[] { "--newbie-expired-owner-recovery-prepare" }))
{
    try { await FiveServiceLiveProtocolTests.PrepareNewbieExpiredOwnerRecovery(); return 0; }
    catch (Exception error) when (error is not OutOfMemoryException) { Console.Error.WriteLine(error); return 1; }
}
if (args.SequenceEqual(new[] { "--newbie-expired-owner-recovery" }))
{
    try { await FiveServiceLiveProtocolTests.NewbieExpiredOwnerRecovery(); return 0; }
    catch (Exception error) when (error is not OutOfMemoryException) { Console.Error.WriteLine(error); return 1; }
}
if (args.SequenceEqual(new[] { "--scene-client-trigger-proposal" }))
{
    try { await FiveServiceLiveProtocolTests.ClientTriggerProposal(); return 0; }
    catch (Exception error) when (error is not OutOfMemoryException) { Console.Error.WriteLine(error); return 1; }
}
if (args.SequenceEqual(new[] { "--ordinary-attribute-phase-repro" }))
{
    try { await FiveServiceLiveProtocolTests.OrdinaryAttributePhaseRepro(); return 0; }
    catch (Exception error) when (error is not OutOfMemoryException) { Console.Error.WriteLine(error); return 1; }
}
if (args.SequenceEqual(new[] { "--scene-gateway-boundary-proposal" }))
{
    try { await FiveServiceLiveProtocolTests.SceneGatewayBoundaryProposal(); return 0; }
    catch (Exception error) when (error is not OutOfMemoryException) { Console.Error.WriteLine(error); return 1; }
}
if (args.SequenceEqual(new[] { "--scene609-state-proposal" }))
{
    try { await FiveServiceLiveProtocolTests.Scene609Proposal(); return 0; }
    catch (Exception error) when (error is not OutOfMemoryException) { Console.Error.WriteLine(error); return 1; }
}
if (args.SequenceEqual(new[] { "--mount-equipment-owned-proposal" }))
{
    try { await FiveServiceLiveProtocolTests.MountEquipmentOwnedProposal(); return 0; }
    catch (Exception error) when (error is not OutOfMemoryException) { Console.Error.WriteLine(error); return 1; }
}
if (args.SequenceEqual(new[] { "--scene-actor-publication-proposal" }))
{
    try { await FiveServiceLiveProtocolTests.SceneActorPublicationProposal(); return 0; }
    catch (Exception error) when (error is not OutOfMemoryException) { Console.Error.WriteLine(error); return 1; }
}
if (args.SequenceEqual(new[] { "--weapon-infusion-owned-proposal" }))
{
    try { await FiveServiceLiveProtocolTests.WeaponInfusionOwnedProposal(); return 0; }
    catch (Exception error) when (error is not OutOfMemoryException) { Console.Error.WriteLine(error); return 1; }
}
if (args.SequenceEqual(new[] { "--service-startup-cancellation" }))
{
    try { await FiveServicePublicFoundationTests.HostStartupCancellation(); return 0; }
    catch (Exception error) when (error is not OutOfMemoryException) { Console.Error.WriteLine(error); return 1; }
}
if (args.SequenceEqual(new[] { "--newbie-quest-journey" }))
{
    try { await FiveServiceLiveProtocolTests.NewbieQuestJourney(); return 0; }
    catch (Exception error) when (error is not OutOfMemoryException) { Console.Error.WriteLine(error); return 1; }
}
if (args.SequenceEqual(new[] { "--newbie-benefit-persistence-repro" }))
{
    try { await NewbieBenefitPersistenceRegression.Run(); return 0; }
    catch (Exception error) when (error is not OutOfMemoryException) { Console.Error.WriteLine(error); return 1; }
}

if (args.SequenceEqual(new[] { "--live-buff-attribute-rewards" }))
{
    try { await FiveServiceLiveProtocolTests.BuffAttributeRewards(); return 0; }
    catch (Exception error) when (error is not OutOfMemoryException) { Console.Error.WriteLine(error); return 1; }
}
if (args.SequenceEqual(new[] { "--existing-character-quest" }))
{
    try { await FiveServiceLiveProtocolTests.ExistingCharacterQuest(); return 0; }
    catch (Exception error) when (error is not OutOfMemoryException) { Console.Error.WriteLine(error); return 1; }
}
if (args.SequenceEqual(new[] { "--live-paired-profession-utilities" }))
{
    try { await FiveServiceLiveProtocolTests.PairedProfessionUtilities(); return 0; }
    catch (Exception error) when (error is not OutOfMemoryException) { Console.Error.WriteLine(error); return 1; }
}
if (args.SequenceEqual(new[] { "--friendly-recovery-presentation-repro" }))
{
    try
    {
        await ZoneEffectDamageRuntimeTests.VerifyFriendlyRecoveryPublication();
        Console.WriteLine("PASS committed recovery recipient presentation, no replay and exact incarnation fences (memory/loopback only).");
        return 0;
    }
    catch (Exception error) when (error is not OutOfMemoryException) { Console.Error.WriteLine(error); return 1; }
}
if (args.SequenceEqual(new[] { "--live-shield-admission-health" }))
{
    try { await FiveServiceLiveProtocolTests.ShieldAdmissionHealth(); return 0; }
    catch (Exception error) when (error is not OutOfMemoryException) { Console.Error.WriteLine(error); return 1; }
}
if (args.SequenceEqual(new[] { "--live-shield-threat-formation" }))
{
    try { await FiveServiceLiveProtocolTests.ShieldThreatFormation(); return 0; }
    catch (Exception error) when (error is not OutOfMemoryException) { Console.Error.WriteLine(error); return 1; }
}
if (args.SequenceEqual(new[] { "--live-shield-reflection" }))
{
    try { await FiveServiceLiveProtocolTests.ShieldReflection(); return 0; }
    catch (Exception error) when (error is not OutOfMemoryException) { Console.Error.WriteLine(error); return 1; }
}
if (args.SequenceEqual(new[] { "--live-holy-charge" }))
{
    try { await FiveServiceLiveProtocolTests.HolySwordCharge(); return 0; }
    catch (Exception error) when (error is not OutOfMemoryException) { Console.Error.WriteLine(error); return 1; }
}
if (args.SequenceEqual(new[] { "--live-granted-formations" }))
{
    try { await FiveServiceLiveProtocolTests.GrantedFormations(); return 0; }
    catch (Exception error) when (error is not OutOfMemoryException) { Console.Error.WriteLine(error); return 1; }
}
if (args.SequenceEqual(new[] { "--retained-recovery-whisper" }))
{
    try { await FiveServiceLiveProtocolTests.RecoveryWhisper(); return 0; }
    catch (Exception error) when (error is not OutOfMemoryException) { Console.Error.WriteLine(error); return 1; }
}
if (args.FirstOrDefault() == "--retained-character-inspect")
{
    if (args.Length != 2 || string.IsNullOrWhiteSpace(args[1]))
    { Console.Error.WriteLine("Usage: --retained-character-inspect <current-profession>"); return 2; }
    try { return await FiveServiceLiveProtocolTests.RetainedCharacterInspect(args[1]); }
    catch (Exception error) when (error is not OutOfMemoryException) { Console.Error.WriteLine(error); return 1; }
}
if (args.FirstOrDefault() == "--retained-character-map-move")
{
    if (args.Length != 4 || string.IsNullOrWhiteSpace(args[1]) || !ushort.TryParse(args[2], out var retainedMoveMap) || retainedMoveMap == 0)
    { Console.Error.WriteLine("Usage: --retained-character-map-move <current-profession> <canonical-map> <work-evidence-folder>"); return 2; }
    try { await FiveServiceLiveProtocolTests.RetainedCharacterMapMove(args[1], retainedMoveMap, args[3]); return 0; }
    catch (Exception error) when (error is not OutOfMemoryException) { Console.Error.WriteLine(error); return 1; }
}
if (args.FirstOrDefault() == "--retained-release-audit")
{
    if (args.Length is not (3 or 4) || !long.TryParse(args[1], System.Globalization.NumberStyles.None,
            System.Globalization.CultureInfo.InvariantCulture, out var retainedAuditCharacter) || retainedAuditCharacter <= 0
        || !long.TryParse(args[2], System.Globalization.NumberStyles.None,
            System.Globalization.CultureInfo.InvariantCulture, out var retainedAuditEpoch) || retainedAuditEpoch <= 0)
    { Console.Error.WriteLine("Usage: --retained-release-audit <retained-character-id> <exact-admitted-owner-epoch> [current-profession]"); return 2; }
    try { return await FiveServiceLiveProtocolTests.RetainedReleaseAudit(retainedAuditCharacter, retainedAuditEpoch,
        args.Length == 4 ? args[3] : null); }
    catch (Exception error) when (error is not OutOfMemoryException) { Console.Error.WriteLine(error); return 1; }
}
if (args.FirstOrDefault() is "--prepare-retained-expired-owner-recovery" or "--retained-expired-owner-recovery")
{
    var prepareRetainedRecovery = args[0] == "--prepare-retained-expired-owner-recovery";
    if (args.Length != (prepareRetainedRecovery ? 5 : 3) || !long.TryParse(args[1], System.Globalization.NumberStyles.None,
            System.Globalization.CultureInfo.InvariantCulture, out var retainedRecoveryCharacter) || retainedRecoveryCharacter <= 0
        || !long.TryParse(args[2], System.Globalization.NumberStyles.None,
            System.Globalization.CultureInfo.InvariantCulture, out var retainedRecoveryEpoch) || retainedRecoveryEpoch <= 0)
    { Console.Error.WriteLine("Usage: --prepare-retained-expired-owner-recovery <character> <old-epoch> <actual-dev-stop-intent> <original-map-failure> OR --retained-expired-owner-recovery <character> <old-epoch>"); return 2; }
    try
    {
        if (prepareRetainedRecovery) await FiveServiceLiveProtocolTests.PrepareRetainedExpiredOwnerRecovery(
            retainedRecoveryCharacter, retainedRecoveryEpoch, args[3], args[4]);
        else await FiveServiceLiveProtocolTests.RetainedExpiredOwnerRecovery(retainedRecoveryCharacter, retainedRecoveryEpoch);
        return 0;
    }
    catch (Exception error) when (error is not OutOfMemoryException) { Console.Error.WriteLine(error); return 1; }
}
if (args.SequenceEqual(new[] { "--retained-skill-level-projection" }))
{
    try { await FiveServiceLiveProtocolTests.RetainedSkillLevelProjection(); return 0; }
    catch (Exception error) when (error is not OutOfMemoryException) { Console.Error.WriteLine(error); return 1; }
}
if (args.SequenceEqual(new[] { "--live-book-orbit-pull" }))
{
    try { await FiveServiceLiveProtocolTests.BookOrbitPull(); return 0; }
    catch (Exception error) when (error is not OutOfMemoryException) { Console.Error.WriteLine(error); return 1; }
}
if (args.SequenceEqual(new[] { "--live-shield-line" }))
{
    try { await FiveServiceLiveProtocolTests.ShieldLinearBlock(); return 0; }
    catch (Exception error) when (error is not OutOfMemoryException) { Console.Error.WriteLine(error); return 1; }
}
if (args.SequenceEqual(new[] { "--live-lance-kill-event" }))
{
    try { await FiveServiceLiveProtocolTests.LanceKillEvent(); return 0; }
    catch (Exception error) when (error is not OutOfMemoryException) { Console.Error.WriteLine(error); return 1; }
}
if (args.SequenceEqual(new[] { "--live-shield-transfer" }))
{
    try { await FiveServiceLiveProtocolTests.ShieldDamageTransfer(); return 0; }
    catch (Exception error) when (error is not OutOfMemoryException) { Console.Error.WriteLine(error); return 1; }
}
if (args.SequenceEqual(new[] { "--live-two-boss-teams" }))
{
    try { await FiveServiceLiveProtocolTests.TwoBossTeams(); return 0; }
    catch (Exception error) when (error is not OutOfMemoryException) { Console.Error.WriteLine(error); return 1; }
}
if (args.SequenceEqual(new[] { "--live-eidolon-combat" }))
{
    try { await FiveServiceLiveProtocolTests.EidolonCombat(); return 0; }
    catch (Exception error) when (error is not OutOfMemoryException) { Console.Error.WriteLine(error); return 1; }
}
if (args.SequenceEqual(new[] { "--live-eidolon-growth" }))
{
    try { await FiveServiceLiveProtocolTests.EidolonGrowth(); return 0; }
    catch (Exception error) when (error is not OutOfMemoryException) { Console.Error.WriteLine(error); return 1; }
}
if (args.SequenceEqual(new[] { "--live-eidolon-zero-direction" }))
{
    try { await FiveServiceLiveProtocolTests.LiveEidolonZeroDirection(); return 0; }
    catch (Exception error) when (error is not OutOfMemoryException) { Console.Error.WriteLine(error); return 1; }
}
if (args.SequenceEqual(new[] { "--live-movement-preparation-cancellation" }))
{
    try { await FiveServiceLiveProtocolTests.LiveMovementPreparationCancellation(); return 0; }
    catch (Exception error) when (error is not OutOfMemoryException) { Console.Error.WriteLine(error); return 1; }
}
if (args.SequenceEqual(new[] { "--prepare-ten-profession-loadouts" }))
{
    try { await FiveServiceLiveProtocolTests.PrepareTenProfessionLoadouts(); return 0; }
    catch (Exception error) when (error is not OutOfMemoryException) { Console.Error.WriteLine(error); return 1; }
}
if (args.SequenceEqual(new[] { "--plan-ten-profession-boss-loadouts" }))
{
    try { await FiveServiceLiveProtocolTests.PlanTenProfessionBossLoadouts(); return 0; }
    catch (Exception error) when (error is not OutOfMemoryException) { Console.Error.WriteLine(error); return 1; }
}
if (args.SequenceEqual(new[] { "--live-six-profession-batch" }))
{
    try { await FiveServiceLiveProtocolTests.SixProfessionBatch(); return 0; }
    catch (Exception error) when (error is not OutOfMemoryException) { Console.Error.WriteLine(error); return 1; }
}
if (args.SequenceEqual(new[] { "--live-shield-charge" }))
{
    try { await FiveServiceLiveProtocolTests.ShieldChargeAndFollowup(); return 0; }
    catch (Exception error) when (error is not OutOfMemoryException) { Console.Error.WriteLine(error); return 1; }
}
if (args.SequenceEqual(new[] { "--prepare-ten-profession-roster" }))
{
    try { await FiveServiceLiveProtocolTests.PrepareTenProfessionRoster(); return 0; }
    catch (Exception error) when (error is not OutOfMemoryException) { Console.Error.WriteLine(error); return 1; }
}
if (args.SequenceEqual(new[] { "--scythe-party-shield-repro" }))
{
    AxeScytheMechanismTests.ScythePartyShieldRepro(new Impact.Server.Persistence.ClientData.ClientResourceCatalog(
        Impact.Server.Persistence.ClientData.ClientResourceIdentity.DatabasePath(workspace),
        Impact.Server.Persistence.ClientData.ClientResourceIdentity.GameSha256,
        Impact.Server.Persistence.ClientData.ClientResourceIdentity.PackageIndexSha256));
    return 0;
}
if (args.SequenceEqual(new[] { "--ordered-skill-reservation-repro" }))
{
    OrderedSkillReservationReproTests.Run(new Impact.Server.Persistence.ClientData.ClientResourceCatalog(
        Impact.Server.Persistence.ClientData.ClientResourceIdentity.DatabasePath(workspace),
        Impact.Server.Persistence.ClientData.ClientResourceIdentity.GameSha256,
        Impact.Server.Persistence.ClientData.ClientResourceIdentity.PackageIndexSha256));
    return 0;
}
if (args.SequenceEqual(new[] { "--map-natural-completion-repro" }))
{
    MapNaturalCompletionQualificationTests.Run();
    return 0;
}
if (args.SequenceEqual(new[] { "--archive-cold-receipt-retirement-repro" }))
{
    await FiveServicePublicFoundationTests.ArchiveColdReceiptsPg();
    return 0;
}
if (args.SequenceEqual(new[] { "--self-spell-event-rider-repro" }))
{
    SelfSpellHitEventRiderTests.Run(new Impact.Server.Persistence.ClientData.ClientResourceCatalog(
        Impact.Server.Persistence.ClientData.ClientResourceIdentity.DatabasePath(workspace),
        Impact.Server.Persistence.ClientData.ClientResourceIdentity.GameSha256,
        Impact.Server.Persistence.ClientData.ClientResourceIdentity.PackageIndexSha256));
    return 0;
}
if (args.SequenceEqual(new[] { "--fixture-owner-safety-repro" }))
{
    await DevelopmentFixtureOwnerSafetyTests.Run();
    return 0;
}
if (args.SequenceEqual(new[] { "--native-cooldown-observer-repro" }))
{
    await FiveServiceLiveProtocolTests.NativeCooldownObserverRepro();
    return 0;
}
if (args.SequenceEqual(new[] { "--monster-siphon-actual-hit-repro" }))
{
    try { await SharedSceneMonsterSiphonTests.Run(); return 0; }
    catch (Exception error) when (error is not OutOfMemoryException) { Console.Error.WriteLine(error); return 1; }
}
if (args.SequenceEqual(new[] { "--biology-effect-source-ownership-repro" }))
{
    try { await BiologyEffectSourceOwnershipTests.Run(); return 0; }
    catch (Exception error) when (error is not OutOfMemoryException) { Console.Error.WriteLine(error); return 1; }
}
if (args.SequenceEqual(new[] { "--combat-buff-immediate-health-presentation-repro" }))
{
    try { await CombatBuffImmediateHealthPresentationTests.Run(); return 0; }
    catch (Exception error) when (error is not OutOfMemoryException) { Console.Error.WriteLine(error); return 1; }
}
if (args.SequenceEqual(new[] { "--boss-native-area-observer-repro" }))
{
    FiveServiceLiveProtocolTests.BossAreaObserverRepro();
    return 0;
}
if (args.SequenceEqual(new[] { "--dual-blade-butterfly-repro" }))
{
    DualBladeButterflyReproTests.Run(new Impact.Server.Persistence.ClientData.ClientResourceCatalog(
        Impact.Server.Persistence.ClientData.ClientResourceIdentity.DatabasePath(workspace),
        Impact.Server.Persistence.ClientData.ClientResourceIdentity.GameSha256,
        Impact.Server.Persistence.ClientData.ClientResourceIdentity.PackageIndexSha256));
    return 0;
}
if (args.SequenceEqual(new[] { "--whip-native-miss-observer-repro" }))
{
    WhipNativeMissObserverTests.Run();
    return 0;
}
if (args.SequenceEqual(new[] { "--scythe-summon-order-repro" }))
{
    await ScytheSummonOrderTests.Run();
    return 0;
}
if (args.SequenceEqual(new[] { "--live-scythe-summon-order" }))
{
    await FiveServiceLiveProtocolTests.ScytheSummonOrder();
    return 0;
}
if (args.SequenceEqual(new[] { "--scythe-primary-damage-repro" }))
{
    await ScythePrimaryDamageReproTests.Run();
    return 0;
}
if (args.SequenceEqual(new[] { "--axe-scythe-mechanism-repro" }))
{
    AxeScytheMechanismTests.Run(new Impact.Server.Persistence.ClientData.ClientResourceCatalog(
        Impact.Server.Persistence.ClientData.ClientResourceIdentity.DatabasePath(workspace),
        Impact.Server.Persistence.ClientData.ClientResourceIdentity.GameSha256,
        Impact.Server.Persistence.ClientData.ClientResourceIdentity.PackageIndexSha256));
    return 0;
}
if (args.SequenceEqual(new[] { "--dual-blade-mechanism-repro" }))
{
    await DualBladePublicChainTests.Run();
    return 0;
}
if (args.SequenceEqual(new[] { "--live-four-profession-party" }))
{
    await FiveServiceLiveProtocolTests.FourProfessionParty();
    return 0;
}
if (args.SequenceEqual(new[] { "--whip-mechanism-repro" }))
{
    WhipMechanismRepairTests.Run();
    return 0;
}
if (args.Length == 1 && args[0].StartsWith("--inspect-scythe-run=", StringComparison.Ordinal))
{
    await DevelopmentDatabaseTestFixture.InspectRecordedRunAsync(args[0][(args[0].IndexOf('=') + 1)..], 9, cleanupReleased: true,
        accountLabels: Enumerable.Range(52501, 9).Select(id => "native" + id).ToArray());
    return 0;
}
if (args.SequenceEqual(new[] { "--live-dual-blade-dummy" }))
{
    await FiveServiceLiveProtocolTests.DualBladeWireProbe();
    return 0;
}
if (args.SequenceEqual(new[] { "--triggered-skill-result-repro" }))
{
    await EffectDamagePacketsTests.Run();
    return 0;
}
if (args.SequenceEqual(new[] { "--live-whip-mark-link" }))
{
    await FiveServiceLiveProtocolTests.WhipPersistentMarkLink();
    return 0;
}
if (args.SequenceEqual(new[] { "--live-whip-dummy" }))
{
    await FiveServiceLiveProtocolTests.WhipDummy();
    return 0;
}
if (args.SequenceEqual(new[] { "--live-scythe-dummy" }))
{
    await FiveServiceLiveProtocolTests.ScytheDummy();
    return 0;
}
if (args.SequenceEqual(new[] { "--live-axe-dummy" }))
{
    await FiveServiceLiveProtocolTests.AxeDummy();
    return 0;
}
if (args.SequenceEqual(new[] { "--live-starball-dummy" }))
{
    await FiveServiceLiveProtocolTests.StarballDummy();
    return 0;
}
if (args.Length == 2 && int.TryParse(args[1], out var observedCount)
    && (args[0].StartsWith("--inspect-live-run=", StringComparison.Ordinal)
        || args[0].StartsWith("--cleanup-released-live-run=", StringComparison.Ordinal)))
{
    var cleanupReleased = args[0].StartsWith("--cleanup-released-live-run=", StringComparison.Ordinal);
    await DevelopmentDatabaseTestFixture.InspectRecordedRunAsync(args[0][(args[0].IndexOf('=') + 1)..], observedCount, cleanupReleased);
    return 0;
}
if (args.Length == 2 && args[0].StartsWith("--cleanup-live-run=", StringComparison.Ordinal)
    && int.TryParse(args[1], out var cleanupCount))
{
    await DevelopmentDatabaseTestFixture.CleanupRecordedRunAsync(args[0][19..], cleanupCount);
    return 0;
}
if (args.SequenceEqual(new[] { "--cleanup-shop-marker" }))
{
    var cleaned = await DevelopmentDatabaseTestFixture.CleanupEquipmentShopMarkerAsync();
    Console.WriteLine($"Development fixture marker cleanup: characters={cleaned}; only FutureEquipmentShopField=73.");
    return 0;
}
var temporary = Path.Combine(workspace, "work", "tmp", "tests", Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(temporary);
var tests = new (string Name, Func<Task> Run)[]
{
    ("Quest transport exact Map capture and actual participant preparation reproduction", MapRuntimeProductionRetirementTests.QuestTransferPreparation),
    ("Shared window inner operation ownership and loading envelope rejection", SharedWindowCommandRoutingTests.Run),
    ("Map loading native business deferred FIFO and retirement isolation", MapRuntimeProductionRetirementTests.LoadingBusinessDeferral),
    ("Dungeon normal combat to quest reward reproduction", () => { QuestDungeonNaturalChainTests.Run(); return Task.CompletedTask; }),
    ("Dungeon public event fault reproduction", () => { QuestDungeonEventTests.Run(); return Task.CompletedTask; }),
    ("Mission transfer destination generator lifecycle reproduction", QuestMissionTransferTests.Run),
    ("Weapon expert native replacement, scalar panel and skill group withdrawal reproduction", WeaponExpertPresentationTests.Run),
    ("Weapon jade quest reward unlock, native ownership and family attribute lifecycle reproduction", WeaponGemBusinessTests.Run),
    ("Weapon jade async PG ownership and feature reload reproduction", WeaponGemBusinessTests.PgReload),
    ("Weapon gem native six-axis panel contribution reproduction", WeaponGemPanelTests.Run),
    ("Adventure road effective skill levels and committed publication reproduction", AdventureRoadSkillLevelTests.Run),
    ("Adventure road modern allocation, reset and source publication reproduction", GameAdventureRoadBusinessTests.Run),
    ("Quest NPC report target acceptance and trace visibility reproduction", QuestNpcReportTraceTests.Run),
    ("Quest NPC automatic rich dialogue and shared item transfer reproduction", QuestNpcAutoDialogueTests.Run),
    ("Quest abandon native operation lifecycle and PG reload reproduction", QuestAbandonTests.Run),
    ("Map collection natural source qualification and task inventory reproduction", MapGatheringNaturalTests.Run),
    ("Natural inventory PMS and item-bound QuestTraceWnd publication regression", QuestNaturalInventoryTests.Run),
    ("Live five-service natural inventory quest wire reproduction", FiveServiceLiveProtocolTests.QuestInventoryReproduction),
    ("Quest tracking native preferences PG reload and quick tool frame ordering", QuestTrackingChainTests.Run),
    ("Target tool native preparation and exact completion lifecycle", TargetToolCastLifecycleTests.Run),
    ("Quest completion cleanup list, bounded inventory and selected PG repair", QuestCompletionItemCleanupTests.Run),
    ("GM quest retest dependency closure, offline fence and durable replay", GmQuestRetestTests.Run),
    ("Quest reentry Archive history, native initialization and successor eligibility", QuestReentryInitializationTests.Run),
    ("Quest reward prototype owner binding and native pickup publication regression", QuestRewardOwnerRegressionTests.Run),
    ("Game early Zone refusal exact receipts and active lease preservation", FiveServicePublicFoundationTests.EarlyEntryRejection),
    ("Entry failure terminal cleanup, native selection return and repeated owner reuse reproduction", EntryFailureCleanupTests.CertainFailureAndReentry),
    ("Map entry reservation refusal, late actor fence and new owner retry reproduction", EntryFailureCleanupTests.MapReservationNegative),
    ("Modern mall World claim dispatch and exact selection lease reproduction", FiveServicePublicFoundationTests.ModernMallClaimIngress),
    ("Mall claim Archive PG owner capability and rollback reproduction", FiveServicePublicFoundationTests.MallClaimArchivePgFence),
    ("Strict rejection preserves exact retirement baseline and unknown guards", FiveServicePublicFoundationTests.StrictRejectionRetirementBaseline),
    ("Map skill reserved qualification, exact participant waits and unchanged guards", SharedScenePlayerTargetSkillTests.VerifyReservedQualification),
    ("PG scheduled connection open pre-operation retry and role fairness", PostgresScheduledOpenIsolationTests.PreOperationRetryAndFairness),
    ("Map runtime full source retirement with real admission and independent ticks", MapRuntimeProductionRetirementTests.FullSourceRetirement),
    ("Scheduled scene frame ownership, phase clock, deadlines and retirement", SharedSceneMonsterSkillTests.ScheduledFrames),
    ("Effect executor owner-scoped publication, staged lazy attributes and exact registration", CombatEffectExecutorScopeTests.Run),
    ("Targeted skill terminal cancellation, native clear and role isolation", SharedScenePlayerTargetSkillTests.VerifyTerminalCancellation),
    ("Bounded keeping ordered impact, terminal clear and second cast cooldown", () => { PlayerSkillKeepingLifecycleTests.Run(); return Task.CompletedTask; }),
    ("Keeping Motion End tail, native completion and cancellation boundaries", () => { PlayerSkillKeepingEndBoundaryTests.Run(); return Task.CompletedTask; }),
    ("Scheduled biology retirement clears exact effect owners in the same frame", SceneBiologyEffectRetirementTests.Run),
    ("Death Buff cleanup End children use the current scene frame", SceneDeathBuffCleanupTests.Run),
    ("Map NPC narrow source qualification and published visibility", MapRuntimeProductionRetirementTests.NpcQualification),
    ("Map committed recovery publication and HP baseline", MapRuntimeProductionRetirementTests.RecoveryPublication),
    ("Map immutable event journals and fresh publication before-images", MapRuntimeProductionRetirementTests.PresentationSnapshots),
    ("Five-service live PG native full-queue retirement cross-map disconnect and role isolation", FiveServiceLiveProtocolTests.Run),
    ("Five-service live native mixed combat movement assets and persistence isolation", FiveServiceLiveProtocolTests.RunMixedCombat),
    ("Monster reward committed Map death versus client notification readiness", MonsterRewardDeathReadinessTests.Run),
    ("Natural reward fixed experience publication and level skill transitions", GameRewardProgressPublicationTests.Run),
    ("Mixed native death reward publication conservation and EOF barrier", FiveServiceLiveProtocolTests.MixedRewardLedgerFoundation),
    ("Game permanent attribute baseline cold JSON reentry and metadata reuse", GamePermanentAttributeBaselineTests.ColdReentryRuntimeMetadata),
    ("Five-service shop canonical quote and native initial currency baseline", FiveServiceLiveProtocolTests.ShopQuoteAndInitialBalance),
    ("Five-service public PG actual Archive cold load and full source snapshot", FiveServicePublicFoundationTests.ArchiveColdLoadPg),
    ("Five-service public PG exact cold receipt replay and confirmation", FiveServicePublicFoundationTests.ArchiveColdReceiptsPg),
    ("Five-service public retained completion deadlines and worker isolation", FiveServicePublicFoundationTests.RetainedCompletionQueue),
    ("Archive client per-request deadline isolation and canonical read-only sets", ArchiveClientDeadlineIsolationTests.SharedChannelAndCanonicalSets),
    ("Map gateway presentation loss preserves accepted input and retirement", MapGatewayPresentationRetirementTests.AcceptedInputAfterPresentationLoss),
    ("Map canonical reward qualification and entry isolation", MapRewardQualificationTests.CanonicalMapEntryAndDeathIsolation),
    ("Scene event capacity compact full retirement fixed receipts and ACK", SceneEventCapacityRegressionTests.PureStateAndAck),
    ("Scene event capacity memory common completion persistence and role isolation", SceneEventCapacityRegressionTests.MemoryCapacityAndIsolation),
    ("Scene event capacity canonical graph window and first progress", SceneEventCapacityRegressionTests.CanonicalWindowAndProgress),
    ("Scene event capacity PG full source rollback replay and cold recovery", SceneEventCapacityRegressionTests.PostgresRoundTrip),
    ("Five-service public common capacity completion and participant atomicity", FiveServicePublicFoundationTests.CommonCapacity),
    ("Five-service public transport output prefixes and fair reserve", FiveServicePublicFoundationTests.OutboxPrefixes),
    ("Five-service public authenticated RPC saturation and disconnect replay", FiveServicePublicFoundationTests.RpcCapacityAndDisconnect),
    ("Five-service public host lifecycle shutdown and delayed completion", FiveServicePublicFoundationTests.HostLifecycleAtomicity),
    ("Map scene event production credit death and prefix lifecycle", MapSceneEventProductionCreditTests.CreditAndDeathLifecycle),
    ("Map scene event production periodic backpressure and role isolation", MapSceneEventProductionCreditTests.PeriodicBackpressureAndRoleIsolation),
    ("Map scene event production retirement and cross-lease allowance", MapSceneEventProductionCreditTests.RetirementAndLeaseAllowance),
    ("Character command scheduler FIFO, coroutine authority, fairness and shutdown foundation", CharacterCommandSchedulerFoundationTests.Run),
    ("Scene memory commit exact authority, atomic receipts and health rebase foundation", SceneMemoryCommitFoundationTests.Run),
    ("Connection input/output FIFO, RC4, bounded admission and physical drain foundation", ConnectionPipelineTests.Run),
    ("Quest card native close ordering and memory acceptance regression PG", QuestCardCloseRegressionTests.Run),
    ("Current trophies, dual slots, permanent and event graph isolation, stack and cooldown inputs", TrophyEquipmentTests.Run),
    ("Mall lifetime weekly monthly quota calendar and validation", MallPurchaseLimitCalendarTests.Run),
    ("Quest batched transaction queries, coherent receipts, rollback and replay SQLite", QuestQueryBatchTests.Sqlite),
    ("Quest target tool shared transaction receipt publication and TCP replay", QuestQueryBatchTests.ToolPublication),
    ("Quest batched transaction queries, coherent receipts, rollback and replay PG", () => PostgresRuntimeMigrationTests.WithEmptyTarget(QuestQueryBatchTests.Verify)),
    ("Character core SQLite migration preserves widths, collections, nulls and rejects malformed legacy state atomically", CharacterProfilePersistenceTests.SqliteMigration),
    ("PG character core explicit legacy upgrade, rollback, normalized stores and asset owner fencing", () => PostgresRuntimeMigrationTests.WithEmptyTarget(CharacterProfilePersistenceTests.PostgresStores)),
    ("PG current typed profile semantics compared with legacy SQLite normalization", CharacterProfileMigrationRoundtripTests.Run),
    ("Quest live projection item treasure level equipment Buff and late revision isolation", QuestMemoryProjectionTests.Pure),
    ("Quest live Ready atomic delivery revalidation insufficient items rollback and replay", QuestMemoryProjectionTests.AtomicTurnIn),
    ("PG quest live goals before save, late receipt isolation and strict collection delivery", () => PostgresRuntimeMigrationTests.WithEmptyTarget(QuestMemoryProjectionTests.Pg)),
    ("Death reward PG row lock preserves real TCP skill casting and ordered inventory mutations", () => PostgresRuntimeMigrationTests.WithEmptyTarget(DeathRewardCombatSessionTests.Verify)),
    ("Death reward memory admission, growth HP isolation and legacy replay SQLite", DeathRewardDispatcherTests.Sqlite),
    ("Death reward memory admission, growth HP isolation and legacy replay PG", DeathRewardDispatcherTests.Postgres),
    ("Death reward constant database round trips, sequential growth, replay and rollback SQLite", DeathRewardRoundTripTests.Sqlite),
    ("Death reward constant database round trips, sequential growth, replay and rollback PG", () => PostgresRuntimeMigrationTests.WithEmptyTarget(DeathRewardRoundTripTests.Verify)),
    ("Scene event post-commit notifications, rollback, isolation and recovery SQLite", SceneEventNotificationTests.Sqlite),
    ("Self event item committed roots, delayed dispatch, casting and reconnect", SelfEventItemSessionTests.EventDispatch),
    ("Scene event post-commit notifications, rollback, isolation and read-only arrival PG", () => PostgresRuntimeMigrationTests.WithEmptyTarget(SceneEventNotificationTests.Verify)),
    ("Quest scene event cold recovery, idle and delayed database silence PG", () => PostgresRuntimeMigrationTests.WithEmptyTarget(QuestSceneEventTests.Verify)),
    ("Ground projection shared load, memory expiry, rollback and lease retirement", LoginGroundOptimizationTests.ProjectionIsolation),
    ("Ground pickup and expiry reservations retain pending removals and isolate owners", LoginGroundOptimizationTests.PickupExpirationClaims),
    ("Maintenance responsibility failure isolation and retry deadlines", SessionMaintenanceScheduleTests.ResponsibilityIsolation),
    ("Login atomic initialization and committed scene ground projection SQLite", LoginGroundOptimizationTests.Sqlite),
    ("Login atomic initialization and committed scene ground projection PG", () => PostgresRuntimeMigrationTests.WithEmptyTarget(LoginGroundOptimizationTests.Verify)),
    ("High-frequency permanent attributes, bounded death rewards, rollback and ground maintenance SQLite", HighFrequencyPersistenceTests.Sqlite),
    ("High-frequency permanent attributes, bounded death rewards, rollback and ground maintenance PG", () => PostgresRuntimeMigrationTests.WithEmptyTarget(HighFrequencyPersistenceTests.Verify)),
    ("PG current development stores, authentication, profiles, Buffs and mall concurrency", PostgresRuntimeMigrationTests.MigrationAndStores),
    ("PG encrypted login, character selection, World-Zone inventory, mall and reconnect", () => PostgresRuntimeMigrationTests.WithEmptyTarget(target => TestLogin(mallEnabled: true, databaseTarget: target))),
    ("PG encrypted item recovery, Buff, cooldown, inventory and reconnect", () => PostgresRuntimeMigrationTests.WithEmptyTarget(target => TestLogin(itemUseEnabled: true, databaseTarget: target))),
    ("PG encrypted initial skill registration and saved equipment initialization", () => PostgresRuntimeMigrationTests.WithEmptyTarget(target => TestLogin(skillsEnabled: true, databaseTarget: target))),
    ("PG foundation configuration, failure classification and shared asset algorithms", PostgresFoundationTests.Pure),
    ("PG asset concurrency, atomic rollback, receipts, read isolation and bounded pooling", PostgresFoundationTests.Integration),
    ("PG foreground minimum, background shared borrowing, lease isolation and pool drain", PostgresPoolBorrowingTests.RunAsync),
    ("Holy Sword ordinary targeted skill families, native actions, repeated damage and one wear", PlayerTargetSkillSessionTests.VerifyHolySwordTargetedSkills),
    ("Holy Sword burst graph, meter consumption and master cooldown ownership", PlayerTargetSkillSessionTests.VerifyHolySwordBurstSkills),
    ("Holy Sword advanced normal skills", PlayerTargetSkillSessionTests.VerifyHolySwordAdvancedSkills),
    ("Holy Sword advanced burst skills and periodic aura", PlayerTargetSkillSessionTests.VerifyHolySwordAdvancedBurstSkills),
    ("Holy Sword resource ticks, native publication, death and reconnect", PlayerTargetSkillSessionTests.VerifyHolySwordResourceLifecycle),
    ("Player skill native preparation phases, delayed action, cancellation and lease isolation", SharedScenePlayerTargetSkillTests.VerifyPreparationLifecycle),
    ("Player cast movement phase, wall clipping, preparation, miss and resource rejection", SharedScenePlayerTargetSkillTests.VerifyPlayerSkillMovement),
    ("Canonical Holy Sword ordinary and burst leap landing and native movement TCP", PlayerTargetSkillSessionTests.VerifyHolySwordLeap),
    ("Holy Sword native held input, short release, energy reservation and successful action without interruption", PlayerTargetSkillSessionTests.VerifyHolySwordHeldInput),
    ("Holy Sword native centered requests and ordered chain presentation and damage", PlayerTargetSkillSessionTests.VerifyHolySwordCenteredAndChain),
    ("Holy Sword periodic healing jitter without repeated native Buff additions", PlayerTargetSkillSessionTests.VerifyHolySwordPeriodicBuffDisplay),
    ("Holy Sword ground field creation and expiry fault reproduction", PlayerTargetSkillSessionTests.VerifyHolySwordGroundFields),
    ("Current Mission semantic columns, all source rows, fresh import, scoped migration and atomic rejection", ClientMissionFieldTests.Run),
    ("Current quest-related table fields, complete source rows and atomic family migration", ClientQuestRelatedFieldTests.Run),
    ("Effect command factory families, atomic decoding, explicit gaps and shared recursive lifecycle", EffectCommandFactoryTests.Run),
    ("Current expiry damage and hostile flat threat candidate lifecycle", SharedScenePlayerTargetSkillTests.VerifyExpiryDamageCandidates),
    ("Equipped mount qualification, transient effects, equipment settlement and native model codec", MountIntegrationTests.Run),
    ("Periodic3001 shared HP transactions and2217 skill group damage lifecycle", SharedScenePlayerTargetSkillTests.VerifyPeriodicHealthAndSpellGroups),
    ("Player notification categories, committed gains, inventory moves and native damage deduplication", PlayerNotificationTests.Run),
    ("Player notification ordinary outgoing TCP cuts and cursor deduplication", PlayerTargetSkillSessionTests.VerifySourceCannonOrdinaryOnly),
    ("Player chat native codecs, strict text and connection-specific layouts", PlayerChatTests.Codec),
    ("Player chat scene-lock isolation, bounded slow-peer drops and unchanged RC4 on rejection", ChatLockIsolationTests.Run),
    ("Player chat channel scopes, whispers, membership, failures and stale sessions", PlayerChatTests.Routing),
    ("Player chat authenticated World-Zone TCP broadcasts, bidirectional whispers and rejection", PlayerChatSessionTests.Run),
    ("Current NPC task item transfer families, acceptance grants, quantity, atomic failure and native PMS3/4", QuestItemTransferTests.Families),
    ("Current full NPC delivery task, native menus, exact range, shop preservation and TCP reconnect", QuestItemTransferTests.Session),
    ("Current built-in gathering family, owned death, interruption and generator replenishment", SceneGatheringTests.Run),
    ("Runtime configuration migration, unified snapshots, GM API, live views and fixed-point experience", RuntimeConfigurationTests.Run),
    ("Current scene collision resources, swept walls, dynamic masks, provenance and atomic field migration", SceneCollisionTests.Run),
    ("Current class reset vouchers, complete effect preflight, atomic consumption, all classes and native reconnect", WeaponClassResetScrollTests.Run),
    ("Self event item canonical doctor task, casting, interruption, complete delayed graph and Buff recycling", SelfEventItemSessionTests.Run),
    ("Quest effect macros, current BuffCheck branches, marker lifetime and canonical task delivery", QuestEffectMacroBuffCheckSessionTests.Run),
    ("Current1070 atomic summons, native item birth and expiry, exact generator killer context and task delivery", QuestSummonContextTests.Run),
    ("Current1070 special presentation family, native birth ordering, exact observers and common GM encoder", QuestSummonPresentationTests.Run),
    ("SQLite test artifact cleanup, pooled handles, bounded failure retention and active directory protection", SqliteTestDirectoryTests.Run),
    ("Strengthening atomic batches, potential guarantee, config hot reload, native fields and source catalog", StrengtheningTests.Run),
    ("Strengthening native session ordering, gold synchronization, rejection and reconnect", StrengtheningSessionTests.Run),
    ("Client data IDs, sample isolation, read-only lookup and full-field verification", ClientDataTests.Run),
    ("Static item cache isolation, concurrent reads and malformed source preservation", ClientCatalogPerformanceTests.Run),
    ("Full reference row identities, duplicate/string keys, scene fields and stable rebuilds", ClientResourceTests.Run),
    ("Confirmed semantic SQL names, unchanged resource arrays, idempotence and atomic DDL rollback", ClientSemanticFieldTests.Run),
    ("Current item and NPC goods field semantics, scoped DDL, unchanged values and atomic rollback", ClientItemFieldSemanticTests.Run),
    ("Current spell execution field names, scoped migration, unchanged typed combat and atomic rollback", ClientSpellExecutionFieldTests.Run),
    ("Current encyclopedia source fields, scoped semantic migration, original rows and missing capability gate", ClientTreasureIndexFieldTests.Run),
    ("Current encyclopedia exchange wire, output quantity, material requirements and currency priority", TreasureIndexExchangeTests.Run),
    ("Current equipment containers, static selection, operational draws, atomic creation and additive source publication", ItemRewardContainerTests.Run),
    ("Native weapon box selection and random opening, rejection, common quality state and reconnect", ItemRewardContainerSessionTests.Run),
    ("Read-only scene catalog identities, missing definitions and complete patrol fields", ClientSceneCatalogTests.Run),
    ("Generic map registry, canonical other-map births, death replenishment and world isolation", LocalSceneRegistryTests.Run),
    ("Current AI prefix types, empty floats, isolated runtime rejection and attack-range provenance", ClientAiRuntimeCatalogTests.Run),
    ("Current biology combat input widths, candidate provenance and isolated invalid-source diagnostics", ClientBiologyCombatCatalogTests.Run),
    ("Current model bounds key families, native field ordinals and conservative radius provenance", ClientModelBoundsCatalogTests.Run),
    ("Current Motion sections, model/action keys, original hit times, source isolation and conservative model links", ClientMotionCatalogTests.Run),
    ("Current original KFM/NIF mapping, immutable model provenance, atomic import and preserved full rebuild", ClientKfmResourceTests.Run),
    ("Current full KFM action IDs, KF sequence references, transition bounds and canonical read-only mapping", ClientModelActionCatalogTests.Run),
    ("KFM action SQL migration, original identities, source verification and bounded transaction rollback", ClientModelActionSqlTests.Run),
    ("V15 candidate attack interval float32 order, signed narrowing and current model hit slice timing", CandidateOrdinaryAttackTimingTests.Run),
    ("V15 ordinary melee hit/critical thresholds, float32 damage and explicit unsupported branches", CandidateOrdinaryMeleeDamageTests.Run),
    ("V15 player-to-biology strict hit/critical, minimum-level rates and separate float32 physical damage", CandidatePlayerMeleeDamageTests.Run),
    ("V15 mode3 population reservations, source-slot tickets, actual-time rebirth and generator controls", CandidateSceneGeneratorTests.Run),
    ("Current fixed-point generator qualification, separate float ranges and complete side-effect isolation", () => { CandidateSceneGeneratorProfileTests.Run(); return Task.CompletedTask; }),
    ("V15 ordinary empty-effect final biology attributes, float32 rounding, template defaults and source boundaries", CandidateBiologyAttributeCalculatorTests.Run),
    ("Profession skill conditions, source IDs and observed initial registration isolation", ClientSkillCatalogTests.Run),
    ("Adventure road current grids, point budgets, native packets, atomic learning/reset and passive rebuild", AdventureRoadTests.Run),
    ("Current player stat point milestones, atomic allocation/reset, persistence and six attribute axes", PlayerStatPointTests.Run),
    ("Modern Game stat point allocation source and snapshot reproduction", GameStatPointBusinessTests.Run),
    ("Player stat point native encrypted allocation, rejection, progress publication and reconnect", PlayerTargetSkillSessionTests.VerifyStatPoints),
    ("Adventure road encrypted session opening, rejection, passive sources, reset and reconnect", PlayerTargetSkillSessionTests.VerifyAdventureRoad),
    ("Level-four ordinary skill registration, native incremental notice, rollback, duplicate isolation and reconnect", PlayerTargetSkillSessionTests.VerifyLevelSkillRegistrationOnly),
    ("Level-two shared growth, current skill combat and Fury preservation", PlayerTargetSkillSessionTests.VerifyLevelTwoCombatOnly),
    ("Character list preview uses saved equipment, fresh owner reads and current DataItem encoding", CharacterPreviewTests.Run),
    ("Native two-stage menu exit, cancellation and encrypted write cleanup", ZoneSessionExitTests.Run),
    ("Two-stage original World character selection, concurrent cleanup and lease-safe reentry", SessionTransitionTests.Run),
    ("Quest script slots, fail-closed preflight, authoritative goals and atomic exactly-once delivery", QuestEngineTests.Run),
    ("Quest family currency, level, derived NPC items and owned ground drops with canonical references", QuestCapabilityFamilyTests.Run),
    ("Quest Buff authoritative comparators, expiry before gated delivery, rollback and canonical family scan", QuestBuffObservationTests.Run),
    ("Quest Buff atomic recycling, exact scope, reward rollback, controls, attributes and expiry", QuestBuffRecyclingTests.Run),
    ("Quest Buff TCP native removal, one-shot delivery and reentry through the common scene commit", QuestBuffRecyclingSessionTests.Run),
    ("Current quest ground pickup, derived NPC delivery and chained TCP acceptance with reentry", QuestFamilySessionTests.Run),
    ("Impact item columns, stack/durability policies and observed starter equipment", ClientItemDefinitionTests.Run),
    ("GM read-only item browsing, classification, source identities, pagination and raw-field evidence", ClientItemBrowseTests.Run),
    ("Data-driven item use, fixed HP effect families, shared cooldowns and unsupported diagnostics", ClientItemUseCatalogTests.Run),
    ("Item use capability routing, whole-effect rejection, reusable cooldowns and normal/batch currency", ItemUseRoutingTests.Run),
    ("Attribute Buff item routes, whole graphs, consumption modes, lifetime and shared cooldown fields", AttributeBuffItemTests.Run),
    ("Gift bundle delivery stacking, binding, mixed capacity and fixed/random source groups", GiftBundleDeliveryTests.Run),
    ("Fixed currency item source, real keys, casting, single-use cooldown and qualified ownership gaps", CurrencyItemCatalogTests.Run),
    ("LP absolute deadlines, divine monthly tiers, full-balance accumulation and reward mail", DivinePointItemTests.Run),
    ("Character system mailbox ownership, atomic claims, fixed LP deadlines and current native codecs", CharacterMailboxTests.Run),
    ("Target tools current capabilities, atomic quest credit, NPC removal and respawn, rejection and native TCP", TargetToolTests.Run),
    ("Shared scene event compiler, ordered branches, short-circuit conditions and authority preflight", SceneEventProgramTests.Run),
    ("Quest scene event roots, atomic outbox, actual-time cinematic chain and native TCP delivery", QuestSceneEventTests.Run),
    ("Quest travel, private admission, gateway production, source stage rewards and body event families", QuestTravelRewardTests.Run),
    ("Item use atomic consumption, durable recovery, cooldown isolation and rollback", ItemUseStoreTests.Run),
    ("Item use native request layouts and authoritative slot state", ItemUseProtocolTests.Run),
    ("Eidolon reference IDs, key/scroll requirements and hash isolation", EidolonCatalogTests.Run),
    ("Eidolon transactional acquisition, shared ownership, summon leases and guardian candidates", EidolonStoreTests.Run),
    ("Eidolon native request widths, vector framing and opaque operation preservation", EidolonProtocolTests.Run),
    ("Eidolon common birth visibility, replacement, recall and owner retirement", EidolonSceneLifecycleTests.Run),
    ("Native buff add/refresh/removal identities and finite duration units", BuffProtocolTests.Run),
    ("Shared buff lifecycle origins, clocks, multisource cleanup, renewal, leases and publication rollback", BuffDisplayLifecycleTests.Run),
    ("Native green HP presentation, direct animation and independent HP state", HealingProtocolTests.Run),
    ("Buff session remaining time on reconnect, expiry and same-effect refresh", ItemBuffSessionTests.Run),
    ("Version-bound RMI annotations, channel isolation and unknown-field preservation", RmiCatalogTests.Run),
    ("RC4 RFC 6229 vector and split-stream continuity", TestRc4),
    ("Encrypted write failures and cancellation close the transport before cipher reuse", GameConnectionFailureTests.Run),
    ("SQLite persistence, unique names/slots, account isolation", TestPersistence),
    ("Account registration, password hashes, legacy ownership and atomic duplicate protection", LocalAccountStoreTests.Run),
    ("GM read-only account/character filtering, inventory snapshots and isolated password resets", GmManagementTests.Run),
    ("PG local GM HP commands, online isolation, native death/revive and recovery consistency", LocalGmCommandTests.Run),
    ("Local GM experience, absolute levels, dynamic biology and selected monster deaths", LocalGmGameplayTests.Run),
    ("Canonical GM presentation resource browsing, models, provenance and pagination", ClientPresentationBrowseTests.Run),
    ("GM item delivery atomic stacks, audit, idempotency, migration and canonical source qualification", GmItemGrantTests.Run),
    ("Launcher HTTP authentication, one-use SDK tickets and account isolation", LocalAuthenticationTests.Run),
    ("Initial class profile wire values and durable per-character progress", CharacterProfileTests.Run),
    ("Current currency ledger migration, atomic balances and snapshot reload", CharacterCurrencyTests.Run),
    ("Common currency state exit, refresh ordering, removal clearing, full-width balances and failed transport", CurrencyStatePublisherTests.Run),
    ("Common derived state exit, concurrent producer deduplication, changed values and reconnect isolation", DerivedStatePublisherTests.Run),
    ("Business schema migration preserves progress and rolls back conflicts", () => { BusinessDatabaseMigrationTests.Run(); return Task.CompletedTask; }),
    ("Native quest inventory and currency rewards share atomic lifecycle", NativeQuestLifecycleTests.Run),
    ("Quest turn-in level growth, passive sources and committed publication", QuestTurnInPublicationTests.Run),
    ("Quest reward instance families, shared generation and durable canonical grants", QuestRewardItemFamilyTests.Run),
    ("Own-player S4038 u64 experience, variable UTF8 names and unchanged adjacent fields", ZoneCharacterStateExperienceTests.Run),
    ("Character source location persistence, ownership and stale checkpoint isolation", CharacterLocationTests.Run),
    ("Native hotbar framing, durable slot removal and character ownership", HotbarTests.Run),
    ("Current and maximum durability initialization, legacy repair and native division safety", ItemDurabilityTests.Run),
    ("TCP character location checkpoints, disconnect flush and reconnect scene coordinates", CharacterLocationSessionTests.Run),
    ("Own-player derived statistics layout and durable baseline percentages", InitialStatsPacketTests.Run),
    ("Own-player basic attribute rate packets, native consumer offsets, zero clearing and profile compatibility", () => { PlayerPanelAttributePacketTests.Run(); return Task.CompletedTask; }),
    ("Current attribute factory, canonical native inventory, conditional channels, source lifecycle and macro gaps", PlayerAttributeFactoryTests.Run),
    ("Immutable battle attribute exit, precompiled expiry, atomic publication and scene authority", PlayerBattleAttributeSnapshotTests.Run),
    ("Unified combat entry, independent conditional selectors, staged snapshots and no consumer aggregation", CombatDamageCalculatorTests.Run),
    ("Priority combat target mitigation, biology sources and recovery, critical composition and basic percentages", CombatPriorityFixTests.Run),
    ("Conditional attribute families, native stages, category and weapon snapshots, Buff decoder and expiry", PlayerConditionalAttributeFamilyTests.Run),
    ("Conditional Buff scene publication, native panel bytes, stacks and shared compiled expiry", SharedScenePlayerTargetSkillTests.VerifyConditionalBuffCore),
    ("Unified attribute contribution sink, atomic source batches and idempotent notifications", PlayerAttributeContributionSinkTests.Run),
    ("Buff attribute source batches, watermarks, orphan reconciliation and complete scene lifecycle", BuffAttributeContributionTests.Run),
    ("Basic Buff compiled core, shared melee/skill/panel values and authoritative HP lifecycle", SharedScenePlayerTargetSkillTests.VerifyBasicBuffCore),
    ("Canonical basic Buff Session skill, ordinary resources, temporary HP and login isolation", PlayerTargetSkillSessionTests.VerifyBasicBuffSession),
    ("Current player defence/dodge cache provenance, committed profile revisions and stale attack invalidation", PlayerCombatCacheSnapshotTests.Run),
    ("Current offensive cache field identities, float bits, independent revisions and incoming damage isolation", PlayerOffensiveCacheSnapshotTests.Run),
    ("Actor input block transition and control flags packet layout", ActorStateProtocolTests.Run),
    ("World global capability update layout and required UI wrappers", GlobalPropertyProtocolTests.Run),
    ("Player action request layout and native pending-action failure response", PlayerActionProtocolTests.Run),
    ("Inventory wire bitmaps, item records, strict requests and move ACK ordering", InventoryProtocolTests.Run),
    ("Canonical icon quality, legacy missing values, instance precedence and shared native inventory exits", ItemIconQualityTests.Run),
    ("Native equipment display dependencies, existing group preservation and strict framing", EquipmentDisplayDependencyTests.Run),
    ("Observed auxiliary inventory capacities and queue completion", AuxiliaryInventoryProtocolTests.Run),
    ("Movement request widths, finite coordinates and source position acknowledgements", MovementProtocolTests.Run),
    ("Jump wire layouts, bounded double jump and per-flight state", JumpProtocolTests.Run),
    ("Active glide/descent effects, movement ownership and flight-only cleanup", ActiveAirEffectTests.Run),
    ("Departed effect caster expiry, shared recipient clock and replacement incarnation", CombatEffectDepartedCasterTests.Run),
    ("Native biology Buff cache refresh, multisource survivors and expired re-entry", BuffNativeCacheTests.Run),
    ("Inventory ownership, persistent instances, atomic split/merge/swap and concurrent quantity conservation", InventoryTests.Run),
    ("Bag organization request, stable compaction, compatible merging and native completion map", InventoryOrganizationTests.Run),
    ("Reusable inventory consumption, container selection, stale rejection and currency rollback", InventoryConsumptionTests.Run),
    ("Automatic equipment slot resolution, atomic swap and authoritative move reply", InventoryAutoEquipTests.Run),
    ("All21 current main weapon families, automatic equip, occupied swap, unequip and family rejection", OrdinaryWeaponEquipmentTests.Run),
    ("Current remaining armour, accessories, dual trophy slots, secondary weapons and all fishing families", RemainingEquipmentTests.Run),
    ("Equipment score qualifications and native weapon class selection transactions", EquipmentQualificationCompletionTests.Run),
    ("Equipment qualification and accessory formula semantic migration", EquipmentSemanticMigrationTests.Run),
    ("Costume groups, transactional dressing/undressing and durable instance state", CostumeInventoryTests.Run),
    ("Costume body masks, level/class boundaries and reverse-swap eligibility", CostumeRequirementTests.Run),
    ("TCP costume ACK ordering, native auto-unequip and reconnect equipment state", CostumeSessionTests.Run),
    ("Item-mall opening state, strict queries, zero balance and empty catalog", ItemMallProtocolTests.Run),
    ("Item-mall native categories, child selectors and classification coverage", ItemMallCategoryTests.Run),
    ("Item-mall canonical icon index, listing exclusions and retained delivery definitions", ItemMallListingResourceTests.Run),
    ("Item-mall atomic debit, persistent orders, claim rollback and concurrent isolation", ItemMallStoreTests.Run),
    ("Independent mall management, capture import, live revisions and existing deliveries", ItemMallManagementTests.Run),
    ("Local scene instance identities, interest hysteresis and current goal snapshot propagation", LocalSceneStateTests.Run),
    ("Shared scene clock, leases, atomic health commits and single death transitions", SharedSceneInstanceTests.Run),
    ("Biology death incarnation journal, ordinary cleanup and Boss actual-execution retention", SharedSceneBiologyLifecycleTests.Run),
    ("Shared multi-actor generation, phase0 population handoff, fresh birth clocks and bounded incarnation history", SharedSceneGeneratorTests.Run),
    ("Activity operation state, timed births, live removal and current scene binding isolation", SceneActivityTests.Run),
    ("Shared passive threat, target leases, Return continuity and static actor AI eligibility", SharedSceneAiTests.Run),
    ("Ordinary attack cut ownership, deadlines, stale-plan isolation and atomic SQLite player HP", SharedSceneOrdinaryAttackTests.Run),
    ("Instance-owned automatic melee, ordered cuts, persistence retries, target qualifications and current S219 presentation", SharedSceneAutomaticCombatTests.Run),
    ("Player HP online memory, retired final checkpoints and uncertain commit receipts", PlayerHealthCheckpointTests.Run),
    ("Online HP memory publication, atomic revival and exact lease retirement", () => { OnlineHealthMemoryTests.Run(); return Task.CompletedTask; }),
    ("Patrol source-slot selection, independent rest, elapsed carry, repeated goals and death isolation", ScenePatrolStateTests.Run),
    ("Passive ordinary Hunt range, guard, native stop, target leases and Return cursor continuity", SceneOrdinaryAiControllerTests.Run),
    ("2055 movement stop, exact incarnations, patrol/AI preservation and natural expiry transport", SceneMovementControlTests.Run),
    ("Shared scene TCP views, HP deltas, independent interest and stale lease isolation", ZoneSceneRuntimeTests.Run),
    ("Automatic combat TCP own-player filtering, committed HP ordering, reconnect cursors and persistence retries", ZoneAutomaticCombatRuntimeTests.Run),
    ("Own-player native death state, ordered UI, dead input refusal and exact lease isolation", PlayerDeathRuntimeTests.Run),
    ("PG native nearby revive, atomic safe point, control cleanup and dead login 1HP", PlayerReviveRuntimeTests.Run),
    ("NPC source dialogues, conditional-script isolation, native shop opening and scoped conversation validation", NpcInteractionTests.Run),
    ("PG deferred combat assets, ordered purchase consumption wear XP drops pickup and journal replay", () => PostgresRuntimeMigrationTests.WithEmptyTarget(CombatDeferredAssetTests.Verify)),
    ("PG memory recovery health bounds, cooldown refresh, expiry and reconnect", () => PostgresRuntimeMigrationTests.WithEmptyTarget(ItemRecoveryMemoryTests.Verify)),
    ("PG potion memory recovery, unknown routing and skill isolation during blocked save", () => PostgresRuntimeMigrationTests.WithEmptyTarget(DeathRewardCombatSessionTests.VerifyRecovery)),
    ("PG native memory rewards and first skill hit during blocked asset persistence", () => PostgresRuntimeMigrationTests.WithEmptyTarget(DeathRewardCombatSessionTests.VerifyDeferred)),
    ("PG deferred death rewards keep quest ticks outside the skill input gate", () => PostgresRuntimeMigrationTests.WithEmptyTarget(DeathRewardCombatSessionTests.VerifyDeferredWithQuests)),
    ("Character assets hundred-role partitions, ordered memory purchase and strict barriers", CharacterAssetCoordinatorTests.Memory),
    ("PG accepted inventory relocation, strengthening, metadata save and reconnect", InventoryAssetPersistenceTests.Run),
    ("Character assets unknown commit replay, rejection atomicity and detach recovery", CharacterAssetCoordinatorTests.Recovery),
    ("Scene memory profile atomic admission, temporary HP, Buff removal and future-frame preflight", SceneMemoryProfileCommitTests.Run),
    ("PG character asset versions, owner fencing, batch replay and legacy writer refresh", () => PostgresRuntimeMigrationTests.WithEmptyTarget(CharacterAssetCoordinatorTests.Versions)),
    ("PG native continuous shop purchase during blocked save, stable instances and reconnect", () => PostgresRuntimeMigrationTests.WithEmptyTarget(NpcEquipmentShopSessionTests.DeferredPg)),
    ("NPC shop atomic purchase, capacity rollback, fresh money and current goods indices", NpcShopPurchaseTests.Run),
    ("NPC shop native restriction producer, complete goods indices and cached canonical rows", () => { ClientNpcShopCatalogTests.Run(); return Task.CompletedTask; }),
    ("Current item quality type/level/group pools, native lower-bound selection and creation boundaries", () => { ClientItemQualityCatalogTests.Run(); return Task.CompletedTask; }),
    ("Ordinary equipment generation, gold parameter routing, fixed effects and native affix slots", EquipmentGenerationTests.Run),
    ("Native equipment shop purchase, quality fields, full-bag rollback and reconnect", NpcEquipmentShopSessionTests.Run),
    ("Player ordinary attack deadlines, target incarnations, cancel and explicit inventory resources", SharedScenePlayerOrdinaryCombatTests.Run),
    ("Player target skill hit, formula, defence and critical candidate", CandidatePlayerTargetSkillDamageTests.Run),
    ("Monster skill scene ownership, native actions, cooldown, cut retry and lease cancellation", SharedSceneMonsterSkillTests.Run),
    ("Compiled scene control formula qualification preserves actual float admission", SharedSceneMonsterSkillTests.SourceControlFormulaQualification),
    ("Current own-player registered skill formula selection, WORD wrap, signed floor and source-qualified timing", CurrentPlayerSkillFormulaTests.Run),
    ("Player target skill capability, native transport and distinct timing gates", SharedScenePlayerTargetSkillTests.Run),
    ("Canonical source cannon multi-hit native results, conserved damage and first-cut effects", PlayerTargetSkillSessionTests.VerifyGenericIceSkillsOnly),
    ("Canonical fire sword repeated native damage, biology slow expiry and conditional child tiers", PlayerTargetSkillSessionTests.VerifyFireSwordSession),
    ("Canonical target skill Session native chain, first-hit wear and reconnect", PlayerTargetSkillSessionTests.Run),
    ("Current effect damage actual HP result codec", EffectDamagePacketsTests.Run),
    ("Effect damage journal HP correction, leases, terminals and history", ZoneEffectDamageRuntimeTests.Run),
    ("Own-player Fury permanent tier transport, current snapshots and cursor recovery", ZoneFuryRuntimeTests.Run),
    ("Current skill conditional child qualification", CurrentSkillEffectTests.Run),
    ("Combat effect stacking, exclusion, source incarnations, periodic scheduling and explicit native buff metadata", CombatEffectLifecycleTests.Run),
    ("Current Fury complete canonical family, no associated spell and caster formula inputs", CurrentFuryCatalogTests.Run),
    ("Fury tier lifecycle, attack deduplication and received damage channels", CandidatePlayerFuryResourcesTests.Run),
    ("Shared Fury area damage, atomic retries and native first-impact phases", SharedSceneFuryIntegrationTests.Run),
    ("Strengthening full equipment contributions and persistent attributes", StrengtheningAttributeTests.Run),
    ("Equipment and level unified source production, compiled panel/combat output and live Buff expiry", PlayerAttributeProducerIntegrationTests.Run),
    ("Explicit pre-equipment baselines and candidate source boundaries", EquipmentAttributeBaselineTests.Run),
    ("Current canonical level growth rows and candidate baseline qualification", CharacterGrowthTests.Run),
    ("Current experience thresholds, atomic rewards, qualified level growth, active attributes and XP wire bytes", CharacterExperienceTests.Run),
    ("Monster canonical rewards, high-level sources, death ownership, atomic XP, full-bag ground fallback and exactly-once pickup", MonsterRewardTests.Run),
    ("TCP monster death tick, native XP, ground visibility, full-bag refusal, reentry and atomic pickup", MonsterRewardSessionTests.Run),
    ("Current main weapon equipment, cache and atomic durability", () => { MainWeaponResourceTests.Run(); return Task.CompletedTask; }),
    ("Combat equipment memory snapshots, no-op database isolation and atomic wear/consumption", CombatEquipmentSnapshotTests.Run),
    ("Independent scene ticks, no overlapping rounds, fault isolation and shutdown drain", SceneTickSchedulerTests.Run),
    ("Scene durable progress and HP waiting isolate other players and preserve incoming damage", SceneResourceIsolationTests.DurableState),
    ("Scene resource waits isolate other players, preserve incoming HP, cancel stale hits and release reservations", SceneResourceIsolationTests.Run),
    ("Scene resource atomic consumption and single wear outside scene gates SQLite", SceneResourceIsolationTests.SqliteAssets),
    ("Scene resource atomic consumption and single wear outside scene gates PG", () => PostgresRuntimeMigrationTests.WithEmptyTarget(SceneResourceIsolationTests.VerifyAssets)),
    ("PG combat equipment snapshots and atomic real wear/consumption", () => PostgresRuntimeMigrationTests.WithEmptyTarget(CombatEquipmentSnapshotTests.Verify)),
    ("Online combat equipment snapshot reuse, bag isolation and native equip/unequip invalidation", PlayerTargetSkillSessionTests.VerifyCombatEquipmentSnapshotReuse),
    ("All profession main weapon definitions, action mappings and skill attacker qualification", AllProfessionMainWeaponCombatTests.Run),
    ("Weapon baseline persistence and source-qualified resource receipts", WeaponBaselinePersistenceTests.Run),
    ("Strengthened equipment full cache composition, effects and first-impact resource transactions", () => { MainWeaponStrengtheningIntegrationTests.Run(); return Task.CompletedTask; }),
    ("Scene interaction source types, offensive target gates and unknown-type defaults", LocalSceneInteractionTests.Run),
    ("Target selection reports, zero clearing and full unsigned biology instance IDs", TargetSelectionProtocolTests.Run),
    ("Distinct ordinary/targeted attack widths, opaque modes, context and refusal framing", CombatRequestProtocolTests.Run),
    ("Skill result target/source order, signed presentation and unchanged jump bytes", SkillResultProtocolTests.Run),
    ("Current melee attribute result source/target order, signed deltas, positive count and trailing flags", MeleeAttributeResultProtocolTests.Run),
    ("Biology spawn wire identities, optional HP and nonzero model scale", SceneEntityProtocolTests.Run),
    ("TCP owned scene entry, inventory ACK/update operations and ticket isolation", () => TestLogin()),
    ("TCP signed water jump origin, double jump and native failure boundaries", () => TestLogin(jumpOrigin: -1.8f)),
    ("TCP mall browse/buy/pending/claim with World replies and Zone inventory updates", () => TestLogin(true)),
    ("TCP single item use, denied contexts/cooldown, timed HP and persistent quantity", () => TestLogin(itemUseEnabled: true)),
    ("TCP initial skills from reference catalog and unchanged equipment boundaries", () => TestLogin(skillsEnabled: true)),
    ("Shared element, spell group and periodic damage sources with preserved native stages", UnifiedModifierDamageTests.Run),
    ("PG multiplayer encrypted protocol load, mixed operations and cross-character row lock isolation", MultiplayerProtocolLoadTests.Run)
};
var selectedTests = tests;
var reportArgument = args.SingleOrDefault(arg => arg.StartsWith("--report=", StringComparison.Ordinal));
var reportPath = reportArgument is null ? null : Path.GetFullPath(reportArgument[9..]);
var selectionArguments = args.Where(arg => !arg.StartsWith("--", StringComparison.Ordinal)).ToArray();
var controls = args.Where(arg => arg.StartsWith("--", StringComparison.Ordinal) && arg != reportArgument).ToArray();
if (controls.Except(new[] { "--list", "--exclude-pg", "--only-pg", "--exclude-load" }).Any()
    || controls.Contains("--exclude-pg") && controls.Contains("--only-pg"))
    throw new ArgumentException("Use --list, --exclude-pg, --only-pg, --exclude-load, --report=path or full group names.");
if (selectionArguments.Length > 0)
{
    var requested = selectionArguments.ToHashSet(StringComparer.Ordinal);
    if (requested.Except(tests.Select(test => test.Name)).Any())
        throw new ArgumentException("Unknown test group name; use the full name from PASS/FAIL output.");
    selectedTests = tests.Where(test => requested.Contains(test.Name)).ToArray();
}
bool IsPgGroup(string name) => name.Split(' ').Contains("PG", StringComparer.Ordinal);
if (controls.Contains("--exclude-pg")) selectedTests = selectedTests.Where(test => !IsPgGroup(test.Name)).ToArray();
if (controls.Contains("--only-pg")) selectedTests = selectedTests.Where(test => IsPgGroup(test.Name)).ToArray();
if (controls.Contains("--exclude-load")) selectedTests = selectedTests.Where(test => test.Run != MultiplayerProtocolLoadTests.Run).ToArray();
if (controls.Contains("--list"))
{
    foreach (var test in selectedTests) Console.WriteLine(test.Name);
    return 0;
}
var failures = 0;
var regressionResults = new List<object>();
var regressionStarted = DateTimeOffset.UtcNow;
foreach (var (name, run) in selectedTests)
{
    var groupStarted = System.Diagnostics.Stopwatch.GetTimestamp();
    string? errorText = null;
    Console.WriteLine($"START {name}");
    try { await run(); Console.WriteLine($"PASS {name}"); }
    catch (Exception error) { failures++; errorText = error.ToString(); Console.Error.WriteLine($"FAIL {name}: {error}"); }
    regressionResults.Add(new
    {
        Name = name,
        Passed = errorText is null,
        ElapsedMilliseconds = System.Diagnostics.Stopwatch.GetElapsedTime(groupStarted).TotalMilliseconds,
        Error = errorText
    });
    if (reportPath is not null)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(reportPath)!);
        File.WriteAllText(reportPath, JsonSerializer.Serialize(new
        {
            StartedUtc = regressionStarted,
            UpdatedUtc = DateTimeOffset.UtcNow,
            Selected = selectedTests.Length,
            Completed = regressionResults.Count,
            Failures = failures,
            Results = regressionResults
        }, new JsonSerializerOptions { WriteIndented = true }));
    }
}
Console.WriteLine($"SUMMARY selected={selectedTests.Length} passed={selectedTests.Length - failures} failed={failures}");
SqliteConnection.ClearAllPools();
return failures == 0 ? 0 : 1;

Task TestRc4()
{
    var cipher = new Rc4([1, 2, 3, 4, 5]);
    var zeros = new byte[32];
    cipher.Transform(zeros.AsSpan(0, 7));
    cipher.Transform(zeros.AsSpan(7));
    // RFC 6229 section 2: https://www.rfc-editor.org/rfc/rfc6229
    Require(Convert.ToHexString(zeros) == "B2396305F03DC027CCC3524A0A1118A86982944F18FC82D589C403A47A0D0919", "RC4 known vector differs");
    return Task.CompletedTask;
}

async Task TestPersistence()
{
    BusinessDatabaseMigrationTests.Run();
    var path = Path.Combine(temporary, "persistence.db");
    var store = new CharacterStore(path);
    store.Initialize();
    var account = store.GetOrCreateLocalAccount("local-' OR 1=1 --");
    var other = store.GetOrCreateLocalAccount("other");
    var character = store.Create(account, 2, "研究角色", 18, [1, 2, 3]);
    var reopened = new CharacterStore(path);
    Require(reopened.List(account).Single().Id == character.Id, "Character did not persist");
    Require(reopened.List(other).Count == 0, "Account isolation failed");
    Expect<SqliteException>(() => store.Create(account, 2, "槽位重复", 1, []));
    Expect<SqliteException>(() => store.Create(other, 0, "研究角色", 1, []));
    Expect<SqliteException>(() => store.Create(9999, 0, "未知账号", 1, []));
    var ids = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(() => store.GetOrCreateLocalAccount("concurrent"))));
    Require(ids.Distinct().Count() == 1, "Concurrent account creation diverged");
}

async Task TestLogin(bool mallEnabled = false, bool itemUseEnabled = false, bool skillsEnabled = false,
    float jumpOrigin = 7.915f, BusinessDatabaseTarget? databaseTarget = null)
{
    var accountName = DevelopmentDatabaseTestFixture.QualifyAccount("SyntheticAccount");
    var otherAccountName = DevelopmentDatabaseTestFixture.QualifyAccount("OtherSyntheticAccount");
    var characterName = DevelopmentDatabaseTestFixture.Qualify("本地角色");
    var loginPort = FreePort();
    var worldPort = FreePort();
    var zonePort = FreePort();
    // Every scenario owns its account database, including repeated jump-origin variants.
    var store = new CharacterStore(databaseTarget ?? (BusinessDatabaseTarget)Path.Combine(temporary, $"server-{Guid.NewGuid():N}.db"));
    var skills = skillsEnabled ? ClientSkillCatalogTests.Create(Path.Combine(temporary, "tcp-skills")) : null;
    ItemDefinition? Define(uint id) => id switch
    {
        10534 => new(id, 999, 0, null, null, "Synthetic potion"),
        10535 => new(id, 999, 0, null, null, "Synthetic currency voucher"),
        10067 => new(id, 1, 0, 2, null, "Synthetic armor"),
        _ => null
    };
    var inventory = new InventoryStore(store.DatabasePath, Define);
    var fixtureEquipment = TestLoginEquipmentFixture.Create(store.DatabasePath, Define);
    var recoveryInterval = databaseTarget?.IsPostgres == true ? 3000 : 1000;
    // A synthetic definition exercises the generic handler; source-table parsing has its own fixtures.
    var itemUse = itemUseEnabled ? new ItemUseStore(store.DatabasePath, inventory, id => id == 10534
        ? new(id, 0, 0, 1, recoveryInterval * 6, [new(35001, 50, 2, recoveryInterval)]) : null,
        id => id == 10535 ? new(id, 0, 0, 999, [new(7, 10, 9999)]) : null) : null;
    // Exceeds one u16 frame: the actual World route must send every continuation batch.
    var mallCatalog = new ItemMallCatalog(2, Enumerable.Range(1, 1301)
        .Select(i => new ItemMallProduct((ushort)(i == 1301 ? 102 : 101), (ushort)i, 10534, 1, 5,
            Page: (ushort)(i == 1301 ? 8 : 1))).ToArray());
    var mall = mallEnabled ? new ItemMallStore(store.DatabasePath, inventory, mallCatalog, 100) : null;
    var sceneDefinition = new SceneBiologyDefinition(40325, "Synthetic biology", null, "2",
        ["40325", "M025020", "", "", "", "Synthetic biology", "2", "", "", "", "5"]);
    var sceneMap = new SceneMapData(2, "Synthetic map", "S002",
        [SceneTestData.Placement(900, sceneDefinition, 476.198f, 437.207f)], [], []);
    var server = new LocalServer(new ServerOptions(temporary, loginPort, worldPort, zonePort, FreePort()), store, inventory,
        _ => itemUseEnabled
            ? [new(0, 0, 10534, 30), new(0, 1, 10534, 20), new(0, 29, 10535, 3), new(1, 2, 10067, 1, BindFlags: 0x18, Field58: 1)]
            : [new(0, 0, 10534, 30), new(0, 1, 10534, 20), new(1, 2, 10067, 1, BindFlags: 0x18, Field58: 1)], sceneMap, mall, itemUse,
        skillCatalog: skills, mainWeaponCatalog: fixtureEquipment.Catalog, weaponResources: fixtureEquipment.Store);
    using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(databaseTarget?.IsPostgres == true ? 60 : 15));
    var running = server.RunAsync(cancellation.Token);
    try
    {
        var registration = server.Authentication.Accounts.Register(accountName, "SyntheticPassword1");
        var accountId = registration.AccountId ?? throw new InvalidOperationException("Synthetic launcher account identity missing.");
        Require(registration.Status == AccountRegistrationStatus.Success,
            "Synthetic launcher registration failed");
        var launchToken = server.Authentication.AuthenticateAndIssue(accountName, "SyntheticPassword1").Token
            ?? throw new InvalidOperationException("Synthetic launcher authentication failed");
        using var client = new TcpClient();
        await client.ConnectAsync(IPAddress.Loopback, loginPort, cancellation.Token);
        var peer = await Peer.OpenAsync(client.GetStream(), cancellation.Token);
        // .58 client waits for this server signal before it sends credentials.
        Require((await peer.ReadAsync(cancellation.Token)).SequenceEqual(new byte[] { 3, 0, 0x33, 0x33, 0xE3, 0x40 }), "Login ready signal missing or malformed");
        var login = new PacketWriter(8).String(accountName).String(launchToken)
            .String("").String("").String("0").String("18.0.1.58").Build();
        await peer.SendAsync(login, cancellation.Token);
        var list = new PacketReader(await peer.ReadAsync(cancellation.Token));
        Require(list.U16() == 5 && list.U16() == 1 && list.U16() == 1, "World list header incorrect");
        Require(list.String() == "Local Impact", "World name incorrect");
        list.U32(); list.String();
        Require(list.U16() == worldPort, "World port incorrect");
        list.U32();
        Require(list.U16() < 100 && list.U16() == 1 && list.U16() != 0, "Local world is marked offline or cannot be entered");
        for (var i = 0; i < 4; i++) list.U16();
        Require(list.U16() == 1 && list.Byte() == 0, "World list suffix incorrect");
        list.End();
        await peer.SendAsync(new PacketWriter(2).U16(1).String("").String("").Build(), cancellation.Token);
        var redirect = new PacketReader(await peer.ReadAsync(cancellation.Token));
        Require(redirect.U16() == 6, "Redirect ID incorrect");
        var ticket = redirect.Raw(22); redirect.End();
        Require(ticket.AsSpan(8, 4).SequenceEqual(new byte[] { 127, 0, 0, 1 }), "Redirect IP incorrect");
        Require(BinaryPrimitives.ReadUInt16LittleEndian(ticket.AsSpan(12)) == worldPort, "Redirect port incorrect");
        // Ready, world list and redirect continue the same RC4 receive stream.
        using var worldClient = new TcpClient();
        await worldClient.ConnectAsync(IPAddress.Loopback, worldPort, cancellation.Token);
        var world = await Peer.OpenAsync(worldClient.GetStream(), cancellation.Token);
        var worldLogin = new PacketWriter(17100).Raw(ticket);
        for (var i = 0; i < 5; i++) worldLogin.String("");
        await world.SendAsync(worldLogin.Build(), cancellation.Token);
        Require((await world.ReadAsync(cancellation.Token)).SequenceEqual(CharacterPackets.SelectionAllowance(0)),
            "Empty account creation allowance differs");
        Require((await world.ReadAsync(cancellation.Token)).SequenceEqual(new byte[] { 0xE7, 0xEC, 0, 0 }), "Empty character segment differs");
        CheckCompletion(await world.ReadAsync(cancellation.Token));
        await world.SendAsync(new PacketWriter(5161).String(characterName).Build(), cancellation.Token);
        Require((await world.ReadAsync(cancellation.Token)).SequenceEqual(new byte[] { 0xDA, 0x1F, 0, 0, 1 }), "Name check result differs");
        await world.SendAsync(new PacketWriter(27843).String(characterName).String("").U32(uint.MaxValue).Build(), cancellation.Token);
        Require((await world.ReadAsync(cancellation.Token)).SequenceEqual(new byte[] { 0xDA, 0x1F, 0, 0, 0 }), "Creation name result differs");
        var appearance = Enumerable.Range(0, 32).Select(value => (byte)value).ToArray();
        var createdClassMask = skillsEnabled ? 4u : 0x10000u;
        await world.SendAsync(new PacketWriter(27094).U32(createdClassMask).Byte(1).Byte(0)
            .U16(ushort.MaxValue).U16(1).U16(1).Raw(appearance).Byte(0).Build(), cancellation.Token);
        Require((await world.ReadAsync(cancellation.Token)).SequenceEqual(CharacterPackets.SelectionAllowance(1)),
            "Successful creation did not refresh remaining slots");
        var characters = new PacketReader(await world.ReadAsync(cancellation.Token));
        Require(characters.U16() == 60647 && characters.Byte() == 0 && characters.Byte() == 1, "Created character list header differs");
        var characterId = characters.U32();
        Require(characters.String() == characterName, "Created name differs");
        characters.U16(); characters.U16();
        characters.U32(); characters.U32(); characters.Byte(); characters.Byte();
        Require(characters.Byte() == 2 && characters.U32() == createdClassMask && characters.U32() == 0,
            "Character class array is missing or the class mask was narrowed to 16 bits");
        Require(characters.Raw(32).SequenceEqual(appearance), "Appearance did not round-trip");
        characters.Byte(); characters.Byte(); characters.U16(); characters.U16(); characters.U16(); characters.End();
        CheckCompletion(await world.ReadAsync(cancellation.Token));
        Require(store.List(accountId).Single().Id == characterId && store.NameExists(characterName), "Created character was not persisted");
        // Reproduce the loading bit that froze the real .58 client after the profile upgrade.
        // Retain a second unrelated flag to prove that scene ready clears only the transient block.
        var ownedCharacter = store.List(accountId).Single();
        var loadingProfile = new CharacterProgressStore(store.DatabasePath).GetOrCreate(ownedCharacter)
            with
        { ActorFlags = 0x21010000 };
        if (itemUseEnabled) loadingProfile = loadingProfile with { CurrentHp = 100, MaxHp = 351 };
        using (var progressConnection = BusinessDatabase.Open(store.DatabasePath))
        {
            CharacterProfileTestSupport.WriteJson(progressConnection, characterId, JsonSerializer.Serialize(loadingProfile));
        }
        await world.SendAsync(new PacketWriter(5161).String(characterName).Build(), cancellation.Token);
        Require((await world.ReadAsync(cancellation.Token)).SequenceEqual(new byte[] { 0xDA, 0x1F, 3, 0, 1 }), "Duplicate name was accepted");
        await world.SendAsync(new PacketWriter(5749).U32(characterId).String("").Byte(0).Build(), cancellation.Token);
        var zoneRedirect = new PacketReader(await world.ReadAsync(cancellation.Token));
        Require(zoneRedirect.U16() == 56472, "Selected character did not produce a Zone redirect");
        var zoneTicket = zoneRedirect.Raw(22); zoneRedirect.End();
        Require(zoneTicket.AsSpan(8, 4).SequenceEqual(new byte[] { 127, 0, 0, 1 })
            && BinaryPrimitives.ReadUInt16LittleEndian(zoneTicket.AsSpan(12)) == zonePort, "Zone redirect leaves localhost");
        using var zoneClient = new TcpClient();
        await zoneClient.ConnectAsync(IPAddress.Loopback, zonePort, cancellation.Token);
        var zone = await Peer.OpenAsync(zoneClient.GetStream(), cancellation.Token);
        await zone.SendAsync(new PacketWriter(56142).Raw(zoneTicket).Build(), cancellation.Token);
        Require((await zone.ReadAsync(cancellation.Token)).SequenceEqual(new byte[] { 0xDF, 0x31, 0, 0, 0x80, 0x3F }), "Zone authentication ready message differs");
        await zone.SendAsync(new PacketWriter(43672).Build(), cancellation.Token);
        var preparation = new PacketReader(await zone.ReadAsync(cancellation.Token));
        Require(preparation.U16() == 28745 && preparation.U16() == 2,
            "Initialization did not select the verified S002 map");
        preparation.U16(); preparation.Byte();
        Require(preparation.U32() == BitConverter.SingleToUInt32Bits(466.198f)
            && preparation.U32() == BitConverter.SingleToUInt32Bits(437.207f),
            "Scene landing point does not use the verified S002 position 11");
        Require(preparation.U32() == 0 && preparation.U32() == 0, "Height was incorrectly placed into the heading field");
        preparation.Raw(6); preparation.End();
        // Request IDs and replies are independently observed in the official .58 capture.
        (ushort Request, ushort Response)[] initialization =
        [
            (49132, 4038),
            (17065, 42300),
            (44875, 57005),
            (34542, 4480),
            (2202, 57168),
            (18883, 54013),
            (32821, 42299),
            (55902, 54920),
            (16957, 62507),
            (58694, 11560),
            (46055, 7429),
            (42145, 8383)
        ];
        foreach (var (requestId, responseId) in initialization)
        {
            await zone.SendAsync(new PacketWriter(requestId).Build(), cancellation.Token);
            var response = new PacketReader(await zone.ReadAsync(cancellation.Token));
            Require(response.U16() == responseId, "Scene replies are missing or out of order");
            if (requestId == 49132)
            {
                Require(response.U32() == characterId && response.String() == characterName,
                    "Zone player data differs from the owned persisted character");
                response.Raw(response.Remaining - 12);
                Require(response.U16() == 0 && response.U16() == 0 && response.U16() == 1
                    && response.U16() == 0 && response.U16() == 0 && response.U16() == 0,
                    "Owned Zone initialization is missing the required default HUD panel resource");
                response.End();
            }
            if (requestId == 34542)
            {
                Require(response.Byte() == 4 && response.Byte() == 0 && response.U32() == 4,
                    "The selected character's equipment group differs");
                response.Raw(24); // The single synthetic equipped item has a fixed known DataItem record.
                Require(response.Byte() == 1 && response.U32() == 0,
                    "The independent empty costume equipment group must be registered on entry");
                Require(response.Byte() == 2 && response.U32() == 0,
                    "Equipment initialization omitted the native tooltip inspection dependency");
                Require(response.Byte() == 7 && response.U32() == 0,
                    "Costume initialization omitted the native model display dependency");
                ushort[] expectedSkills = skillsEnabled ? [9100, 9101, 62005, 62006, 62009, 62029] : [62005, 62006];
                Require(response.U16() == expectedSkills.Length, "Initial learned skill count differs.");
                foreach (var skill in expectedSkills)
                    Require(response.U16() == skill && response.Byte() == 1, "Initial learned skill ID/value differs.");
                Require(response.U16() == 6 && response.Raw(12).All(value => value == 0)
                    && response.Byte() == 0 && response.Byte() == 0, "Skill registration shifted equipment trailing fields");
                response.End();
            }
            if (requestId == 18883)
            {
                Require(response.Byte() == 1 && response.U16() == 100 && response.U16() == 0 && response.U16() == 13,
                    "Wide item container capacity or group differs");
                Require(response.Raw(13).All(value => value == 0) && response.Byte() == 1,
                    "Empty items never completed their queue stage");
                response.End();
            }
        }
        // S8383 constructs the player/UI and emits an empty World C22971 follow-up.
        await world.SendAsync(new PacketWriter(22971).Build(), cancellation.Token);
        Require((await world.ReadAsync(cancellation.Token)).SequenceEqual(new byte[]
        { 0x2D, 0xF9, 7, 0, 0, 0, 1, 0, 1, 0, 120, 0, 0, 0,
            2, 0, 1, 0, 1, 0, 0, 0, 21, 0, 1, 0, 1, 0, 0, 0,
            65, 0, 1, 0, 1, 0, 0, 0,
            66, 0, 1, 0, 1, 0, 0, 0, 0x85, 0, 1, 0, 1, 0, 0, 0,
            0x9C, 0, 1, 0, 1, 0, 0, 0 }),
            "Post-construction World capability refresh must retain required UI wrappers");
        // The real .58 startup reports kind 7 after construction but before map-ready.
        await zone.SendAsync(new PacketWriter(51826).Byte(7).U32(uint.MaxValue).U32(0).U32(0).U16(0).Build(), cancellation.Token);
        // A repeated 43672 must not inject another map notice or reset the completed queue.
        await zone.SendAsync(new PacketWriter(43672).Build(), cancellation.Token);
        await zone.SendAsync(new PacketWriter(15433).Build(), cancellation.Token);
        var readyControl = new PacketReader(await zone.ReadAsync(cancellation.Token));
        Require(readyControl.U16() == 63709 && readyControl.U32() == characterId
            && readyControl.U32() == 0x21000000 && readyControl.Byte() == 4,
            "Scene ready must update the selected actor's control flags before derived stats and migration");
        readyControl.End();
        Require((await zone.ReadAsync(cancellation.Token)).SequenceEqual(new byte[]
        { 0x7F, 0x88, 11, 0, 0, 0, 0, 0, 1, 0, 1, 0, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }),
            "Scene ready must supply AK/GP/LP gates before derived stats and migration");
        var initialStats = new PacketReader(await zone.ReadAsync(cancellation.Token));
        Require(initialStats.U16() == 8825 && initialStats.Remaining == 54,
            "Own-player derived stats must arrive after construction and before MigrationDone");
        initialStats.Raw(20);
        Require(initialStats.U32() == BitConverter.SingleToUInt32Bits(150f), "Base critical damage must encode 150 percent");
        initialStats.U32();
        Require(initialStats.U32() == BitConverter.SingleToUInt32Bits(100f), "Second local baseline percentage differs");
        initialStats.U16();
        var expectedRate = BitConverter.UInt32BitsToSingle(skillsEnabled ? 0x4109999Au : 0x41000000u) * 100f;
        Require(initialStats.U32() == BitConverter.SingleToUInt32Bits(expectedRate)
            && initialStats.U32() == BitConverter.SingleToUInt32Bits(100f),
            "Base rate and percentage must retain their separate wire encodings");
        initialStats.Raw(12); initialStats.End();
        var rateProfile = new CharacterProgressStore(store.DatabasePath).GetOrCreate(ownedCharacter);
        var initialPanel = new Dictionary<ushort, byte[]>();
        var migration = await zone.ReadAsync(cancellation.Token);
        while (BinaryPrimitives.ReadUInt16LittleEndian(migration) == ActorStatePackets.PropertyAbsoluteMessage)
        {
            var property = new PacketReader(migration);
            property.U16();
            Require(property.U32() == characterId, "Pre-migration panel property names a foreign actor");
            var key = property.U16();
            Require(key is >= 1072 and <= 1342 && float.IsFinite(BitConverter.UInt32BitsToSingle(property.U32()))
                && property.Byte() == 0 && initialPanel.TryAdd(key, migration), "Invalid or repeated pre-migration panel property");
            property.End();
            migration = await zone.ReadAsync(cancellation.Token);
        }
        foreach (var ratePacket in PlayerPanelAttributePackets.DerivedAttributeRates(characterId, rateProfile))
            Require(initialPanel.TryGetValue(BinaryPrimitives.ReadUInt16LittleEndian(ratePacket.AsSpan(6)), out var actualRate)
                && actualRate.SequenceEqual(ratePacket), "Persisted equipment attribute rates differ before migration");
        Require(initialPanel.ContainsKey(1078) && migration.SequenceEqual(new byte[] { 0xB7, 0xD9, 1, 0, 0, 0 }),
            "Migration completed early or repeated initialization reset the player's state");
        var ownSpeed = new PacketReader(await zone.ReadAsync(cancellation.Token));
        Require(ownSpeed.U16() == ActorStatePackets.PropertyAbsoluteMessage && ownSpeed.U32() == characterId
            && ownSpeed.U16() == ActorStatePackets.MovementSpeedProperty
            && ownSpeed.U32() == BitConverter.SingleToUInt32Bits(expectedRate) && ownSpeed.Byte() == 0,
            "Scene entry omitted the own-player baseline movement speed");
        ownSpeed.End();
        var biology = new PacketReader(await zone.ReadAsync(cancellation.Token));
        Require(biology.U16() == 36124 && biology.U32() == 0xC0000000 && biology.U16() == 40325,
            "Local scene biology must be created after migration with its own runtime identity");
        Require(biology.Byte() == 0 && biology.U32() == BitConverter.SingleToUInt32Bits(476.198f)
            && biology.U32() == BitConverter.SingleToUInt32Bits(437.207f),
            "Local scene biology did not use its source placement");
        biology.Raw(55);
        Require(biology.Raw(3).SequenceEqual(new byte[] { 0x93, 0, 0 })
            && biology.U32() == 1 && biology.U32() == 1
            && biology.U32() == 5 && biology.U32() == 0x80000003,
            "Scene creation dropped source interaction type or the offensive-target runtime flag");
        biology.End();
        if (skillsEnabled && databaseTarget?.IsPostgres == true) return; // This group qualifies initialization; canonical gathering has a separate fixture.
        if (!mallEnabled && !itemUseEnabled && !skillsEnabled)
        {
            var beforeEidolonRequests = inventory.Get(ownedCharacter.AccountId, ownedCharacter.Id);
            foreach (var request in new[]
            {
                new PacketWriter(13189).U16(0).U16(1).Build(),
                new PacketWriter(57211).U32(116).U16(0).U16(0).U16(0)
                    .U16(0).U16(0).U16(0).U16(0).U16(0).U16(0).Build(),
                new PacketWriter(52390).U16(1).Build(),
                new PacketWriter(12176).Build(),
                new PacketWriter(26951).U16(116).Build()
            })
            {
                await zone.SendAsync(request, cancellation.Token);
                Require((await zone.ReadAsync(cancellation.Token)).SequenceEqual(
                    RequestFailurePackets.Failure(BinaryPrimitives.ReadUInt16LittleEndian(request))),
                    "Unverified eidolon adapter did not return the explicit local failure response.");
            }
            Require(inventory.Get(ownedCharacter.AccountId, ownedCharacter.Id).Items.SequenceEqual(beforeEidolonRequests.Items),
                "Unverified eidolon messages changed inventory.");
        }
        await zone.SendAsync(new PacketWriter(18447).U32(0xC0000000).Build(), cancellation.Token);
        await zone.SendAsync(new PacketWriter(18447).U32(0).Build(), cancellation.Token);
        var hpBeforeUnsupportedCombat = new CharacterProgressStore(store.DatabasePath).GetOrCreate(ownedCharacter).CurrentHp;
        await zone.SendAsync(new PacketWriter(CombatRequests.TargetedSkillMessage)
            .U16(51501).U32(0xC0000000).U16(0).Build(), cancellation.Token);
        Require((await zone.ReadAsync(cancellation.Token)).SequenceEqual(
                TargetedSkillFailurePackets.Refused(51501)),
            "An unmapped skill must release native skill UI and action waiting without a successful cast.");
        Require(new CharacterProgressStore(store.DatabasePath).GetOrCreate(ownedCharacter).CurrentHp == hpBeforeUnsupportedCombat,
            "A refused skill changed persisted HP.");
        await world.SendAsync(new PacketWriter(22971).Build(), cancellation.Token);
        await world.SendAsync(new PacketWriter(14285).Build(), cancellation.Token);
        await world.SendAsync(new PacketWriter(7200).U16(0).String("").String("").Build(), cancellation.Token);
        Require((await world.ReadAsync(cancellation.Token)).SequenceEqual(new byte[] { 0x4C, 0x82, 0, 0 }),
            "Repeated capability and separate follow-up requests must not inject replies before the empty mall list");
        await world.SendAsync(new PacketWriter(1844).Build(), cancellation.Token);
        var balanceReply = new PacketReader(await world.ReadAsync(cancellation.Token));
        Require(balanceReply.U16() == 48600 && balanceReply.U32() == (mallEnabled ? 100u : 0u) && balanceReply.U32() == 0,
            "Authenticated main mall query must receive the owned local balance");
        balanceReply.End();
        foreach (var catalogVersion in new ushort[] { 0, 1, ushort.MaxValue })
        {
            await world.SendAsync(new PacketWriter(54370).U16(catalogVersion).Build(), cancellation.Token);
            foreach (var packet in mallEnabled ? ItemMallPackets.CatalogChunks(mallCatalog) : [ItemMallPackets.EmptyCatalog()])
                Require((await world.ReadAsync(cancellation.Token)).SequenceEqual(packet),
                    "Mall reopen/version queries must complete every owned local catalog batch");
        }
        if (mallEnabled)
        {
            await world.SendAsync(new PacketWriter(25463).U16(101).U16(1).U16(3).U16(1)
                .String("").String("").String("").Build(), cancellation.Token);
            var stale = new PacketReader(await world.ReadAsync(cancellation.Token));
            Require(stale.U16() == 59851 && stale.U16() == 99 && stale.U32() == 100 && stale.U32() == 0,
                "Stale catalog purchase changed balance or left the native client pending");
            stale.End();
            await world.SendAsync(new PacketWriter(25463).U16(102).U16(1301).U16(3).U16(2)
                .String("").String("").String("").Build(), cancellation.Token);
            var purchased = new PacketReader(await world.ReadAsync(cancellation.Token));
            Require(purchased.U16() == 59851 && purchased.U16() == 0 && purchased.U32() == 85 && purchased.U32() == 0,
                "World mall purchase reply differs from committed balance");
            purchased.End();
            await world.SendAsync(new PacketWriter(7200).U16(0).String("").String("").Build(), cancellation.Token);
            var pending = new PacketReader(await world.ReadAsync(cancellation.Token));
            Require(pending.U16() == 33356 && pending.U16() == 1, "Purchased item did not appear in pending list");
            var deliveryId = pending.U32();
            Require(deliveryId != 0 && pending.U32() == 10534 && pending.U16() == 3 &&
                pending.String() == deliveryId.ToString("D10", System.Globalization.CultureInfo.InvariantCulture) &&
                pending.U32() == 0 && pending.U16() == 0, "Pending delivery fields differ");
            pending.End();
            await world.SendAsync(new PacketWriter(7200).U16(20)
                .String(deliveryId.ToString("D10")).String(deliveryId.ToString("D10")).Build(), cancellation.Token);
            Require((await world.ReadAsync(cancellation.Token)).SequenceEqual(ItemMallPackets.EmptyReceivableList()),
                "Cached pending rows were sent again and would duplicate the native client list");
            await world.SendAsync(new PacketWriter(43615).U32(deliveryId).Build(), cancellation.Token);
            await CheckSlot(0, 2, 10534, 3);
            var claimed = new PacketReader(await world.ReadAsync(cancellation.Token));
            Require(claimed.U16() == 46355 && claimed.U16() == 0 && claimed.U32() == deliveryId,
                "Claim did not acknowledge the delivered local order");
            claimed.End();
            await world.SendAsync(new PacketWriter(43615).U32(deliveryId).Build(), cancellation.Token);
            var mallReplay = new PacketReader(await world.ReadAsync(cancellation.Token));
            Require(mallReplay.U16() == 46355 && mallReplay.U16() == 99 && mallReplay.U32() == deliveryId, "Claim replay succeeded");
            mallReplay.End();
            await world.SendAsync(new PacketWriter(7200).U16(0).String("").String("").Build(), cancellation.Token);
            Require((await world.ReadAsync(cancellation.Token)).SequenceEqual(ItemMallPackets.EmptyReceivableList()),
                "Claimed item remained in the owned pending list");
            Require(mall!.GetBalance(ownedCharacter.AccountId).Primary == 85 && mall.Pending(ownedCharacter.AccountId).Count == 0,
                "TCP mall state did not persist");
            // Real .58 puts newer deliveries at the front, then sends oldest tail / newest head.
            // Keep the window open across eight buys: each first delta must show exactly the new order.
            var nativeCache = new List<uint>();
            for (var index = 0; index < 8; index++)
            {
                await world.SendAsync(new PacketWriter(25463).U16(102).U16(1301).U16(1).U16(2)
                    .String("").String("").String("").Build(), cancellation.Token);
                var nextPurchase = new PacketReader(await world.ReadAsync(cancellation.Token));
                Require(nextPurchase.U16() == 59851 && nextPurchase.U16() == 0 &&
                    nextPurchase.U32() == 85u - 5u * (uint)(index + 1) && nextPurchase.U32() == 0,
                    "Continuous TCP purchase did not debit exactly once.");
                nextPurchase.End();
                await world.SendAsync(new PacketWriter(7200).U16((ushort)(21 - nativeCache.Count))
                    .String(nativeCache.Count == 0 ? "" : nativeCache[^1].ToString("D10"))
                    .String(nativeCache.Count == 0 ? "" : nativeCache[0].ToString("D10")).Build(), cancellation.Token);
                var delta = new PacketReader(await world.ReadAsync(cancellation.Token));
                Require(delta.U16() == 33356 && delta.U16() == 1,
                    "New delivery became invisible after two purchases until the native window reopened.");
                var nextId = delta.U32();
                Require(nextId != 0 && (nativeCache.Count == 0 || nextId > nativeCache[0]) &&
                    delta.U32() == 10534 && delta.U16() == 1 && delta.String() == nextId.ToString("D10") &&
                    delta.U32() == 0 && delta.U16() == 0, "Incremental delivery repeated an old order or changed quantity.");
                delta.End();
                nativeCache.Insert(0, nextId);
                await world.SendAsync(new PacketWriter(7200).U16((ushort)(21 - nativeCache.Count))
                    .String(nativeCache[^1].ToString("D10")).String(nativeCache[0].ToString("D10")).Build(), cancellation.Token);
                Require((await world.ReadAsync(cancellation.Token)).SequenceEqual(ItemMallPackets.EmptyReceivableList()),
                    "Repeated native query duplicated deliveries in the temporary list.");
            }
            Require(mall.Pending(ownedCharacter.AccountId).Select(row => row.Id).SequenceEqual(nativeCache),
                "Displayed TCP orders differ from the actual persisted pending orders.");
            ushort claimedQuantity = 3;
            foreach (var nextId in nativeCache)
            {
                await world.SendAsync(new PacketWriter(43615).U32(nextId).Build(), cancellation.Token);
                await CheckSlot(0, 2, 10534, ++claimedQuantity);
                var nextClaim = new PacketReader(await world.ReadAsync(cancellation.Token));
                Require(nextClaim.U16() == 46355 && nextClaim.U16() == 0 && nextClaim.U32() == nextId,
                    "Continuous pending order did not claim exactly once.");
                nextClaim.End();
            }
            Require(mall.GetBalance(ownedCharacter.AccountId).Primary == 45 && mall.Pending(ownedCharacter.AccountId).Count == 0,
                "Continuous TCP buy/query/claim changed persisted debit or retained delivered orders.");
            // Remove the purchased test stack so the existing move/equipment regressions remain independent.
            await zone.SendAsync(new PacketWriter(36629).U16(0).U16(2).U16(0).U16(0).Build(), cancellation.Token);
            await CheckSlot(0, 2, 0, 0);
        }
        // Native .58 emits this finite relative-height report immediately before its jump request.
        // It must not inject an independent reply ahead of the short skill-action response.
        // Grounded roofs and water report signed offsets; preserve them through all four replies.
        var jumpRoofHeight = jumpOrigin;
        await zone.SendAsync(new PacketWriter(36684).U32(BitConverter.SingleToUInt32Bits(jumpRoofHeight)).Build(), cancellation.Token);
        await zone.SendAsync(new PacketWriter(41097).U16(62005)
            .U32(BitConverter.SingleToUInt32Bits(1.25f)).U16(0).Build(), cancellation.Token);
        await CheckJumpSkillSequence(1, 62005, jumpRoofHeight);
        var jumpReply = new PacketReader(await zone.ReadAsync(cancellation.Token));
        Require(jumpReply.U16() == 47983 && jumpReply.U32() == characterId,
            "Ground-jump response must target the character selected by the Zone ticket");
        Require(jumpReply.U32() == BitConverter.SingleToUInt32Bits(jumpRoofHeight)
            && jumpReply.U32() == BitConverter.SingleToUInt32Bits(0.88f)
            && jumpReply.U32() == BitConverter.SingleToUInt32Bits(0.88f) && jumpReply.U16() == 4,
            "Ground-jump response must align the observed ordinary mode and ground parameters");
        jumpReply.End();
        await Task.Delay(100, cancellation.Token);
        await zone.SendAsync(new PacketWriter(36684).U32(BitConverter.SingleToUInt32Bits(jumpRoofHeight + 1.365f)).Build(), cancellation.Token);
        await zone.SendAsync(new PacketWriter(41097).U16(62006)
            .U32(BitConverter.SingleToUInt32Bits(1.25f)).U16(0).Build(), cancellation.Token);
        await CheckJumpSkillSequence(2, 62006, jumpRoofHeight + 1.365f);
        var airJumpReply = new PacketReader(await zone.ReadAsync(cancellation.Token));
        Require(airJumpReply.U16() == 47983 && airJumpReply.U32() == characterId
            && airJumpReply.U32() == BitConverter.SingleToUInt32Bits(jumpRoofHeight + 1.365f),
            "Second jump must keep the authenticated actor and consume the preceding height report");
        var airParameter = BitConverter.UInt32BitsToSingle(airJumpReply.U32());
        Require(float.IsFinite(airParameter) && airParameter >= 0.88f && airParameter <= 1.76f
            && airJumpReply.U32() == BitConverter.SingleToUInt32Bits(airParameter) && airJumpReply.U16() == 4,
            "Second jump must use bounded ordinary motion with a positive activation parameter");
        airJumpReply.End();
        foreach (var (skillId, field16) in new (ushort, ushort)[] { (62006, 0), (62005, 0), (62005, 1), (62007, 0) })
        {
            await zone.SendAsync(new PacketWriter(36684).U32(BitConverter.SingleToUInt32Bits(0f)).Build(), cancellation.Token);
            await zone.SendAsync(new PacketWriter(41097).U16(skillId)
                .U32(BitConverter.SingleToUInt32Bits(1.25f)).U16(field16).Build(), cancellation.Token);
            var rejectedSkill = new PacketReader(await zone.ReadAsync(cancellation.Token));
            Require(rejectedSkill.U16() == 1978 && rejectedSkill.U32() == 41097 && rejectedSkill.U32() == 0,
                "Third jumps, forged airborne ground jumps and unsupported variants must receive a native failure");
            rejectedSkill.End();
        }
        var movementRequest = new PacketWriter(46982)
            .U32(BitConverter.SingleToUInt32Bits(466.198f)).U32(BitConverter.SingleToUInt32Bits(437.207f))
            .U32(BitConverter.SingleToUInt32Bits(467.198f)).U32(BitConverter.SingleToUInt32Bits(437.707f))
            .U16(0).U16(1570).U16(0).U32(0).Build();
        await zone.SendAsync(movementRequest, cancellation.Token);
        var movementAck = new PacketReader(await zone.ReadAsync(cancellation.Token));
        Require(movementAck.U16() == 65238 && movementAck.U32() == characterId,
            "Movement acknowledgement is not bound to the selected actor");
        Require(movementAck.U32() == BitConverter.SingleToUInt32Bits(466.198f)
            && movementAck.U32() == BitConverter.SingleToUInt32Bits(437.207f),
            "Movement acknowledgement must confirm source XY rather than teleport to the target");
        movementAck.End();
        foreach (byte actionKind in new byte[] { 4, 5, 6 })
        {
            await zone.SendAsync(new PacketWriter(51826).Byte(actionKind).U32(0).U32(0).U32(0).U16(0).Build(), cancellation.Token);
            var rejectedAction = new PacketReader(await zone.ReadAsync(cancellation.Token));
            Require(rejectedAction.U16() == 1978 && rejectedAction.U32() == 51826 && rejectedAction.U32() == 0,
                "Unsupported player action must complete the client's native failure path");
            rejectedAction.End();
            await zone.SendAsync(movementRequest, cancellation.Token);
            var nextMovementAck = new PacketReader(await zone.ReadAsync(cancellation.Token));
            Require(nextMovementAck.U16() == 65238 && nextMovementAck.U32() == characterId,
                "The Zone connection did not continue receiving movement after rejecting an action");
            nextMovementAck.Raw(8); nextMovementAck.End();
        }
        var unchangedProgress = new CharacterProgressStore(store.DatabasePath).GetOrCreate(ownedCharacter);
        Require(unchangedProgress.ActorFlags == loadingProfile.ActorFlags && unchangedProgress.MaxHp == loadingProfile.MaxHp
            && unchangedProgress.CurrentHp == loadingProfile.CurrentHp && unchangedProgress.Level == loadingProfile.Level,
            "Initialization or rejected player actions changed persisted progress");
        // A second view cannot discard items from slots it has not seen after the first view changes them.
        await world.SendAsync(new PacketWriter(5749).U32(characterId).String("").Byte(0).Build(), cancellation.Token);
        var duplicateRedirect = new PacketReader(await world.ReadAsync(cancellation.Token));
        Require(duplicateRedirect.U16() == 56472, "Duplicate selection redirect missing");
        using var duplicateClient = new TcpClient();
        await duplicateClient.ConnectAsync(IPAddress.Loopback, zonePort, cancellation.Token);
        var duplicateZone = await Peer.OpenAsync(duplicateClient.GetStream(), cancellation.Token);
        await duplicateZone.SendAsync(new PacketWriter(56142).Raw(duplicateRedirect.Raw(22)).Build(), cancellation.Token);
        try { await duplicateZone.ReadAsync(cancellation.Token); throw new InvalidOperationException("Two simultaneous Zone views were accepted"); }
        catch (EndOfStreamException) { }
        // A real transport operation sends the client's ACK before authoritative per-slot updates.
        await zone.SendAsync(new PacketWriter(54095).U16(0).U16(0).U16(0).U16(0).U16(1).U16(0).Build(), cancellation.Token);
        var moveAck = new PacketReader(await zone.ReadAsync(cancellation.Token));
        Require(moveAck.U16() == 45251, "Move ACK must precede updates");
        moveAck.Raw(12); Require(moveAck.Byte() == 1, "Valid merge was rejected"); moveAck.End();
        await CheckSlot(0, 0, 0, 0);
        await CheckSlot(0, 1, 10534, 50);
        Require(inventory.Get(accountId, characterId).Items.Single(i => i.ContainerId == 0 && i.Slot == 1).Quantity == 50,
            "TCP merge did not commit its authoritative quantity");
        await zone.SendAsync(new PacketWriter(50553).U16(1).U16(0).U16(2).U16(0).U16(10).U16(0).Build(), cancellation.Token);
        await CheckSlot(0, 1, 10534, 40);
        await CheckSlot(0, 2, 10534, 10);
        await zone.SendAsync(new PacketWriter(54095).U16(1).U16(2).U16(0).U16(0).U16(4).U16(0).Build(), cancellation.Token);
        var unequipAck = new PacketReader(await zone.ReadAsync(cancellation.Token));
        Require(unequipAck.U16() == 45251, "Unequip ACK missing");
        unequipAck.Raw(12); Require(unequipAck.Byte() == 1, "Known equipment could not enter the bag"); unequipAck.End();
        await CheckSlot(0, 4, 10067, 1);
        await CheckSlot(1, 2, 0, 0);
        await zone.SendAsync(new PacketWriter(54095).U16(0).U16(4).U16(0).U16(1).U16(ushort.MaxValue).U16(0).Build(), cancellation.Token);
        var equipAck = new PacketReader(await zone.ReadAsync(cancellation.Token));
        Require(equipAck.U16() == 45251, "Equip ACK missing");
        Require(equipAck.U16() == 0 && equipAck.U16() == 4 && equipAck.U16() == 0
            && equipAck.U16() == 1 && equipAck.U16() == 2 && equipAck.U16() == 0,
            "Automatic equipment ACK must replace the sentinel with the authoritative equipment slot");
        Require(equipAck.Byte() == 1, "Known equipment could not return to its slot"); equipAck.End();
        await CheckSlot(0, 4, 0, 0);
        await CheckSlot(1, 2, 10067, 1);
        await zone.SendAsync(new PacketWriter(54095).U16(0).U16(1).U16(0).U16(1).U16(ushort.MaxValue).U16(0).Build(), cancellation.Token);
        var rejectedAutoEquip = new PacketReader(await zone.ReadAsync(cancellation.Token));
        Require(rejectedAutoEquip.U16() == 45251, "Rejected automatic equipment left client pending");
        Require(rejectedAutoEquip.U16() == 0 && rejectedAutoEquip.U16() == 1 && rejectedAutoEquip.U16() == 0
            && rejectedAutoEquip.U16() == 1 && rejectedAutoEquip.U16() == ushort.MaxValue && rejectedAutoEquip.U16() == 0
            && rejectedAutoEquip.Byte() == 0,
            "Unknown equipment slot must fail with the original request address");
        rejectedAutoEquip.End();
        await CheckSlot(0, 1, 10534, 40);
        await zone.SendAsync(new PacketWriter(54095).U16(0).U16(1).U16(0).U16(0).U16(99).U16(0).Build(), cancellation.Token);
        var rejectedAck = new PacketReader(await zone.ReadAsync(cancellation.Token));
        Require(rejectedAck.U16() == 45251, "Rejected drag left client pending");
        rejectedAck.Raw(12); Require(rejectedAck.Byte() == 0, "Invalid slot was accepted"); rejectedAck.End();
        await CheckSlot(0, 1, 10534, 40);
        await zone.SendAsync(new PacketWriter(36629).U16(0).U16(2).U16(0).U16(0).Build(), cancellation.Token);
        await CheckSlot(0, 2, 0, 0);
        Require(inventory.Get(accountId, characterId).Items.Count == (itemUseEnabled ? 3 : 2), "Whole-stack discard did not persist");

        async Task CheckJumpSkillSequence(uint castId, ushort skillId, float height)
        {
            var start = new PacketReader(await zone.ReadAsync(cancellation.Token));
            Require(start.U16() == 40994 && start.U16() == skillId && start.U32() == 0 && start.U32() == 0
                && start.Byte() == 1 && start.Byte() == 0, "Jump skill start must precede its animation");
            start.End();
            var action = new PacketReader(await zone.ReadAsync(cancellation.Token));
            Require(action.U16() == 16863 && action.U32() == castId && action.U32() == 0
                && action.U16() == skillId && action.U32() == 0, "Jump cast sequence or empty target differs");
            Require(action.U32() == BitConverter.SingleToUInt32Bits(466.198f)
                && action.U32() == BitConverter.SingleToUInt32Bits(437.207f)
                && action.U32() == BitConverter.SingleToUInt32Bits(height)
                && action.U32() == (skillId == 62005 ? 602u : 603u),
                "Jump skill animation must use own scene context and distinguish first/second jump");
            Require(action.U16() == 0 && action.U16() == 0 && action.Byte() == 0
                && action.Byte() == 0 && action.Byte() == 0, "Jump skill action must not fabricate effect lists");
            action.End();
            var result = new PacketReader(await zone.ReadAsync(cancellation.Token));
            Require(result.U16() == 8941 && result.U16() == skillId && result.U32() == characterId
                && result.U32() == characterId && result.U32() == 0 && result.U32() == 1 && result.U32() == 0
                && result.Byte() == 0 && result.Byte() == 1,
                "Jump skill result must retain the owned actor and no-damage fields before air motion");
            result.End();
        }
        async Task CheckSlot(ushort kind, ushort slot, uint template, ushort quantity)
        {
            var update = new PacketReader(await zone.ReadAsync(cancellation.Token));
            Require(update.U16() == 17962 && update.U16() == kind && update.U16() == 0 && update.U16() == slot,
                "Authoritative slot address differs");
            Require(update.U32() == template, "Authoritative slot template differs");
            if (template != 0)
            {
                Require(update.U16() == quantity, "Authoritative slot quantity differs");
                update.U16(); update.String(); update.Byte();
                Require(update.Raw(7).SequenceEqual(new byte[] { 1, 0, 0, 0x40, 0, 0, 0 }), "Item optional mask differs");
                Require(update.U32() == uint.MaxValue && update.U16() == 1, "Item constructor defaults differ");
            }
            update.End();
        }
        static void CheckCompletion(byte[] payload)
        {
            var completion = new PacketReader(payload);
            Require(completion.U16() == 60647 && completion.Byte() == 2 && completion.Byte() == 0 && completion.U32() == 7,
                "Character list completion shape differs");
            Require(completion.U16() == 1 && completion.U16() == 1 && completion.U32() == 120,
                "Encyclopedia content threshold must be present before UI construction");
            Require(completion.U16() == 2 && completion.U16() == 1 && completion.U32() == 1,
                "Main mall button capability must be present before UI construction");
            Require(completion.U16() == 21 && completion.U16() == 1 && completion.U32() == 1,
                "Normal/mall character tabs must be enabled before UI construction");
            Require(completion.U16() == 65 && completion.U16() == 1 && completion.U32() == 1,
                "Appearance capability must be enabled before UI construction");
            Require(completion.U16() == 66 && completion.U16() == 1 && completion.U32() == 1,
                "Encyclopedia special-currency entries must be enabled before UI construction");
            Require(completion.U16() == 133 && completion.U16() == 1 && completion.U32() == 1,
                "Required UI capability 133 is missing, leaving null equipment wrappers");
            Require(completion.U16() == 156 && completion.U16() == 1 && completion.U32() == 1,
                "Origin helper capability must be enabled before UI construction");
            completion.End();
        }
        // Interest changes run while no input is arriving, and ordinary ACKs precede scene updates.
        await MoveObserver(900, 437.207f);
        var departed = new PacketReader(await zone.ReadAsync(cancellation.Token));
        Require(departed.U16() == 34024 && departed.U32() == 0xC0000000,
            "Leaving interest range did not remove the biology actor on the background tick");
        departed.End();
        await MoveObserver(466.198f, 437.207f);
        var reentered = new PacketReader(await zone.ReadAsync(cancellation.Token));
        Require(reentered.U16() == 36124 && reentered.U32() == 0xC0000000 && reentered.U16() == 40325,
            "Re-entering interest range changed the template or runtime actor identity");
        reentered.Raw(reentered.Remaining); reentered.End();

        if (itemUseEnabled)
        {
            byte[] Use(uint template = 10534, uint target = 0, string parameter = "") =>
                new PacketWriter(21783).U16(0).U16(0).U16(1).U32(target).U32(template)
                    .String(parameter).U16(0).U16(0).U16(0).Build();
            // Wrong templates, foreign targets, opaque context and the unconfirmed batch path
            // all resynchronize the current slot and leave both item quantity and HP unchanged.
            foreach (var invalid in new[]
            {
                Use(template: 10067), Use(target: uint.MaxValue), Use(parameter: "opaque"),
                new PacketWriter(5016).U16(0).U16(0).U16(1).U32(0).U32(10534).U32(2).String("").Build()
            })
            {
                await zone.SendAsync(invalid, cancellation.Token);
                await CheckSlot(0, 1, 10534, 40);
            }
            Require(new CharacterProgressStore(store.DatabasePath).GetOrCreate(ownedCharacter).CurrentHp == 100,
                "Rejected item uses modified HP");
            await zone.SendAsync(Use(), cancellation.Token);
            await CheckSlot(0, 1, 10534, 39);
            var addedBuff = new PacketReader(await zone.ReadAsync(cancellation.Token));
            Require(addedBuff.U16() == 17501 && addedBuff.U32() == characterId && addedBuff.U32() == 35001
                && addedBuff.U32() == checked((uint)(recoveryInterval / 50)) && addedBuff.Byte() == 1 && addedBuff.U16() == 1 && addedBuff.U32() == 0
                && addedBuff.U16() == 1 && addedBuff.U16() == ushort.MaxValue && addedBuff.U32() == characterId
                && addedBuff.U32() == 0 && addedBuff.Byte() == 0,
                "Committed use must apply its buff with two seconds remaining and the native source key");
            addedBuff.End();
            Require(new CharacterProgressStore(store.DatabasePath).GetOrCreate(ownedCharacter).CurrentHp == 100,
                "Using an over-time potion healed immediately");
            await zone.SendAsync(Use(), cancellation.Token);
            await CheckSlot(0, 1, 10534, 39);
            for (var tick = 0; tick < 2; tick++)
            {
                var heal = new PacketReader(await zone.ReadAsync(cancellation.Token));
                Require(heal.U16() == 53742 && heal.U32() == characterId && heal.U16() == 0 && heal.U32() == 50,
                    "Committed HP ticks did not reach the owned actor through the native delta message");
                heal.End();
                var number = new PacketReader(await zone.ReadAsync(cancellation.Token));
                Require(number.U16() == 219 && number.U32() == 0 && number.U32() == characterId
                    && number.U32() == 50 && number.U16() == 0x8200 && number.U16() == ushort.MaxValue && number.U16() == 0,
                    "Actual committed healing must produce the native green direct-result number");
                number.End();
            }
            var removedBuff = new PacketReader(await zone.ReadAsync(cancellation.Token));
            Require(removedBuff.U16() == 28356 && removedBuff.U32() == characterId && removedBuff.U32() == 35001
                && removedBuff.Byte() == 2 && removedBuff.U32() == 0 && removedBuff.U32() == characterId && removedBuff.U32() == 0,
                "The buff must be removed after its final committed recovery and presentation");
            removedBuff.End();
            Require(new CharacterProgressStore(store.DatabasePath).GetOrCreate(ownedCharacter).CurrentHp == 200
                && new InventoryStore(store.DatabasePath, Define).Get(accountId, characterId).Items.Single(i => i.ContainerId == 0 && i.Slot == 1).Quantity == 39,
                "Timed healing or consumed quantity did not persist");
            // The same capability supports C21783 single use and C5016 batches.
            await zone.SendAsync(new PacketWriter(21783).U16(0).U16(0).U16(29).U32(0).U32(10535)
                .String("").U16(0).U16(0).U16(0).Build(), cancellation.Token);
            await CheckSlot(0, 29, 10535, 2);
            var currency = new PacketReader(await zone.ReadAsync(cancellation.Token));
            Require(currency.U16() == 30580 && currency.U16() == 7 && currency.U32() == 10 && currency.U32() == 0,
                "Normal currency use lost its committed absolute balance or inventory-first ordering");
            currency.End();
            await zone.SendAsync(new PacketWriter(5016).U16(0).U16(0).U16(29).U32(0).U32(10535).U32(2).String("").Build(), cancellation.Token);
            await CheckSlot(0, 29, 0, 0);
            currency = new PacketReader(await zone.ReadAsync(cancellation.Token));
            Require(currency.U16() == 30580 && currency.U16() == 7 && currency.U32() == 30 && currency.U32() == 0,
                "Batch currency did not share the normal route's durable ledger");
            currency.End();
            await MoveObserver(466.198f, 437.207f);
        }

        async Task MoveObserver(float x, float y)
        {
            await zone.SendAsync(new PacketWriter(46982).U32(BitConverter.SingleToUInt32Bits(x))
                .U32(BitConverter.SingleToUInt32Bits(y)).U32(BitConverter.SingleToUInt32Bits(x + 1))
                .U32(BitConverter.SingleToUInt32Bits(y)).U16(0).U16(1570).U16(0).U32(0).Build(), cancellation.Token);
            var acknowledgement = new PacketReader(await zone.ReadAsync(cancellation.Token));
            Require(acknowledgement.U16() == 65238 && acknowledgement.U32() == characterId,
                "Scene interest update overtook its source-position acknowledgement");
            acknowledgement.Raw(8); acknowledgement.End();
        }
        await zone.SendAsync(new PacketWriter(15433).Build(), cancellation.Token);
        await zone.SendAsync(new PacketWriter(43672).Build(), cancellation.Token);
        await zone.SendAsync(new PacketWriter(49132).Build(), cancellation.Token);
        try { await zone.ReadAsync(cancellation.Token); throw new InvalidOperationException("Initialization or completion was replayed"); }
        catch (EndOfStreamException) { }
        // A client cannot finish a new scene before receiving its selected player's data.
        await world.SendAsync(new PacketWriter(5749).U32(characterId).String("").Byte(0).Build(), cancellation.Token);
        var earlyRedirect = new PacketReader(await world.ReadAsync(cancellation.Token));
        Require(earlyRedirect.U16() == 56472, "New selected-character ticket missing");
        using var earlyClient = new TcpClient();
        await earlyClient.ConnectAsync(IPAddress.Loopback, zonePort, cancellation.Token);
        var earlyZone = await Peer.OpenAsync(earlyClient.GetStream(), cancellation.Token);
        await earlyZone.SendAsync(new PacketWriter(56142).Raw(earlyRedirect.Raw(22)).Build(), cancellation.Token);
        await earlyZone.ReadAsync(cancellation.Token);
        await earlyZone.SendAsync(new PacketWriter(15433).Build(), cancellation.Token);
        try { await earlyZone.ReadAsync(cancellation.Token); throw new InvalidOperationException("Uninitialized player received MigrationDone"); }
        catch (EndOfStreamException) { }
        using var zoneReplayClient = new TcpClient();
        await zoneReplayClient.ConnectAsync(IPAddress.Loopback, zonePort, cancellation.Token);
        var zoneReplay = await Peer.OpenAsync(zoneReplayClient.GetStream(), cancellation.Token);
        await zoneReplay.SendAsync(new PacketWriter(56142).Raw(zoneTicket).Build(), cancellation.Token);
        try { await zoneReplay.ReadAsync(cancellation.Token); throw new InvalidOperationException("Zone ticket replay was accepted"); }
        catch (EndOfStreamException) { }
        // A World ticket cannot authenticate Zone, and a different account cannot select this character.
        Require(server.Authentication.Accounts.Register(otherAccountName, "OtherSyntheticPassword1").Status == AccountRegistrationStatus.Success,
            "Other synthetic launcher registration failed");
        var otherLaunchToken = server.Authentication.AuthenticateAndIssue(otherAccountName, "OtherSyntheticPassword1").Token
            ?? throw new InvalidOperationException("Other synthetic launcher authentication failed");
        using var otherLoginClient = new TcpClient();
        await otherLoginClient.ConnectAsync(IPAddress.Loopback, loginPort, cancellation.Token);
        var otherLoginPeer = await Peer.OpenAsync(otherLoginClient.GetStream(), cancellation.Token);
        await otherLoginPeer.ReadAsync(cancellation.Token); // Login ready before SDK credentials.
        var otherLogin = new PacketWriter(8).String(otherAccountName).String(otherLaunchToken)
            .String("").String("").String("0").String("18.0.1.58").Build();
        await otherLoginPeer.SendAsync(otherLogin, cancellation.Token);
        await otherLoginPeer.ReadAsync(cancellation.Token);
        await otherLoginPeer.SendAsync(new PacketWriter(2).U16(1).String("").String("").Build(), cancellation.Token);
        var otherRedirect = new PacketReader(await otherLoginPeer.ReadAsync(cancellation.Token));
        Require(otherRedirect.U16() == 6, "Different account World redirect is missing");
        var otherTicket = otherRedirect.Raw(22); otherRedirect.End();
        using var wrongEndpointClient = new TcpClient();
        await wrongEndpointClient.ConnectAsync(IPAddress.Loopback, zonePort, cancellation.Token);
        var wrongEndpoint = await Peer.OpenAsync(wrongEndpointClient.GetStream(), cancellation.Token);
        await wrongEndpoint.SendAsync(new PacketWriter(56142).Raw(otherTicket).Build(), cancellation.Token);
        try { await wrongEndpoint.ReadAsync(cancellation.Token); throw new InvalidOperationException("World ticket authenticated Zone"); }
        catch (EndOfStreamException) { }
        using var otherWorldClient = new TcpClient();
        await otherWorldClient.ConnectAsync(IPAddress.Loopback, worldPort, cancellation.Token);
        var otherWorld = await Peer.OpenAsync(otherWorldClient.GetStream(), cancellation.Token);
        var otherWorldLogin = new PacketWriter(17100).Raw(otherTicket);
        for (var i = 0; i < 5; i++) otherWorldLogin.String("");
        await otherWorld.SendAsync(otherWorldLogin.Build(), cancellation.Token);
        Require((await otherWorld.ReadAsync(cancellation.Token)).SequenceEqual(CharacterPackets.SelectionAllowance(0)),
            "Another account received the wrong creation allowance");
        Require((await otherWorld.ReadAsync(cancellation.Token)).SequenceEqual(new byte[] { 0xE7, 0xEC, 0, 0 }),
            "Wrong endpoint destroyed the ticket or leaked another account's characters");
        CheckCompletion(await otherWorld.ReadAsync(cancellation.Token));
        await otherWorld.SendAsync(new PacketWriter(5749).U32(characterId).String("").Byte(0).Build(), cancellation.Token);
        try { await otherWorld.ReadAsync(cancellation.Token); throw new InvalidOperationException("Different account selected this character"); }
        catch (EndOfStreamException) { }
        // A world ticket can only be redeemed once.
        using var replayClient = new TcpClient();
        await replayClient.ConnectAsync(IPAddress.Loopback, worldPort, cancellation.Token);
        var replay = await Peer.OpenAsync(replayClient.GetStream(), cancellation.Token);
        await replay.SendAsync(worldLogin.Build(), cancellation.Token);
        try { await replay.ReadAsync(cancellation.Token); throw new InvalidOperationException("Ticket replay received a response"); }
        catch (EndOfStreamException) { }
    }
    finally
    {
        cancellation.Cancel();
        await running;
    }
}

static int FreePort()
{
    var listener = new TcpListener(IPAddress.Loopback, 0);
    listener.Start(); var port = ((IPEndPoint)listener.LocalEndpoint).Port; listener.Stop(); return port;
}

static void Require(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

static void Expect<T>(Action action) where T : Exception
{
    try { action(); }
    catch (T) { return; }
    throw new InvalidOperationException($"Expected {typeof(T).Name}");
}

sealed class Peer(Stream stream, byte[] key)
{
    private readonly Rc4 sending = new(key);
    private readonly Rc4 receiving = new(key);

    public static async Task<Peer> OpenAsync(Stream stream, CancellationToken token)
    {
        var header = new byte[8]; await stream.ReadExactlyAsync(header, token);
        var modulus = new byte[BinaryPrimitives.ReadUInt32LittleEndian(header)];
        var exponent = new byte[BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(4))];
        await stream.ReadExactlyAsync(modulus, token); await stream.ReadExactlyAsync(exponent, token);
        using var rsa = RSA.Create();
        rsa.ImportParameters(new RSAParameters { Modulus = modulus, Exponent = exponent });
        byte[] key = [1, 2, 3, 4, 5];
        var encrypted = rsa.Encrypt(key, RSAEncryptionPadding.Pkcs1);
        // Deliberately split the RSA response to exercise TCP partial reads.
        await stream.WriteAsync(encrypted.AsMemory(0, 17), token);
        await stream.WriteAsync(encrypted.AsMemory(17), token);
        return new Peer(stream, key);
    }

    public async Task SendAsync(byte[] payload, CancellationToken token)
    {
        var frame = new byte[payload.Length + 2];
        BinaryPrimitives.WriteUInt16LittleEndian(frame, (ushort)payload.Length);
        payload.CopyTo(frame, 2); sending.Transform(frame.AsSpan(2));
        await stream.WriteAsync(frame.AsMemory(0, 1), token);
        await stream.WriteAsync(frame.AsMemory(1, 3), token);
        await stream.WriteAsync(frame.AsMemory(4), token);
    }

    public async Task<byte[]> ReadAsync(CancellationToken token, bool includeBuffRemovalRefresh = false,
        bool includeEconomicNotifications = false)
    {
        while (true)
        {
            var header = new byte[2]; await stream.ReadExactlyAsync(header, token);
            var payload = new byte[BinaryPrimitives.ReadUInt16LittleEndian(header)];
            await stream.ReadExactlyAsync(payload, token); receiving.Transform(payload);
            // Economic/combat notifications are verified separately by PlayerNotificationTests.
            // These transport scenarios assert state packet ordering while both providers emit the same logs.
            if (!includeEconomicNotifications && payload.Length > 2 && BinaryPrimitives.ReadUInt16LittleEndian(payload) == ChannelTextPackets.Message
                && payload[2] is >= 12 and <= 16) continue;
            if (!includeEconomicNotifications && payload.Length == 20
                && BinaryPrimitives.ReadUInt16LittleEndian(payload) == GroundTreasurePackets.PickUpOkMessage) continue;
            // The deferred empty-window UI reconciliation was added after this state fixture.
            // Its exact identity/revision and timer order are covered by ItemBuffSessionTests.
            if (!includeBuffRemovalRefresh && payload.Length == 15 && BinaryPrimitives.ReadUInt16LittleEndian(payload) == 28336
                && BinaryPrimitives.ReadUInt32LittleEndian(payload.AsSpan(11)) == 0) continue;
            return payload;
        }
    }
}
