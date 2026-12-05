[CmdletBinding()]
param(
 [Parameter(Mandatory)][string]$FleetEvidence,
 [Parameter(Mandatory)][string]$Inventory,
 [Parameter(Mandatory)][string]$Output,
 [string]$RunDirectory,
 [string]$NativeInput,
 [switch]$FamilyOnly,
 [string]$ExpertContextSource,
 [string]$ExpertContextProof,
 [string]$WorkspaceRoot=(Get-Location).Path,
 [string]$Database='work/runtime/sqlite/impact_client_18_0_1_58_idx_f6ca849d0efe.db'
)
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath($WorkspaceRoot)
function PathIn([string]$value){
 if(![IO.Path]::IsPathRooted($value)){$value=Join-Path $root $value}
 $value=[IO.Path]::GetFullPath($value)
 if(!$value.StartsWith($root+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase)){throw 'Original leaves workspace'}
 return $value
}
function Bound([string]$path){$p=PathIn $path;[ordered]@{Path=[IO.Path]::GetRelativePath($root,$p).Replace('\','/');Sha256=(Get-FileHash -LiteralPath $p -Algorithm SHA256).Hash.ToLowerInvariant()}}
$outputPath=PathIn $Output
if(!$outputPath.StartsWith((Join-Path $root 'work/tmp/'),[StringComparison]::OrdinalIgnoreCase) -or (Test-Path -LiteralPath $outputPath)){throw 'Use a new work/tmp source output'}
$inventoryPath=PathIn $Inventory;$inventoryDoc=Get-Content -LiteralPath $inventoryPath -Raw|ConvertFrom-Json
$fleetPath=PathIn $FleetEvidence;$fleet=Get-Content -LiteralPath $fleetPath -Raw|ConvertFrom-Json
$map=@($fleet.services|Where-Object role -eq map)
if($map.Count -ne 1){throw 'Exactly one preserved Map package required'}
$bin=Split-Path -Parent $map[0].dll;$core=Join-Path $bin 'Impact.Gameplay.Core.dll'
$coreBefore=(Get-FileHash -LiteralPath $core -Algorithm SHA256).Hash.ToLowerInvariant()
$bindings=[ordered]@{Inventory=(Bound $inventoryPath)}
$execution=[ordered]@{FleetEvidence=(Bound $fleetPath)}
if(!$FamilyOnly){
 if(!$RunDirectory -or !$NativeInput){throw 'Actual run and original input required'}
 $base=PathIn $RunDirectory;$inputPath=PathIn $NativeInput
 if((Split-Path -Parent $inputPath) -ne $base){throw 'Another native input directory'}
 $wrapper=Get-Content -LiteralPath (Join-Path $base 'wrapper-batch.json') -Raw|ConvertFrom-Json
 $setup=Get-Content -LiteralPath (Join-Path $base 'setup.json') -Raw|ConvertFrom-Json
 $native=Get-Content -LiteralPath $inputPath -Raw|ConvertFrom-Json
 if($native.NativeInput){throw 'Preparation scope requires one original non-ordered input'}
 $meta=$native.SelectorPreparation
 if($wrapper.ExitCode -ne 0 -or @($setup.Members).Count -ne 1 -or !$meta -or $meta.SchemaVersion -ne 1 -or $meta.Mode -notin @('selector8-early-key-up','selector8-full-key-up') -or $wrapper.PreparationMode -ne $meta.Mode -or $wrapper.DirectReleaseRequested -or $wrapper.Core.ToLowerInvariant() -ne $coreBefore -or $wrapper.MapInstance -ne $map[0].instanceId){throw 'Actual retained preparation run identity differs'}
 $actor=$setup.Members[0].Id;$sourcePath=Join-Path $base "sources-$actor.json";$source=Get-Content -LiteralPath $sourcePath -Raw|ConvertFrom-Json
 if($native.Receipt.Character -ne $actor -or $source.Profile.WeaponExpert.SelectedBranch -ne $wrapper.Branch){throw 'Actual owner/branch differs'}
 foreach($name in @('GameSha256','PackageIndexSha256')){if($setup.$name -ne $inventoryDoc.$name){throw 'Actual current resource identity differs'}}
 foreach($pair in @(@('Input',$inputPath),@('Sources',$sourcePath),@('Whole',(Join-Path $base 'frames.json')),@('Wrapper',(Join-Path $base 'wrapper-batch.json')),@('Setup',(Join-Path $base 'setup.json')),@('Admission',(Join-Path $base "admission-$actor.json")),@('Release',(Join-Path $base "release-$actor.json")))){$bindings[$pair[0]]=Bound $pair[1]}
 $buildPath=PathIn $wrapper.BuildProof;$build=Get-Content -LiteralPath $buildPath -Raw|ConvertFrom-Json
 $productPath=PathIn $build.ProductBuildProof;$product=Get-Content -LiteralPath $productPath -Raw|ConvertFrom-Json
 $execution.BuildProof=Bound $buildPath;$execution.ProductBuildProof=Bound $productPath;$execution.ProductSourceManifest=Bound (PathIn $product.SourceManifest);$execution.ProductArtifactManifest=Bound (PathIn $product.ArtifactManifest)
}
$env:PATH=(Join-Path $bin 'runtimes/win-x64/native')+';'+$env:PATH
[void][Runtime.InteropServices.NativeLibrary]::Load((Join-Path $bin 'runtimes/win-x64/native/e_sqlite3.dll'))
foreach($file in Get-ChildItem -LiteralPath $bin -File -Filter '*.dll'){[void][Runtime.Loader.AssemblyLoadContext]::Default.LoadFromAssemblyPath($file.FullName)}
if([Impact.Server.Persistence.ClientData.ClientTargetedSkillCatalog].Assembly.Location -ne $core){throw 'Loaded Core location differs'}
[SQLitePCL.Batteries_V2]::Init()
$resources=[Impact.Server.Persistence.ClientData.ClientResourceCatalog]::new((PathIn $Database),$inventoryDoc.GameSha256,$inventoryDoc.PackageIndexSha256)
$definitions=[Impact.Server.Persistence.ClientData.ClientTargetedSkillCatalog]::new($resources)
$variables=[Impact.Server.Persistence.ClientData.ClientSpellVariableCatalog]::new($resources)
$models=[Impact.Server.Persistence.ClientData.ClientModelActionCatalog]::new($resources)
$motions=[Impact.Server.Persistence.ClientData.ClientMotionCatalog]::new($resources)
$effects=[Impact.Server.Persistence.ClientData.ClientCombatEffectCatalog]::new($resources)
$programs=[Impact.Server.Persistence.ClientData.CurrentSkillEffectCatalog]::new($resources)
function Spell($d){[ordered]@{Skill=[int]$d.SkillId;Kind=$d.Kind;WeaponMask=$d.WeaponMask;TargetMode=$d.TargetMode;AreaShapeMode=$d.AreaShapeMode;FormulaKey=$d.FormulaKey;SharedCooldownKey=$d.SharedCooldownKey;AnimationSelector=$d.AnimationSelector;SpellSha256=$d.SpellSha256;FormulaSha256=$d.FormulaSha256;RawFields=@($d.RawFields);EffectIds=@($d.EffectIds);RootEffects=$d.RootEffects;IsSelfEffectCast=$d.IsSelfEffectCast;Damage=$d.Damage}}
function Family([uint16]$id,[uint16]$rank){
 [string]$reason=$null;$normal=$definitions.Get($id,$rank,[ref]$reason)
 if(!$normal){throw ('Current normal unavailable/'+$reason)}
 $v=$variables.GetByClientId($id)
 if(!$v -or $v.DefinitionSelectorRaw -ne 8 -or $v.Variables.Count -ne 1 -or !$v.Variables.ContainsKey(1) -or $v.Variables[1].Count -ne 1 -or $v.First(1) -lt 1 -or $v.First(1) -gt [ushort]::MaxValue){throw 'Complete selector8 key1 single variant required'}
 $variant=$definitions.Get([uint16]$v.First(1),[uint16]$normal.FormulaKey,[ref]$reason)
 if(!$variant -or $normal.Kind -notin 2,18 -or $variant.Kind -ne $normal.Kind -or $variant.WeaponMask -ne $normal.WeaponMask -or $variant.TargetMode -ne $normal.TargetMode -or $variant.FormulaKey -ne $normal.FormulaKey -or $variant.SkillId -eq $normal.SkillId){throw 'Current inherited normal/variant family differs'}
 return [pscustomobject]@{Normal=$normal;Variant=$variant;Variable=$v}
}
function Timing($d,[string]$modelKey,[uint16]$rank){
 $model=$models.Get('char/'+$modelKey+'.kfm').Definition;$motion=$motions.Get($modelKey,[int]$d.AnimationSelector).Definition
 if(!$model -or !$model.FindAction([int]$d.AnimationSelector) -or !$motion -or $motion.DeclaredKeyCount -ne $motion.Keys.Count){throw 'Complete current execution action/Motion required'}
 $ends=@($motion.Keys|Where-Object Name -ceq end);$hits=@($motion.Keys|Where-Object {$_.Name.Contains('hit',[StringComparison]::Ordinal)}|Sort-Object TimeSeconds)
 if($d.IsSelfEffectCast -and $d.Damage.Attribute -eq 7 -and !$hits.Count -and $ends.Count -eq 1){$hits=$ends}
 if($ends.Count -ne 1 -or !$hits.Count -or $ends[0].TimeSeconds -le 0 -or @($motion.Keys|Where-Object{![float]::IsFinite($_.TimeSeconds) -or $_.TimeSeconds -lt 0}).Count -or @($hits|Where-Object{$_.TimeSeconds -gt $ends[0].TimeSeconds}).Count){throw 'Finite complete hit/end schedule required'}
 [string]$reason=$null;$expanded=$null;[int]$gate=0
 if(![Impact.Server.Domain.CandidatePlayerSkillHitExpansion]::TryCreate($d,[Impact.Server.Domain.MotionTextKeyDefinition[]]$hits,[ref]$expanded,[ref]$reason) -or ![Impact.Server.Persistence.ClientData.ClientPlayerSkillTimingCatalog]::TryReadCastGateTenths($d,[ref]$gate,[ref]$reason)){throw ('Canonical timing refused/'+$reason)}
 [ordered]@{Derived=[ordered]@{Skill=[int]$d.SkillId;Registered=[int]$rank;Actionless=$false;PreparationMilliseconds=0;LastHitMilliseconds=[Math]::Max([int](($expanded|Measure-Object Tenths -Maximum).Maximum)*100,[int][Math]::Ceiling([double](($expanded|ForEach-Object{[double]$_.Source.TimeSeconds}|Measure-Object -Maximum).Maximum)*1000));EndMilliseconds=[int][Math]::Ceiling([double]$ends[0].TimeSeconds*1000);CastGateMilliseconds=$gate*100;Model=$modelKey;Action=$d.AnimationSelector;MotionSha256=$motion.SourceSha256;KfmSha256=$model.Source.Sha256};Motion=$motion;KfmAction=$model.FindAction([int]$d.AnimationSelector)}
}

# Candidate evidence extension only. The old payload/FamilyOnly contract is unchanged.
function Copy-EvidenceRecord($Value,[hashtable]$Changes){
 $copy=$Value.GetType().GetMethod('<Clone>$').Invoke($Value,[object[]]@())
 foreach($name in $Changes.Keys){$copy.GetType().GetProperty($name).SetValue($copy,$Changes[$name])}
 return ,$copy
}
function Evidence-Row([string]$table,[uint32]$id){
 $rows=@($resources.GetByClientId($table,$id));if($rows.Count -ne 1){throw ('Exact current evidence row missing/'+$table+'/'+$id)}
 [ordered]@{ClientId=$id;ClientKey=$rows[0].ClientKey;SourceRow=$rows[0].SourceRow;RawFields=@($rows[0].Fields);SourceSha256=$resources.GetSourceInfo($table).Sha256}
}
function Evidence-Commands($commands){
 @(foreach($command in @($commands)){
  $properties=[ordered]@{}
  foreach($property in $command.PSObject.Properties){
   $value=$property.Value
   if($null -eq $value -or $value -is [string] -or $value -is [ValueType]){
    $properties[$property.Name]=$(if($value -is [TimeSpan]){[ordered]@{Ticks=$value.Ticks}}else{$value})
   }elseif($value -is [Collections.IEnumerable] -and $value -isnot [Collections.IDictionary]){
    $items=@($value);if(@($items|Where-Object {$null -ne $_ -and $_ -isnot [string] -and $_ -isnot [ValueType]}).Count -eq 0){$properties[$property.Name]=$items}else{$properties[$property.Name]=[ordered]@{OpaqueType=$value.GetType().FullName;Count=$items.Count}}
   }else{$properties[$property.Name]=[ordered]@{OpaqueType=$value.GetType().FullName}}
  }
  [ordered]@{Command=$command.GetType().Name;SourceSlot=$(if($command.PSObject.Properties['SourceSlot']){$command.SourceSlot}else{$command.Slot});Delta=$(if($command.PSObject.Properties['Delta']){$command.Delta}else{$null});Child=$(if($command.PSObject.Properties['ChildId']){$command.ChildId}else{$null});DurationTenths=$(if($command.PSObject.Properties['DurationTenths']){$command.DurationTenths}else{$null});Properties=$properties}
 })
}
function Evidence-Program([uint32]$stateKey){
 $identity=[Activator]::CreateInstance([Impact.Server.Domain.SceneEnchantIdentity])
 if(![Impact.Server.Domain.SceneEnchantIdentity]::TryFromStateKey($stateKey,[ref]$identity)){throw ('Evidence state key invalid/'+$stateKey)}
 $d=$effects.Get($identity.EffectId).Definition;$ordinary=$programs.Programs.Get($identity.EffectId).Program
 $p=if($identity.IsEventProjection){$ordinary.EventProgram.Program}else{$ordinary}
 if(!$d -or !$p){return [ordered]@{Effect=$identity.EffectId;StateKey=$stateKey;IsEventProjection=$identity.IsEventProjection;Available=$false;Kind=$null;SourceSha256=$null;RawFields=@();Gaps=@('compiled-program-unavailable');Once=@();End=@();PeriodicCommands=@();SpellHits=@();HolyChargeCommands=@();Macros=@();Children=@()}}
 $macros=if($identity.IsEventProjection){@($d.EventMacros)}else{@($d.OrdinaryMacros)}
 $all=@($p.Once)+@($p.End)+@($p.PeriodicCommands)+@($p.SpellHits);$children=[Collections.Generic.HashSet[uint32]]::new()
 foreach($cmd in $all){
  if($cmd.PSObject.Properties['ChildIds']){foreach($child in $cmd.ChildIds){[void]$children.Add([uint32]$child)}}
  if($cmd.PSObject.Properties['ChildId']){[void]$children.Add([uint32]$cmd.ChildId)}
  if($cmd.GetType().Name -eq 'CandidateEffectSpellHitCommand'){[void]$children.Add([uint32]$cmd.EffectId)}
 }
 [ordered]@{Effect=$identity.EffectId;StateKey=$stateKey;IsEventProjection=$identity.IsEventProjection;Available=$true;Kind=$d.Kind;SourceSha256=$d.SourceSha256;RawFields=@($d.RawFields);Gaps=@($p.Gaps);DirectGaps=@($p.DirectGaps);MacroDiagnostics=@($p.MacroDiagnostics);Once=@(Evidence-Commands $p.Once);End=@(Evidence-Commands $p.End);PeriodicCommands=@(Evidence-Commands $p.PeriodicCommands);SpellHits=@(Evidence-Commands $p.SpellHits);Start=@(Evidence-Commands $p.Start);GeneratedStart=@(Evidence-Commands $p.GeneratedStart);HolyChargeCommands=@($all|Where-Object {$_.GetType().Name -eq 'CandidateEffectHolySwordChargeCommand'}|ForEach-Object{[ordered]@{SourceSlot=$_.Slot;Delta=$_.Delta}});Macros=@($macros|ForEach-Object{[ordered]@{Kind=$_.Kind;SourceSlot=$_.SourceSlot;Parameters=@($_.RawParameters)}});Children=@($children|Where-Object {$_ -ne 0}|Sort-Object);EventProgram=$(if(!$identity.IsEventProjection -and $ordinary.EventProgram){[ordered]@{Trigger=$ordinary.EventProgram.Trigger;Probability=$ordinary.EventProgram.Probability;DurationTenths=$ordinary.EventProgram.DurationTenths;CooldownTenths=$ordinary.EventProgram.CooldownTenths;StateKey=[Impact.Server.Protocol.BuffPackets]::EventEffectId($identity.EffectId)}}else{$null});PhaseBoundary='Complete typed command arrays for this ordinary/event half; raw fields and compiler diagnostics retained. Delegates, where any, are explicitly unrendered.'}
}
function Evidence-Projection($saved){
 $parameters=[Impact.Server.Persistence.ClientData.ClientParameterCatalog]::new($resources)
 $roadCatalog=[Impact.Server.Persistence.ClientData.ClientAdventureRoadCatalog]::new($resources,$parameters)
 $expertCatalog=[Impact.Server.Persistence.ClientData.ClientWeaponExpertCatalog]::new($resources)
 $options=[System.Text.Json.JsonSerializerOptions]::new();$options.PropertyNameCaseInsensitive=$true
 $state=[System.Text.Json.JsonSerializer]::Deserialize(($saved.WeaponExpert|ConvertTo-Json -Depth 32),[Impact.Server.Domain.WeaponExpertState],$options)
 $profile=Copy-EvidenceRecord ([Impact.Server.Domain.CharacterInitialProfile]::Create([uint32]$saved.ClassMask)) @{Level=[uint16]$saved.Level;AdventureRoadNodes=[uint32[]]@($saved.AdventureRoadNodes);WeaponExpert=$state}
 $factory=[Impact.Server.Domain.PlayerAttributeFactory]::new([uint32]$actor,[Impact.Server.Domain.PlayerAttributeMacroFactory]::QualifiedDefinitions)
 $roadProjection=[Impact.Server.Persistence.ClientData.ClientAdventureRoadEffectCatalog]::new($resources).Project($profile,$factory)
 $expertProjection=[Impact.Server.Persistence.ClientData.ClientWeaponExpertEffectCatalog]::new($resources).Project($profile,$factory)
 $road=$roadCatalog.Get($profile.ClassMask);$nodeViews=@();$definitionViews=@();$rootSet=[Collections.Generic.HashSet[uint32]]::new()
 foreach($position in $profile.AdventureRoadNodes){
  $node=$road.Nodes[[uint32]$position];if(!$node){throw ('Actual saved Road position absent/'+$position)}
  $rowId=[uint32](([System.Numerics.BitOperations]::TrailingZeroCount([uint32]$profile.ClassMask))*9+1+[Math]::Floor($position/9))
  $nodeViews+=,[ordered]@{Position=$position;DefinitionIds=@($node.DefinitionIds);Column=[int]($position%9);OriginalRow=(Evidence-Row 'C_AdventureRoad.ini' $rowId)}
  foreach($id in $node.DefinitionIds){[void]$rootSet.Add([uint32]$id);$definitionViews+=,[ordered]@{Origin='saved-road';Position=$position;Effect=$id;Original=(Evidence-Row 'C_Enchant.ini' $id)}}
 }
 $expertRoots=@();$expertDefinitions=@();$activeBranch=$state.Weapons[$profile.ClassMask][$state.SelectedBranch]
 foreach($definition in $expertCatalog.Route($profile.ClassMask,$state.SelectedBranch)){
  $ids=@($definition.EffectsAt($activeBranch.Level));$expertDefinitions+=,[ordered]@{Id=$definition.Id;Origin='saved-expert-route';Level=$activeBranch.Level;EffectIds=$ids;Original=(Evidence-Row 'C_WeaponExpert.ini' $definition.Id);Definition=$definition}
  foreach($id in $ids){[void]$rootSet.Add([uint32]$id);$expertRoots+=,[ordered]@{Effect=$id;Origin='saved-expert-route';DefinitionId=$definition.Id;Original=(Evidence-Row 'C_Enchant.ini' $id)}}
 }
 foreach($allocation in $activeBranch.Allocation.GetEnumerator()|Sort-Object Key){
  $definition=$expertCatalog.Definitions[$allocation.Key];$id=$definition.CommonEffectId;[void]$rootSet.Add([uint32]$id)
  $expertDefinitions+=,[ordered]@{Id=$definition.Id;Origin='saved-expert-allocation';Rank=$allocation.Value;EffectIds=@($id);Original=(Evidence-Row 'C_WeaponExpert.ini' $definition.Id);Definition=$definition}
  $expertRoots+=,[ordered]@{Effect=$id;Origin='saved-expert-allocation';DefinitionId=$definition.Id;Rank=$allocation.Value;Original=(Evidence-Row 'C_Enchant.ini' $id)}
 }
 $events=@();foreach($pair in @(@('saved-road',$roadProjection.Events),@('saved-expert',$expertProjection.Events))){foreach($event in $pair[1]){$events+=,[ordered]@{Origin=$pair[0];EffectId=$event.EffectId;Trigger=$event.Trigger;Probability=$event.Probability;DurationTenths=$event.DurationTenths;CooldownTenths=$event.CooldownTenths;StateKey=[Impact.Server.Protocol.BuffPackets]::EventEffectId($event.EffectId);SpellGroups=@($event.SpellGroups);SourceEffectId=$event.SourceEffectId}}}
 $contributions=@();foreach($pair in @(@('saved-road',$roadProjection.ActiveSources),@('saved-expert',$expertProjection.Sources))){foreach($update in $pair[1]){foreach($contribution in $update.Contributions){$contributions+=,[ordered]@{Origin=$pair[0];Source=$update.Source;Contribution=[ordered]@{Source=$contribution.Source;SourceSlot=$contribution.SourceSlot;Definition=[ordered]@{Id=$contribution.Definition.Id;Name=$contribution.Definition.Name;Stage=$contribution.Definition.Stage.ToString();Unit=$contribution.Definition.Unit.ToString();NativeKey=$contribution.Definition.NativeKey;ConsumerQualified=$contribution.Definition.ConsumerQualified};Value=$contribution.Value;Rule=$contribution.Rule;EffectId=$contribution.EffectId;MacroKind=$contribution.MacroKind;EvaluationOrder=$contribution.EvaluationOrder}}}}}
 $addition=@($contributions|Where-Object {$_.Contribution.Definition.Id -eq 'profession.holy-charge-tick-addition'})
 [ordered]@{SavedProfile=$saved;Profile=$saved;RoadNodes=@($profile.AdventureRoadNodes);Nodes=$nodeViews;Definitions=$definitionViews;ExpertDefinitions=$expertDefinitions;ExpertRoots=$expertRoots;Events=$events;Contributions=$contributions;HolyTickContributions=$addition;RoadPendingCenterEffects=@($roadProjection.PendingCenterEffects);RootEffectIds=@($rootSet|Sort-Object);Scope='Exact saved level/class/Road/WeaponExpert public projections only. No equipment, temporary buff, learned-state, live account or whole-actor attribute frame is invented.'}
}
function Evidence-FrozenConsumers($manifest){
 $paths=@(
 'src/server/Services/Impact.Map/Runtime/MapRuntime.Gameplay.cs',
 'src/server/Services/Impact.Map/Runtime/MapRuntime.TargetSkills.cs',
 'src/server/Shared/Impact.Client.Protocol/Codecs/BuffPackets.cs',
 'src/server/Shared/Impact.Gameplay.Core/Domain/BuffDisplayLifecycle.cs',
 'src/server/Shared/Impact.Gameplay.Core/Domain/CandidateCombatEffectRuntime.Activity.cs',
 'src/server/Shared/Impact.Gameplay.Core/Domain/PlayerExtendedCombatMacros.cs',
 'src/server/Shared/Impact.Gameplay.Core/Domain/SharedSceneCombatBuffs.cs',
 'src/server/Shared/Impact.Gameplay.Core/Domain/SharedSceneNonAttackEffects.cs',
 'src/server/Shared/Impact.Gameplay.Core/Domain/SharedSceneNonAttackTrace.cs',
 'src/server/Shared/Impact.Gameplay.Core/Domain/SharedScenePlayerHolySword.cs',
 'src/server/Shared/Impact.Gameplay.Core/Domain/SharedScenePlayerTargetSkill.cs',
 'src/server/Shared/Impact.Gameplay.Core/Domain/SharedSceneWorldEffects.cs',
 'src/server/Shared/Impact.Gameplay.Core/Persistence/ClientData/ClientEffectProfessionHandlers.cs',
 'src/server/Shared/Impact.Gameplay.Core/Persistence/ClientData/ClientSpellVariableCatalog.cs',
 'src/server/Shared/Impact.Gameplay.Core/Protocol/PlayerDeathPackets.cs',
 'src/server/Shared/Impact.Gameplay.Core/Scenes/Presentation/ZoneSceneRuntime.cs')
 @(foreach($original in $paths){
  $entry=@($manifest|Where-Object {$_.Path.Replace('\','/') -ceq $original});if($entry.Count -ne 1){throw ('Product consumer source is not unique/'+$original)}
  $sha=$entry[0].Hash.ToLowerInvariant();if($sha -notmatch '^[0-9a-f]{64}$'){throw 'Invalid product consumer SHA'}
  $folder=Join-Path $root ('work/tmp/selector-resource-evidence-proposal-20261020/source-consumers/'+$sha);$frozen=Join-Path $folder ([IO.Path]::GetFileName($original))
  if(!(Test-Path -LiteralPath $frozen)){
   $current=PathIn $original;if((Get-FileHash -LiteralPath $current -Algorithm SHA256).Hash.ToLowerInvariant() -ne $sha){throw ('Product consumer differs before first evidence freeze/'+$original)}
   [void][IO.Directory]::CreateDirectory($folder);[IO.File]::Copy($current,$frozen,$false)
  }
  if((Get-FileHash -LiteralPath $frozen -Algorithm SHA256).Hash.ToLowerInvariant() -ne $sha){throw ('Frozen product consumer differs/'+$original)}
  [ordered]@{OriginalSource=$original;Sha256=$sha;FrozenSource=(Bound $frozen);ProductSourceManifest=$execution.ProductSourceManifest}
 })
}
function Evidence-Resource($payload){
 $diagnostics=@();$appendBindings=@();$captures=@()
 foreach($entry in @($wrapper.Appends)){
  if([IO.Path]::GetFileName([string]$entry.File) -cne $entry.File){throw 'Map append file must stay in exact original run'}
  $appendPath=Join-Path $base $entry.File;$binding=Bound $appendPath
  if($binding.Sha256 -cne $entry.Sha256.ToLowerInvariant() -or (Get-Item -LiteralPath $appendPath).Length -ne ([long]$entry.End-[long]$entry.Start)){throw 'Map append hash or byte range differs'}
  $appendBindings+=,[ordered]@{Binding=$binding;SourcePath=$entry.Path;Start=$entry.Start;End=$entry.End}
  $lineNumber=0;foreach($line in [IO.File]::ReadAllLines($appendPath)){$lineNumber++
   $marker='nonattack event trace: ';$offset=$line.IndexOf($marker,[StringComparison]::Ordinal)
   if($offset -lt 0){continue}
   $captured=$line.Substring($offset+$marker.Length)|ConvertFrom-Json
   if($captured.Schema -eq 1 -and $captured.Status -eq 'captured' -and $captured.Trigger -eq 10 -and $captured.InstanceId -eq $null -and $captured.Owner.ActorId -eq $actor){$captures+=,[ordered]@{Append=$binding;LineNumber=$lineNumber;RawLine=$line;Trace=$captured}}
  }
 }
 $execution.MapAppendBindings=$appendBindings
 $manifest=Get-Content -LiteralPath (PathIn $execution.ProductSourceManifest.Path) -Raw|ConvertFrom-Json
 if((Bound $execution.ProductSourceManifest.Path).Sha256 -cne $execution.ProductSourceManifest.Sha256){throw 'Product source manifest changed'}
 $execution.SourceConsumerBindings=Evidence-FrozenConsumers $manifest
 $parameter=Evidence-Row 'C_Parameter.ini' 534;$parameter.NumericValue=[Impact.Server.Persistence.ClientData.ClientParameterCatalog]::new($resources).GetNumericValue(534)
 $projection=$null;try{$projection=Evidence-Projection $source.Profile}catch{$diagnostics+=,[ordered]@{Stage='saved-profile-public-projection';Reason=$_.Exception.ToString()}}
 $states=[Collections.Generic.HashSet[uint32]]::new();foreach($graph in $payload.Effects){[void]$states.Add([uint32]$graph.StateKey)}
 if($projection){foreach($id in $projection.RootEffectIds){[void]$states.Add([uint32]$id)};foreach($event in $projection.Events){[void]$states.Add([uint32]$event.EffectId);[void]$states.Add([uint32]$event.StateKey)}}
 foreach($capture in $captures){[void]$states.Add([uint32]$capture.Trace.Effect);[void]$states.Add([Impact.Server.Protocol.BuffPackets]::EventEffectId([uint32]$capture.Trace.Effect))}
 $todo=[Collections.Generic.Queue[uint32]]::new();foreach($state in $states){$todo.Enqueue($state)};$evidencePrograms=@()
 while($todo.Count){
  if($states.Count -gt 1024){throw 'Saved resource source closure exceeds1024'}
  $state=$todo.Dequeue();$program=Evidence-Program $state;$evidencePrograms+=,$program
  if(!$program.Available){$diagnostics+=,[ordered]@{Stage='resource-program';StateKey=$state;Reason='compiled-program-unavailable'};continue}
  foreach($child in @($program.Children)) {if($states.Add([uint32]$child)){$todo.Enqueue([uint32]$child)}}
  if($program.EventProgram -and $states.Add([uint32]$program.EventProgram.StateKey)){$todo.Enqueue([uint32]$program.EventProgram.StateKey)}
 }
 $mutationCatalog=@();foreach($row in $resources.GetAll('C_Enchant.ini')){
  $slots=@(0..3|Where-Object {$row.Fields.Count -eq 63 -and $row.Fields[9+7*$_] -ceq '3027'})
  if(!$slots.Count){continue}
  $macros=@();$familyDiagnostics=@();foreach($slot in $slots){
   $values=@($row.Fields[(10+7*$slot)..(15+7*$slot)]);$typed=@()
   foreach($value in $values){[int]$number=0;if($value -and ![int]::TryParse($value,[Globalization.NumberStyles]::AllowLeadingSign,[Globalization.CultureInfo]::InvariantCulture,[ref]$number)){$familyDiagnostics+='noninteger3027-parameter'};$typed+=$number}
   if(@($typed|Select-Object -Skip 1|Where-Object {$_ -ne 0}).Count){$familyDiagnostics+='unqualified3027-controls'}
   if($typed[0] -lt 0){$familyDiagnostics+='negative3027-delta'}
   $macros+=,[ordered]@{Kind=3027;SourceSlot=1+$slot;Parameters=$values;TypedParameters=$typed;Delta=$typed[0]}
  }
  $normalProgram=Evidence-Program ([uint32]$row.ClientId);$eventProgram=$null
  if($normalProgram.EventProgram){$eventProgram=Evidence-Program ([uint32]$normalProgram.EventProgram.StateKey)}
  $mutationCatalog+=,[ordered]@{Effect=$row.ClientId;SourceSha256=$resources.GetSourceInfo('C_Enchant.ini').Sha256;RawFields=@($row.Fields);Macros=$macros;OrdinaryProgram=$normalProgram;EventProgram=$eventProgram;Classification=$(if($familyDiagnostics.Count){'unqualified-or-negative'}else{'nonnegative-complete-raw3027-controls'});Diagnostics=$familyDiagnostics}
 }
 [ordered]@{SchemaVersion=1;Kind='current-source-bound-holy-resource-evidence';Scope='SavedProfile Road/Expert public projections plus actually published own effects and permanent trigger10 captures; all current raw3027-family controls are separately enumerated. No equipment full snapshot or native zero is fabricated.';Parameter534=$parameter;HolySwordChargeStep=$variables.HolySwordChargeStep;SavedProfileProjection=$projection;Programs=@($evidencePrograms|Sort-Object StateKey);ActualNonAttackCaptures=$captures;ResourceMutationCatalog=$mutationCatalog;Diagnostics=$diagnostics}
}

if($FamilyOnly){
 if(!$ExpertContextSource -or !$ExpertContextProof){throw 'Complete current expert source/proof required for nominations'}
 $tierPath=PathIn $ExpertContextSource;$tier=Get-Content -LiteralPath $tierPath -Raw|ConvertFrom-Json;$tierProofPath=PathIn $ExpertContextProof;$tierProof=Get-Content -LiteralPath $tierProofPath -Raw|ConvertFrom-Json
 if($tierProof.OutputSha256.ToLowerInvariant() -ne (Get-FileHash -LiteralPath $tierPath -Algorithm SHA256).Hash.ToLowerInvariant() -or $tier.GameSha256 -ne $inventoryDoc.GameSha256 -or $tier.PackageIndexSha256 -ne $inventoryDoc.PackageIndexSha256){throw 'Current tier source identity differs'}
 $bindings.ExpertContextSource=Bound $tierPath;$bindings.ExpertContextProof=Bound $tierProofPath
 $families=@();$diagnostics=@()
 foreach($row in $resources.GetAll('C_Spell.ini')|Where-Object {$_.Fields.Count -eq 87 -and $_.Fields[31] -eq '8'}){
  try{$f=Family ([uint16]$row.ClientId) 1;$families+=,[ordered]@{Normal=(Spell $f.Normal);Variant=(Spell $f.Variant);ClientId=$row.ClientId;SourceRow=$f.Variable.SourceRow;ProbeOnly=$true}}
  catch{$diagnostics+=,[ordered]@{ClientId=$row.ClientId;Reason=$_.Exception.Message}}
 }
 if(@($tier.LevelRanges).Count -eq 0 -or @($tier.LevelRanges|Where-Object {$_.Qualified -ne $true}).Count){throw 'Complete qualified current LevelRanges required'}
 $contexts=@(foreach($range in $tier.LevelRanges){foreach($f in $families){if($range.OwnerClassMask -eq $f.Normal.WeaponMask -and @($range.EffectiveRegistrationCandidates) -contains $f.Normal.Skill){
  [ordered]@{Key=('{0}:{1}:{2}' -f $range.OwnerClassMask,$range.Branch,$f.Variant.Skill);OwnerClassMask=$range.OwnerClassMask;Branch=$range.Branch;ParentSkillId=$f.Normal.Skill;VariantSkillId=$f.Variant.Skill;RangeId=$range.RangeId;FromLevel=$range.FromLevel;ToLevel=$range.ToLevel;SourceKind='current-selector8-resource-variant';NominationOnly=$true}
 }}})
 if(!$contexts.Count){throw 'No all-family legal branch contexts were derived; no empty-source qualification'}
 $payload=[ordered]@{Families=$families;Contexts=$contexts;Diagnostics=$diagnostics;Scope='All canonical selector8 families and all supplied current legal expert intervals; qualification nominations only, no native rank or accepted mark. Road-only parent grants require separate saved-Road proof, not an invented tier union.'}
}else{
 $master=[uint16]$meta.RequestedMaster;$rank=[uint16]$meta.ActualParentNativeRank
 if(!$rank -or $master -ne $native.Plan.Skill){throw 'Actual parent rank/master required'}
 $f=Family $master $rank;$modelKey=[string]$native.ReleaseObservation.Context.Timing.Model
 if($modelKey -cnotin @('g','b','l','s')){throw 'Actual observer model required'}
 $warning=$f.Normal.RawFields[36];if($warning -notmatch '^([0-9]+)(?:\..*)?$'){throw 'Current preparation source prefix required'}
 $prepMs=[int]$Matches[1]*100;$prepAction=[int]$f.Normal.RawFields[2];$model=$models.Get('char/'+$modelKey+'.kfm').Definition
 if($prepMs -le 0 -or !$model.FindAction($prepAction)){throw 'Current source preparation/action unavailable'}
 $rootIds=[Collections.Generic.HashSet[uint32]]::new();foreach($id in @($f.Normal.EffectIds)+@($f.Variant.EffectIds)){[void]$rootIds.Add($id)}
 $published=@()
 # Capture every actually published own effect during this zone, not a guessed
 # full equipment snapshot. Recursive current child-bearing command properties
 # close Once/End/periodic/spell-hit graphs; unsupported programs retain gaps.
 foreach($frame in $native.Frames){$raw=[Convert]::FromHexString($frame.Hex);if($frame.Opcode -eq 17501 -and $raw.Length -ge 34 -and [BitConverter]::ToUInt32($raw,2) -eq $actor){
  $wire=[BitConverter]::ToUInt32($raw,6);$identity=[Activator]::CreateInstance([Impact.Server.Domain.SceneEnchantIdentity])
  if(![Impact.Server.Domain.SceneEnchantIdentity]::TryFromStateKey($wire,[ref]$identity)){throw ('Invalid published effect state key/'+$wire)}
  $published+=,[ordered]@{At=$frame.At;Hex=$frame.Hex;WireEffectId=$wire;CanonicalEffectId=$identity.EffectId;IsEventProjection=$identity.IsEventProjection;StateKey=$identity.StateKey;SourceKey=[BitConverter]::ToUInt32($raw,25)}
  [void]$rootIds.Add($identity.StateKey)
 }}
 $queue=[Collections.Generic.Queue[uint32]]::new();foreach($id in $rootIds){$queue.Enqueue($id)};$graphs=@()
 while($queue.Count){
  if($rootIds.Count -gt 512){throw 'Current effect closure exceeds512 nodes'}
  $stateKey=$queue.Dequeue();$identity=[Activator]::CreateInstance([Impact.Server.Domain.SceneEnchantIdentity])
  if(![Impact.Server.Domain.SceneEnchantIdentity]::TryFromStateKey($stateKey,[ref]$identity)){throw ('Invalid graph state key/'+$stateKey)}
  $id=$identity.EffectId;$d=$effects.Get($id).Definition;$ordinary=$programs.Programs.Get($id).Program
  $p=if($identity.IsEventProjection){$ordinary.EventProgram.Program}else{$ordinary}
  if(!$d -or !$p){throw ('Current observed/root program missing/'+$identity.ToString())}
  if(!$identity.IsEventProjection -and $p.EventProgram){$eventKey=[Impact.Server.Protocol.BuffPackets]::EventEffectId($id);if($rootIds.Add($eventKey)){$queue.Enqueue($eventKey)}}
  $children=[Collections.Generic.HashSet[uint32]]::new()
  $commands=@($p.Once)+@($p.End)+@($p.PeriodicCommands)+@($p.SpellHits)
  foreach($cmd in $commands){
   if($cmd.PSObject.Properties['ChildIds']){foreach($child in $cmd.ChildIds){[void]$children.Add([uint32]$child)}}
   if($cmd.PSObject.Properties['ChildId']){[void]$children.Add([uint32]$cmd.ChildId)}
   if($cmd.GetType().Name -eq 'CandidateEffectSpellHitCommand'){[void]$children.Add([uint32]$cmd.EffectId)}
  }
  foreach($child in $children){if($child -and $rootIds.Add($child)){$queue.Enqueue($child)}}
  $macros=if($identity.IsEventProjection){@($d.EventMacros)}else{@($d.OrdinaryMacros)}
  $graphs+=,[ordered]@{Effect=$id;StateKey=$stateKey;IsEventProjection=$identity.IsEventProjection;Kind=$d.Kind;SourceSha256=$d.SourceSha256;RawFields=@($d.RawFields);Gaps=@($p.Gaps);Children=@($children|Sort-Object);CommandTypes=@($commands|ForEach-Object{$_.GetType().Name});HolyChargeCommands=@($commands|Where-Object {$_.GetType().Name -eq 'CandidateEffectHolySwordChargeCommand'}|ForEach-Object{[ordered]@{SourceSlot=$_.Slot;Delta=$_.Delta}});Macros=@($macros|ForEach-Object{[ordered]@{Kind=$_.Kind;SourceSlot=$_.SourceSlot;Parameters=@($_.RawParameters)}})}
 }
 $payload=[ordered]@{Normal=(Spell $f.Normal);Variant=(Spell $f.Variant);Variables=[ordered]@{Selector=$f.Variable.DefinitionSelectorRaw;Values=@($f.Variable.Variables.GetEnumerator()|Sort-Object Key|ForEach-Object{[ordered]@{Key=[int]$_.Key;Values=@($_.Value)}});SourceRow=$f.Variable.SourceRow;SourceSha256=$f.Variable.SourceSha256};ActualParentNativeRank=[int]$rank;ResourceClassMask=$f.Normal.WeaponMask;ResourceFullValue=1000;SourcePreparationMilliseconds=$prepMs;PreparationAction=$prepAction;PreparationKfmAction=$model.FindAction($prepAction);NormalTiming=(Timing $f.Normal $modelKey $rank);VariantTiming=(Timing $f.Variant $modelKey $rank);PublishedOwnEffects=$published;Effects=@($graphs|Sort-Object StateKey);ResourceSourceBoundary='Canonical ordinary/event namespaces retain exact published wire identities and each program half. Equipment/passive contributions absent from source snapshot are not fabricated. Native full/reset/no-reset observations are separate from a complete causal or official-formula claim.'}
}
if(!$FamilyOnly){$payload.ResourceEvidence=Evidence-Resource $payload}

$after=(Get-FileHash -LiteralPath $core -Algorithm SHA256).Hash.ToLowerInvariant();if($after -ne $coreBefore){throw 'Core changed during read'}
$frozenFolder=Join-Path $root ('work/tmp/selector-preparation-catalog-binaries/'+$coreBefore);[void][IO.Directory]::CreateDirectory($frozenFolder);$frozen=Join-Path $frozenFolder 'Impact.Gameplay.Core.dll'
if(!(Test-Path -LiteralPath $frozen)){[IO.File]::Copy($core,$frozen,$false)}
if((Get-FileHash -LiteralPath $frozen -Algorithm SHA256).Hash.ToLowerInvariant() -ne $coreBefore){throw 'Frozen Core differs'}
$execution.FrozenCore=Bound $frozen;$execution.BeforeCoreSha256=$coreBefore;$execution.AfterCoreSha256=$after
$mapBinary=Join-Path $bin 'Impact.Map.dll'
$mapBefore=(Get-FileHash -LiteralPath $mapBinary -Algorithm SHA256).Hash.ToLowerInvariant()
$mapFolder=Join-Path $root ('work/tmp/selector-preparation-catalog-binaries/'+$mapBefore);[void][IO.Directory]::CreateDirectory($mapFolder)
$frozenMap=Join-Path $mapFolder 'Impact.Map.dll'
if(!(Test-Path -LiteralPath $frozenMap)){[IO.File]::Copy($mapBinary,$frozenMap,$false)}
if((Get-FileHash -LiteralPath $frozenMap -Algorithm SHA256).Hash.ToLowerInvariant() -ne $mapBefore -or (Get-FileHash -LiteralPath $mapBinary -Algorithm SHA256).Hash.ToLowerInvariant() -ne $mapBefore){throw 'Map consumer changed during read'}
$execution.FrozenMap=Bound $frozenMap
$result=[ordered]@{SchemaVersion=1;Kind='current-selector8-preparation-family';ReadOnly=$true;StaticOnly=[bool]$FamilyOnly;GameSha256=$inventoryDoc.GameSha256;PackageIndexSha256=$inventoryDoc.PackageIndexSha256;Bindings=$bindings;Execution=$execution;Data=$payload;SourceInfo=@('C_Spell.ini','C_SpellFormula.ini','C_Enchant.ini','C_AdventureRoad.ini','C_WeaponExpert.ini','Motion.ini'|ForEach-Object{$resources.GetSourceInfo($_)});HelperSha256=(Get-FileHash -LiteralPath $PSCommandPath -Algorithm SHA256).Hash.ToLowerInvariant();Boundary='Canonical same-Core read only; preparation duration is existing local source-prefix policy. Static family nominations are not native/full-source/gameplay acceptance.'}
[IO.File]::WriteAllText($outputPath,($result|ConvertTo-Json -Depth 64)+[Environment]::NewLine,[Text.UTF8Encoding]::new($false))
[ordered]@{Output=$Output;Sha256=(Get-FileHash -LiteralPath $outputPath -Algorithm SHA256).Hash;StaticOnly=[bool]$FamilyOnly}|ConvertTo-Json -Compress
