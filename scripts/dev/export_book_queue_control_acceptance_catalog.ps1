[CmdletBinding()]
param(
 [Parameter(Mandatory)][string]$RunDirectory,
 [Parameter(Mandatory)][string]$FleetEvidence,
 [Parameter(Mandatory)][string]$Output,
 [string]$Database='work/runtime/sqlite/impact_client_18_0_1_58_idx_f6ca849d0efe.db'
)
# A read-only projection from the actual native package. Never connects to PG
# or a game service, casts, learns a tail, or awards an acceptance verdict.
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
function PathIn([string]$value){
 if(![IO.Path]::IsPathRooted($value)){$value=Join-Path $root $value}
 $value=[IO.Path]::GetFullPath($value)
 if(!$value.StartsWith($root+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase)){throw 'Path leaves workspace'}
 return $value
}
function Bound([string]$value){$p=PathIn $value;[ordered]@{Path=[IO.Path]::GetRelativePath($root,$p).Replace('\','/');Sha256=(Get-FileHash -LiteralPath $p -Algorithm SHA256).Hash.ToLowerInvariant()}}
function NativeRecord($value){
 # Match the harness's System.Text.Json projection, including ushort-keyed
 # variable dictionaries, instead of PowerShell's string-key-only adapter.
 [System.Text.Json.JsonSerializer]::Serialize($value,$value.GetType())|ConvertFrom-Json -AsHashtable
}
function FreezeBinary([string]$original){
 $hash=(Get-FileHash -LiteralPath $original -Algorithm SHA256).Hash.ToLowerInvariant()
 $folder=Join-Path $root ('work/tmp/book-queue-control-catalog-binaries/'+$hash)
 [void][IO.Directory]::CreateDirectory($folder)
 $path=Join-Path $folder ([IO.Path]::GetFileName($original))
 if(!(Test-Path -LiteralPath $path)){
  $bytes=[IO.File]::ReadAllBytes($original)
  if([Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($bytes)).ToLowerInvariant() -ne $hash){throw 'Binary drift before freeze'}
  $stream=[IO.File]::Open($path,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::Read)
  try{$stream.Write($bytes,0,$bytes.Length)}finally{$stream.Dispose()}
 }
 if((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant() -ne $hash -or (Get-FileHash -LiteralPath $original -Algorithm SHA256).Hash.ToLowerInvariant() -ne $hash){throw 'Binary changed during freeze'}
 return Bound $path
}
$base=PathIn $RunDirectory;$out=PathIn $Output
if(!$out.StartsWith((Join-Path $root 'work/tmp')+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase) -or (Test-Path -LiteralPath $out)){throw 'Use a new work/tmp output'}
$wrapper=Get-Content -LiteralPath (Join-Path $base 'wrapper-batch.json') -Raw|ConvertFrom-Json
$setup=Get-Content -LiteralPath (Join-Path $base 'setup.json') -Raw|ConvertFrom-Json
if($wrapper.ExitCode -ne 0 -or !$setup.Persistent -or !$setup.Retained -or $setup.Members.Count -ne 1){throw 'One terminal retained actual run required'}
$actor=$setup.Members[0].Id
$inputs=@(Get-ChildItem -LiteralPath $base -Filter ('book-queue-control-'+$actor+'-*-0.json') -File)
if($inputs.Count -ne 1){throw 'Exactly one controller original per Catalog required'}
$original=Get-Content -LiteralPath $inputs[0].FullName -Raw|ConvertFrom-Json
if($original.Kind -ne 'remaining-book-resource-queue-controller' -or !$original.ExecutionInput){throw 'Actual typed queue input required'}
$fleetPath=PathIn $FleetEvidence;$fleet=Get-Content -LiteralPath $fleetPath -Raw|ConvertFrom-Json
$map=@($fleet.services|Where-Object role -eq map)
if($map.Count -ne 1 -or $map[0].instanceId -ne $wrapper.MapInstance){throw 'Exact original Map instance required'}
$bin=Split-Path -Parent $map[0].dll;$core=Join-Path $bin 'Impact.Gameplay.Core.dll'
$coreHash=(Get-FileHash -LiteralPath $core -Algorithm SHA256).Hash.ToLowerInvariant()
if($coreHash -ne $wrapper.Core.ToLowerInvariant()){throw 'Actual Map Core differs from native wrapper'}
$env:PATH=(Join-Path $bin 'runtimes/win-x64/native')+';'+$env:PATH
[void][Runtime.InteropServices.NativeLibrary]::Load((Join-Path $bin 'runtimes/win-x64/native/e_sqlite3.dll'))
foreach($file in Get-ChildItem -LiteralPath $bin -Filter '*.dll' -File){[void][Runtime.Loader.AssemblyLoadContext]::Default.LoadFromAssemblyPath($file.FullName)}
if([Impact.Server.Persistence.ClientData.ClientBookVoidCatalog].Assembly.Location -ne $core){throw 'Loaded Core location differs'}
[SQLitePCL.Batteries_V2]::Init()
$resources=[Impact.Server.Persistence.ClientData.ClientResourceCatalog]::new((PathIn $Database),$setup.GameSha256,$setup.PackageIndexSha256)
$definitions=[Impact.Server.Persistence.ClientData.ClientTargetedSkillCatalog]::new($resources)
$players=[Impact.Server.Persistence.ClientData.ClientSkillCatalog]::new($resources)
$variables=[Impact.Server.Persistence.ClientData.ClientSpellVariableCatalog]::new($resources)
$book=[Impact.Server.Persistence.ClientData.ClientBookVoidCatalog]::new($resources)
$models=[Impact.Server.Persistence.ClientData.ClientModelActionCatalog]::new($resources)
$motions=[Impact.Server.Persistence.ClientData.ClientMotionCatalog]::new($resources)
$programs=[Impact.Server.Persistence.ClientData.CurrentSkillEffectCatalog]::new($resources)
function Spell($d){[ordered]@{Skill=[int]$d.SkillId;Kind=$d.Kind;WeaponMask=$d.WeaponMask;TargetMode=$d.TargetMode;AreaShapeMode=$d.AreaShapeMode;AnimationSelector=$d.AnimationSelector;SpellSha256=$d.SpellSha256;FormulaSha256=$d.FormulaSha256;RawFields=@($d.RawFields);EffectIds=@($d.EffectIds);IsSelfEffectCast=$d.IsSelfEffectCast;IsActionlessSelfEffect=$d.IsActionlessSelfEffect;IsActionlessTargetCommand=$d.IsActionlessTargetCommand;Damage=$d.Damage}}
function Timing($d,[string]$modelKey,[uint16]$rank){
 [string]$reason=$null;[int]$gate=0
 if(![Impact.Server.Persistence.ClientData.ClientPlayerSkillTimingCatalog]::TryReadCastGateTenths($d,[ref]$gate,[ref]$reason)){throw ('Cast gate unavailable/'+$reason)}
 if($d.IsActionlessSelfEffect){return [ordered]@{Derived=[ordered]@{Skill=[int]$d.SkillId;Registered=[int]$rank;Actionless=$true;PreparationMilliseconds=0;LastHitMilliseconds=0;EndMilliseconds=0;CastGateMilliseconds=$gate*100;Model=$modelKey;Action=0;MotionSha256=$null;KfmSha256=$null};Motion=$null;KfmAction=$null}}
 if($d.IsActionlessTargetCommand){throw 'Actionless target commands require their own existing capability reviewer'}
 $model=$models.Get('char/'+$modelKey+'.kfm').Definition;$motion=$motions.Get($modelKey,[int]$d.AnimationSelector).Definition
 if(!$model -or !$model.FindAction([int]$d.AnimationSelector) -or !$motion -or $motion.DeclaredKeyCount -ne $motion.Keys.Count){throw 'Complete current execution action/Motion required'}
 $ends=@($motion.Keys|Where-Object Name -ceq end);$hits=@($motion.Keys|Where-Object {$_.Name.Contains('hit',[StringComparison]::Ordinal)}|Sort-Object TimeSeconds)
 if($d.IsSelfEffectCast -and $d.Damage.Attribute -eq 7 -and !$hits.Count -and $ends.Count -eq 1){$hits=$ends}
 if($ends.Count -ne 1 -or !$hits.Count -or $ends[0].TimeSeconds -le 0 -or @($motion.Keys|Where-Object{![float]::IsFinite($_.TimeSeconds) -or $_.TimeSeconds -lt 0}).Count -or @($hits|Where-Object{$_.TimeSeconds -gt $ends[0].TimeSeconds}).Count){throw 'Finite complete hit/end schedule required'}
 $expanded=$null
 if(![Impact.Server.Domain.CandidatePlayerSkillHitExpansion]::TryCreate($d,[Impact.Server.Domain.MotionTextKeyDefinition[]]$hits,[ref]$expanded,[ref]$reason)){throw ('Canonical hit timing refused/'+$reason)}
 [ordered]@{Derived=[ordered]@{Skill=[int]$d.SkillId;Registered=[int]$rank;Actionless=$false;PreparationMilliseconds=0;LastHitMilliseconds=[Math]::Max([int](($expanded|Measure-Object Tenths -Maximum).Maximum)*100,[int][Math]::Ceiling([double](($expanded|ForEach-Object{[double]$_.Source.TimeSeconds}|Measure-Object -Maximum).Maximum)*1000));EndMilliseconds=[int][Math]::Ceiling([double]$ends[0].TimeSeconds*1000);CastGateMilliseconds=$gate*100;Model=$modelKey;Action=$d.AnimationSelector;MotionSha256=$motion.SourceSha256;KfmSha256=$model.Source.Sha256};Motion=$motion;KfmAction=$model.FindAction([int]$d.AnimationSelector)}
}
$inputRows=@(for($n=0;$n -lt $original.Preparations.Count;$n++){[pscustomobject]@{Label=('Preparation'+$n);Native=$original.Preparations[$n].NativeInput}})+@([pscustomobject]@{Label='Execution';Native=$original.ExecutionInput})
$rootQueue=[Collections.Generic.Queue[uint32]]::new();$seen=[Collections.Generic.HashSet[uint32]]::new()
$executions=@(foreach($item in $inputRows){
 $native=$item.Native;$rank=[ushort]$native.ReleaseObservation.Context.ActualRank;[string]$reason=$null
 $d=$definitions.Get([ushort]$native.Plan.Skill,$rank,[ref]$reason)
 if(!$d){throw ('Current exact-rank execution unavailable/'+$reason)}
 foreach($id in $d.EffectIds){$rootQueue.Enqueue([uint32]$id)}
 [ordered]@{Label=$item.Label;Definition=(Spell $d);PlayerDefinition=(NativeRecord $players.GetByClientId([ushort]$native.Plan.Skill));Variables=(NativeRecord $variables.GetByClientId([ushort]$native.Plan.Skill));Timing=(Timing $d ([string]$native.ReleaseObservation.Context.Timing.Model) $rank)}
})
$effects=[Collections.Generic.List[object]]::new()
while($rootQueue.Count){
 $id=$rootQueue.Dequeue();if(!$seen.Add($id)){continue};if($seen.Count -gt 2048){throw 'Effect graph limit reached'}
 $lookup=$programs.Programs.Get($id);$p=$lookup.Program
 if(!$p){throw ('Current effect program unavailable/'+$id+'/'+$lookup.Reason)}
 $macros=@($p.Definition.Macros|Where-Object {$null -ne $_}|ForEach-Object{[ordered]@{Kind=$_.Kind;Slot=$_.SourceSlot;Parameters=@($_.Command.Parameters)}})
 foreach($m in $macros){if($m.Kind -eq 1084 -and $m.Parameters[0] -eq 100 -and $m.Parameters[1] -gt 0 -and $m.Parameters[2] -gt 0){$rootQueue.Enqueue([uint32]$m.Parameters[1])}}
 $effects.Add([ordered]@{Effect=$id;Gaps=@($p.Gaps);SourceSha256=$p.Definition.SourceSha256;RawFields=@($p.Definition.RawFields);Macros=$macros})
}
$rows=@($resources.GetAll('C_Spell.ini')|Where-Object {$_.Fields.Length -eq 87 -and $_.Fields[31] -eq '3' -and $_.Fields[33] -eq '64'}|ForEach-Object{[ordered]@{ClientId=$_.ClientId;ClientKey=$_.ClientKey;SourceRow=$_.SourceRow;RawFields=@($_.Fields)}})
$bindings=[ordered]@{Input=(Bound $inputs[0].FullName);Wrapper=(Bound (Join-Path $base 'wrapper-batch.json'));Setup=(Bound (Join-Path $base 'setup.json'));Sources=(Bound (Join-Path $base ('sources-'+$actor+'.json')));Whole=(Bound (Join-Path $base 'frames.json'));Admission=(Bound (Join-Path $base ('admission-'+$actor+'.json')));Release=(Bound (Join-Path $base ('release-'+$actor+'.json')))}
$payload=[ordered]@{SchemaVersion=1;Kind='current-book-resource-queue-control';ReadOnly=$true;StaticOnly=$false;GameSha256=$setup.GameSha256;PackageIndexSha256=$setup.PackageIndexSha256;Bindings=$bindings;Execution=[ordered]@{FrozenCore=(FreezeBinary $core);FrozenMap=(FreezeBinary (Join-Path $bin 'Impact.Map.dll'));FleetEvidence=(Bound $fleetPath);ExecutedCoreBeforeSha256=$coreHash;ExecutedCoreAfterSha256=(Get-FileHash -LiteralPath $core -Algorithm SHA256).Hash.ToLowerInvariant()};GenerationDefinition=(NativeRecord $book.Definition);Selector3Rows=$rows;ControllerDefinition=(NativeRecord $players.GetByClientId([ushort]$original.Controller.Skill));Executions=$executions;Effects=@($effects);SourceInfo=@('C_Spell.ini','C_SpellFormula.ini','C_Enchant.ini','Motion.ini'|ForEach-Object{$resources.GetSourceInfo($_)});HelperSha256=(Get-FileHash -LiteralPath $PSCommandPath -Algorithm SHA256).Hash.ToLowerInvariant();Boundary='Same executed Core and current resource Catalog. Family minimum-ID alias dedup and equal-family RNG remain explicit local policy; no native input, PG operation, official probability, GUI or formal verdict.'}
if($payload.Execution.ExecutedCoreAfterSha256 -ne $coreHash){throw 'Executed Core drifted'}
$bytes=[Text.UTF8Encoding]::new($false).GetBytes(($payload|ConvertTo-Json -Depth 55)+"`n")
$stream=[IO.File]::Open($out,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::Read)
try{$stream.Write($bytes,0,$bytes.Length)}finally{$stream.Dispose()}
[ordered]@{Output=$Output;Sha256=(Get-FileHash -LiteralPath $out -Algorithm SHA256).Hash.ToLowerInvariant();Controller=$original.Controller.Skill;Executions=$executions.Count;Families=$book.Definition.GenerationFamilies.Count}|ConvertTo-Json -Compress
