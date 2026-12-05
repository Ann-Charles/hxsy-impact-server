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
 [string]$InputFile='',
 [uint16]$Skill=0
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
 $folder=Join-Path $root ('work/tmp/ordinary-auto-preparation-catalog-binaries/'+$hash)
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
$bindings=[ordered]@{};$executions=@();$effectRows=@();$inputEvidence=$null;$fleetBinding=$null
if($actual){
 $base=PathIn $RunDirectory
 $wrapper=Get-Content -LiteralPath (Join-Path $base 'wrapper-batch.json') -Raw|ConvertFrom-Json
 $setup=Get-Content -LiteralPath (Join-Path $base 'setup.json') -Raw|ConvertFrom-Json
 if($wrapper.ExitCode -ne 0 -or !$setup.Persistent -or !$setup.Retained -or $setup.Members.Count -ne 1){throw 'One terminal retained actual run required'}
 $actor=$setup.Members[0].Id
 if($InputFile){
  $inputPath=if(![IO.Path]::IsPathRooted($InputFile) -and $InputFile.IndexOfAny([char[]]@('/','\')) -lt 0){PathIn (Join-Path $base $InputFile)}else{PathIn $InputFile}
  $inputs=@(Get-Item -LiteralPath $inputPath)
 }else{
  $pattern=if($Skill){'input-'+$actor+'-'+$Skill+'-*.json'}else{'input-'+$actor+'-*.json'}
  $inputs=@(Get-ChildItem -LiteralPath $base -Filter $pattern -File)
 }
 if($inputs.Count -ne 1 -or $inputs[0].DirectoryName -ne $base){throw 'Exactly one original ordinary input in this run is required'}
 $inputDocument=Get-Content -LiteralPath $inputs[0].FullName -Raw|ConvertFrom-Json
 $inputEvidence=if($inputDocument.PSObject.Properties['NativeInput']){$inputDocument.NativeInput}else{$inputDocument}
 if(!$inputEvidence -or !$inputEvidence.Plan -or !$inputEvidence.ReleaseObservation -or $inputEvidence.Receipt.Character -ne $actor){throw 'Actual owner Plan/ReleaseObservation required, directly or in NativeInput'}
 if($Skill -and $Skill -ne $inputEvidence.Plan.Skill){throw 'Explicit Skill differs from original native Plan'}
 $Skill=[uint16]$inputEvidence.Plan.Skill
 if(!$Skill -or $inputEvidence.Plan.InputKind -ne 'ordinary-preparation'){throw 'Positive ordinary-preparation input required; held/release/keeping stays separate'}
 $fleetPath=PathIn $FleetEvidence
 $fleet=Get-Content -LiteralPath $fleetPath -Raw|ConvertFrom-Json
 $map=@($fleet.services|Where-Object role -eq map)
 if($map.Count -ne 1 -or $map[0].instanceId -ne $wrapper.MapInstance){throw 'Exact original Map instance required'}
 $bin=PathIn (Split-Path -Parent $map[0].dll)
 if($CoreDirectory -and (PathIn $CoreDirectory) -ne $bin){throw 'CoreDirectory differs from original Map bin'}
 $CoreDirectory=$bin
 if(($GameSha256 -and $GameSha256 -ne $setup.GameSha256) -or ($PackageIndexSha256 -and $PackageIndexSha256 -ne $setup.PackageIndexSha256)){throw 'Explicit resource identity differs from original setup'}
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
if([Impact.Server.Domain.PlayerSkillPreparationPolicy].Assembly.Location -ne $core){throw 'Loaded preparation policy Core location differs'}
[SQLitePCL.Batteries_V2]::Init()
$resources=[Impact.Server.Persistence.ClientData.ClientResourceCatalog]::new((PathIn $Database),$GameSha256,$PackageIndexSha256)
$variables=[Impact.Server.Persistence.ClientData.ClientSpellVariableCatalog]::new($resources)
$spellInfo=$resources.GetSourceInfo('C_Spell.ini');$formulaInfo=$resources.GetSourceInfo('C_SpellFormula.ini')
if(!$spellInfo -or $spellInfo.Version -ne 'V.16' -or $spellInfo.ColumnCount -ne 87 -or !$formulaInfo -or $formulaInfo.Version -ne 'V.4' -or $formulaInfo.ColumnCount -ne 22){throw 'Current complete Spell87/Formula22 sources required'}
$all=@($resources.GetAll('C_Spell.ini'))
function OrdinaryPreparation([string[]]$raw){
 if($raw.Count -ne 87){throw 'Complete source87 required while enumerating ordinary policy'}
 [uint32]$kind=0;[ulong]$flags=0
 if($raw[28].Length -and ![uint32]::TryParse($raw[28],[Globalization.NumberStyles]::None,[Globalization.CultureInfo]::InvariantCulture,[ref]$kind)){return $null}
 if($raw[30].Length -and ![ulong]::TryParse($raw[30],[Globalization.NumberStyles]::None,[Globalization.CultureInfo]::InvariantCulture,[ref]$flags)){return $null}
 if(![Impact.Server.Domain.PlayerSkillPreparationPolicy]::IsOrdinary($kind,$flags,$raw)){return $null}
 [int]$tenths=0
 if(![Impact.Server.Domain.CurrentSpellWarningBaseTime]::TryReadTenths($raw[36],[ref]$tenths)){throw 'Public qualified warning prefix drift'}
 $keeping=($flags -band ([ulong]1 -shl 36)) -ne 0 -or (($flags -band ([ulong]1 -shl 41)) -ne 0 -and $raw[34] -cnotin @('','0'))
 [ordered]@{PolicyQualified=$true;RawWarningBase=$raw[36];WarningBaseTenths=$tenths;WarningAction=[int]::Parse($raw[2],[Globalization.NumberStyles]::None,[Globalization.CultureInfo]::InvariantCulture);DefinitionFlagsRaw=$flags;DefinitionSelectorRaw=$raw[31];Kind=$kind;KeepingShape=[bool]$keeping}
}
$familyRows=@(foreach($row in ($all|Sort-Object ClientId,SourceRow)){
 $preparation=OrdinaryPreparation $row.Fields
 if(!$preparation){continue}
 if($null -eq $row.ClientId -or $row.ClientId -le 0 -or $row.ClientId -gt [ushort]::MaxValue){throw 'Policy family source client ID unavailable'}
 $variable=$null;$reason=$null
 try{$variable=NativeRecord ($variables.GetByClientId([ushort]$row.ClientId));if(!$variable){throw 'Current variable Catalog returned null'}}catch{$reason=$_.Exception.Message}
 [ordered]@{ClientId=[int]$row.ClientId;ClientKey=$row.ClientKey;SourceRow=$row.SourceRow;RawFields=@($row.Fields);Variables=$variable;VariableReason=$reason;OrdinaryPreparation=$preparation}
})
if(!$familyRows.Count -or @($familyRows.ClientId|Select-Object -Unique).Count -ne $familyRows.Count){throw 'Complete unique current ordinary preparation family required'}

# Preserve concrete command members, including derived record properties.
# System.Text.Json on IReadOnlyList<CandidateEffectOnceCommand> alone would
# erase their runtime fields. Delegates are described, never serialized or
# invoked by this projection. Resolution below uses the canonical read-only
# TargetedSkill Catalog with each actual input's exact registered formula rank.
function Project($value,[int]$depth=0){
 if($null -eq $value){return $null}
 $type=$value.GetType()
 if($depth -gt 40){$script:projectionIssues.Add('projection-depth-limit/'+$type.FullName);return [ordered]@{RuntimeType=$type.FullName;ProjectionReason='projection-depth-limit'}}
 if($value -is [Delegate]){return [ordered]@{RuntimeType=$type.FullName;DelegateOnly=$true;Method=$value.Method.Name;Invoked=$false}}
 if($value -is [string] -or $type.IsPrimitive -or $type.IsEnum -or $value -is [decimal] -or $value -is [Guid] -or $value -is [TimeSpan] -or $value -is [DateTime] -or $value -is [DateTimeOffset]){return NativeRecord $value}
 if($value -is [Collections.IDictionary]){
  $result=[ordered]@{};foreach($key in $value.Keys){$result[[string]$key]=Project $value[$key] ($depth+1)};return $result
 }
 if($value -is [Collections.IEnumerable]){
  $result=@(foreach($item in $value){Project $item ($depth+1)});return ,$result
 }
 if($type.FullName -eq 'Impact.Server.Domain.CandidateCombatEffectRuntime'){
  $script:projectionIssues.Add('opaque-runtime-reference');return [ordered]@{RuntimeType=$type.FullName;ProjectionReason='scene-runtime-is-not-static-data'}
 }
 $result=[ordered]@{RuntimeType=$type.FullName}
 foreach($property in $type.GetProperties([Reflection.BindingFlags]'Public,Instance')|Sort-Object Name){
  if($property.GetIndexParameters().Count){continue}
  try{$result[$property.Name]=Project ($property.GetValue($value)) ($depth+1)}catch{
   $reason='property-projection/'+$type.FullName+'/'+$property.Name+'/'+$_.Exception.Message
   $script:projectionIssues.Add($reason);$result[$property.Name]=[ordered]@{ProjectionReason=$reason}
  }
 }
 return $result
}

function GraphEdge($entry,[uint32]$child,[uint16]$rank,[string]$phase,[string]$type,[string]$relation){
 if(!$child){$entry.GraphReasons.Add('nonpositive-typed-effect-reference/'+$phase+'/'+$type);return}
 $entry.Edges.Add([ordered]@{Phase=$phase;CommandType=$type;Relation=$relation;Effect=$child;FormulaRank=[int]$rank})
 $script:autoGraphQueue.Enqueue([pscustomobject]@{Effect=$child;Rank=$rank})
}

function SpellDependencies($definition,[uint16]$rank,[string]$origin,[int]$depth=0,$path=$null){
 if($null -eq $path){$path=[Collections.Generic.HashSet[string]]::new()}
 $key=([string]$definition.SkillId+'/'+$rank)
 if($depth -gt 32 -or !$path.Add($key)){$script:spellGraphReasons.Add('linked-spell-cycle-or-depth/'+$origin+'/'+$key);return}
 try{
  if(!$script:spellGraphSeen.Add($key)){return}
  if($definition.AdditionalRootEffects){$script:autoGraphQueue.Enqueue([pscustomobject]@{Effect=[uint32]$definition.AdditionalRootEffects.EffectId;Rank=$rank})}
  $raw=[string]$definition.RawFields[52];if(!$raw){return}
  $parts=$raw.Split('$');[uint16]$child=0;[uint16]$limit=0
  if($parts.Count -ne 3 -or ![uint16]::TryParse($parts[0],[ref]$child) -or !$child -or ![uint16]::TryParse($parts[1],[ref]$limit) -or !$limit -or $parts[2] -notin @('0','1')){throw 'unqualified-current-linked-compound'}
  [string]$reason=$null;$nested=$definitions.GetTriggered($child,$rank,[ref]$reason)
  if(!$nested){throw ('current-linked-definition/'+$reason)}
  $script:linkedSkillRows.Add([ordered]@{Origin=$origin;ParentSkill=[int]$definition.SkillId;ChildSkill=[int]$child;FormulaRank=[int]$rank;RawLink=$raw;Limit=[int]$limit;Control=[int]$parts[2];Definition=(Spell $nested);Qualification='current-GetTriggered-source-reference-only'})
  foreach($id in $nested.EffectIds){$script:autoGraphQueue.Enqueue([pscustomobject]@{Effect=[uint32]$id;Rank=$rank})}
  SpellDependencies $nested $rank ($origin+'.Linked') ($depth+1) $path
 }catch{$script:spellGraphReasons.Add('linked-spell-dependency/'+$origin+'/'+$key+'/'+$_.Exception.Message)}
 finally{[void]$path.Remove($key)}
}

function TriggeredDependencies($entry,$command,[uint16]$rank,[string]$where,[int]$depth=0){
 if($depth -gt 32){$entry.GraphReasons.Add('typed-triggered-command-depth/'+$where);return}
 [string]$reason=$null
 try{
  $triggered=$definitions.GetTriggered([ushort]$command.Skill,$rank,[ref]$reason)
  if(!$triggered){throw ('current-triggered-definition/'+$reason)}
  $entry.TriggeredSpells.Add([ordered]@{Phase=$where;CommandType=$command.GetType().Name;SourceSlot=$command.SourceSlot;FormulaRank=[int]$rank;Skill=[int]$command.Skill;Definition=(Spell $triggered);IsResonanceSequence=$false})
  foreach($child in $triggered.EffectIds){GraphEdge $entry $child $rank $where $command.GetType().Name 'triggered-spell-root'}
  SpellDependencies $triggered $rank $where
  if($command.AdditionalSelfRoot){GraphEdge $entry $command.AdditionalSelfRoot.EffectId $rank $where $command.GetType().Name 'triggered-additional-self-root'}
  if($command.LinkedEffectSpell){TriggeredDependencies $entry $command.LinkedEffectSpell $rank ($where+'.LinkedEffectSpell') ($depth+1)}
 }catch{$entry.GraphReasons.Add('triggered-spell-projection/'+$where+'/'+$command.Skill+'/'+$_.Exception.Message)}
}

function GraphCommands($entry,$program,[uint16]$rank,[string]$prefix,[int]$depth=0){
 if($depth -gt 32){$entry.GraphReasons.Add('nested-program-depth-limit/'+$prefix);return}
 foreach($phase in @('Once','End','PeriodicCommands')){
  foreach($command in $program.$phase){
   $name=$command.GetType().Name;$where=$prefix+$phase
   if($name -in @('CandidateEffectChildCommand','CandidateEffectConditionalChildrenCommand')){
    foreach($child in $command.ChildIds){GraphEdge $entry $child $rank $where $name 'typed-child'}
   }elseif($name -in @('CandidateEffectTargetChildCommand','CandidateEffectChildByTypeCommand','CandidateEffectActivityChildCommand')){
    GraphEdge $entry $command.ChildId $rank $where $name 'typed-target-child'
   }elseif($name -eq 'CandidateEffectRemoveCommand'){
    foreach($child in $command.EffectIds){GraphEdge $entry $child $rank $where $name 'explicit-removal-reference'}
   }elseif($name -eq 'CandidateEffectResonanceSequenceCommand'){
    $entry.ResonanceSequences.Add([ordered]@{Phase=$where;CommandType=$name;SourceSlot=$command.SourceSlot;FormulaRank=[int]$rank;Definition=(NativeRecord $command.Definition);Notes=@($command.Definition.Notes);SourceSkillId=[int]$command.Definition.SourceSkillId;TriggeredSequenceOnly=$command.Definition.TriggeredSequenceOnly;NativeSecondFlag=$command.NativeSecondFlag;GeneratedOnly=$command.Definition.TriggeredSequenceOnly})
   }elseif($name -eq 'CandidateEffectTriggeredSpellCommand'){
    TriggeredDependencies $entry $command $rank $where
   }elseif($name -eq 'CandidateEffectCooldownResetCommand'){
    # These are timer target keys, not invoked spell roots. The public scene
    # command only calls ResetPlayerSkillCooldown for each original WORD.
    # Preserve them explicitly instead of treating a property named Skills as
    # an unknown spell invocation or traversing unrelated target effect graphs.
    $targets=@($command.Skills)
    if(!$targets.Count -or @($targets|Where-Object{$_ -le 0 -or $_ -gt [uint16]::MaxValue}).Count){
     $entry.GraphReasons.Add('invalid-cooldown-target-word-vector/'+$where)
    }else{
     $entry.NonExecutingSkillReferences.Add([ordered]@{Phase=$where;CommandType=$name;SourceSlot=$command.SourceSlot;Skills=$targets;RequiredProfessionMask=$command.RequiredProfessionMask;ClearDestinyReleaseGate=$command.ClearDestinyReleaseGate;Relation='cooldown-target-only-no-spell-execution'})
    }
   }elseif($name -eq 'CandidateEffectFormulaHealthCommand'){
    # This current definition identity labels a world health action. The
    # factory copies definition.EffectId/Kind; runtime queues health directly
    # and does not invoke another effect. Never invoke the formula delegate.
    $source=@($program.Definition.Macros|Where-Object{$_.Kind -eq 1002 -and $_.SourceSlot -eq $command.SourceSlot})
    $values=if($source.Count -eq 1 -and $source[0].Command){@($source[0].Command.Parameters)}else{@()}
    $valid=$command.EffectId -eq $program.Definition.EffectId -and $command.EffectKind -eq $program.Definition.Kind -and $command.EffectKind -in @(1,2) -and $values.Count -eq 6
    if($valid){
     $valid=@($values[0..3]|Where-Object{$_ -lt [short]::MinValue -or $_ -gt [short]::MaxValue -or $_ -ne [decimal]::Truncate($_)}).Count -eq 0 -and $values[4] -eq 0 -and $values[5] -eq 0 -and $values[0] -le $values[1] -and $values[2] -le $values[3] -and $values[0]*$values[1] -ge 0 -and $values[2]*$values[3] -ge 0 -and $command.MinimumRate -eq $values[0] -and $command.MaximumRate -eq $values[1] -and $command.MinimumAttackRate -eq $values[2] -and $command.MaximumAttackRate -eq $values[3]
    }
    if(!$valid){$entry.GraphReasons.Add('formula-health-current-source-or-original-domain-unqualified/'+$where)}else{
     $entry.SourceIdentityReferences.Add([ordered]@{Phase=$where;CommandType=$name;SourceSlot=$command.SourceSlot;Effect=$command.EffectId;EffectKind=$command.EffectKind;Parameters=$values;RawParameters=@($source[0].RawParameters);FormulaDelegateInvoked=$false;Relation='current-definition-formula-health-source-only-no-child-execution'})
    }
   }elseif($name -eq 'CandidateEffectMultiStrokeCommand'){
    # DecodeMultiStroke assigns the current definition's identity here. This
    # labels the staged extra-hit source, not a second effect to invoke.
    $parts=@($command.Parts)
    if($command.EffectId -ne $program.Definition.EffectId -or $parts.Count -ne 3 -or @($parts|Where-Object{$_.ProbabilityPercent -lt 0 -or $_.ProbabilityPercent -gt 100 -or $_.DamagePercent -lt 0 -or $_.DamagePercent -gt 999}).Count){
     $entry.GraphReasons.Add('multi-stroke-current-source-or-original-domain-unqualified/'+$where)
    }else{
     $entry.SourceIdentityReferences.Add([ordered]@{Phase=$where;CommandType=$name;SourceSlot=$command.SourceSlot;Effect=$command.EffectId;Parts=(NativeRecord $command.Parts);Relation='current-definition-multi-stroke-source-only'})
    }
   }else{
    $referenceProperties=@($command.GetType().GetProperties([Reflection.BindingFlags]'Public,Instance')|Where-Object{$_.Name -match 'Child|EffectId|Root|Skill' -and $_.Name -notin @('SourceSlot')})
    if($referenceProperties.Count){$entry.GraphReasons.Add('unhandled-reference-command/'+$where+'/'+$name+'/'+(($referenceProperties.Name|Sort-Object)-join ','))}
   }
  }
 }
 if($program.EventProgram){GraphCommands $entry $program.EventProgram.Program $rank ($prefix+'EventProgram.') ($depth+1)}
 if($program.PassiveSourceLifecycle){GraphCommands $entry $program.PassiveSourceLifecycle $rank ($prefix+'PassiveSourceLifecycle.') ($depth+1)}
 if($program.OwnedSummonControlPhases){$entry.GraphReasons.Add('owned-summon-phase-references-retained-in-CurrentProgram')}
 # Match the runtime's ValidateEventChildren reference enumeration. Ordinary
 # compiled attribute values and formula delegates are leaf/code metadata;
 # their mere existence is not an unresolved child graph. Actual triggering
 # attribute references still enter the same bounded source/rank traversal.
 foreach($hit in $program.SpellHits){GraphEdge $entry $hit.EffectId $rank ($prefix+'SpellHits') $hit.GetType().Name 'hit-effect-reference'}
 foreach($macro in $program.BasicAttributes){
  if($macro.Kind -in @(2144,2148,2149)){
   $index=if($macro.Kind -eq 2149){2}else{1};$parameters=$macro.Command.Parameters
   if($null -eq $parameters -or $parameters.Count -le $index -or $parameters[$index] -le 0 -or $parameters[$index] -gt [uint32]::MaxValue -or $parameters[$index] -ne [decimal]::Truncate($parameters[$index])){
    $entry.GraphReasons.Add('invalid-trigger-attribute-reference/'+$prefix+'/'+$macro.Kind)
   }else{GraphEdge $entry ([uint32]$parameters[$index]) $rank ($prefix+'BasicAttributes') ('macro'+$macro.Kind) 'trigger-attribute-effect-reference'}
  }
 }
 foreach($family in @('Shields','DeathProtections','HealthFloors')){
  foreach($command in $program.$family){
   foreach($property in @('ChildId','BreakEffectId','ExpireEffectId')){
    if($command.PSObject.Properties[$property] -and $command.$property){GraphEdge $entry $command.$property $rank ($prefix+$family) $command.GetType().Name $property}
   }
  }
 }
}

if($actual){
 $definitions=[Impact.Server.Persistence.ClientData.ClientTargetedSkillCatalog]::new($resources)
 $players=[Impact.Server.Persistence.ClientData.ClientSkillCatalog]::new($resources)
 $models=[Impact.Server.Persistence.ClientData.ClientModelActionCatalog]::new($resources)
 $motions=[Impact.Server.Persistence.ClientData.ClientMotionCatalog]::new($resources)
 $programs=[Impact.Server.Persistence.ClientData.CurrentSkillEffectCatalog]::new($resources)
 function Spell($d){
  [ordered]@{Skill=[int]$d.SkillId;Kind=$d.Kind;WeaponMask=$d.WeaponMask;TargetMode=$d.TargetMode;AreaShapeMode=$d.AreaShapeMode;FormulaKey=$d.FormulaKey;AnimationSelector=$d.AnimationSelector;SpellSha256=$d.SpellSha256;FormulaSha256=$d.FormulaSha256;RawFields=@($d.RawFields);EffectIds=@($d.EffectIds);RootEffects=(NativeRecord $d.RootEffects);AdditionalRootEffects=(NativeRecord $d.AdditionalRootEffects);IsSelfEffectCast=$d.IsSelfEffectCast;IsActionlessSelfEffect=$d.IsActionlessSelfEffect;IsActionlessTargetCommand=$d.IsActionlessTargetCommand;HasOrdinaryPreparation=$d.HasOrdinaryPreparation;Damage=(NativeRecord $d.Damage)}
 }
 function Timing($d,[string]$modelKey,[uint16]$rank,$preparation){
  if($modelKey -cnotin @('g','b','l','s')){throw 'Actual current model key required'}
  [string]$reason=$null;[int]$gate=0
  if(![Impact.Server.Persistence.ClientData.ClientPlayerSkillTimingCatalog]::TryReadCastGateTenths($d,[ref]$gate,[ref]$reason)){throw ('Cast gate unavailable/'+$reason)}
  if(!$preparation.PolicyQualified -or $preparation.KeepingShape -or !$d.HasOrdinaryPreparation -or $d.IsActionlessSelfEffect -or $d.IsActionlessTargetCommand -or $d.AnimationSelector -le 0){throw 'Only positive-action ordinary automatic preparation supported here'}
  $model=$models.Get('char/'+$modelKey+'.kfm').Definition;$motion=$motions.Get($modelKey,[int]$d.AnimationSelector).Definition
  if(!$model -or !$model.FindAction([int]$d.AnimationSelector) -or !$model.FindAction([int]$preparation.WarningAction) -or !$motion -or $motion.DeclaredKeyCount -ne $motion.Keys.Count){throw 'Complete current warning/execution KFM and Motion required'}
  $ends=@($motion.Keys|Where-Object Name -ceq end);$hits=@($motion.Keys|Where-Object{$_.Name.Contains('hit',[StringComparison]::Ordinal)}|Sort-Object TimeSeconds)
  if($d.IsSelfEffectCast -and ($d.Damage.Attribute -eq 7 -or $d.IsEffectOnlySelf) -and !$hits.Count -and $ends.Count -eq 1){$hits=$ends}
  if($ends.Count -ne 1 -or !$hits.Count -or $ends[0].TimeSeconds -le 0 -or $ends[0].TimeSeconds -gt 600 -or @($motion.Keys|Where-Object{![float]::IsFinite($_.TimeSeconds) -or $_.TimeSeconds -lt 0}).Count -or @($hits|Where-Object{$_.TimeSeconds -gt $ends[0].TimeSeconds}).Count){throw 'Finite complete hit/end schedule required'}
  $expanded=$null
  if(![Impact.Server.Domain.CandidatePlayerSkillHitExpansion]::TryCreate($d,[Impact.Server.Domain.MotionTextKeyDefinition[]]$hits,[ref]$expanded,[ref]$reason)){throw ('Canonical hit timing refused/'+$reason)}
  [ordered]@{Derived=[ordered]@{Skill=[int]$d.SkillId;Registered=[int]$rank;Actionless=$false;PreparationMilliseconds=[int]$preparation.WarningBaseTenths*100;LastHitMilliseconds=[Math]::Max([int](($expanded|Measure-Object Tenths -Maximum).Maximum)*100,[int][Math]::Ceiling([double](($expanded|ForEach-Object{[double]$_.Source.TimeSeconds}|Measure-Object -Maximum).Maximum)*1000));EndMilliseconds=[int][Math]::Ceiling([double]$ends[0].TimeSeconds*1000);CastGateMilliseconds=$gate*100;Model=$modelKey;Action=$d.AnimationSelector;MotionSha256=$motion.SourceSha256;KfmSha256=$model.Source.Sha256};Motion=(NativeRecord $motion);KfmAction=(NativeRecord $model.FindAction([int]$d.AnimationSelector));WarningKfmAction=(NativeRecord $model.FindAction([int]$preparation.WarningAction))}
 }
 $native=$inputEvidence;$context=$native.ReleaseObservation.Context
 if($context.ActualRank -le 0 -or $context.ActualRank -gt [ushort]::MaxValue -or $context.RankSource -ne $Skill -or $native.Plan.NativeRegisteredValue -ne $context.ActualRank){throw 'Actual own positive native registration required; no borrowed Formula rank'}
 if($context.KeepingInput -or $null -ne $context.ConcurrentMovement){throw 'Keeping/concurrent movement requires a separate typed reviewer'}
 $rank=[ushort]$context.ActualRank;[string]$reason=$null
 $d=$definitions.Get($Skill,$rank,[ref]$reason)
 if(!$d){throw ('Current exact actual-rank execution unavailable/'+$reason)}
 $selected=@($familyRows|Where-Object ClientId -eq $Skill)
 if($selected.Count -ne 1){throw 'Actual execution not in complete current ordinary family'}
 $preparation=$selected[0].OrdinaryPreparation
 $timing=Timing $d ([string]$context.Timing.Model) $rank $preparation
 $nativeTenths=$null;$nativeFrame=$native.ReleaseObservation.Accepted;$nativeReason=$null
 if($nativeFrame){
  $packet=[Convert]::FromHexString([string]$nativeFrame.Hex)
  if($packet.Length -ne 14 -or $nativeFrame.Opcode -ne 40994 -or [BitConverter]::ToUInt16($packet,0) -ne 40994 -or [BitConverter]::ToUInt16($packet,2) -ne $Skill -or $packet[12] -ne 1 -or $packet[13] -ne 1 -or [BitConverter]::ToUInt32($packet,4) -le 0){throw 'ActualNativeTenths requires original positive preparing S40994, never instant/key-up metadata'}
  $nativeTenths=[long][BitConverter]::ToUInt32($packet,4)
 }else{$nativeReason='original-positive-preparing-S40994-unavailable'}
 $actualPreparation=[ordered]@{}
 foreach($key in $preparation.Keys){$actualPreparation[$key]=$preparation[$key]}
 $actualPreparation.PublicCandidateTenths=$preparation.WarningBaseTenths
 $actualPreparation.ActualNativeTenths=$nativeTenths;$actualPreparation.ActualNativeFrame=$nativeFrame;$actualPreparation.ActualNativeReason=$nativeReason
 $actualPreparation.WarningKfmAction=$timing.WarningKfmAction;$actualPreparation.Model=$timing.Derived.Model;$actualPreparation.KfmSha256=$timing.Derived.KfmSha256
 $actualPreparation.Boundary='Current public TryCreatePreparation raw warning-base candidate and current-model KFM membership only; no buff/speed modifier is applied by that helper. ActualNativeTenths is independently decoded from original preparing S40994. Equality in a run does not establish a universal or official final formula. Warning KFM membership is not observed animation/UI. Source-derived automatic timer/no secondary input/full effective delay and complete End need independent original review.'
 $formulaRows=@($resources.GetByClientId('C_SpellFormula.ini',$rank))
 if($formulaRows.Count -ne 1 -or $formulaRows[0].Fields.Count -ne 22 -or $d.FormulaKey -ne $rank){throw 'Exact own registered Formula22 row required'}
 $formulaRow=ResourceRow $formulaRows[0] 'C_SpellFormula.ini';$formulaRow['SourceSha256']=$formulaInfo.Sha256
 $script:autoGraphQueue=[Collections.Generic.Queue[object]]::new()
 $script:spellGraphReasons=[Collections.Generic.List[string]]::new();$script:linkedSkillRows=[Collections.Generic.List[object]]::new();$script:spellGraphSeen=[Collections.Generic.HashSet[string]]::new()
 foreach($id in $d.EffectIds){$script:autoGraphQueue.Enqueue([pscustomobject]@{Effect=[uint32]$id;Rank=$rank})}
 SpellDependencies $d $rank 'Execution'
 $executions=@([ordered]@{Label='Execution';Definition=(Spell $d);PlayerDefinition=(NativeRecord $players.GetByClientId($Skill));Variables=(NativeRecord $variables.GetByClientId($Skill));FormulaRow=$formulaRow;Timing=$timing;OrdinaryPreparation=$actualPreparation})
 $graph=@{};$visited=[Collections.Generic.HashSet[string]]::new()
 while($script:autoGraphQueue.Count){
  $node=$script:autoGraphQueue.Dequeue();$id=[uint32]$node.Effect;$rank=[uint16]$node.Rank
  if(!$visited.Add(([string]$id+'/'+$rank))){continue};if($visited.Count -gt 4096){throw 'Typed effect/rank graph limit reached'}
  $lookup=$programs.Programs.Get($id);$program=$lookup.Program
  if(!$graph.ContainsKey($id)){
   $script:projectionIssues=[Collections.Generic.List[string]]::new()
   $original=@(foreach($table in @('C_Enchant.ini','C_ItemMallEnchant.ini')){foreach($row in $resources.GetByClientId($table,$id)){ResourceRow $row $table}})
   $entry=[ordered]@{Effect=$id;Qualified=($null -ne $program);Reason=$lookup.Reason;Rows=$original;Gaps=@(if($program){$program.Gaps}else{'program-unavailable/'+$lookup.Reason});SourceSha256=if($program){$program.Definition.SourceSha256}else{$null};RawFields=if($program){@($program.Definition.RawFields)}else{@()};Macros=@();CurrentProgram=if($program){Project $program}else{$null};ProjectionReasons=@($script:projectionIssues);AtRanks=[Collections.Generic.List[int]]::new();Edges=[Collections.Generic.List[object]]::new();ResonanceSequences=[Collections.Generic.List[object]]::new();TriggeredSpells=[Collections.Generic.List[object]]::new();NonExecutingSkillReferences=[Collections.Generic.List[object]]::new();SourceIdentityReferences=[Collections.Generic.List[object]]::new();GraphReasons=[Collections.Generic.List[string]]::new()}
   if($program){$entry.Macros=@($program.Definition.Macros|ForEach-Object{[ordered]@{Kind=$_.Kind;Slot=$_.SourceSlot;RawParameters=@($_.RawParameters);Parameters=if($null -ne $_.Command){@($_.Command.Parameters)}else{$null}}})}
   $graph[$id]=$entry
  }
  $entry=$graph[$id];$entry.AtRanks.Add([int]$rank)
  if($program){
   $matched=@($entry.Rows|Where-Object{$_.RawFields.Count -eq 63 -and $_.ClientKey -ceq ([string]$id) -and ($_.RawFields -join [char]0) -ceq ($program.Definition.RawFields -join [char]0) -and $resources.GetSourceInfo($_.SourceTable).Sha256 -ceq $program.Definition.SourceSha256})
   if($matched.Count -ne 1){$entry.GraphReasons.Add('exact-source63-row-or-hash-unqualified')}
   GraphCommands $entry $program $rank ''
  }else{$entry.GraphReasons.Add('program-unavailable/'+$lookup.Reason)}
 }
 $effectRows=@(foreach($id in ($graph.Keys|Sort-Object)){$entry=$graph[$id];$entry['GraphQualified']=($entry.Qualified -and !$entry.Gaps.Count -and !$entry.GraphReasons.Count -and !$entry.ProjectionReasons.Count);$entry})
 $bindings=[ordered]@{Input=(Bound $inputs[0].FullName);Wrapper=(Bound (Join-Path $base 'wrapper-batch.json'));Setup=(Bound (Join-Path $base 'setup.json'));Sources=(Bound (Join-Path $base ('sources-'+$actor+'.json')));Whole=(Bound (Join-Path $base 'frames.json'));Admission=(Bound (Join-Path $base ('admission-'+$actor+'.json')));Release=(Bound (Join-Path $base ('release-'+$actor+'.json')))}
}
$mapDll=Join-Path $bin 'Impact.Map.dll'
if($actual -and !(Test-Path -LiteralPath $mapDll)){throw 'Actual Map assembly unavailable'}
$execution=[ordered]@{FrozenCore=(FreezeBinary $core);FrozenMap=if(Test-Path -LiteralPath $mapDll){FreezeBinary $mapDll}else{$null};FleetEvidence=$fleetBinding;ExecutedCoreBeforeSha256=$beforeCore;ExecutedCoreAfterSha256=(Get-FileHash -LiteralPath $core -Algorithm SHA256).Hash.ToLowerInvariant()}
if($execution.ExecutedCoreAfterSha256 -ne $beforeCore){throw 'Source Core drifted during export'}
$infos=@('C_Spell.ini','C_SpellFormula.ini','C_Enchant.ini','C_ItemMallEnchant.ini','C_WeaponExpert.ini','C_WeaponSkill.ini','Motion.ini'|ForEach-Object{$resources.GetSourceInfo($_)}|Where-Object{$null -ne $_})
$graphReasons=@(foreach($entry in $effectRows){foreach($reason in @($entry.Gaps)+@($entry.GraphReasons)+@($entry.ProjectionReasons)){if($reason){'effect'+$entry.Effect+'/'+$reason}}})
if($actual){$graphReasons+=@($script:spellGraphReasons)}else{$graphReasons=@('static-only-no-actual-execution-graphs')}
$completeGraphsQualified=$actual -and !$graphReasons.Count -and !@($effectRows|Where-Object{!$_.GraphQualified}).Count
$payload=[ordered]@{SchemaVersion=1;Kind='current-ordinary-auto-preparation-release';ReadOnly=$true;StaticOnly=(!$actual);GameSha256=$GameSha256;PackageIndexSha256=$PackageIndexSha256;CoreSha256=$beforeCore;Execution=$execution;Bindings=$bindings;Selection=[ordered]@{SourceTable='C_Spell.ini';Policy='PlayerSkillPreparationPolicy.IsOrdinary';KindValues=@(2,18);ExcludedSelectors=@('8','34');ExcludedFlagBit=34;FlagPredicate='bit41-or-exact-bit37-plus-0x20';TotalSourceRows=$all.Count;MatchedRows=$familyRows.Count;ClientKeys=@($familyRows.ClientKey)};FamilyRows=$familyRows;SelectedSkill=if($actual){[int]$Skill}else{$null};Executions=$executions;Effects=$effectRows;CompleteGraphsQualified=[bool]$completeGraphsQualified;GraphReasons=$graphReasons;SourceInfo=$infos;HelperSha256=(Get-FileHash -LiteralPath $PSCommandPath -Algorithm SHA256).Hash.ToLowerInvariant();Boundary='Complete current ordinary preparation policy across all professions, preserving full raw87 including replacement/keeping distinctions. Static qualification is never actual registration or native release. Actual mode binds one completed original input, same executed Core/Map, own native registered rank, Formula22, current model warning/execution KFM and full Motion, with complete typed current effect projections. Public raw-base preparation is a local candidate distinct from effective S40994; no official formula, gameplay, UI or release verdict is granted. No native input/PG, registration injection, build, service change or historical replay.'}
$payload['LinkedSkillDefinitions']=if($actual){@($script:linkedSkillRows)}else{@()}
$bytes=[Text.UTF8Encoding]::new($false).GetBytes(($payload|ConvertTo-Json -Depth 75)+"`n")
$stream=[IO.File]::Open($out,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::Read)
try{$stream.Write($bytes,0,$bytes.Length)}finally{$stream.Dispose()}
[ordered]@{Output=$Output;Sha256=(Get-FileHash -LiteralPath $out -Algorithm SHA256).Hash.ToLowerInvariant();StaticOnly=(!$actual);FamilyRows=$familyRows.Count;SelectedSkill=$payload.SelectedSkill;Executions=$executions.Count}|ConvertTo-Json -Compress
