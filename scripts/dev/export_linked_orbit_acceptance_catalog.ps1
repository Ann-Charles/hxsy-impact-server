[CmdletBinding()]
param(
 [Parameter(Mandatory)][string]$RunDirectory,
 [Parameter(Mandatory)][string]$FleetEvidence,
 [Parameter(Mandatory)][string]$ParentReview,
 [Parameter(Mandatory)][uint16]$Child,
 [Parameter(Mandatory)][string]$Output,
 [string]$Database='work/runtime/sqlite/impact_client_18_0_1_58_idx_f6ca849d0efe.db'
)
# Read-only current Catalog proof from one independently reviewed native parent.
# No actor, runtime execution, business data, native input or acceptance write.
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
function WorkspacePath([string]$path){
 if(![IO.Path]::IsPathRooted($path)){$path=Join-Path $root $path}
 $path=[IO.Path]::GetFullPath($path)
 if(!$path.StartsWith($root+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase)){throw 'Evidence escapes workspace'}
 return $path
}
$base=WorkspacePath $RunDirectory
$parentReviewPath=WorkspacePath $ParentReview
$outputPath=WorkspacePath $Output
if(!$outputPath.StartsWith((Join-Path $root 'work/tmp')+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase) -or (Test-Path -LiteralPath $outputPath)){throw 'Use a new immutable Catalog JSON under work/tmp'}
$wrapper=Get-Content -LiteralPath (Join-Path $base 'wrapper-batch.json') -Raw|ConvertFrom-Json
$setup=Get-Content -LiteralPath (Join-Path $base 'setup.json') -Raw|ConvertFrom-Json
$parentReviewHash=(Get-FileHash -LiteralPath $parentReviewPath -Algorithm SHA256).Hash
$review=Get-Content -LiteralPath $parentReviewPath -Raw|ConvertFrom-Json
if($wrapper.ExitCode -ne 0 -or !$setup.Persistent -or !$setup.Retained -or $setup.Members.Count -ne 1 -or $review.Records.Count -ne 1){throw 'One completed retained run and independently reviewed parent required'}
$record=$review.Records[0]
if($record.Status -ne '已通过' -or $record.Counted -ne $true -or $record.InputKind -ne 'ordinary' -or $record.Batch -ne ('skill-release-'+$wrapper.Run)){throw 'Exact same-run ordinary parent verdict required'}
foreach($fact in @('LegalSource','PositiveNativeRegistration','Accepted','ActionOrQualifiedActionlessEffect','FullObservation','NoUnexpectedFailureOrCancellation','ActualConfirmedRelease')){
 if($record.Facts.$fact -ne $true){throw ('Independent parent lacks '+$fact)}
}
$actor=[uint32]$setup.Members[0].Id
$source=Get-Content -LiteralPath (Join-Path $base ('sources-'+$actor+'.json')) -Raw|ConvertFrom-Json
if($source.Profile.ClassMask -ne $record.ClassMask -or $source.Profile.WeaponExpert.SelectedBranch -ne $record.Branch -or $wrapper.Branch -ne $record.Branch -or $setup.Branch -ne $record.Branch){throw 'Actual parent source owner/branch differs'}
$timing=$review.Audit.Timing
$parentId=[uint16]$record.SkillId
foreach($name in @('Skill','Registered','Model','Action','Actionless','PreparationMilliseconds','MotionSha256','KfmSha256','EndMilliseconds','LastHitMilliseconds')){
 if($name -notin $timing.PSObject.Properties.Name){throw ('Complete actual parent timing lacks '+$name)}
}
if($parentId -eq 0 -or $parentId -eq $Child -or $timing.Skill -ne $parentId -or $timing.Registered -le 0 -or $timing.Registered -gt 65535 -or $timing.Actionless -or $timing.PreparationMilliseconds -ne 0 -or $timing.Action -le 0 -or $timing.EndMilliseconds -lt $timing.LastHitMilliseconds -or $timing.LastHitMilliseconds -lt 0 -or $timing.MotionSha256 -notmatch '^[0-9a-fA-F]{64}$' -or $timing.KfmSha256 -notmatch '^[0-9a-fA-F]{64}$' -or $review.Audit.ActualEndAt -le $review.Audit.Request.At){throw 'Actual positive parent rank/action/full-End timing required'}
$fleet=Get-Content -LiteralPath (WorkspacePath $FleetEvidence) -Raw|ConvertFrom-Json
$map=@($fleet.services|Where-Object role -eq map)
if($map.Count -ne 1){throw 'Unique original Map snapshot required'}
$bin=Split-Path -Parent (WorkspacePath $map[0].dll)
$core=Join-Path $bin 'Impact.Gameplay.Core.dll'
$coreHash=(Get-FileHash -LiteralPath $core -Algorithm SHA256).Hash
if($coreHash -ne $wrapper.Core){throw 'Original native and Catalog Core differ'}
$env:PATH=(Join-Path $bin 'runtimes/win-x64/native')+';'+$env:PATH
[void][System.Runtime.InteropServices.NativeLibrary]::Load((Join-Path $bin 'runtimes/win-x64/native/e_sqlite3.dll'))
foreach($file in Get-ChildItem -LiteralPath $bin -File -Filter '*.dll'){[void][System.Runtime.Loader.AssemblyLoadContext]::Default.LoadFromAssemblyPath($file.FullName)}
[SQLitePCL.Batteries_V2]::Init()
$resources=[Impact.Server.Persistence.ClientData.ClientResourceCatalog]::new((WorkspacePath $Database),$setup.GameSha256,$setup.PackageIndexSha256)
$spells=[Impact.Server.Persistence.ClientData.ClientTargetedSkillCatalog]::new($resources)
$programs=[Impact.Server.Persistence.ClientData.ClientCombatEffectProgramCatalog]::new([Impact.Server.Persistence.ClientData.ClientCombatEffectCatalog]::new($resources),[Impact.Server.Persistence.ClientData.CurrentSkillEffectCatalog]::new($resources))
$motions=[Impact.Server.Persistence.ClientData.ClientMotionCatalog]::new($resources)
[string]$reason=$null
$parent=$spells.Get($parentId,[uint16]$timing.Registered,[ref]$reason)
if(!$parent){throw ('Current actual-rank parent unavailable: '+$reason)}
if([IO.Path]::GetFullPath($parent.GetType().Assembly.Location) -ine [IO.Path]::GetFullPath($core)){throw 'Actual executing Catalog assembly differs from the pinned DLL'}
$childDefinition=$spells.GetTriggered($Child,[uint16]$parent.FormulaKey,[ref]$reason,$false)
if(!$childDefinition){throw ('Current inherited-formula child unavailable: '+$reason)}
$savedParent=@($source.Skills|Where-Object SkillId -eq $parentId)
if($savedParent.Count -ne 1 -or $parent.RawFields.Count -ne 87 -or $childDefinition.RawFields.Count -ne 87 -or ($parent.RawFields -join [char]0) -cne ($savedParent[0].Source.RawFields -join [char]0)){throw 'Current complete parent/child spell source differs from actual saved parent'}
if($parent.FormulaKey -ne $timing.Registered -or $childDefinition.FormulaKey -ne $parent.FormulaKey -or $parent.AnimationSelector -ne $timing.Action -or $parent.SpellSha256 -ne $childDefinition.SpellSha256 -or $parent.FormulaSha256 -ne $childDefinition.FormulaSha256){throw 'Actual registered formula/action or current spell identities differ'}
$link=[regex]::Match($parent.RawFields[52],'^([0-9]+)\$([0-9]+)\$0$')
if(!$link.Success -or [uint16]$link.Groups[1].Value -ne $Child -or [uint16]$link.Groups[2].Value -le 0){throw 'Current exact source link unavailable'}
if($childDefinition.Kind -ne 2 -or $childDefinition.TargetMode -ne 4 -or $childDefinition.AreaShapeMode -ne 11 -or $childDefinition.AnimationSelector -ne 0){throw 'Current automatic linked orbit family required'}
$resolver=[Func[uint32,Impact.Server.Domain.CandidateCombatEffectProgramLookup]]{param([uint32]$id) $programs.Get($id)}
$pattern=$null
if(![Impact.Server.Hosting.PlayerSkillExecutionAdapter]::TryReadOrbitSkillPattern($parent,$childDefinition,$resolver,[ref]$pattern,[ref]$reason) -or !$pattern){throw ('Current public orbit mapping refused: '+$reason)}
$motion=$motions.Get($timing.Model,[int]$timing.Action).Definition
if(!$motion -or $motion.SourceSha256 -ne $timing.MotionSha256 -or $motion.Keys.Count -ne $motion.DeclaredKeyCount){throw 'Complete actual parent Motion identity differs'}
$hits=[Impact.Server.Domain.MotionTextKeyDefinition[]]@($motion.Keys|Where-Object {$_.Name.Contains('hit',[StringComparison]::Ordinal)}|Sort-Object TimeSeconds)
$ends=@($motion.Keys|Where-Object Name -eq end)
if($hits.Count -eq 0 -or $ends.Count -ne 1 -or [Math]::Abs([double]$ends[0].TimeSeconds*1000-[double]$timing.EndMilliseconds) -gt 1){throw 'Exact complete parent hit/End keys differ'}
$expanded=$null
if(![Impact.Server.Domain.CandidatePlayerSkillHitExpansion]::TryCreate($parent,$hits,[ref]$expanded,[ref]$reason)){throw ('Current parent complete hit expansion refused: '+$reason)}
$effectKeys=@($expanded|ForEach-Object{[Impact.Server.Domain.CandidatePlayerSkillEffectTiming]::IsEffectKey($_.Name)})
if($effectKeys -notcontains $true){throw 'Current parent has no actual linked effect key'}
$qualifier=$programs.CommandFactory.GetType().GetMethod('QualifyAttackTriggerGraph',[Reflection.BindingFlags]'Instance,Public,NonPublic')
if(!$qualifier){throw 'Complete internal graph qualifier unavailable'}
$nodes=[System.Collections.Generic.Dictionary[uint32,object]]::new()
$queue=[System.Collections.Generic.Queue[uint32]]::new()
foreach($id in @($parent.EffectIds)+@($childDefinition.EffectIds)){$queue.Enqueue([uint32]$id)}
if($parent.EffectIds.Count -eq 0 -or $childDefinition.EffectIds.Count -eq 0){throw 'Separate complete parent and child roots required'}
function ProgramChildren($program){
 $ids=[System.Collections.Generic.HashSet[uint32]]::new()
 foreach($command in @($program.Once)+@($program.End)+@($program.PeriodicCommands)){
  switch($command.GetType().Name){
   'CandidateEffectChildCommand' {foreach($id in $command.ChildIds){[void]$ids.Add([uint32]$id)}}
   'CandidateEffectConditionalChildrenCommand' {foreach($id in $command.ChildIds){[void]$ids.Add([uint32]$id)}}
   'CandidateEffectActivityChildCommand' {[void]$ids.Add([uint32]$command.ChildId)}
   'CandidateEffectTargetChildCommand' {[void]$ids.Add([uint32]$command.ChildId)}
   'CandidateEffectChildByTypeCommand' {[void]$ids.Add([uint32]$command.ChildId)}
   'CandidateEffectSummonCommand' {if($command.FixedEmitterProfile){foreach($id in $command.FixedEmitterProfile.CandidateBirthEffects){[void]$ids.Add([uint32]$id)}}}
  }
 }
 foreach($command in $program.SpellHits){[void]$ids.Add([uint32]$command.EffectId)}
 foreach($macro in $program.BasicAttributes){
  if($macro.Kind -in 2144,2148){[void]$ids.Add([uint32]$macro.Command.Parameters[1])}
  elseif($macro.Kind -eq 2149){[void]$ids.Add([uint32]$macro.Command.Parameters[2])}
 }
 if($program.EventProgram){foreach($id in (ProgramChildren $program.EventProgram.Program)){[void]$ids.Add([uint32]$id)}}
 return @($ids|Sort-Object)
}
$enchantSource=$resources.GetSourceInfo('C_Enchant.ini')
while($queue.Count){
 $id=$queue.Dequeue()
 if($nodes.ContainsKey($id)){continue}
 if($nodes.Count -ge 4096){throw 'Bounded complete graph node budget exceeded'}
 $lookup=$programs.Get($id);$original=$programs.GetDefinition($id).Definition
 if(!$original -or !$lookup.Program -or $lookup.Program.Gaps.Count -or $original.RawFields.Count -ne 63 -or $original.RawFields[0] -ne [string]$id -or $original.SourceSha256 -ne $enchantSource.Sha256){throw ('Missing complete current root/child source program: '+$id)}
 [void]$qualifier.Invoke($programs.CommandFactory,[object[]]@($original))
 $children=@(ProgramChildren $lookup.Program)
 foreach($ref in $children){$queue.Enqueue([uint32]$ref)}
 $nodes.Add($id,[ordered]@{Effect=$id;Gaps=@($lookup.Program.Gaps);SourceSha256=$original.SourceSha256;RawFields=@($original.RawFields);Macros=@($original.Macros|ForEach-Object{[ordered]@{Kind=$_.Kind;Slot=$_.SourceSlot;Parameters=@($_.Command.Parameters)}});ChildEffects=$children;OnceTypes=@($lookup.Program.Once|ForEach-Object{$_.GetType().Name});PeriodicTypes=@($lookup.Program.PeriodicCommands|ForEach-Object{$_.GetType().Name});EndTypes=@($lookup.Program.End|ForEach-Object{$_.GetType().Name});HasEvent=($null -ne $lookup.Program.EventProgram)})
}
function SpellView($spell){[ordered]@{Skill=[int]$spell.SkillId;Kind=[int]$spell.Kind;Flags=[string]$spell.DefinitionFlags;WeaponMask=$spell.WeaponMask;SpellGroup=$spell.SpellGroup;FormulaKey=$spell.FormulaKey;FormulaSha256=$spell.FormulaSha256;SpellSha256=$spell.SpellSha256;TargetMode=$spell.TargetMode;AreaShapeMode=$spell.AreaShapeMode;AreaShapeExtent=$spell.AreaShapeExtent;MaximumRange=$spell.MaximumRange;AnimationSelector=$spell.AnimationSelector;Damage=$spell.Damage;EffectIds=@($spell.EffectIds);RootEffects=$spell.RootEffects;AdditionalRootEffects=$spell.AdditionalRootEffects;RawFields=@($spell.RawFields)}}
if((Get-FileHash -LiteralPath $core -Algorithm SHA256).Hash -ne $coreHash -or (Get-FileHash -LiteralPath $parentReviewPath -Algorithm SHA256).Hash -ne $parentReviewHash){throw 'Actual executing Core or independent parent review changed during Catalog extraction'}
$coreBytes=[IO.File]::ReadAllBytes($core)
if([Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($coreBytes)) -ne $coreHash){throw 'Actual Core bytes changed before immutable copy'}
$coreFolder=Join-Path $root ('work/tmp/linked-orbit-catalog-core/'+$coreHash.ToLowerInvariant())
[void][IO.Directory]::CreateDirectory($coreFolder)
$immutableCore=Join-Path $coreFolder 'Impact.Gameplay.Core.dll'
if(Test-Path -LiteralPath $immutableCore){
 if((Get-FileHash -LiteralPath $immutableCore -Algorithm SHA256).Hash -ne $coreHash){throw 'Existing immutable Core bytes changed'}
}else{
 $stream=[IO.File]::Open($immutableCore,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::Read)
 try{$stream.Write($coreBytes,0,$coreBytes.Length)}finally{$stream.Dispose()}
}
if((Get-FileHash -LiteralPath $core -Algorithm SHA256).Hash -ne $coreHash -or (Get-FileHash -LiteralPath $immutableCore -Algorithm SHA256).Hash -ne $coreHash){throw 'Executing/immutable Core post-copy identity differs'}
$proof=[ordered]@{StaticOnly=$false;GameSha256=$setup.GameSha256;PackageIndexSha256=$setup.PackageIndexSha256;CoreSha256=$coreHash;CorePath=$immutableCore;OriginalExecutedCorePath=$core;OriginalExecutedCoreSha256=$coreHash;ActualExecutedCorePath=$core;OriginalCoreVerifiedBeforeAfter=$true;Parent=(SpellView $parent);Child=(SpellView $childDefinition);ParentTiming=$timing;ParentMotion=$motion;HitOffsetsSeconds=@($expanded|ForEach-Object{$_.Tenths/10.0});EffectKeys=$effectKeys;ParentAnimationSeconds=$ends[0].TimeSeconds;CurrentPublicOrbitQualified=$true;CompleteParentGraphsQualified=$true;CompleteChildGraphsQualified=$true;Orbit=[ordered]@{Layers=$pattern.Layers;SamplesPerLayer=$pattern.SamplesPerLayer;FirstRadius=$pattern.FirstRadius;RadiusPitch=$pattern.RadiusPitch;OrbRadius=$pattern.OrbRadius;Turns=$pattern.Turns;OrbCount=$pattern.OrbCount;PeriodSeconds=$pattern.PeriodSeconds;LifetimeSeconds=$pattern.Lifetime.TotalSeconds;VisualSpeed=$pattern.VisualSpeed;MaximumRange=$pattern.MaximumRange};Effects=@($nodes.Values|Sort-Object Effect);SourceInfo=@('C_Spell.ini','C_SpellFormula.ini','C_Enchant.ini','Motion.ini','effect.ini'|ForEach-Object{$resources.GetSourceInfo($_)});ParentReviewSha256=$parentReviewHash;HelperSha256=(Get-FileHash -LiteralPath $PSCommandPath -Algorithm SHA256).Hash;Boundary='Current exact independently reviewed parent rank/formula and full Motion End, public TryReadOrbitSkillPattern, complete original parent/child effect roots and reachable program graph, including fixed-emitter static birth references. CorePath retains immutable byte-identical evidence; OriginalExecutedCorePath and ActualExecutedCorePath identify the actual verified loaded DLL. Orbit geometry/timing is the shared explicit local candidate. This Catalog does not prove an actual orbit launch, cut, natural expiry, native child result or acceptance; fixed-emitter evidence never substitutes for orbit lifecycle. No actor, PG, native, build, service or acceptance mutation.'}
$bytes=[Text.UTF8Encoding]::new($false).GetBytes(($proof|ConvertTo-Json -Depth 32)+"`n")
$stream=[IO.File]::Open($outputPath,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::Read)
try{$stream.Write($bytes,0,$bytes.Length)}finally{$stream.Dispose()}
[ordered]@{Output=$Output;StaticOnly=$false;Parent=$parentId;Child=$Child;Qualified=$true;Graphs=$nodes.Count;Period=$pattern.PeriodSeconds;Lifetime=$pattern.Lifetime.TotalSeconds;Core=$coreHash}|ConvertTo-Json
