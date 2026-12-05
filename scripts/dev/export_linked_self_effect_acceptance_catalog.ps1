[CmdletBinding()]
param(
 [Parameter(Mandatory)][string]$Output,
 [Parameter(Mandatory)][string]$RunDirectory,
 [Parameter(Mandatory)][string]$InputFile,
 [Parameter(Mandatory)][string]$ParentReview,
 [Parameter(Mandatory)][uint16]$ChildSkill,
 [Parameter(Mandatory)][string]$FleetEvidence,
 [Parameter(Mandatory)][string]$EquipmentBefore,
 [Parameter(Mandatory)][string]$EquipmentAfter,
 [string]$Database='work/runtime/sqlite/impact_client_18_0_1_58_idx_f6ca849d0efe.db',
 [string]$Harness='work/build/Impact.Server.Tests/bin/Debug/net8.0/Impact.Server.Tests.dll'
)
# Only reads completed originals and runs the pure Catalog exporter. It opens
# no native connection, performs no inspector/PG request, and never builds.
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
 return [ordered]@{Path=[IO.Path]::GetRelativePath($root,$p).Replace('\','/');Sha256=(Get-FileHash -LiteralPath $p -Algorithm SHA256).Hash.ToLowerInvariant()}
}
function FreezeBinary([string]$original){
 $value=Bound $original;$folder=Join-Path $root ('work/tmp/linked-self-effect-catalog-binaries/'+$value.Sha256)
 [void][IO.Directory]::CreateDirectory($folder);$target=Join-Path $folder ([IO.Path]::GetFileName($original))
 if(!(Test-Path -LiteralPath $target)){
  $bytes=[IO.File]::ReadAllBytes($original);$stream=[IO.File]::Open($target,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::Read)
  try{$stream.Write($bytes,0,$bytes.Length)}finally{$stream.Dispose()}
 }
 if((Bound $target).Sha256 -ne $value.Sha256 -or (Bound $original).Sha256 -ne $value.Sha256){throw 'Executed binary drifted'}
 return Bound $target
}
function WriteNew([string]$path,$value){
 $bytes=[Text.UTF8Encoding]::new($false).GetBytes(($value|ConvertTo-Json -Depth 100)+"`n")
 $stream=[IO.File]::Open($path,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::Read)
 try{$stream.Write($bytes,0,$bytes.Length)}finally{$stream.Dispose()}
}
$base=PathIn $RunDirectory;$out=PathIn $Output;$harnessPath=PathIn $Harness
if(!$out.StartsWith((Join-Path $root 'work/tmp')+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase) -or (Test-Path -LiteralPath $out)){throw 'Fresh work/tmp output required'}
$inputPath=if($InputFile.IndexOfAny([char[]]@('/','\')) -lt 0){PathIn (Join-Path $base $InputFile)}else{PathIn $InputFile}
if((Split-Path -Parent $inputPath) -ne $base){throw 'Input must be an original in this exact run'}
$wrapper=Get-Content -LiteralPath (Join-Path $base 'wrapper-batch.json') -Raw|ConvertFrom-Json -AsHashtable
$setup=Get-Content -LiteralPath (Join-Path $base 'setup.json') -Raw|ConvertFrom-Json -AsHashtable
$inputDocument=Get-Content -LiteralPath $inputPath -Raw|ConvertFrom-Json -AsHashtable
$native=if($inputDocument.ContainsKey('ExecutionInput')){$inputDocument.ExecutionInput}elseif($inputDocument.ContainsKey('NativeInput')){$inputDocument.NativeInput}else{$inputDocument}
if($wrapper.ExitCode -ne 0 -or !$setup.Persistent -or !$setup.Retained -or $setup.Members.Count -ne 1 -or !$native.ReleaseObservation -or $native.Inputs.Count -ne 1){throw 'One terminal retained completed input required'}
$actor=$setup.Members[0].Id;$sourcePath=Join-Path $base ('sources-'+$actor+'.json')
$source=Get-Content -LiteralPath $sourcePath -Raw|ConvertFrom-Json -AsHashtable
$fleet=Get-Content -LiteralPath (PathIn $FleetEvidence) -Raw|ConvertFrom-Json -AsHashtable
$map=@($fleet.services|Where-Object role -eq map)
if($map.Count -ne 1 -or $map[0].instanceId -ne $wrapper.MapInstance){throw 'Original exact Map fleet required'}
$bin=Split-Path -Parent (PathIn $map[0].dll);$core=Join-Path $bin 'Impact.Gameplay.Core.dll';$mapDll=Join-Path $bin 'Impact.Map.dll'
if((Bound $core).Sha256 -ne $wrapper.Core.ToLowerInvariant() -or (Bound $harnessPath).Sha256 -ne $wrapper.Harness.ToLowerInvariant()){throw 'Exporter harness/Core differs from actual completed run'}
$bindings=[ordered]@{Input=(Bound $inputPath);Wrapper=(Bound (Join-Path $base 'wrapper-batch.json'));Setup=(Bound (Join-Path $base 'setup.json'));Sources=(Bound $sourcePath);Whole=(Bound (Join-Path $base 'frames.json'));Admission=(Bound (Join-Path $base ('admission-'+$actor+'.json')));Release=(Bound (Join-Path $base ('release-'+$actor+'.json')))}
$execution=[ordered]@{FrozenCore=(FreezeBinary $core);FrozenMap=(FreezeBinary $mapDll);FleetEvidence=(Bound $FleetEvidence);ExecutedCoreBeforeSha256=(Bound $core).Sha256;ExecutedCoreAfterSha256=(Bound $core).Sha256;CatalogHarness=(FreezeBinary $harnessPath);CatalogExporter=(Bound $PSCommandPath);ParentReview=(Bound $ParentReview);EquipmentBefore=(Bound $EquipmentBefore);EquipmentAfter=(Bound $EquipmentAfter)}
$requestPath=$out+'.request.json'
$request=[ordered]@{SchemaVersion=1;Output=$out;Database=(PathIn $Database);CoreSha256=$wrapper.Core.ToLowerInvariant();GameSha256=$setup.GameSha256;PackageIndexSha256=$setup.PackageIndexSha256;Profile=$source.Profile;ParentSkill=$native.Plan.Skill;ChildSkill=$ChildSkill;Rank=$native.ReleaseObservation.Context.ActualRank;Model=$native.ReleaseObservation.Context.Timing.Model;Bindings=$bindings;Execution=$execution}
WriteNew $requestPath $request
Push-Location $root
try{& dotnet $harnessPath --export-linked-self-effect-catalog $requestPath;$exitCode=$LASTEXITCODE}finally{Pop-Location}
if($exitCode -ne 0){throw ('Pure Catalog exporter failed, actual exit '+$exitCode)}
if(!(Test-Path -LiteralPath $out) -or (Bound $core).Sha256 -ne $execution.ExecutedCoreBeforeSha256 -or (Bound $harnessPath).Sha256 -ne $execution.CatalogHarness.Sha256){throw 'Catalog failed or actual inputs drifted'}
[ordered]@{Output=(Bound $out);Request=(Bound $requestPath);BuildCount=0;NativeRequests=0;BusinessWrites=0}|ConvertTo-Json -Compress
