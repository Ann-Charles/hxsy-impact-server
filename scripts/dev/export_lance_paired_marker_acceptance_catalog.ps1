[CmdletBinding()]
param(
 [Parameter(Mandatory)][string]$Output,
 [string]$Database='work/runtime/sqlite/impact_client_18_0_1_58_idx_f6ca849d0efe.db',
 [string]$CoreDirectory='',
 [string]$CoreSha256='',
 [string]$GameSha256='',
 [string]$PackageIndexSha256='',
 [string]$RunDirectory='',
 [string]$FleetEvidence='',
 [string]$InputFile=''
)
# Read-only canonical Catalog projection. A static export is never native
# entitlement. The optional completed-run mode also freezes the exact executed
# Core/Map and exports the existing common full-End inputs, without casting,
# connecting to services/PG, changing learned keys, building, or granting marks.
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
function PathIn([string]$value){
 if(![IO.Path]::IsPathRooted($value)){$value=Join-Path $root $value}
 $value=[IO.Path]::GetFullPath($value)
 if(!$value.StartsWith($root+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase)){throw 'Path leaves workspace'}
 return $value
}
function Bound([string]$value){
 $p=PathIn $value
 [ordered]@{Path=[IO.Path]::GetRelativePath($root,$p).Replace('\','/');Sha256=(Get-FileHash -LiteralPath $p -Algorithm SHA256).Hash.ToLowerInvariant()}
}
function NativeRecord($value){
 if($null -eq $value){return $null}
 [System.Text.Json.JsonSerializer]::Serialize($value,$value.GetType())|ConvertFrom-Json -AsHashtable
}
function FreezeBinary([string]$original){
 $hash=(Get-FileHash -LiteralPath $original -Algorithm SHA256).Hash.ToLowerInvariant()
 $folder=Join-Path $root ('work/tmp/lance-paired-marker-catalog-binaries/'+$hash)
 [void][IO.Directory]::CreateDirectory($folder)
 $target=Join-Path $folder ([IO.Path]::GetFileName($original))
 if(!(Test-Path -LiteralPath $target)){
  $bytes=[IO.File]::ReadAllBytes($original)
  if([Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($bytes)).ToLowerInvariant() -ne $hash){throw 'Binary drift before freeze'}
  $stream=[IO.File]::Open($target,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::Read)
  try{$stream.Write($bytes,0,$bytes.Length)}finally{$stream.Dispose()}
 }
 if((Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash.ToLowerInvariant() -ne $hash -or (Get-FileHash -LiteralPath $original -Algorithm SHA256).Hash.ToLowerInvariant() -ne $hash){throw 'Binary changed during freeze'}
 return Bound $target
}
function ResourceRow($row,[string]$source){
 [ordered]@{SourceTable=$source;ClientKey=$row.ClientKey;SourceRow=$row.SourceRow;RawFields=@($row.Fields)}
}
$out=PathIn $Output
if(!$out.StartsWith((Join-Path $root 'work/tmp')+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase) -or (Test-Path -LiteralPath $out)){throw 'Use a fresh work/tmp output'}
$actual=![string]::IsNullOrWhiteSpace($RunDirectory)
if($actual -ne (![string]::IsNullOrWhiteSpace($FleetEvidence))){throw 'RunDirectory and FleetEvidence must be supplied together'}
if(!$actual -and $InputFile){throw 'InputFile requires a completed retained run'}
$bindings=[ordered]@{};$executions=@();$effectRows=@();$controllerDefinition=$null;$inputEvidence=$null;$fleetBinding=$null
if($actual){
 $base=PathIn $RunDirectory
 $wrapper=Get-Content -LiteralPath (Join-Path $base 'wrapper-batch.json') -Raw|ConvertFrom-Json
 $setup=Get-Content -LiteralPath (Join-Path $base 'setup.json') -Raw|ConvertFrom-Json
 if($wrapper.ExitCode -ne 0 -or !$setup.Persistent -or !$setup.Retained -or $setup.Members.Count -ne 1){throw 'One terminal retained actual run required'}
 $actor=$setup.Members[0].Id
 if($InputFile){
  $inputPath=if(![IO.Path]::IsPathRooted($InputFile) -and $InputFile.IndexOfAny([char[]]@('/','\')) -lt 0){PathIn (Join-Path $base $InputFile)}else{PathIn $InputFile}
  $inputs=@(Get-Item -LiteralPath $inputPath)
 }else{$inputs=@(Get-ChildItem -LiteralPath $base -Filter ('lance-choice-control-'+$actor+'-*.json') -File)}
 if($inputs.Count -ne 1 -or $inputs[0].DirectoryName -ne $base){throw 'Exactly one original paired-marker choice in this run is required'}
 $inputEvidence=Get-Content -LiteralPath $inputs[0].FullName -Raw|ConvertFrom-Json
 if($inputEvidence.Kind -ne 'remaining-lance-paired-marker-choice' -or $inputEvidence.Character -ne $actor -or !$inputEvidence.ExecutionInput){throw 'Actual typed paired-marker ExecutionInput required'}
 $fleetPath=PathIn $FleetEvidence
 $fleet=Get-Content -LiteralPath $fleetPath -Raw|ConvertFrom-Json
 $map=@($fleet.services|Where-Object role -eq map)
 if($map.Count -ne 1 -or $map[0].instanceId -ne $wrapper.MapInstance){throw 'Exact original Map instance required'}
 $bin=Split-Path -Parent $map[0].dll
 if($CoreDirectory -and (PathIn $CoreDirectory) -ne $bin){throw 'CoreDirectory differs from original Map bin'}
 $CoreDirectory=$bin
 if($GameSha256 -and $GameSha256 -ne $setup.GameSha256 -or $PackageIndexSha256 -and $PackageIndexSha256 -ne $setup.PackageIndexSha256){throw 'Explicit source identity differs from original setup'}
 $GameSha256=$setup.GameSha256;$PackageIndexSha256=$setup.PackageIndexSha256
 if($CoreSha256 -and $CoreSha256.ToLowerInvariant() -ne $wrapper.Core.ToLowerInvariant()){throw 'Explicit Core differs from native wrapper'}
 $CoreSha256=$wrapper.Core.ToLowerInvariant();$fleetBinding=Bound $fleetPath
}else{
 if(!$CoreDirectory -or !$GameSha256 -or !$PackageIndexSha256 -or !$CoreSha256){throw 'Static mode requires explicit CoreDirectory/CoreSha256/GameSha256/PackageIndexSha256'}
 $bin=PathIn $CoreDirectory
}
if($GameSha256 -cnotmatch '^[0-9a-fA-F]{64}$' -or $PackageIndexSha256 -cnotmatch '^[0-9a-fA-F]{64}$' -or $CoreSha256 -cnotmatch '^[0-9a-fA-F]{64}$'){throw 'Complete source/Core SHA256 required'}
$core=Join-Path $bin 'Impact.Gameplay.Core.dll'
$beforeCore=(Get-FileHash -LiteralPath $core -Algorithm SHA256).Hash.ToLowerInvariant()
if($beforeCore -ne $CoreSha256.ToLowerInvariant()){throw 'Current source Core differs from explicitly bound Core'}
$sqlite=Join-Path $bin 'runtimes/win-x64/native/e_sqlite3.dll'
$env:PATH=(Split-Path -Parent $sqlite)+';'+$env:PATH
[void][Runtime.InteropServices.NativeLibrary]::Load($sqlite)
foreach($file in Get-ChildItem -LiteralPath $bin -Filter '*.dll' -File){[void][Runtime.Loader.AssemblyLoadContext]::Default.LoadFromAssemblyPath($file.FullName)}
if([Impact.Server.Persistence.ClientData.ClientLanceChargeCatalog].Assembly.Location -ne $core){throw 'Loaded Catalog Core location differs'}
[SQLitePCL.Batteries_V2]::Init()
$resources=[Impact.Server.Persistence.ClientData.ClientResourceCatalog]::new((PathIn $Database),$GameSha256,$PackageIndexSha256)
$variables=[Impact.Server.Persistence.ClientData.ClientSpellVariableCatalog]::new($resources)
$lance=[Impact.Server.Persistence.ClientData.ClientLanceChargeCatalog]::new($resources)
$effects=[Impact.Server.Persistence.ClientData.ClientCombatEffectCatalog]::new($resources)
$spellInfo=$resources.GetSourceInfo('C_Spell.ini')
if(!$spellInfo -or $spellInfo.Version -ne 'V.16' -or $spellInfo.ColumnCount -ne 87){throw 'Current complete87 spell source required'}
$all=@($resources.GetAll('C_Spell.ini'))
$familyRows=@(foreach($row in ($all|Where-Object {$_.Fields.Length -ge 34 -and $_.Fields[33] -ceq '16384' -and $_.Fields[31] -cin @('10','27','28')}|Sort-Object ClientId,SourceRow)){
 if($null -eq $row.ClientId -or $row.ClientId -le 0 -or $row.ClientId -gt [ushort]::MaxValue -or $row.Fields.Length -ne 87){throw 'Family source client ID/layout unavailable'}
 $variable=$null;$reason=$null
 try{$variable=NativeRecord ($variables.GetByClientId([ushort]$row.ClientId));if(!$variable){throw 'Current variable Catalog returned null'}}catch{$reason=$_.Exception.Message}
 [ordered]@{ClientId=[int]$row.ClientId;ClientKey=$row.ClientKey;SourceRow=$row.SourceRow;RawFields=@($row.Fields);Variables=$variable;VariableReason=$reason}
})
if(!$familyRows.Count -or @($familyRows.ClientId|Select-Object -Unique).Count -ne $familyRows.Count){throw 'Complete unique current family required'}
$markerIds=[Collections.Generic.HashSet[uint32]]::new()
foreach($row in $familyRows){
 if(!$row.Variables){continue}
 $keys=if($row.RawFields[31] -eq '28'){@('0')}else{@('0','2')}
 foreach($key in $keys){
  if(!$row.Variables.Variables.ContainsKey($key)){continue}
  foreach($value in $row.Variables.Variables[$key]){if($value -gt 0){[void]$markerIds.Add([uint32]$value)}}
 }
}
$markerRows=@(foreach($id in ($markerIds|Sort-Object)){
 $source='C_Enchant.ini';$rows=@($resources.GetByClientId($source,$id))
 if(!$rows.Count){$source='C_ItemMallEnchant.ini';$rows=@($resources.GetByClientId($source,$id))}
 $lookup=$effects.Get($id)
 [ordered]@{Effect=$id;Rows=@($rows|ForEach-Object{ResourceRow $_ $source});Definition=(NativeRecord $lookup.Definition);Reason=$lookup.Reason}
})
$castDefinitions=@(foreach($row in $familyRows|Where-Object {$_.RawFields[31] -in @('10','27')}){
 $definition=$null;$reason=$null
 try{$definition=NativeRecord ($lance.Get([ushort]$row.ClientId))}catch{$reason=$_.Exception.Message}
 [ordered]@{Skill=$row.ClientId;Qualified=($null -ne $definition);Definition=$definition;Reason=$reason}
})
$controllers=@(foreach($row in $familyRows|Where-Object {$_.RawFields[31] -eq '28'}){
 $choices=@();$reason=$null
 try{$choices=@($lance.ReleaseChoices([ushort]$row.ClientId))}catch{$reason=$_.Exception.Message}
 [ordered]@{Controller=$row.ClientId;Qualified=($null -eq $reason);Choices=$choices;Reason=$reason}
})

if($actual){
 $definitions=[Impact.Server.Persistence.ClientData.ClientTargetedSkillCatalog]::new($resources)
 $players=[Impact.Server.Persistence.ClientData.ClientSkillCatalog]::new($resources)
 $models=[Impact.Server.Persistence.ClientData.ClientModelActionCatalog]::new($resources)
 $motions=[Impact.Server.Persistence.ClientData.ClientMotionCatalog]::new($resources)
 $programs=[Impact.Server.Persistence.ClientData.CurrentSkillEffectCatalog]::new($resources)
 function Spell($d){
  [ordered]@{Skill=[int]$d.SkillId;Kind=$d.Kind;WeaponMask=$d.WeaponMask;TargetMode=$d.TargetMode;AreaShapeMode=$d.AreaShapeMode;AnimationSelector=$d.AnimationSelector;SpellSha256=$d.SpellSha256;FormulaSha256=$d.FormulaSha256;RawFields=@($d.RawFields);EffectIds=@($d.EffectIds);IsSelfEffectCast=$d.IsSelfEffectCast;IsActionlessSelfEffect=$d.IsActionlessSelfEffect;IsActionlessTargetCommand=$d.IsActionlessTargetCommand;Damage=$d.Damage}
 }
 function Timing($d,[string]$modelKey,[uint16]$rank){
  [string]$reason=$null;[int]$gate=0
  if(![Impact.Server.Persistence.ClientData.ClientPlayerSkillTimingCatalog]::TryReadCastGateTenths($d,[ref]$gate,[ref]$reason)){throw ('Cast gate unavailable/'+$reason)}
  if($d.RawFields[36] -notin @('','0')){throw 'Ordinary paired input has unsupported nonzero preparation; do not manufacture zero timing'}
  if($d.IsActionlessSelfEffect){return [ordered]@{Derived=[ordered]@{Skill=[int]$d.SkillId;Registered=[int]$rank;Actionless=$true;PreparationMilliseconds=0;LastHitMilliseconds=0;EndMilliseconds=0;CastGateMilliseconds=$gate*100;Model=$modelKey;Action=0;MotionSha256=$null;KfmSha256=$null};Motion=$null;KfmAction=$null}}
  if($d.IsActionlessTargetCommand){throw 'Actionless target command requires its explicit existing capability reviewer'}
  $model=$models.Get('char/'+$modelKey+'.kfm').Definition;$motion=$motions.Get($modelKey,[int]$d.AnimationSelector).Definition
  if(!$model -or !$model.FindAction([int]$d.AnimationSelector) -or !$motion -or $motion.DeclaredKeyCount -ne $motion.Keys.Count){throw 'Complete current KFM/action/Motion required'}
  $ends=@($motion.Keys|Where-Object Name -ceq end);$hits=@($motion.Keys|Where-Object{$_.Name.Contains('hit',[StringComparison]::Ordinal)}|Sort-Object TimeSeconds)
  if($d.IsSelfEffectCast -and $d.Damage.Attribute -eq 7 -and !$hits.Count -and $ends.Count -eq 1){$hits=$ends}
  if($ends.Count -ne 1 -or !$hits.Count -or $ends[0].TimeSeconds -le 0 -or @($motion.Keys|Where-Object{![float]::IsFinite($_.TimeSeconds) -or $_.TimeSeconds -lt 0}).Count -or @($hits|Where-Object{$_.TimeSeconds -gt $ends[0].TimeSeconds}).Count){throw 'Finite complete hit/end schedule required'}
  $expanded=$null
  if(![Impact.Server.Domain.CandidatePlayerSkillHitExpansion]::TryCreate($d,[Impact.Server.Domain.MotionTextKeyDefinition[]]$hits,[ref]$expanded,[ref]$reason)){throw ('Canonical hit timing refused/'+$reason)}
  [ordered]@{Derived=[ordered]@{Skill=[int]$d.SkillId;Registered=[int]$rank;Actionless=$false;PreparationMilliseconds=0;LastHitMilliseconds=[Math]::Max([int](($expanded|Measure-Object Tenths -Maximum).Maximum)*100,[int][Math]::Ceiling([double](($expanded|ForEach-Object{[double]$_.Source.TimeSeconds}|Measure-Object -Maximum).Maximum)*1000));EndMilliseconds=[int][Math]::Ceiling([double]$ends[0].TimeSeconds*1000);CastGateMilliseconds=$gate*100;Model=$modelKey;Action=$d.AnimationSelector;MotionSha256=$motion.SourceSha256;KfmSha256=$model.Source.Sha256};Motion=$motion;KfmAction=$model.FindAction([int]$d.AnimationSelector)}
 }
 $controllerDefinition=NativeRecord ($players.GetByClientId([ushort]$inputEvidence.Controller.Skill))
 if(!$controllerDefinition -or $inputEvidence.Controller.ActualRegisteredRank -le 0){throw 'Actual controller source/rank unavailable'}
 $inputRows=@(for($index=0;$index -lt $inputEvidence.Preparations.Count;$index++){[pscustomobject]@{Label=('Preparation'+$index);Native=$inputEvidence.Preparations[$index].NativeInput}})+@([pscustomobject]@{Label='Execution';Native=$inputEvidence.ExecutionInput})
 $rootQueue=[Collections.Generic.Queue[uint32]]::new();$seen=[Collections.Generic.HashSet[uint32]]::new()
 $executions=@(foreach($item in $inputRows){
  $native=$item.Native
  if(!$native -or !$native.ReleaseObservation -or $native.ReleaseObservation.Context.ActualRank -le 0){throw 'Every actual input needs its original positive timing rank'}
  $rank=[ushort]$native.ReleaseObservation.Context.ActualRank;[string]$reason=$null
  if($item.Label -eq 'Execution' -and ($native.ReleaseObservation.Context.RankSource -ne $inputEvidence.Controller.Skill -or $rank -ne $inputEvidence.Controller.ActualRegisteredRank -or $native.Plan.NativeRegisteredValue -ne 0)){throw 'Choice timing must borrow the exact controller rank without inventing child registration'}
  $d=$definitions.Get([ushort]$native.Plan.Skill,$rank,[ref]$reason)
  if(!$d){throw ('Current exact-rank execution unavailable/'+$reason)}
  foreach($id in $d.EffectIds){$rootQueue.Enqueue([uint32]$id)}
  [ordered]@{Label=$item.Label;Definition=(Spell $d);PlayerDefinition=(NativeRecord $players.GetByClientId([ushort]$native.Plan.Skill));Variables=(NativeRecord $variables.GetByClientId([ushort]$native.Plan.Skill));CastDefinition=(NativeRecord $lance.Get([ushort]$native.Plan.Skill));Timing=(Timing $d ([string]$native.ReleaseObservation.Context.Timing.Model) $rank)}
 })
 $graph=[Collections.Generic.List[object]]::new()
 while($rootQueue.Count){
  $id=$rootQueue.Dequeue();if(!$seen.Add($id)){continue};if($seen.Count -gt 2048){throw 'Effect graph limit reached'}
  $lookup=$programs.Programs.Get($id);$program=$lookup.Program
  if(!$program){throw ('Current effect program unavailable/'+$id+'/'+$lookup.Reason)}
  $macros=@($program.Definition.Macros|Where-Object{$null -ne $_}|ForEach-Object{[ordered]@{Kind=$_.Kind;Slot=$_.SourceSlot;RawParameters=@($_.RawParameters);Parameters=if($null -ne $_.Command){@($_.Command.Parameters)}else{$null}}})
  foreach($macro in $macros){if($macro.Kind -eq 1084 -and $null -ne $macro.Parameters -and $macro.Parameters[0] -eq 100 -and $macro.Parameters[1] -gt 0 -and $macro.Parameters[2] -gt 0){$rootQueue.Enqueue([uint32]$macro.Parameters[1])}}
  $graph.Add([ordered]@{Effect=$id;Gaps=@($program.Gaps);SourceSha256=$program.Definition.SourceSha256;RawFields=@($program.Definition.RawFields);Macros=$macros})
 }
 $effectRows=@($graph)
 $bindings=[ordered]@{Input=(Bound $inputs[0].FullName);Wrapper=(Bound (Join-Path $base 'wrapper-batch.json'));Setup=(Bound (Join-Path $base 'setup.json'));Sources=(Bound (Join-Path $base ('sources-'+$actor+'.json')));Whole=(Bound (Join-Path $base 'frames.json'));Admission=(Bound (Join-Path $base ('admission-'+$actor+'.json')));Release=(Bound (Join-Path $base ('release-'+$actor+'.json')))}
}
$mapDll=Join-Path $bin 'Impact.Map.dll'
if($actual -and !(Test-Path -LiteralPath $mapDll)){throw 'Actual Map assembly unavailable'}
$execution=[ordered]@{FrozenCore=(FreezeBinary $core);FrozenMap=if(Test-Path -LiteralPath $mapDll){FreezeBinary $mapDll}else{$null};FleetEvidence=$fleetBinding;ExecutedCoreBeforeSha256=$beforeCore;ExecutedCoreAfterSha256=(Get-FileHash -LiteralPath $core -Algorithm SHA256).Hash.ToLowerInvariant()}
if($execution.ExecutedCoreAfterSha256 -ne $beforeCore){throw 'Source Core drifted during export'}
$infos=@('C_Spell.ini','C_SpellFormula.ini','C_Enchant.ini','C_ItemMallEnchant.ini','C_WeaponExpert.ini','C_WeaponSkill.ini','Motion.ini'|ForEach-Object{$resources.GetSourceInfo($_)}|Where-Object{$null -ne $_})
$payload=[ordered]@{SchemaVersion=1;Kind='current-lance-paired-marker-choice';ReadOnly=$true;StaticOnly=(!$actual);GameSha256=$GameSha256;PackageIndexSha256=$PackageIndexSha256;CoreSha256=$beforeCore;Execution=$execution;Bindings=$bindings;Selection=[ordered]@{SourceTable='C_Spell.ini';WeaponClassMask=16384;Selectors=@(10,27,28);TotalSourceRows=$all.Count;MatchedRows=$familyRows.Count;ClientKeys=@($familyRows.ClientKey)};FamilyRows=$familyRows;MarkerRows=$markerRows;CastDefinitions=$castDefinitions;Controllers=$controllers;ControllerDefinition=$controllerDefinition;Executions=$executions;Effects=$effectRows;SourceInfo=$infos;HelperSha256=(Get-FileHash -LiteralPath $PSCommandPath -Algorithm SHA256).Hash.ToLowerInvariant();Boundary='Current canonical read-only Catalog and complete selector10/27/28 raw family, with source-derived markers and ordered choices. StaticOnly=true is never native entitlement. Native mode additionally binds exact completed input/Core and original rank/KFM/Motion/full root programs plus qualified1084 descendants. Capacity normalization, resource phase and timing policies retain their existing explicit local-candidate boundaries; no skill/marker whitelist, learned grant, native/PG request, build, gameplay repair, GUI or release verdict.'}
$bytes=[Text.UTF8Encoding]::new($false).GetBytes(($payload|ConvertTo-Json -Depth 75)+"`n")
$stream=[IO.File]::Open($out,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::Read)
try{$stream.Write($bytes,0,$bytes.Length)}finally{$stream.Dispose()}
[ordered]@{Output=$Output;Sha256=(Get-FileHash -LiteralPath $out -Algorithm SHA256).Hash.ToLowerInvariant();StaticOnly=(!$actual);FamilyRows=$familyRows.Count;Markers=$markerRows.Count;Controllers=$controllers.Count;Executions=$executions.Count}|ConvertTo-Json -Compress
