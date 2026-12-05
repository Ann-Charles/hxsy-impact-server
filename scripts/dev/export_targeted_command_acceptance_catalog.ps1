[CmdletBinding()]
param(
 [Parameter(Mandatory)][string]$RunDirectory,
 [Parameter(Mandatory)][string]$FleetEvidence,
 [Parameter(Mandatory)][Alias('Input')][string]$CommandInput,
 [Parameter(Mandatory)][string]$ProducerInput,
 [Parameter(Mandatory)][string]$Output,
 [string]$Database='work/runtime/sqlite/impact_client_18_0_1_58_idx_f6ca849d0efe.db'
)
# Only current canonical SQLite/Catalog reads. This does not run a game cast.
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
function WorkspacePath([string]$path){
 if(![IO.Path]::IsPathRooted($path)){$path=Join-Path $root $path}
 $path=[IO.Path]::GetFullPath($path)
 if(!$path.StartsWith($root+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase)){throw 'Evidence escapes workspace'}
 return $path
}
$outputPath=WorkspacePath $Output
if(!$outputPath.StartsWith((Join-Path $root 'work/tmp')+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase) -or (Test-Path -LiteralPath $outputPath)){throw 'Use a new immutable Catalog output under work/tmp'}
$base=WorkspacePath $RunDirectory
$inputPath=WorkspacePath $CommandInput; $producerPath=WorkspacePath $ProducerInput
if((Split-Path -Parent $inputPath) -ne $base -or (Split-Path -Parent $producerPath) -ne $base){throw 'Both original inputs must belong to this exact run'}
$wrapper=Get-Content -LiteralPath (Join-Path $base 'wrapper-batch.json') -Raw|ConvertFrom-Json
$setup=Get-Content -LiteralPath (Join-Path $base 'setup.json') -Raw|ConvertFrom-Json
$inputDocument=Get-Content -LiteralPath $inputPath -Raw|ConvertFrom-Json
$producerDocument=Get-Content -LiteralPath $producerPath -Raw|ConvertFrom-Json
$native=if($inputDocument.NativeInput){$inputDocument.NativeInput}else{$inputDocument}
$producerNative=if($producerDocument.NativeInput){$producerDocument.NativeInput}else{$producerDocument}
if($wrapper.ExitCode -ne 0 -or !$setup.Persistent -or !$setup.Retained -or $setup.Members.Count -ne 1){throw 'One actually completed retained run required; no static nomination is native proof'}
$source=Get-Content -LiteralPath (Join-Path $base ('sources-'+$setup.Members[0].Id+'.json')) -Raw|ConvertFrom-Json
$fleet=Get-Content -LiteralPath (WorkspacePath $FleetEvidence) -Raw|ConvertFrom-Json
$map=@($fleet.services|Where-Object role -eq map)
if($map.Count -ne 1){throw 'One exact original Map snapshot required'}
$bin=Split-Path -Parent $map[0].dll
$core=Join-Path $bin 'Impact.Gameplay.Core.dll'
$executedCoreHash=(Get-FileHash -LiteralPath $core -Algorithm SHA256).Hash.ToLowerInvariant()
if($executedCoreHash -ne $wrapper.Core.ToLowerInvariant()){throw 'Catalog binary differs from original native Core'}
$env:PATH=(Join-Path $bin 'runtimes/win-x64/native')+';'+$env:PATH
[void][System.Runtime.InteropServices.NativeLibrary]::Load((Join-Path $bin 'runtimes/win-x64/native/e_sqlite3.dll'))
foreach($file in Get-ChildItem -LiteralPath $bin -File -Filter '*.dll'){[void][System.Runtime.Loader.AssemblyLoadContext]::Default.LoadFromAssemblyPath($file.FullName)}
[SQLitePCL.Batteries_V2]::Init()
$resources=[Impact.Server.Persistence.ClientData.ClientResourceCatalog]::new((WorkspacePath $Database),$setup.GameSha256,$setup.PackageIndexSha256)
$spells=[Impact.Server.Persistence.ClientData.ClientTargetedSkillCatalog]::new($resources)
$effects=[Impact.Server.Persistence.ClientData.ClientCombatEffectCatalog]::new($resources)
$programs=[Impact.Server.Persistence.ClientData.ClientCombatEffectProgramCatalog]::new($effects,[Impact.Server.Persistence.ClientData.CurrentSkillEffectCatalog]::new($resources))
[string]$reason=$null
$command=$spells.Get([uint16]$native.Plan.Skill,[uint16]$native.ReleaseObservation.Context.ActualRank,[ref]$reason)
$producer=$spells.Get([uint16]$producerNative.Plan.Skill,[uint16]$producerNative.ReleaseObservation.Context.ActualRank,[ref]$reason)
if(!$command -or !$producer -or !$command.IsActionlessTargetCommand){throw ('Current actual-rank command/producer unavailable: '+$reason)}
$resolver=[Func[uint32,Impact.Server.Domain.CandidateCombatEffectProgramLookup]]{param([uint32]$id) $programs.Get($id)}
$commands=$null
if(![Impact.Server.Domain.CandidateSkillTargetCommands]::TrySelect($command,$resolver,[ref]$commands)){throw 'Complete public target-command qualification refused'}
[int]$gate=0
if(![Impact.Server.Persistence.ClientData.ClientPlayerSkillTimingCatalog]::TryReadCastGateTenths($command,[ref]$gate,[ref]$reason)){throw ('Current cast gate refused: '+$reason)}
$family=[Impact.Server.Persistence.ClientData.ClientSummonSelectionCatalog]::new($resources).Family([uint32]$source.Profile.ClassMask)
if(!$family){throw 'Current opt-in summon selection family unavailable'}
function SpellView($spell){[ordered]@{Skill=[int]$spell.SkillId;Kind=[int]$spell.Kind;Flags=[string]$spell.DefinitionFlags;FormulaKey=$spell.FormulaKey;FormulaSha256=$spell.FormulaSha256;SpellSha256=$spell.SpellSha256;WeaponMask=$spell.WeaponMask;SharedCooldownKey=$spell.SharedCooldownKey;TargetMode=$spell.TargetMode;AreaShapeMode=$spell.AreaShapeMode;AnimationSelector=$spell.AnimationSelector;CooldownTenths=$spell.CooldownTenths;IsActionlessTargetCommand=$spell.IsActionlessTargetCommand;Damage=$spell.Damage;EffectIds=@($spell.EffectIds);RootEffects=$spell.RootEffects;AdditionalRootEffects=$spell.AdditionalRootEffects;RawFields=@($spell.RawFields)}}
$emptyCollections=@('Conditions','ActorConditions','Start','End','Forms','Rides','Shields','DeathProtections','HealthFloors','DamageTransfers','LinearBlocks','SkillBlocks','PetModifiers','SpellHits','Controls','AttributeOverrides','GeneratedStart','BasicAttributes','Movement','SpellGroups','PeriodicHealth','PeriodicCommands')
function RootView([uint32]$id){
 $lookup=$programs.Get($id);$original=$effects.Get($id).Definition
 if(!$original -or !$lookup.Program -or $lookup.Program.Gaps.Count){throw ('Incomplete current root: '+$id)}
 $program=$lookup.Program
 $counts=[ordered]@{};foreach($name in $emptyCollections){$counts[$name]=$program.$name.Count}
 $once=@(foreach($item in $program.Once){
  $row=[ordered]@{Type=$item.GetType().Name;SourceSlot=$item.SourceSlot}
  if($item -is [Impact.Server.Domain.CandidateEffectPetAttackCommand]){$row.BirthType=$item.BirthType}
  if($item -is [Impact.Server.Domain.CandidateEffectSummonCommand]){
   foreach($name in @('OwnedType','IsOwned','Count','TemplateGroup','RequiredDistinctSelections','LifetimeTenths','IndependentLifetime')){$row[$name]=$item.$name}
  };$row
 })
 [ordered]@{Effect=$id;SourceSha256=$original.SourceSha256;RawFields=@($original.RawFields);Macros=@($original.Macros|ForEach-Object{[ordered]@{Kind=$_.Kind;SourceSlot=$_.SourceSlot;Parameters=@($_.Command.Parameters)}});Gaps=@($program.Gaps);PeriodTenths=$original.PeriodTenths;Counts=$counts;HasEvent=($null -ne $program.EventProgram);Once=$once}
}
function Copy-Record($value,[hashtable]$changes){
 $copy=$value.GetType().GetMethod('<Clone>$').Invoke($value,[object[]]@())
 foreach($name in $changes.Keys){$copy.GetType().GetProperty($name).SetValue($copy,$changes[$name])}
 return ,$copy
}
function DefinitionView([uint32]$id){
 $d=$effects.Get($id).Definition;if(!$d){throw ('Missing actual passive source definition: '+$id)}
 [ordered]@{Effect=$id;Kind=$d.Kind;SourceSha256=$d.SourceSha256;RawFields=@($d.RawFields);Macros=@($d.Macros|ForEach-Object{[ordered]@{Kind=$_.Kind;SourceSlot=$_.SourceSlot;Parameters=@($_.Command.Parameters)}})}
}
# Rebuild only the exact saved level/Road/expert passive source subset. This is
# not an invented equipment/Buff snapshot. Actual Map-born root and native root
# installation must independently agree with this public projection.
$expertState=[System.Text.Json.JsonSerializer]::Deserialize(($source.Profile.WeaponExpert|ConvertTo-Json -Depth 32),[Impact.Server.Domain.WeaponExpertState])
$profile=Copy-Record ([Impact.Server.Domain.CharacterInitialProfile]::Create([uint32]$source.Profile.ClassMask)) @{
 Level=[uint16]$source.Profile.Level;AdventureRoadNodes=[uint32[]]@($source.Profile.AdventureRoadNodes);WeaponExpert=$expertState
}
$factory=[Impact.Server.Domain.PlayerAttributeFactory]::new([uint32]$setup.Members[0].Id,[Impact.Server.Domain.PlayerAttributeMacroFactory]::QualifiedDefinitions)
$roadProjection=[Impact.Server.Persistence.ClientData.ClientAdventureRoadEffectCatalog]::new($resources).Project($profile,$factory)
$expertProjection=[Impact.Server.Persistence.ClientData.ClientWeaponExpertEffectCatalog]::new($resources).Project($profile,$factory)
$updates=[System.Collections.Generic.List[Impact.Server.Domain.PlayerAttributeSourceUpdate]]::new()
foreach($update in $roadProjection.ActiveSources){$updates.Add($update)}
foreach($update in $expertProjection.Sources){$updates.Add($update)}
[void]$factory.ApplyBatch($updates)
$passiveSnapshot=$factory.ReadSnapshot([DateTimeOffset]::UtcNow)
$replacements=@($passiveSnapshot.Skills.EffectReplacements.GetEnumerator()|Sort-Object Key|ForEach-Object{[ordered]@{Group=[int]$_.Key;Effect=[uint32]$_.Value}})
function EffectiveDefinition($definition){
 if($passiveSnapshot.Skills.EffectReplacements.ContainsKey($definition.SharedCooldownKey)){
  $replacement=[uint32]$passiveSnapshot.Skills.EffectReplacements[$definition.SharedCooldownKey]
  return Copy-Record $definition @{EnchantId=$replacement;EffectIds=[uint32[]]@($replacement)}
 }
 return $definition
}
$effectiveProducer=EffectiveDefinition $producer
$effectiveCommand=EffectiveDefinition $command
$commands=$null
if(![Impact.Server.Domain.CandidateSkillTargetCommands]::TrySelect($effectiveCommand,$resolver,[ref]$commands)){throw 'Public target-command qualifier refused actual saved passive mapping'}
$roadDefinition=[Impact.Server.Persistence.ClientData.ClientAdventureRoadCatalog]::new($resources,[Impact.Server.Persistence.ClientData.ClientParameterCatalog]::new($resources)).Get($profile.ClassMask)
$firstRoadKey=[uint32]([Numerics.BitOperations]::TrailingZeroCount([uint32]$profile.ClassMask)*9+1)
$roadNodes=@(foreach($position in $profile.AdventureRoadNodes){
 $row=@($resources.GetByClientId('C_AdventureRoad.ini',[uint32]($firstRoadKey+[Math]::Floor($position/9))))
 if($row.Count -ne 1){throw 'Unique saved selected Road source row unavailable'}
 [ordered]@{Position=$position;DefinitionIds=@($roadDefinition.Nodes[$position].DefinitionIds);Row=[ordered]@{ClientId=$row[0].ClientId;SourceSha256=$resources.GetSourceInfo('C_AdventureRoad.ini').Sha256;RawFields=@($row[0].Fields)}}
})
$replacementContributions=@(foreach($update in $updates){foreach($row in $update.Contributions){
 if($row.Definition.Id.StartsWith('skill.effect-replacement.',[StringComparison]::Ordinal)){
  [ordered]@{Source=$row.Source;SourceKindName=$row.Source.Kind.ToString();SourceSlot=$row.SourceSlot;Attribute=$row.Definition.Id;Value=$row.Value;RuleMerge=$row.Rule.Merge.ToString();EffectId=$row.EffectId;MacroKind=$row.MacroKind;EvaluationOrder=$row.EvaluationOrder}
 }
}})
$sourceIds=[System.Collections.Generic.HashSet[uint32]]::new()
foreach($node in $roadNodes){foreach($id in $node.DefinitionIds){[void]$sourceIds.Add([uint32]$id)}}
foreach($update in $updates){foreach($row in $update.Contributions){if($row.EffectId -gt 0){[void]$sourceIds.Add($row.EffectId)}}}
$producerPassiveProjection=[ordered]@{QualifiedFromSavedProfile=$true;Scope='saved-level-road-weapon-expert-passives';Profile=$source.Profile;SharedCooldownKey=$producer.SharedCooldownKey;CommandSharedCooldownKey=$command.SharedCooldownKey;EffectReplacements=$replacements;Contributions=@($updates);ReplacementContributions=$replacementContributions;ResolvedTotals=@($passiveSnapshot.Totals|Where-Object {$_.Definition.Id.StartsWith('skill.effect-replacement.',[StringComparison]::Ordinal)});SourceDefinitions=@($sourceIds|Sort-Object|ForEach-Object{DefinitionView $_});SelectedRoadNodes=$roadNodes;PendingCenterEffects=@($roadProjection.PendingCenterEffects);Boundary='Exact saved Profile public Road then expert projections and shared attribute factory, in the current build-plan order. MapRuntime.TryApplyPassiveSkillEffects applies Skills.EffectReplacements by SharedCooldownKey. Equipment, infusion and runtime Buff contributions are not reconstructed from absent data; actual Map-born/effect-root bytes must independently match the selected root. Existing candidate merge/rule provenance is preserved, not promoted to official/current-client adjudication.'}
$commandRoots=@($command.EffectIds|ForEach-Object{RootView $_})
$producerRoots=@($producer.EffectIds|ForEach-Object{RootView $_})
$effectiveCommandRoots=@($effectiveCommand.EffectIds|ForEach-Object{RootView $_})
$effectiveProducerRoots=@($effectiveProducer.EffectIds|ForEach-Object{RootView $_})
$selections=@(foreach($id in $family.Effects){
 $definition=$effects.Get([uint32]$id).Definition
 if(!$definition){throw 'Current selected effect source unavailable'}
 [ordered]@{Effect=[uint32]$id;Kind=$definition.Kind;SourceSha256=$definition.SourceSha256;RawFields=@($definition.RawFields);Macros=@($definition.Macros|ForEach-Object{[ordered]@{Kind=$_.Kind;SourceSlot=$_.SourceSlot;Parameters=@($_.Command.Parameters)}})}
})
if((Get-FileHash -LiteralPath $core -Algorithm SHA256).Hash.ToLowerInvariant() -ne $executedCoreHash){throw 'Actual executed Core changed during Catalog read'}
$coreFolder=Join-Path $root ('work/tmp/targeted-command-catalog-binaries/'+$executedCoreHash)
[void][IO.Directory]::CreateDirectory($coreFolder)
$frozenCore=Join-Path $coreFolder 'Impact.Gameplay.Core.dll'
if(Test-Path -LiteralPath $frozenCore){
 if((Get-FileHash -LiteralPath $frozenCore -Algorithm SHA256).Hash.ToLowerInvariant() -ne $executedCoreHash){throw 'Immutable Catalog Core changed'}
}else{
 $coreBytes=[IO.File]::ReadAllBytes($core)
 $copyHash=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($coreBytes)).ToLowerInvariant()
 if($copyHash -ne $executedCoreHash){throw 'Core drifted before immutable copy'}
 $coreStream=[IO.File]::Open($frozenCore,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::Read)
 try{$coreStream.Write($coreBytes,0,$coreBytes.Length)}finally{$coreStream.Dispose()}
}
if((Get-FileHash -LiteralPath $core -Algorithm SHA256).Hash.ToLowerInvariant() -ne $executedCoreHash){throw 'Executed Core drifted after immutable copy'}
$consumerOriginal=Join-Path $bin 'Impact.Map.dll'
$consumerHash=(Get-FileHash -LiteralPath $consumerOriginal -Algorithm SHA256).Hash.ToLowerInvariant()
$consumerFolder=Join-Path $root ('work/tmp/targeted-command-catalog-binaries/'+$consumerHash)
[void][IO.Directory]::CreateDirectory($consumerFolder)
$consumerFrozen=Join-Path $consumerFolder 'Impact.Map.dll'
if(!(Test-Path -LiteralPath $consumerFrozen)){
 $bytes=[IO.File]::ReadAllBytes($consumerOriginal)
 if([Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($bytes)).ToLowerInvariant() -ne $consumerHash){throw 'Map consumer drift before freeze'}
 $stream=[IO.File]::Open($consumerFrozen,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::Read)
 try{$stream.Write($bytes,0,$bytes.Length)}finally{$stream.Dispose()}
}
if((Get-FileHash -LiteralPath $consumerFrozen -Algorithm SHA256).Hash.ToLowerInvariant() -ne $consumerHash -or (Get-FileHash -LiteralPath $consumerOriginal -Algorithm SHA256).Hash.ToLowerInvariant() -ne $consumerHash){throw 'Map consumer changed during freeze'}
$producerPassiveProjection.ConsumerBinary=[ordered]@{OriginalPath=$consumerOriginal;Path=$consumerFrozen;Sha256=$consumerHash;BeforeSha256=$consumerHash;AfterSha256=$consumerHash;Boundary='Frozen native package Map consumer implementation; the projection above invokes its public data producers and reproduces its source-pinned shared-group substitution, not this private actor method.'}
$proof=[ordered]@{SchemaVersion=1;Kind='current-complete-targeted-pet-command';StaticOnly=$false;GameSha256=$setup.GameSha256;PackageIndexSha256=$setup.PackageIndexSha256;CoreSha256=$executedCoreHash;CorePath=$frozenCore;ExecutedCorePath=$core;ExecutedCoreBeforeSha256=$executedCoreHash;ExecutedCoreAfterSha256=$executedCoreHash;Command=(SpellView $command);Producer=(SpellView $producer);CommandRoots=$commandRoots;ProducerRoots=$producerRoots;EffectiveCommandEffectIds=@($effectiveCommand.EffectIds);EffectiveCommandRoots=$effectiveCommandRoots;EffectiveProducerEffectIds=@($effectiveProducer.EffectIds);EffectiveProducerRoots=$effectiveProducerRoots;ProducerPassiveProjection=$producerPassiveProjection;CurrentPublicTargetCommandsQualified=$true;Commands=@($commands|ForEach-Object{[ordered]@{SourceSlot=$_.SourceSlot;BirthType=$_.BirthType}});CastGateTenths=$gate;Family=$family;Selections=$selections;SourceInfo=@('C_Spell.ini','C_SpellFormula.ini','C_Enchant.ini','C_AdventureRoad.ini','C_WeaponExpert.ini','C_Parameter.ini','C_Level.ini'|ForEach-Object{$resources.GetSourceInfo($_)});InputSha256=(Get-FileHash -LiteralPath $inputPath -Algorithm SHA256).Hash;ProducerInputSha256=(Get-FileHash -LiteralPath $producerPath -Algorithm SHA256).Hash;FleetEvidence=[ordered]@{Path=(WorkspacePath $FleetEvidence);Sha256=(Get-FileHash -LiteralPath (WorkspacePath $FleetEvidence) -Algorithm SHA256).Hash};HelperSha256=(Get-FileHash -LiteralPath $PSCommandPath -Algorithm SHA256).Hash;Boundary='Exact actual positive-rank Catalog/public TrySelect and complete typed 1072 roots; saved-Profile passive projection retains original and effective roots separately. Executed Core before/after hashes and immutable same-byte CorePath; actual load path is provenance metadata only. Family capacity is a current producer/selection precondition, never a universal pet-attack count. Existing legacy mapping provenance is retained; no new V15 evidence or official semantics claimed. No native/PG/build/service or acceptance mutation.'}
$json=($proof|ConvertTo-Json -Depth 36)+"`n"
$stream=[IO.File]::Open($outputPath,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::Read)
try{$bytes=[Text.UTF8Encoding]::new($false).GetBytes($json);$stream.Write($bytes,0,$bytes.Length)}finally{$stream.Dispose()}
[ordered]@{Output=$Output;Command=$command.SkillId;Producer=$producer.SkillId;Qualified=$true;Commands=$commands.Count;FamilyCapacity=$family.Capacity}|ConvertTo-Json
