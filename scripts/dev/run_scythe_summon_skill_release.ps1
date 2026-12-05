param(
 [Parameter(Mandatory)][ValidateRange(0,1)][int]$Branch,
 [Parameter(Mandatory)][ValidatePattern('^[a-zA-Z0-9-]+$')][string]$Run,
 [Parameter(Mandatory)][string]$InputSequence,
 [Parameter(Mandatory)][string]$BuildProof,
 [Parameter(Mandatory)][string]$SourceManifest,
 [Parameter(Mandatory)][string]$FleetEvidence,
 [switch]$ScytheSummons,
 [uint[]]$SummonChoices=@(),
 [ValidateRange(1000,30000)][int]$BirthWaitMilliseconds=15000,
 [ValidateRange(1000,45000)][int]$ObserveMilliseconds=4000,
 [string]$RoadNodes,
 [Nullable[float]]$AssemblyX,
 [Nullable[float]]$AssemblyY
)
$ErrorActionPreference='Stop'
function Read-OptionalSummonRoadNodes([string]$raw){
 if([string]::IsNullOrWhiteSpace($raw)-or$raw-notmatch'^[0-9]+(,[0-9]+)*$'){throw 'RoadNodes requires an explicit comma-separated unsigned node list'}
 $nodes=[uint32[]]@($raw.Split(',')|ForEach-Object{[uint32]::Parse($_,[Globalization.NumberStyles]::None,[Globalization.CultureInfo]::InvariantCulture)})
 if($nodes.Count-eq0-or$nodes.Count-gt81-or@($nodes|Where-Object{$_-gt80}).Count-ne0-or@($nodes|Sort-Object -Unique).Count-ne$nodes.Count-or$nodes-notcontains40){throw 'RoadNodes must be unique0..80 positions including the public center40'}
 ,$nodes
}
$hasRoad=$PSBoundParameters.ContainsKey('RoadNodes')
$roadSelection=if($hasRoad){Read-OptionalSummonRoadNodes $RoadNodes}else{$null}
$hasAssemblyX=$PSBoundParameters.ContainsKey('AssemblyX');$hasAssemblyY=$PSBoundParameters.ContainsKey('AssemblyY')
if($hasAssemblyX-ne$hasAssemblyY-or$hasAssemblyX-and($null-eq$AssemblyX-or$null-eq$AssemblyY-or![float]::IsFinite([float]$AssemblyX)-or![float]::IsFinite([float]$AssemblyY))){throw 'AssemblyX/Y must be supplied together as finite current-map coordinates'}
Set-Location (Split-Path -Parent (Split-Path -Parent $PSScriptRoot))
if(!$ScytheSummons){throw 'Use explicit -ScytheSummons to allow native selection preparation'}
$Profession='scythe'
$Skills=$null
$DedicatedRoutes=$false
if($InputSequence -match ':grants'){throw 'Summon sequence uses real registered inputs, never grant expansion'}
if(@(Get-CimInstance Win32_Process|Where-Object {$_.Name -eq 'dotnet.exe' -and $_.CommandLine -like '*Impact.Server.Tests.dll*'}).Count -ne 0){throw 'An existing native batch must finish first'}
$proof=Get-Content -LiteralPath $BuildProof -Raw|ConvertFrom-Json
$sources=@(Get-Content -LiteralPath $SourceManifest -Raw|ConvertFrom-Json)
if($sources.Count -ne $proof.Sources){throw 'Harness source manifest count differs from build proof'}
foreach($entry in $sources){if((Get-FileHash -LiteralPath $entry.Path -Algorithm SHA256).Hash -ne $entry.Hash){throw ('Frozen harness source changed: '+$entry.Path)}}
$harness='F:/AI/hxsy/work/build/Impact.Server.Tests/bin/Debug/net8.0/Impact.Server.Tests.dll'
$buildExit = if($null -ne $proof.PSObject.Properties['BuildExitCode']){ $proof.BuildExitCode } elseif($null -ne $proof.PSObject.Properties['ExitCode']){ $proof.ExitCode } else {throw 'Build proof has no actual compiler exit code'}
if($null -ne $proof.PSObject.Properties['BuildExitCode'] -and $null -ne $proof.PSObject.Properties['ExitCode'] -and $proof.BuildExitCode -ne $proof.ExitCode){throw 'Conflicting actual compiler exit codes'}
if($buildExit -ne 0 -or (Get-FileHash -LiteralPath $harness -Algorithm SHA256).Hash -ne $proof.Dll){throw 'Harness build identity mismatch'}
$fleet=Get-Content -LiteralPath $FleetEvidence -Raw|ConvertFrom-Json
foreach($svc in $fleet.services){
 $actual=Get-CimInstance Win32_Process -Filter ('ProcessId='+[int]$svc.pid)
 if(!$svc.ready -or !$svc.authenticated -or !$actual -or $actual.CommandLine.IndexOf($svc.dll,[StringComparison]::OrdinalIgnoreCase) -lt 0){throw ('Published role no longer matches: '+$svc.role)}
}
$map=@($fleet.services|Where-Object role -eq 'map')
if($map.Count -ne 1){throw 'No unique Map'}
if((Get-FileHash -LiteralPath (Join-Path (Split-Path -Parent $map[0].dll) 'Impact.Gameplay.Core.dll') -Algorithm SHA256).Hash -ne $proof.Core){throw 'Published Map Core differs from harness'}
$evidence='F:/AI/hxsy/work/logs/20261020/skill-release-'+$Run
$console='F:/AI/hxsy/work/tmp/skill-release-'+$Run+'-console.log'
if((Test-Path -LiteralPath $evidence) -or (Test-Path -LiteralPath $console)){throw 'Preserve old evidence; choose a new run'}
$captures=@(foreach($path in @($map[0].stdout,$map[0].stderr)){
 $s=[IO.File]::Open($path,'Open','Read','ReadWrite');try{[pscustomobject]@{Path=$path;Start=$s.Length}}finally{$s.Dispose()}
})
Get-ChildItem Env:HXSY_REMAINING_*|ForEach-Object{Remove-Item -LiteralPath ('Env:'+ $_.Name)}
Get-ChildItem Env:HXSY_BOSS_*|ForEach-Object{Remove-Item -LiteralPath ('Env:'+ $_.Name)}
$env:HXSY_REMAINING_PROFESSION=$Profession
$env:HXSY_REMAINING_BRANCH="$Branch"
if($Skills){$env:HXSY_REMAINING_SKILLS=$Skills}
$env:HXSY_REMAINING_REPEATS='1'
$env:HXSY_REMAINING_RELEASE_ACCEPTANCE='1'
$env:HXSY_REMAINING_RELEASE_WINDOW_BUDGET_MS='60000'
$env:HXSY_REMAINING_OBSERVE_MS="$ObserveMilliseconds"
$env:HXSY_REMAINING_PROFESSION_EVIDENCE=$evidence
$env:HXSY_REMAINING_SCYTHE_SUMMONS='1'
if($hasRoad){$env:HXSY_REMAINING_ROAD_NODES=($roadSelection -join ',')}
# No reset parameter or environment value is supplied; the retained harness
# must validate the current original selection as a subset of this proposal.
if($hasAssemblyX){
 $env:HXSY_BOSS_ASSEMBLY_X=([float]$AssemblyX).ToString('R',[Globalization.CultureInfo]::InvariantCulture)
 $env:HXSY_BOSS_ASSEMBLY_Y=([float]$AssemblyY).ToString('R',[Globalization.CultureInfo]::InvariantCulture)
}

