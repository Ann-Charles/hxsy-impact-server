[CmdletBinding()]
param(
 [Parameter(Mandatory)][string]$RunDirectory,
 [Parameter(Mandatory)][string]$FleetEvidence,
 [Parameter(Mandatory)][Alias('Input')][string]$NativeInput,
 [Parameter(Mandatory)][string]$Inventory,
 [Parameter(Mandatory)][string]$Output,
 [string]$WorkspaceRoot=(Get-Location).Path,
 [string]$Database='work/runtime/sqlite/impact_client_18_0_1_58_idx_f6ca849d0efe.db'
)
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath($WorkspaceRoot)
function WorkspacePath([string]$value){
 if(![IO.Path]::IsPathRooted($value)){$value=Join-Path $root $value}
 $value=[IO.Path]::GetFullPath($value)
 if(!$value.StartsWith($root+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase)){throw 'Evidence leaves workspace'}
 return $value
}
function Bound([string]$path){$path=WorkspacePath $path;[ordered]@{Path=[IO.Path]::GetRelativePath($root,$path).Replace('\','/');Sha256=(Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()}}
function SwapMap($pairs){$map=[ordered]@{};foreach($item in $pairs.GetEnumerator()){$map[[string]$item.Key]=[int]$item.Value};return $map}
function CopyRecord($value,[hashtable]$changes){
 $copy=$value.GetType().GetMethod('<Clone>$').Invoke($value,[object[]]@())
 foreach($name in $changes.Keys){$copy.GetType().GetProperty($name).SetValue($copy,$changes[$name])};return ,$copy
}
$outputPath=WorkspacePath $Output
if(!(Split-Path -Parent $outputPath).StartsWith((Join-Path $root 'work/tmp'),[StringComparison]::OrdinalIgnoreCase) -or (Test-Path -LiteralPath $outputPath)){throw 'Use a new immutable work/tmp Catalog'}
$base=WorkspacePath $RunDirectory; $inputPath=WorkspacePath $NativeInput; $inventoryPath=WorkspacePath $Inventory
if((Split-Path -Parent $inputPath) -ne $base){throw 'Input belongs to another run'}
$wrapper=Get-Content -LiteralPath (Join-Path $base 'wrapper-batch.json') -Raw|ConvertFrom-Json
$setup=Get-Content -LiteralPath (Join-Path $base 'setup.json') -Raw|ConvertFrom-Json
$inventoryDocument=Get-Content -LiteralPath $inventoryPath -Raw|ConvertFrom-Json
$inputDocument=Get-Content -LiteralPath $inputPath -Raw|ConvertFrom-Json
$native=if($inputDocument.NativeInput){$inputDocument.NativeInput}else{$inputDocument}
if($wrapper.ExitCode -ne 0 -or @($setup.Members).Count -ne 1){throw 'Complete retained single owner run required'}
$actor=$setup.Members[0].Id
$sourcePath=Join-Path $base "sources-$actor.json"; $source=Get-Content -LiteralPath $sourcePath -Raw|ConvertFrom-Json
if($actor -ne $native.Receipt.Character -or $source.Profile.WeaponExpert.SelectedBranch -ne $wrapper.Branch){throw 'Native owner/branch differs'}
foreach($name in @('GameSha256','PackageIndexSha256')){if($setup.$name -ne $inventoryDocument.$name){throw 'Current resource/inventory identity differs'}}
$fleetPath=WorkspacePath $FleetEvidence; $fleet=Get-Content -LiteralPath $fleetPath -Raw|ConvertFrom-Json
$maps=@($fleet.services|Where-Object role -eq map)
if($maps.Count -ne 1 -or $maps[0].instanceId -ne $wrapper.MapInstance){throw 'Original Map instance differs'}
$bin=Split-Path -Parent $maps[0].dll; $core=Join-Path $bin 'Impact.Gameplay.Core.dll'
$coreBefore=(Get-FileHash -LiteralPath $core -Algorithm SHA256).Hash.ToLowerInvariant()
if($coreBefore -ne $wrapper.Core.ToLowerInvariant()){throw 'Catalog Core differs from actual native run'}
$env:PATH=(Join-Path $bin 'runtimes/win-x64/native')+';'+$env:PATH
[void][System.Runtime.InteropServices.NativeLibrary]::Load((Join-Path $bin 'runtimes/win-x64/native/e_sqlite3.dll'))
foreach($file in Get-ChildItem -LiteralPath $bin -File -Filter '*.dll'){[void][System.Runtime.Loader.AssemblyLoadContext]::Default.LoadFromAssemblyPath($file.FullName)}
if([Impact.Server.Persistence.ClientData.ClientTargetedSkillCatalog].Assembly.Location -ne $core){throw 'Actual loaded public Core location differs'}
[SQLitePCL.Batteries_V2]::Init()
$resources=[Impact.Server.Persistence.ClientData.ClientResourceCatalog]::new((WorkspacePath $Database),$setup.GameSha256,$setup.PackageIndexSha256)
$definitions=[Impact.Server.Persistence.ClientData.ClientTargetedSkillCatalog]::new($resources)
$variables=[Impact.Server.Persistence.ClientData.ClientSpellVariableCatalog]::new($resources)
$motions=[Impact.Server.Persistence.ClientData.ClientMotionCatalog]::new($resources)
$models=[Impact.Server.Persistence.ClientData.ClientModelActionCatalog]::new($resources)
$skill=[uint16]$native.Plan.Skill;$rank=[uint16]$native.ReleaseObservation.Context.ActualRank
if($rank -eq 0){throw 'Actual positive native rank required'}
[string]$reason=$null
$normal=$definitions.Get($skill,$rank,[ref]$reason)
if(!$normal){throw ('Current actual-rank normal unavailable/'+$reason)}
$var=$variables.GetByClientId($skill)
if(!$var -or $var.DefinitionSelectorRaw -ne 8 -or $var.Variables.Count -ne 1 -or !$var.Variables.ContainsKey(1) -or $var.Variables[1].Count -ne 1 -or $var.First(1) -lt 1 -or $var.First(1) -gt [ushort]::MaxValue){throw 'Complete exact selector8 variable family required'}
$opposite=[uint16]$var.First(1)
$variant=$definitions.Get($opposite,[uint16]$normal.FormulaKey,[ref]$reason)
if(!$variant -or $normal.Kind -notin 2,18 -or $variant.Kind -ne $normal.Kind -or $variant.WeaponMask -ne $normal.WeaponMask -or $variant.TargetMode -ne $normal.TargetMode){throw 'Current normal/variant kind/weapon/target lineage differs'}
$modelKey=[string]$native.ReleaseObservation.Context.Timing.Model
if($modelKey -cnotin @('g','b','l','s')){throw 'Exact observed normal model key unavailable'}
$model=$models.Get('char/'+$modelKey+'.kfm').Definition
if(!$model -or !$model.FindAction([int]$normal.AnimationSelector)){throw 'Current model action unavailable'}
$motion=$motions.Get($modelKey,[int]$normal.AnimationSelector).Definition
if(!$motion -or $motion.DeclaredKeyCount -ne $motion.Keys.Count){throw 'Complete Motion unavailable'}
$ends=@($motion.Keys|Where-Object Name -ceq end)
$hits=@($motion.Keys|Where-Object {$_.Name.Contains('hit',[StringComparison]::Ordinal)}|Sort-Object TimeSeconds)
if($normal.IsSelfEffectCast -and $normal.Damage.Attribute -eq 7 -and $hits.Count -eq 0 -and $ends.Count -eq 1){$hits=$ends}
if($ends.Count -ne 1 -or $hits.Count -eq 0 -or $ends[0].TimeSeconds -le 0 -or @($motion.Keys|Where-Object{![float]::IsFinite($_.TimeSeconds) -or $_.TimeSeconds -lt 0}).Count -or @($hits|Where-Object{$_.TimeSeconds -gt $ends[0].TimeSeconds}).Count){throw 'Complete finite normal hit/end schedule required'}
$expanded=$null
if(![Impact.Server.Domain.CandidatePlayerSkillHitExpansion]::TryCreate($normal,[Impact.Server.Domain.MotionTextKeyDefinition[]]$hits,[ref]$expanded,[ref]$reason)){throw ('Exact current normal hit expansion refused/'+$reason)}
$maxTenths=($expanded|Measure-Object Tenths -Maximum).Maximum
$maxSource=($expanded|ForEach-Object{[double]$_.Source.TimeSeconds}|Measure-Object -Maximum).Maximum
[int]$gate=0
if(![Impact.Server.Persistence.ClientData.ClientPlayerSkillTimingCatalog]::TryReadCastGateTenths($normal,[ref]$gate,[ref]$reason)){throw 'Current cast gate refused'}
$warning=$normal.RawFields[36]
if($warning -notmatch '^([0-9]+)(?:\..*)?$'){throw 'Original preparation base prefix unavailable'}
$sourcePreparation=[int]$Matches[1]*100
function SpellView($d){[ordered]@{Skill=[int]$d.SkillId;Kind=[int]$d.Kind;WeaponMask=$d.WeaponMask;TargetMode=$d.TargetMode;FormulaKey=$d.FormulaKey;SpellSha256=$d.SpellSha256;FormulaSha256=$d.FormulaSha256;AnimationSelector=$d.AnimationSelector;RawFields=@($d.RawFields)}}
$effectCatalog=[Impact.Server.Persistence.ClientData.ClientCombatEffectCatalog]::new($resources)
$programs=[Impact.Server.Persistence.ClientData.CurrentSkillEffectCatalog]::new($resources)
$effects=@(foreach($id in $normal.EffectIds){
 $d=$effectCatalog.Get($id).Definition;$p=$programs.Programs.Get($id).Program
 if(!$d -or !$p){throw 'Current normal root graph source absent'}
 [ordered]@{Effect=$id;RawFields=@($d.RawFields);SourceSha256=$d.SourceSha256;Gaps=@($p.Gaps);Macros=@($d.Macros|ForEach-Object{[ordered]@{Kind=$_.Kind;SourceSlot=$_.SourceSlot;Parameters=@($_.Command.Parameters)}})}
})
$coreAfter=(Get-FileHash -LiteralPath $core -Algorithm SHA256).Hash.ToLowerInvariant()
if($coreBefore -ne $coreAfter){throw 'Actual Core changed during canonical family read'}
$folder=Join-Path $root ('work/tmp/direct-normal-catalog-binaries/'+$coreBefore);[void][IO.Directory]::CreateDirectory($folder)
$frozen=Join-Path $folder 'Impact.Gameplay.Core.dll'
if(Test-Path -LiteralPath $frozen){if((Get-FileHash -LiteralPath $frozen -Algorithm SHA256).Hash.ToLowerInvariant() -ne $coreBefore){throw 'Immutable Core changed'}}else{[IO.File]::Copy($core,$frozen,$false)}
$buildPath=WorkspacePath $wrapper.BuildProof;$build=Get-Content -LiteralPath $buildPath -Raw|ConvertFrom-Json
$productPath=WorkspacePath $build.ProductBuildProof;$product=Get-Content -LiteralPath $productPath -Raw|ConvertFrom-Json
$bindings=[ordered]@{Inventory=(Bound $inventoryPath);Sources=(Bound $sourcePath);Input=(Bound $inputPath);Whole=(Bound (Join-Path $base 'frames.json'));Wrapper=(Bound (Join-Path $base 'wrapper-batch.json'));Admission=(Bound (Join-Path $base "admission-$actor.json"));Release=(Bound (Join-Path $base "release-$actor.json"))}
$result=[ordered]@{SchemaVersion=1;Kind='current-selector8-direct-normal-family';ReadOnly=$true;StaticOnly=$false;GameSha256=$setup.GameSha256;PackageIndexSha256=$setup.PackageIndexSha256;Bindings=$bindings;
 Execution=[ordered]@{FrozenCore=(Bound $frozen);BeforeCoreSha256=$coreBefore;AfterCoreSha256=$coreAfter;BuildProof=(Bound $buildPath);ProductBuildProof=(Bound $productPath);ProductSourceManifest=(Bound (WorkspacePath $product.SourceManifest));FleetEvidence=(Bound $fleetPath)};
 ActualNativeRank=[int]$rank;Normal=(SpellView $normal);Variant=(SpellView $variant);
 Variables=[ordered]@{Selector=$var.DefinitionSelectorRaw;Values=@($var.Variables.GetEnumerator()|Sort-Object Key|ForEach-Object{[ordered]@{Key=[int]$_.Key;Values=@($_.Value)}});SourceRow=$var.SourceRow;SourceSha256=$var.SourceSha256};
 SourcePreparationMilliseconds=$sourcePreparation;ResourceClassMask=$source.Profile.ClassMask;ObserveMilliseconds=$wrapper.ObserveMilliseconds;
 DerivedTiming=[ordered]@{Skill=[int]$skill;Registered=[int]$rank;Actionless=$false;PreparationMilliseconds=0;LastHitMilliseconds=[Math]::Max([int]$maxTenths*100,[int][Math]::Ceiling([double]$maxSource*1000.0));EndMilliseconds=[int][Math]::Ceiling([double]$ends[0].TimeSeconds*1000.0);CastGateMilliseconds=$gate*100;Model=$modelKey;Action=$normal.AnimationSelector;MotionSha256=$motion.SourceSha256;KfmSha256=$model.Source.Sha256};
 Motion=$motion;KfmAction=$model.FindAction([int]$normal.AnimationSelector);Effects=$effects;
 SourceInfo=@('C_Spell.ini','C_SpellFormula.ini','C_Enchant.ini','Motion.ini'|ForEach-Object{$resources.GetSourceInfo($_)});
 HelperSha256=(Get-FileHash -LiteralPath $PSCommandPath -Algorithm SHA256).Hash.ToLowerInvariant();
 Boundary='Current actual-rank selector8 family and observer model/Motion/KFM source only. Explicit normal prep0 retains original preparation source separately. Variant is not registered or accepted here; no forced charge/resource, gameplay execution, official formula or GUI-model claim.'}
[IO.File]::WriteAllText($outputPath,($result|ConvertTo-Json -Depth 64)+[Environment]::NewLine,[Text.UTF8Encoding]::new($false))
[ordered]@{Output=$outputPath;Sha256=(Get-FileHash -LiteralPath $outputPath -Algorithm SHA256).Hash;Master=$skill;Variant=$opposite;Rank=$rank;Core=$coreBefore}|ConvertTo-Json -Compress
