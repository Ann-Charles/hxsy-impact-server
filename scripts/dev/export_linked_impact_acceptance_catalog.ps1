param(
 [Parameter(Mandatory)][string]$RunDirectory,
 [Parameter(Mandatory)][string]$FleetEvidence,
 [Parameter(Mandatory)][string]$ParentReview,
 [Parameter(Mandatory)][uint16]$Child,
 [Parameter(Mandatory)][string]$Output,
 [string]$Database='work/runtime/sqlite/impact_client_18_0_1_58_idx_f6ca849d0efe.db'
)
$ErrorActionPreference='Stop'
if(Test-Path -LiteralPath $Output){throw 'Preserve existing Catalog proof'}
$wrapper=Get-Content -LiteralPath (Join-Path $RunDirectory 'wrapper-batch.json') -Raw | ConvertFrom-Json
$setup=Get-Content -LiteralPath (Join-Path $RunDirectory 'setup.json') -Raw | ConvertFrom-Json
$review=Get-Content -LiteralPath $ParentReview -Raw | ConvertFrom-Json
if($wrapper.ExitCode -ne 0 -or $review.Records.Count -ne 1 -or $review.Records[0].Status -ne '已通过'){throw 'An actual completed run and independently passed parent are required'}
$timing=$review.Audit.Timing
$parentId=[uint16]$review.Records[0].SkillId
$fleet=Get-Content -LiteralPath $FleetEvidence -Raw | ConvertFrom-Json
$map=@($fleet.services | Where-Object role -eq 'map')
if($map.Count -ne 1){throw 'Unique original Map snapshot required'}
$bin=Split-Path -Parent $map[0].dll
$core=Join-Path $bin 'Impact.Gameplay.Core.dll'
if((Get-FileHash -LiteralPath $core -Algorithm SHA256).Hash -ne $wrapper.Core){throw 'Original native Core and read-only Catalog Core differ'}
$env:PATH=(Join-Path $bin 'runtimes/win-x64/native')+';'+$env:PATH
[void][System.Runtime.InteropServices.NativeLibrary]::Load((Join-Path $bin 'runtimes/win-x64/native/e_sqlite3.dll'))
foreach($file in Get-ChildItem -LiteralPath $bin -File -Filter '*.dll'){
 [void][System.Runtime.Loader.AssemblyLoadContext]::Default.LoadFromAssemblyPath($file.FullName)
}
[SQLitePCL.Batteries_V2]::Init()
$resources=[Impact.Server.Persistence.ClientData.ClientResourceCatalog]::new((Resolve-Path -LiteralPath $Database).Path,$setup.GameSha256,$setup.PackageIndexSha256)
$definitions=[Impact.Server.Persistence.ClientData.ClientTargetedSkillCatalog]::new($resources)
$programs=[Impact.Server.Persistence.ClientData.ClientCombatEffectProgramCatalog]::new([Impact.Server.Persistence.ClientData.ClientCombatEffectCatalog]::new($resources),[Impact.Server.Persistence.ClientData.CurrentSkillEffectCatalog]::new($resources))
$motions=[Impact.Server.Persistence.ClientData.ClientMotionCatalog]::new($resources)
[string]$reason=$null
$parent=$definitions.Get($parentId,[uint16]$timing.Registered,[ref]$reason)
if(!$parent){throw ('Parent definition unavailable: '+$reason)}
$childDefinition=$definitions.GetTriggered($Child,[uint16]$timing.Registered,[ref]$reason,$false)
if(!$childDefinition){throw ('Child definition unavailable: '+$reason)}
$link=$parent.RawFields[52].Split('$')
if($link.Count -ne 3 -or $link[0] -ne [string]$Child -or [int]$link[1] -le 0 -or $link[2] -ne '0'){throw 'Actual explicit impact link unavailable'}
$motion=$motions.Get($timing.Model,[int]$timing.Action).Definition
if(!$motion -or $motion.SourceSha256 -ne $timing.MotionSha256 -or $motion.Keys.Count -ne $motion.DeclaredKeyCount){throw 'Complete actual parent Motion identity unavailable'}
$hits=[Impact.Server.Domain.MotionTextKeyDefinition[]]@($motion.Keys | Where-Object { $_.Name.Contains('hit',[StringComparison]::Ordinal) } | Sort-Object TimeSeconds)
$ends=@($motion.Keys | Where-Object Name -eq 'end')
if($ends.Count -ne 1 -or $hits.Count -eq 0){throw 'Complete parent hit/end unavailable'}
$execution=$null
if(![Impact.Server.Domain.CandidatePlayerSkillHitExpansion]::TryCreate($parent,$hits,[ref]$execution,[ref]$reason)){throw ('Current parent expansion refused: '+$reason)}
$offsets=[TimeSpan[]]@($execution | ForEach-Object { [TimeSpan]::FromMilliseconds($_.Tenths*100L) })
$effectKeys=[bool[]]@($execution | ForEach-Object { [Impact.Server.Domain.CandidatePlayerSkillEffectTiming]::IsEffectKey($_.Name) })
$presentations=[Impact.Server.Domain.CurrentSkillResultPresentation[]]@($execution | ForEach-Object {
 $reaction=if($parent.ReactionFromMotion){[uint32]$_.Source.RawFields[8]}else{$parent.Presentation.ReactionSelector}
 [Impact.Server.Domain.CurrentSkillResultPresentation]::new($reaction,$parent.Presentation.Field56,[byte]0)
})
# The public shape qualifier reads only the current definition and complete
# timeline. This DTO has no actor/runtime authority; null unused offensive
# fields do not claim actual damage qualification or create business state.
$profile=[Impact.Server.Domain.ScenePlayerTargetSkillProfile]::new($parent,$null,$null,$offsets,0,0,$parent.MaximumRange,'Read-only complete current timeline shape proof only')
$profile.GetType().GetProperty('EffectKeys').SetValue($profile,$effectKeys)
$profile.GetType().GetProperty('CutPresentations').SetValue($profile,$presentations)
$profile.GetType().GetProperty('AnimationDuration').SetValue($profile,[TimeSpan]::FromSeconds($ends[0].TimeSeconds))
$fieldEvidence=[Impact.Server.Domain.CandidateLinkedImpactProjectile].Assembly.GetType('Impact.Server.Persistence.ClientData.ClientSpellFieldEvidence',$true)
$visualIndex=[int]$fieldEvidence.GetField('ExecutionProjectileVisualIndex',[Reflection.BindingFlags]'Static,NonPublic').GetRawConstantValue()
$pattern=[Impact.Server.Domain.CandidateLinkedImpactProjectile]::Read($profile,$childDefinition,$visualIndex)
$qualifier=$programs.CommandFactory.GetType().GetMethod('QualifyAttackTriggerGraph',[Reflection.BindingFlags]'Instance,Public,NonPublic')
if(!$qualifier){throw 'Exact current complete graph qualifier unavailable'}
$effects=@(foreach($id in $childDefinition.EffectIds){
 $found=$programs.Get([uint32]$id)
 if(!$found.Program -or $found.Program.Gaps.Count -ne 0){throw ('Current child root unavailable: '+$id)}
 $definition=$programs.GetDefinition([uint32]$id).Definition
 [void]$qualifier.Invoke($programs.CommandFactory,[object[]]@($definition))
 [ordered]@{Effect=[uint32]$id;Gaps=@($found.Program.Gaps);SourceSha256=$definition.SourceSha256;RawFields=@($definition.RawFields);Macros=@($definition.Macros|ForEach-Object{[ordered]@{Kind=$_.Kind;Slot=$_.SourceSlot;Parameters=@($_.Command.Parameters)}})}
})
function SpellView($definition){
 [ordered]@{Skill=[int]$definition.SkillId;Kind=[int]$definition.Kind;Flags=[string]$definition.DefinitionFlags;WeaponMask=$definition.WeaponMask;SpellGroup=$definition.SpellGroup;FormulaKey=$definition.FormulaKey;FormulaSha256=$definition.FormulaSha256;SpellSha256=$definition.SpellSha256;TargetMode=$definition.TargetMode;AreaShapeMode=$definition.AreaShapeMode;AreaShapeExtent=$definition.AreaShapeExtent;MaximumRange=$definition.MaximumRange;AnimationSelector=$definition.AnimationSelector;Damage=$definition.Damage;EffectIds=@($definition.EffectIds);RootEffects=$definition.RootEffects;AdditionalRootEffects=$definition.AdditionalRootEffects;RawFields=@($definition.RawFields)}
}
$proof=[ordered]@{GameSha256=$setup.GameSha256;PackageIndexSha256=$setup.PackageIndexSha256;CoreSha256=$wrapper.Core;CorePath=$core;Parent=(SpellView $parent);Child=(SpellView $childDefinition);ParentTiming=$timing;ParentMotion=$motion;HitOffsetsSeconds=@($offsets|ForEach-Object TotalSeconds);EffectKeys=@($effectKeys);ParentAnimationSeconds=$profile.AnimationDuration.TotalSeconds;CurrentPublicImpactQualified=$true;CompleteChildGraphsQualified=$true;Pattern=$pattern;Effects=$effects;SourceInfo=@('C_Spell.ini','C_SpellFormula.ini','C_Enchant.ini','Motion.ini'|ForEach-Object{$resources.GetSourceInfo($_)});ParentReviewSha256=(Get-FileHash -LiteralPath $ParentReview -Algorithm SHA256).Hash;HelperSha256=(Get-FileHash -LiteralPath $PSCommandPath -Algorithm SHA256).Hash;Boundary='Read-only original-run pinned Catalog, actual-model complete Motion and public impact shape qualifier; exact internal graph qualifier invoked without execution. Timeline-only DTO grants no actor, damage, command runtime or business authority. No PG/native/build/service mutation. Local candidate timing/geometry are not official formulas.'}
$json=$proof|ConvertTo-Json -Depth 32
[IO.File]::WriteAllText([IO.Path]::GetFullPath($Output),$json+"`n",[Text.UTF8Encoding]::new($false))
[ordered]@{Output=$Output;Parent=$parentId;Child=$Child;Qualified=$true;ChildGraphs=$effects.Count;Core=$wrapper.Core}|ConvertTo-Json