$env:HXSY_REMAINING_SCYTHE_BIRTH_WAIT_MS="$BirthWaitMilliseconds"
if($SummonChoices.Count -gt 0){$env:HXSY_REMAINING_SCYTHE_CHOICES=($SummonChoices -join ',')}
if($DedicatedRoutes){$env:HXSY_REMAINING_DEDICATED_ROUTES='1'}
if($InputSequence){$env:HXSY_REMAINING_INPUT_SEQUENCE=$InputSequence;$env:HXSY_REMAINING_INPUT_SEQUENCE_ONLY='1'}
$started=[DateTimeOffset]::Now;$code=$null
try{
 & dotnet $harness --live-remaining-professions *> $console
 $code=$LASTEXITCODE
}finally{
 [IO.Directory]::CreateDirectory($evidence)|Out-Null
 $appends=@(for($i=0;$i -lt $captures.Count;$i++){
  $c=$captures[$i];$s=[IO.File]::Open($c.Path,'Open','Read','ReadWrite')
  try{
   if($s.Length -lt $c.Start){throw 'Original Map log was truncated'}
   $end=$s.Length;$null=$s.Seek($c.Start,[IO.SeekOrigin]::Begin)
   $name=if($i -eq 0){'wrapper-map-whole-append.log'}else{'wrapper-map-whole-append.stderr.log'}
   $outPath=Join-Path $evidence $name
   $o=[IO.File]::Open($outPath,'CreateNew','Write','Read');try{$s.CopyTo($o)}finally{$o.Dispose()}
   [pscustomobject]@{Path=$c.Path;Start=$c.Start;End=$end;File=$name;Sha256=(Get-FileHash -LiteralPath $outPath -Algorithm SHA256).Hash}
  }finally{$s.Dispose()}
 })
 $roadBindings=@(foreach($file in @(Get-ChildItem -LiteralPath $evidence -File|Where-Object{$_.Name -match '^road-(native|native-journal|persisted|summon-registration)-[0-9]+\.json$'})){
  $value=$null;$readError=$null
  try{$value=Get-Content -LiteralPath $file.FullName -Raw|ConvertFrom-Json}catch{$readError=$_.Exception.Message}
  [ordered]@{File=$file.Name;Sha256=(Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash;Before=$value.Before;Expected=$value.Expected;Actual=$value.Actual;NativeWire=$value.NativeWire;Events=$value.Events;ReadError=$readError}
 })
 $sourceBindings=@(foreach($file in @(Get-ChildItem -LiteralPath $evidence -File -Filter 'sources-*.json')){
  $value=Get-Content -LiteralPath $file.FullName -Raw|ConvertFrom-Json
  [ordered]@{File=$file.Name;Sha256=(Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash;OriginalRoad=$value.OriginalRoad;ProfileRoad=$value.Profile.AdventureRoadNodes}
 })
 [pscustomobject]@{Run=$Run;Profession=$Profession;Branch=$Branch;Skills=$Skills;InputSequence=$InputSequence;RoadRequested=$hasRoad;RequestedRoadNodes=$roadSelection;RoadReset=$false;RoadEvidence=$roadBindings;OriginalSourceBindings=$sourceBindings;BeforeTargetBirthAssembly=$(if($hasAssemblyX){[ordered]@{X=$AssemblyX;Y=$AssemblyY;RequiresActualNativeMoveAndS65238=$true}}else{$null});ScytheSummons=$true;SummonChoices=$SummonChoices;BirthWaitMilliseconds=$BirthWaitMilliseconds;ObserveMilliseconds=$ObserveMilliseconds;Started=$started;Ended=[DateTimeOffset]::Now;ExitCode=$code;Harness=$proof.Dll;Core=$proof.Core;BuildProof=$BuildProof;BuildProofSha256=(Get-FileHash -LiteralPath $BuildProof -Algorithm SHA256).Hash;SourceManifest=$SourceManifest;SourceManifestSha256=(Get-FileHash -LiteralPath $SourceManifest -Algorithm SHA256).Hash;WrapperSha256=(Get-FileHash -LiteralPath $PSCommandPath -Algorithm SHA256).Hash;MapInstance=$map[0].instanceId;Appends=$appends;Boundary='One retained profession/branch native wooden-dummy run only. No Boss, no forced resource/learned/cooldown, no fabricated success; individual release rows and exact Confirmed need independent review. Explicit native Catalog selections and actual new owned births are retained; optional explicit append-only Road is learned through its real native request/state and retained after Confirmed; no reset or experience change. Command ReleaseUnproven needs independent Map source/target/pet commit review. No learned-value grant, tier advance or GM summon preparation. Optional paired assembly coordinates reuse actual Move and S65238 before target birth; a desired point is not proof of arrival.'}|ConvertTo-Json -Depth 5|Set-Content (Join-Path $evidence 'wrapper-batch.json') -Encoding utf8
}
Get-Content -LiteralPath $console -Tail 12
if($null -eq $code){throw 'No actual native exit code'}
exit $code
