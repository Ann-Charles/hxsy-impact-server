param(
 [Parameter(Mandatory)][string]$Profession,
 [Parameter(Mandatory)][ValidateRange(0,1)][int]$TargetBranch,
 [Parameter(Mandatory)][ValidateSet('-1','0','1')][string]$ExpectedSelected,
 [Parameter(Mandatory)][string]$ExpectedLeftLevel,
 [Parameter(Mandatory)][string]$ExpectedLeftExperience,
 [Parameter(Mandatory)][string]$ExpectedRightLevel,
 [Parameter(Mandatory)][string]$ExpectedRightExperience,
 [Parameter(Mandatory)][ValidatePattern('^[a-zA-Z0-9-]+$')][string]$Run,
 [Parameter(Mandatory)][string]$BuildProof,
 [Parameter(Mandatory)][string]$SourceManifest,
 [Parameter(Mandatory)][string]$FleetEvidence,
 [Parameter(Mandatory)][ValidatePattern('^[0-9a-fA-F]{64}$')][string]$ExpectedGameSha256
)
$ErrorActionPreference='Stop'
Set-Location (Split-Path -Parent (Split-Path -Parent $PSScriptRoot))
function Exact-Level([string]$Value){
 [uint16]$parsed=0
 if($Value -notmatch '^[1-9][0-9]{0,2}$' -or ![uint16]::TryParse($Value,[Globalization.NumberStyles]::None,[Globalization.CultureInfo]::InvariantCulture,[ref]$parsed) -or $parsed -lt 1 -or $parsed -gt 255){throw 'Expected branch level must be an exact decimal integer1..255'}
 return $parsed
}
function Exact-Experience([string]$Value){
 [long]$parsed=0
 if($Value -notmatch '^(0|[1-9][0-9]*)$' -or ![long]::TryParse($Value,[Globalization.NumberStyles]::None,[Globalization.CultureInfo]::InvariantCulture,[ref]$parsed) -or $parsed -lt 0){throw 'Expected branch remainder must be an exact decimal integer0..9223372036854775807'}
 return $parsed
}
$leftLevel=Exact-Level $ExpectedLeftLevel;$leftExperience=Exact-Experience $ExpectedLeftExperience
$rightLevel=Exact-Level $ExpectedRightLevel;$rightExperience=Exact-Experience $ExpectedRightExperience
$selected=[int16]$ExpectedSelected
if($selected -eq $TargetBranch){throw 'Target branch must differ from expected selected branch; no same-branch substitute'}
# Use direct system pwsh until the separate Task/WMI visibility issue is fixed.
# Keep the exact process/hosted-DLL identity gate; GetProcess visibility alone is insufficient.
if(@(Get-CimInstance Win32_Process|Where-Object {$_.Name -eq 'dotnet.exe' -and $_.CommandLine -like '*Impact.Server.Tests.dll*'}).Count -ne 0){throw 'An existing native batch must finish first'}
$proof=Get-Content -LiteralPath $BuildProof -Raw|ConvertFrom-Json
$sources=@(Get-Content -LiteralPath $SourceManifest -Raw|ConvertFrom-Json)
if($sources.Count -ne $proof.Sources){throw 'Harness source manifest count differs from build proof'}
foreach($entry in $sources){if((Get-FileHash -LiteralPath $entry.Path -Algorithm SHA256).Hash -ne $entry.Hash){throw ('Frozen harness source changed: '+$entry.Path)}}
$harness=Join-Path (Get-Location) 'work/build/Impact.Server.Tests/bin/Debug/net8.0/Impact.Server.Tests.dll'
$buildExit=if($null -ne $proof.PSObject.Properties['BuildExitCode']){$proof.BuildExitCode}elseif($null -ne $proof.PSObject.Properties['ExitCode']){$proof.ExitCode}else{throw 'Build proof has no actual compiler exit code'}
if($null -ne $proof.PSObject.Properties['BuildExitCode'] -and $null -ne $proof.PSObject.Properties['ExitCode'] -and $proof.BuildExitCode -ne $proof.ExitCode){throw 'Conflicting compiler exit codes'}
if($buildExit -ne 0 -or (Get-FileHash -LiteralPath $harness -Algorithm SHA256).Hash -ne $proof.Dll){throw 'Harness build identity mismatch'}
$fleet=Get-Content -LiteralPath $FleetEvidence -Raw|ConvertFrom-Json
$map=@($fleet.services|Where-Object role -eq 'map');$game=@($fleet.services|Where-Object role -eq 'game')
if($map.Count -ne 1 -or $game.Count -ne 1){throw 'Require exact published Game and Map'}
foreach($svc in $fleet.services){
 $actual=Get-CimInstance Win32_Process -Filter ('ProcessId='+[int]$svc.pid)
 if(!$svc.ready -or !$svc.authenticated -or !$actual -or $actual.CommandLine.IndexOf($svc.dll,[StringComparison]::OrdinalIgnoreCase) -lt 0){throw ('Published role no longer matches: '+$svc.role)}
}
$coreFiles=@((Join-Path (Split-Path -Parent $map[0].dll) 'Impact.Gameplay.Core.dll'),(Join-Path (Split-Path -Parent $game[0].dll) 'Impact.Gameplay.Core.dll'))
foreach($coreFile in $coreFiles){if((Get-FileHash -LiteralPath $coreFile -Algorithm SHA256).Hash -ne $proof.Core){throw 'Published Game/Map Core differs from the harness build'}}
$gameAssembly=Join-Path (Split-Path -Parent $game[0].dll) 'Impact.Game.dll'
if((Get-FileHash -LiteralPath $gameAssembly -Algorithm SHA256).Hash -ne $ExpectedGameSha256){throw 'Published Game does not match the reviewed public expert-selection implementation'}
$date=[DateTimeOffset]::Now.ToString('yyyyMMdd')
$evidence=Join-Path (Get-Location) ('work/logs/'+$date+'/retained-expert-selection-'+$Run)
$console=Join-Path (Get-Location) ('work/tmp/retained-expert-selection-'+$Run+'-console.log')
if((Test-Path -LiteralPath $evidence) -or (Test-Path -LiteralPath $console)){throw 'Preserve prior evidence; choose a fresh run'}
$captures=@(foreach($service in @($game[0],$map[0])){foreach($streamName in @('stdout','stderr')){
 $path=$service.$streamName;$stream=[IO.File]::Open($path,'Open','Read','ReadWrite')
 try{[pscustomobject]@{Role=$service.role;Stream=$streamName;Path=$path;Start=$stream.Length}}finally{$stream.Dispose()}
}})
Get-ChildItem Env:HXSY_EXPERT_SELECT_*|ForEach-Object{Remove-Item -LiteralPath ('Env:'+ $_.Name)}
$env:HXSY_EXPERT_SELECT_PROFESSION=$Profession;$env:HXSY_EXPERT_SELECT_TARGET_BRANCH="$TargetBranch"
$env:HXSY_EXPERT_SELECT_EXPECTED_SELECTED=$selected.ToString([Globalization.CultureInfo]::InvariantCulture)
$env:HXSY_EXPERT_SELECT_EXPECTED_LEFT_LEVEL=$leftLevel.ToString([Globalization.CultureInfo]::InvariantCulture)
$env:HXSY_EXPERT_SELECT_EXPECTED_LEFT_EXPERIENCE=$leftExperience.ToString([Globalization.CultureInfo]::InvariantCulture)
$env:HXSY_EXPERT_SELECT_EXPECTED_RIGHT_LEVEL=$rightLevel.ToString([Globalization.CultureInfo]::InvariantCulture)
$env:HXSY_EXPERT_SELECT_EXPECTED_RIGHT_EXPERIENCE=$rightExperience.ToString([Globalization.CultureInfo]::InvariantCulture)
$env:HXSY_EXPERT_SELECT_EVIDENCE=$evidence
$started=[DateTimeOffset]::Now;$code=$null
try{
 & dotnet $harness --live-retained-expert-selection *> $console
 $code=$LASTEXITCODE
}finally{
 [IO.Directory]::CreateDirectory($evidence)|Out-Null
 $appends=@(foreach($capture in $captures){
  $stream=[IO.File]::Open($capture.Path,'Open','Read','ReadWrite')
  try{
   if($stream.Length -lt $capture.Start){throw 'Original Game/Map log was truncated'}
   $end=$stream.Length;$null=$stream.Seek($capture.Start,[IO.SeekOrigin]::Begin)
   $name='wrapper-'+$capture.Role+'-whole-append.'+$capture.Stream+'.log';$output=Join-Path $evidence $name
   $destination=[IO.File]::Open($output,'CreateNew','Write','Read')
   try{
    $remaining=$end-$capture.Start;$buffer=[byte[]]::new(65536)
    while($remaining -gt 0){$read=$stream.Read($buffer,0,[int][Math]::Min($remaining,$buffer.Length));if($read -eq 0){throw 'Incomplete bounded log capture'};$destination.Write($buffer,0,$read);$remaining-=$read}
   }finally{$destination.Dispose()}
   [pscustomobject]@{Role=$capture.Role;Stream=$capture.Stream;Path=$capture.Path;Start=$capture.Start;End=$end;File=$name;Sha256=(Get-FileHash -LiteralPath $output -Algorithm SHA256).Hash}
  }finally{$stream.Dispose()}
 })
 $postSourceMismatches=@($sources|Where-Object{(Get-FileHash -LiteralPath $_.Path -Algorithm SHA256).Hash -ne $_.Hash})
 $postPinsMatched=(Get-FileHash -LiteralPath $harness -Algorithm SHA256).Hash -eq $proof.Dll -and (Get-FileHash -LiteralPath $gameAssembly -Algorithm SHA256).Hash -eq $ExpectedGameSha256
 foreach($coreFile in $coreFiles){$postPinsMatched=$postPinsMatched -and (Get-FileHash -LiteralPath $coreFile -Algorithm SHA256).Hash -eq $proof.Core}
 [pscustomobject]@{Run=$Run;Profession=$Profession;TargetBranch=$TargetBranch;ExpectedSelected=$selected;ExpectedLeftLevel=$leftLevel;ExpectedLeftExperience=$leftExperience;ExpectedRightLevel=$rightLevel;ExpectedRightExperience=$rightExperience;Started=$started;Ended=[DateTimeOffset]::Now;ExitCode=$code;Harness=$proof.Dll;Core=$proof.Core;Game=$ExpectedGameSha256;BuildProof=$BuildProof;BuildProofSha256=(Get-FileHash -LiteralPath $BuildProof -Algorithm SHA256).Hash;SourceManifest=$SourceManifest;SourceManifestSha256=(Get-FileHash -LiteralPath $SourceManifest -Algorithm SHA256).Hash;FleetEvidence=$FleetEvidence;FleetEvidenceSha256=(Get-FileHash -LiteralPath $FleetEvidence -Algorithm SHA256).Hash;WrapperSha256=(Get-FileHash -LiteralPath $PSCommandPath -Algorithm SHA256).Hash;GameInstance=$game[0].instanceId;MapInstance=$map[0].instanceId;Appends=$appends;PostSourceMismatches=$postSourceMismatches;PostPinsMatched=$postPinsMatched;Boundary='Exactly one public native C64683 selection session with retained identities; no GM/XP/casts/fixtures/drops/branch preparation. Require exact full branch-state/expected prior values, normal Confirmed and actual PG re-projection. Only selection/cooldown and public derived projection may change. No skill records; next XP/skill runner reconnects with fresh actual sources.'}|ConvertTo-Json -Depth 6|Set-Content (Join-Path $evidence 'wrapper-batch.json') -Encoding utf8
 if(!$postPinsMatched -or $postSourceMismatches.Count -ne 0){throw 'Actual execution source/build identity changed during the native session'}
}
Get-Content -LiteralPath $console -Tail 12
if($null -eq $code){throw 'No actual native process terminal code'}
exit $code
