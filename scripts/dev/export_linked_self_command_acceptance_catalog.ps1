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
$wrapper=Get-Content -LiteralPath (Join-Path $RunDirectory 'wrapper-batch.json') -Raw|ConvertFrom-Json
$setup=Get-Content -LiteralPath (Join-Path $RunDirectory 'setup.json') -Raw|ConvertFrom-Json
$review=Get-Content -LiteralPath $ParentReview -Raw|ConvertFrom-Json
if($wrapper.ExitCode -ne 0 -or $review.Records.Count -ne 1 -or $review.Records[0].Status -ne '已通过'){throw 'Actual completed run and passed parent required'}
$fleet=Get-Content -LiteralPath $FleetEvidence -Raw|ConvertFrom-Json
$map=@($fleet.services|Where-Object role -eq map)
if($map.Count -ne 1){throw 'Unique original Map required'}
$bin=Split-Path -Parent $map[0].dll
$core=Join-Path $bin 'Impact.Gameplay.Core.dll'
if((Get-FileHash -LiteralPath $core -Algorithm SHA256).Hash -ne $wrapper.Core){throw 'Original native and Catalog Core differ'}
$env:PATH=(Join-Path $bin 'runtimes/win-x64/native')+';'+$env:PATH
[void][System.Runtime.InteropServices.NativeLibrary]::Load((Join-Path $bin 'runtimes/win-x64/native/e_sqlite3.dll'))
foreach($file in Get-ChildItem -LiteralPath $bin -File -Filter '*.dll'){
 [void][System.Runtime.Loader.AssemblyLoadContext]::Default.LoadFromAssemblyPath($file.FullName)
}
[SQLitePCL.Batteries_V2]::Init()
$resources=[Impact.Server.Persistence.ClientData.ClientResourceCatalog]::new((Resolve-Path -LiteralPath $Database).Path,$setup.GameSha256,$setup.PackageIndexSha256)
$spells=[Impact.Server.Persistence.ClientData.ClientTargetedSkillCatalog]::new($resources)
$programs=[Impact.Server.Persistence.ClientData.ClientCombatEffectProgramCatalog]::new([Impact.Server.Persistence.ClientData.ClientCombatEffectCatalog]::new($resources),[Impact.Server.Persistence.ClientData.CurrentSkillEffectCatalog]::new($resources))
[string]$reason=$null
$parent=$spells.Get([uint16]$review.Records[0].SkillId,[uint16]$review.Audit.Timing.Registered,[ref]$reason)
$definition=$spells.GetTriggered($Child,[uint16]$review.Audit.Timing.Registered,[ref]$reason,$false)
if(!$parent -or !$definition){throw ('Current parent/child refused: '+$reason)}
$link=$parent.RawFields[52].Split('$')
if($link.Count -ne 3 -or $link[0] -ne [string]$Child -or [int]$link[1] -le 0 -or $link[2] -ne '0'){throw 'Current explicit linked source unavailable'}
$damage=$definition.Damage
if($definition.Kind -notin 2,18 -or $definition.TargetMode -ne 1 -or $definition.AreaShapeMode -ne 0 -or $definition.AnimationSelector -ne 0 -or $damage.Attribute -ne 7 -or $damage.AttackOffset -ne 0 -or $damage.Damage -ne 0 -or $damage.AttrPlus -ne 0 -or $damage.AttrPlusRate -ne 0 -or !$definition.EffectIds.Count -or $definition.AdditionalRootEffects){throw 'Strict current linked self-command shape unavailable'}
[bool]$effectOnlyTarget=$false;[bool]$directionalAttack=$false;[bool]$impactBurst=$false
if(![Impact.Server.Hosting.PlayerSkillExecutionAdapter]::TryClassifyLinkedGenerator($definition,[ref]$effectOnlyTarget,[ref]$directionalAttack,[ref]$impactBurst)){throw 'Current public generator refused self-command'}
$qualifier=$programs.CommandFactory.GetType().GetMethod('QualifyAttackTriggerGraph',[Reflection.BindingFlags]'Instance,Public,NonPublic')
if(!$qualifier){throw 'Exact complete current graph qualifier unavailable'}
$effects=@(foreach($id in $definition.EffectIds){
 $found=$programs.Get([uint32]$id)
 if(!$found.Program -or $found.Program.Gaps.Count){throw ('Current child root unavailable: '+$id)}
 $root=$programs.GetDefinition([uint32]$id).Definition
 [void]$qualifier.Invoke($programs.CommandFactory,[object[]]@($root))
 $once=@($found.Program.Once)
 if($once.Count -ne 1 -or $once[0] -isnot [Impact.Server.Domain.CandidateEffectCooldownResetCommand]){throw 'Strict single direct cooldown-reset root required; other graphs need separate typed review'}
 $reset=$once[0]
 [ordered]@{Effect=[uint32]$id;Gaps=@($found.Program.Gaps);SourceSha256=$root.SourceSha256;RawFields=@($root.RawFields);Macros=@($root.Macros|ForEach-Object{[ordered]@{Kind=$_.Kind;Slot=$_.SourceSlot;Parameters=@($_.Command.Parameters)}});CooldownReset=[ordered]@{SourceSlot=$reset.SourceSlot;Skills=@($reset.Skills);RequiredProfessionMask=$reset.RequiredProfessionMask;ClearDestinyReleaseGate=$reset.ClearDestinyReleaseGate};PeriodicCount=$found.Program.PeriodicCommands.Count;EndCount=$found.Program.End.Count}
})
function SpellView($spell){[ordered]@{Skill=[int]$spell.SkillId;Kind=[int]$spell.Kind;FormulaKey=$spell.FormulaKey;FormulaSha256=$spell.FormulaSha256;SpellSha256=$spell.SpellSha256;TargetMode=$spell.TargetMode;AreaShapeMode=$spell.AreaShapeMode;AnimationSelector=$spell.AnimationSelector;Damage=$spell.Damage;EffectIds=@($spell.EffectIds);RootEffects=$spell.RootEffects;AdditionalRootEffects=$spell.AdditionalRootEffects;RawFields=@($spell.RawFields)}}
$proof=[ordered]@{GameSha256=$setup.GameSha256;PackageIndexSha256=$setup.PackageIndexSha256;CoreSha256=$wrapper.Core;CorePath=$core;Parent=(SpellView $parent);Child=(SpellView $definition);CurrentPublicSelfCommandQualified=$true;CompleteChildGraphsQualified=$true;Effects=$effects;SourceInfo=@('C_Spell.ini','C_SpellFormula.ini','C_Enchant.ini'|ForEach-Object{$resources.GetSourceInfo($_)});ParentReviewSha256=(Get-FileHash -LiteralPath $ParentReview -Algorithm SHA256).Hash;HelperSha256=(Get-FileHash -LiteralPath $PSCommandPath -Algorithm SHA256).Hash;Boundary='Read-only original-run pinned Catalog and exact public generator/complete internal child graph qualification. Strict direct cooldown-reset commands only. Static probability/duration remain local mapping candidates; actual trigger and native early recast must be independently proved. No PG/native/build/service mutation.'}
[IO.File]::WriteAllText([IO.Path]::GetFullPath($Output),($proof|ConvertTo-Json -Depth 30)+"`n",[Text.UTF8Encoding]::new($false))
[ordered]@{Output=$Output;Parent=$parent.SkillId;Child=$Child;Qualified=$true;Roots=$effects.Count}|ConvertTo-Json
