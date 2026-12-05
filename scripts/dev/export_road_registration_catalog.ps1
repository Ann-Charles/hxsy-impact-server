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
if([Impact.Server.Domain.AdventureRoadDefinition].Assembly.Location -ne $core){throw 'Actual loaded public Core location differs'}
[SQLitePCL.Batteries_V2]::Init()
$resources=[Impact.Server.Persistence.ClientData.ClientResourceCatalog]::new((WorkspacePath $Database),$setup.GameSha256,$setup.PackageIndexSha256)
$effects=[Impact.Server.Persistence.ClientData.ClientCombatEffectCatalog]::new($resources)
$roadCatalog=[Impact.Server.Persistence.ClientData.ClientAdventureRoadCatalog]::new($resources,[Impact.Server.Persistence.ClientData.ClientParameterCatalog]::new($resources))
$roadEffects=[Impact.Server.Persistence.ClientData.ClientAdventureRoadEffectCatalog]::new($resources)
$expertEffects=[Impact.Server.Persistence.ClientData.ClientWeaponExpertEffectCatalog]::new($resources)
$expert=[System.Text.Json.JsonSerializer]::Deserialize(($source.Profile.WeaponExpert|ConvertTo-Json -Depth 32),[Impact.Server.Domain.WeaponExpertState])
$profile=CopyRecord ([Impact.Server.Domain.CharacterInitialProfile]::Create([uint32]$source.Profile.ClassMask)) @{
 Level=[uint16]$source.Profile.Level;AdventureRoadNodes=[uint32[]]@($source.Profile.AdventureRoadNodes);WeaponExpert=$expert
}
$definition=$roadCatalog.Get($profile.ClassMask)
[void]$definition.ValidateSelection($profile.Level,$profile.AdventureRoadNodes)
$roadEffects.RequireLearnable($profile)
$road=$roadEffects.Project($profile,[Impact.Server.Domain.PlayerAttributeFactory]::new([uint32]$actor,[Impact.Server.Domain.PlayerAttributeMacroFactory]::QualifiedDefinitions))
$weapon=$expertEffects.Project($profile,[Impact.Server.Domain.PlayerAttributeFactory]::new([uint32]$actor,[Impact.Server.Domain.PlayerAttributeMacroFactory]::QualifiedDefinitions))
$firstKey=[uint32]([Numerics.BitOperations]::TrailingZeroCount([uint32]$profile.ClassMask)*9+1)
$queue=[System.Collections.Generic.Queue[uint32]]::new();$visited=[System.Collections.Generic.HashSet[uint32]]::new()
$nodes=@(foreach($position in $profile.AdventureRoadNodes){
 $rows=@($resources.GetByClientId('C_AdventureRoad.ini',[uint32]($firstKey+[Math]::Floor($position/9))))
 if($rows.Count -ne 1 -or $rows[0].Fields.Count -ne 11){throw 'Unique original Road row unavailable'}
 $roots=@($definition.Nodes[[uint32]$position].DefinitionIds)
 foreach($id in $roots){$queue.Enqueue([uint32]$id)}
 [ordered]@{Position=[uint32]$position;RootEffectIds=$roots;RawFields=@($rows[0].Fields);SourceSha256=$resources.GetSourceInfo('C_AdventureRoad.ini').Sha256}
})
$effectRows=[System.Collections.Generic.List[object]]::new()
while($queue.Count){
 $id=$queue.Dequeue();if(!$visited.Add($id)){continue};if($visited.Count -gt 4096){throw 'Unbounded Road permanent closure'}
 $lookup=$effects.Get($id);$e=$lookup.Definition;if(!$e){throw ('Missing original permanent source/'+$id)}
 $effectRows.Add([ordered]@{EffectId=$id;RawFields=@($e.RawFields);SourceSha256=$e.SourceSha256})
 foreach($macro in $e.OrdinaryMacros){
  if($macro.Kind -ne 1082 -or !$macro.Command){continue};$p=$macro.Command.Parameters
  if($p.Count -eq 6 -and $p[0] -ge 100 -and $p[0] -le 32767 -and $p[2] -eq -2 -and $p[3] -eq 0 -and $p[4] -eq 0 -and $p[5] -eq 0){$queue.Enqueue([uint32]$p[1])}
 }
}
$coreAfter=(Get-FileHash -LiteralPath $core -Algorithm SHA256).Hash.ToLowerInvariant()
if($coreAfter -ne $coreBefore){throw 'Executed Core changed during Catalog export'}
$folder=Join-Path $root ('work/tmp/road-registration-catalog-binaries/'+$coreBefore);[void][IO.Directory]::CreateDirectory($folder)
$frozen=Join-Path $folder 'Impact.Gameplay.Core.dll'
if(Test-Path -LiteralPath $frozen){if((Get-FileHash -LiteralPath $frozen -Algorithm SHA256).Hash.ToLowerInvariant() -ne $coreBefore){throw 'Frozen Core changed'}}else{[IO.File]::Copy($core,$frozen,$false)}
$buildPath=WorkspacePath $wrapper.BuildProof;$build=Get-Content -LiteralPath $buildPath -Raw|ConvertFrom-Json
$productPath=WorkspacePath $build.ProductBuildProof;$product=Get-Content -LiteralPath $productPath -Raw|ConvertFrom-Json
$bindings=[ordered]@{Inventory=(Bound $inventoryPath);Sources=(Bound $sourcePath);Input=(Bound $inputPath);Whole=(Bound (Join-Path $base 'frames.json'));Wrapper=(Bound (Join-Path $base 'wrapper-batch.json'));Admission=(Bound (Join-Path $base "admission-$actor.json"));Release=(Bound (Join-Path $base "release-$actor.json"));RoadNative=(Bound (Join-Path $base "road-native-$actor.json"));RoadPersisted=(Bound (Join-Path $base "road-persisted-$actor.json"))}
$journal=Join-Path $base "road-native-journal-$actor.json"
if(Test-Path -LiteralPath $journal){$bindings.RoadJournal=Bound $journal}
$result=[ordered]@{SchemaVersion=1;Kind='current-saved-road-registration-source';ReadOnly=$true;StaticOnly=$false;GameSha256=$setup.GameSha256;PackageIndexSha256=$setup.PackageIndexSha256;Bindings=$bindings;
 Execution=[ordered]@{FrozenCore=(Bound $frozen);BeforeCoreSha256=$coreBefore;AfterCoreSha256=$coreAfter;BuildProof=(Bound $buildPath);ProductBuildProof=(Bound $productPath);ProductSourceManifest=(Bound (WorkspacePath $product.SourceManifest));FleetEvidence=(Bound $fleetPath)};
 Road=[ordered]@{ClassMask=$profile.ClassMask;SelectedNodes=@($profile.AdventureRoadNodes);PointLevelCap=$definition.PointLevelCap;ValidateSelectionSucceeded=$true;RequireLearnableSucceeded=$true;Nodes=$nodes;GrantedSkills=@($road.GrantedSkills|Sort-Object);SwappedSkills=(SwapMap $road.SwappedSkills);PendingCenterRootEffectIds=@($road.PendingCenterEffects|ForEach-Object EffectId|Sort-Object -Unique)};
 Expert=[ordered]@{GrantedSkills=@($weapon.GrantedSkills|Sort-Object);SwappedSkills=(SwapMap $weapon.SwappedSkills)};EffectDefinitions=@($effectRows);
 SourceInfo=@('C_AdventureRoad.ini','C_Enchant.ini','C_Spell.ini','C_WeaponExpert.ini','C_Parameter.ini','C_Level.ini'|ForEach-Object{$resources.GetSourceInfo($_)});
 HelperSha256=(Get-FileHash -LiteralPath $PSCommandPath -Algorithm SHA256).Hash.ToLowerInvariant();Boundary='Read-only exact saved Profile projection and original deterministic permanent source paths. No native/gameplay execution, official-formula claim, PG write, accepted release or passed mark. Executed same-byte Core is immutable.'}
$json=$result|ConvertTo-Json -Depth 64
[IO.File]::WriteAllText($outputPath,$json+[Environment]::NewLine,[Text.UTF8Encoding]::new($false))
[ordered]@{Output=$outputPath;Sha256=(Get-FileHash -LiteralPath $outputPath -Algorithm SHA256).Hash;Core=$coreBefore;RoadGrantCount=@($road.GrantedSkills).Count}|ConvertTo-Json -Compress
