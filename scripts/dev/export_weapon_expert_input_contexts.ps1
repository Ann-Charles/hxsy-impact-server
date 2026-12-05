param(
    [Parameter(Mandatory)][string]$Inventory,
    [Parameter(Mandatory)][string]$CatalogDirectory,
    [Parameter(Mandatory)][ValidatePattern('^[0-9a-fA-F]{64}$')][string]$ExpectedCoreSha256,
    [Parameter(Mandatory)][string]$Output,
    [Parameter(Mandatory)][string]$ProofOutput,
    [string]$FleetEvidence,
    [string]$Database,
    [ValidateRange(1, 255)][uint16]$CharacterLevel = 85,
    [ValidateRange(1, 65535)][uint16]$ShapeFormulaKey = 1
)
# Static, read-only Catalog probes. No accounts, scene/runtime execution,
# learned/rank grants, XP changes, acceptance Records or denominator updates.
$ErrorActionPreference = 'Stop'
$taskRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
function Task-Path([string]$Value) {
    if ([IO.Path]::IsPathRooted($Value)) { return [IO.Path]::GetFullPath($Value) }
    return [IO.Path]::GetFullPath((Join-Path $taskRoot $Value))
}
function File-Hash([string]$Path) { return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant() }
function Json-Hash($Value) {
    # -InputObject preserves empty/singleton arrays; pipeline enumeration does not.
    $bytes = [Text.UTF8Encoding]::new($false).GetBytes((ConvertTo-Json -InputObject $Value -Depth 32 -Compress))
    return [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($bytes)).ToLowerInvariant()
}
function New-OutputPath([string]$Value) {
    $path = Task-Path $Value
    $workPrefix = (Task-Path 'work') + [IO.Path]::DirectorySeparatorChar
    if (-not $path.StartsWith($workPrefix, [StringComparison]::OrdinalIgnoreCase) -or
        [IO.Path]::GetExtension($path) -ine '.json' -or (Test-Path -LiteralPath $path)) {
        throw 'Each output must be a new JSON file under work; preserve existing evidence.'
    }
    return $path
}
function Write-NewJson([string]$Path, $Value) {
    $bytes = [Text.UTF8Encoding]::new($false).GetBytes(($Value | ConvertTo-Json -Depth 32) + "`n")
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($Path))
    $stream = [IO.File]::Open($Path, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
    try { $stream.Write($bytes, 0, $bytes.Length) } finally { $stream.Dispose() }
}
function Copy-Record($Value, [hashtable]$Changes) {
    $copy = $Value.GetType().GetMethod('<Clone>$').Invoke($Value, [object[]]@())
    foreach ($name in $Changes.Keys) { $copy.GetType().GetProperty($name).SetValue($copy, $Changes[$name]) }
    return ,$copy
}
function Read-RootIds([string]$Raw) {
    if (-not $Raw) { return @() }
    $values = @($Raw.Split(';'))
    $seen = [System.Collections.Generic.HashSet[uint32]]::new()
    foreach ($value in $values) {
        [uint32]$id = 0
        if (-not [uint32]::TryParse($value, [ref]$id) -or $id -eq 0 -or -not $seen.Add($id)) {
            throw ('Unqualified original root-effect vector: ' + $Raw)
        }
    }
    return @($values | ForEach-Object { [uint32]$_ })
}
$outputPath = New-OutputPath $Output
$proofPath = New-OutputPath $ProofOutput
if ($outputPath -ieq $proofPath) { throw 'Export and proof need distinct new paths.' }
$inventoryPath = Task-Path $Inventory
$inventoryHash = File-Hash $inventoryPath
$original = Get-Content -LiteralPath $inventoryPath -Raw | ConvertFrom-Json
if ($original.Classes.Count -ne 21 -or $original.LinkedContextSchemaVersion) {
    throw 'Use the unchanged original current21 inventory, not an augmented or partial copy.'
}
if (@($original.Classes.ClassMask | Sort-Object -Unique).Count -ne 21 -or
    @($original.Classes.Name | Sort-Object -Unique).Count -ne 21) { throw 'Original professions are not21 distinct identities.' }
$catalogPath = Task-Path $CatalogDirectory
$buildPrefix = (Task-Path 'work/build') + [IO.Path]::DirectorySeparatorChar
if ($catalogPath.StartsWith($buildPrefix, [StringComparison]::OrdinalIgnoreCase)) { throw 'Use an explicit frozen/published Catalog directory.' }
$corePath = Join-Path $catalogPath 'Impact.Gameplay.Core.dll'
$coreHash = File-Hash $corePath
if ($coreHash -cne $ExpectedCoreSha256.ToLowerInvariant()) { throw 'Frozen Catalog Core pin differs.' }
$fleetProof = $null
if ($FleetEvidence) {
    $fleetPath = Task-Path $FleetEvidence
    $fleet = Get-Content -LiteralPath $fleetPath -Raw | ConvertFrom-Json
    $maps = @($fleet.services | Where-Object role -eq 'map')
    if ($maps.Count -ne 1 -or (Task-Path (Split-Path -Parent $maps[0].dll)) -ine $catalogPath) {
        throw 'Fleet evidence does not identify this unique frozen Map directory.'
    }
    $fleetProof = [ordered]@{ Path = $fleetPath; Sha256 = File-Hash $fleetPath; MapInstance = $maps[0].instanceId;
        Boundary = 'Historical artifact identity only; no process, health or service operation.' }
}
if (-not $Database) { $Database = $original.Database }
$databasePath = Task-Path $Database
$preserved = @($inventoryPath, (Join-Path $PSScriptRoot 'export_linked_skill_acceptance_contexts.ps1'),
    (Join-Path $PSScriptRoot 'skill_release_acceptance.py')) | ForEach-Object {
        [ordered]@{ Path = $_; Sha256 = File-Hash $_ }
    }
$env:PATH = (Join-Path $catalogPath 'runtimes/win-x64/native') + ';' + $env:PATH
[void][System.Runtime.InteropServices.NativeLibrary]::Load((Join-Path $catalogPath 'runtimes/win-x64/native/e_sqlite3.dll'))
foreach ($assembly in Get-ChildItem -LiteralPath $catalogPath -File -Filter '*.dll') {
    [void][System.Runtime.Loader.AssemblyLoadContext]::Default.LoadFromAssemblyPath($assembly.FullName)
}
[SQLitePCL.Batteries_V2]::Init()
$resources = [Impact.Server.Persistence.ClientData.ClientResourceCatalog]::new($databasePath, $original.GameSha256, $original.PackageIndexSha256)
$skills = [Impact.Server.Persistence.ClientData.ClientSkillCatalog]::new($resources)
$experts = [Impact.Server.Persistence.ClientData.ClientWeaponExpertCatalog]::new($resources)
$projections = [Impact.Server.Persistence.ClientData.ClientWeaponExpertEffectCatalog]::new($resources)
$effects = [Impact.Server.Persistence.ClientData.ClientCombatEffectCatalog]::new($resources)
$programs = [Impact.Server.Persistence.ClientData.ClientCombatEffectProgramCatalog]::new($effects,
    [Impact.Server.Persistence.ClientData.CurrentSkillEffectCatalog]::new($resources))
$targeted = [Impact.Server.Persistence.ClientData.ClientTargetedSkillCatalog]::new($resources)
$sourceNames = @(@($original.Sources.Name) + 'C_SpellFormula.ini' | Sort-Object -Unique)
$sourceInfo = @($sourceNames | ForEach-Object { $resources.GetSourceInfo($_) })
if ($sourceInfo.Count -ne $sourceNames.Count -or @($sourceInfo | Where-Object { $null -eq $_ }).Count) { throw 'Required current source metadata is unavailable.' }
foreach ($baseline in $original.Sources) {
    $current = $resources.GetSourceInfo($baseline.Name)
    foreach ($property in 'Name', 'Version', 'ColumnCount', 'Sha256', 'ResourceHash') {
        if ($current.$property -cne $baseline.$property) { throw ('Canonical source differs from original inventory: ' + $baseline.Name + '/' + $property) }
    }
}
$classes = @($skills.Classes | Sort-Object ClassMask)
if ($classes.Count -ne 21) { throw 'Current canonical Catalog is not21 professions.' }
foreach ($class in $classes) {
    if (@($original.Classes | Where-Object { $_.ClassMask -eq $class.ClassMask -and $_.Name -ceq $class.Name }).Count -ne 1) {
        throw 'Current canonical class/mask/name differs from the original inventory.'
    }
}
if ($CharacterLevel -lt $experts.OpeningLevel) { throw 'The explicit read-only character-level probe is below current expert opening level.' }
# Threshold(level) reads canonical C_Level[level+1]. No Advance is invoked.
$terminalLevel = 0
for ($level = 1; $level -le 254; $level++) {
    if ($experts.Threshold([uint16]$level) -eq 0) { $terminalLevel = $level; break }
}
if ($terminalLevel -eq 0) { throw 'A canonical terminal expert threshold within the current state domain was not found.' }
$expertDefinitions = [System.Collections.Generic.Dictionary[uint32, object]]::new()
$effectDefinitions = [System.Collections.Generic.Dictionary[uint32, object]]::new()
$spellDefinitions = [System.Collections.Generic.Dictionary[uint16, object]]::new()
$contexts = @{}
$linkedContexts = @{}
$ranges = [System.Collections.Generic.List[object]]::new()
$diagnostics = [System.Collections.Generic.List[object]]::new()
$spellSource = $resources.GetSourceInfo('C_Spell.ini')
$enchantSource = $resources.GetSourceInfo('C_Enchant.ini')
$expertSource = $resources.GetSourceInfo('C_WeaponExpert.ini')

function Effect-View([uint32]$Id) {
    if ($effectDefinitions.ContainsKey($Id)) { return $effectDefinitions[$Id] }
    $raw = @($resources.GetByClientId('C_Enchant.ini', $Id))
    $definition = $effects.Get($Id).Definition
    if ($raw.Count -ne 1 -or $raw[0].ClientKey -cne [string]$Id -or $raw[0].Fields.Count -ne 63 -or -not $definition -or
        $definition.SourceSha256 -cne $enchantSource.Sha256) { throw ('Exact current effect unavailable: ' + $Id) }
    $runtime = $programs.Get($Id)
    $view = [ordered]@{ EffectId = $Id; ClientKey = $raw[0].ClientKey; SourceRow = $raw[0].SourceRow;
        SourceSha256 = $enchantSource.Sha256; ResourceHash = $enchantSource.ResourceHash; RawFields = @($raw[0].Fields);
        Macros = @($definition.Macros | ForEach-Object { [ordered]@{ Kind = $_.Kind; SourceSlot = $_.SourceSlot; Parameters = @($_.Command.Parameters) } });
        RuntimeProgramAvailable = ($null -ne $runtime.Program); RuntimeProgramReason = $runtime.Reason;
        RuntimeProgramGaps = @(if ($runtime.Program) { $runtime.Program.Gaps }); RuntimeGraphExecuted = $false }
    $view.RawFingerprintSha256 = Json-Hash ([ordered]@{ ClientKey = $view.ClientKey; SourceRow = $view.SourceRow; RawFields = $view.RawFields })
    $effectDefinitions.Add($Id, $view)
    return $view
}
function Effect-Paths([uint32]$At, [uint32]$Terminal, [uint32[]]$Path = @()) {
    if ($Path.Count -ge 17 -or $Path -contains $At) { throw 'Cyclic or excessive current expert permanent-child path.' }
    $next = [uint32[]]@($Path + $At)
    $view = Effect-View $At
    if ($At -eq $Terminal) { return ,$next }
    foreach ($macro in $view.Macros) {
        $p = $macro.Parameters
        if ($macro.Kind -eq 1082 -and $p.Count -eq 6 -and $p[0] -ge 100 -and $p[0] -le [int16]::MaxValue -and
            $p[1] -gt 0 -and $p[1] -le [uint32]::MaxValue -and $p[1] -eq [decimal]::Truncate($p[1]) -and
            $p[2] -eq -2 -and @($p | Select-Object -Skip 3 | Where-Object { $_ -ne 0 }).Count -eq 0) {
            Effect-Paths ([uint32]$p[1]) $Terminal $next
        }
    }
}
function Spell-View([uint16]$Id) {
    if ($spellDefinitions.ContainsKey($Id)) { return $spellDefinitions[$Id] }
    if ($spellDefinitions.Count -ge 8192) { throw 'Spell source budget exceeded.' }
    $raw = @($resources.GetByClientId('C_Spell.ini', [uint32]$Id))
    if ($Id -eq 0 -or $raw.Count -ne 1 -or $raw[0].ClientKey -cne [string]$Id -or $raw[0].Fields.Count -ne 87) {
        throw ('Exact current Spell unavailable: ' + $Id)
    }
    [string]$reason = $null
    $mapped = $targeted.GetTriggered($Id, $ShapeFormulaKey, [ref]$reason, $false)
    $name = @($resources.GetByClientId('T_Spell_cn.ini', [uint32]$Id))
    $view = [ordered]@{ SkillId = [int]$Id; ClientKey = $raw[0].ClientKey; SourceRow = $raw[0].SourceRow;
        Name = $(if ($name.Count -eq 1) { $name[0].Fields[1] } else { $raw[0].Fields[26] });
        SourceSha256 = $spellSource.Sha256; ResourceHash = $spellSource.ResourceHash; RawFields = @($raw[0].Fields);
        PlayerSkillDefinitionAvailable = ($null -ne $skills.GetByClientId($Id)); ShapeFormulaKey = [int]$ShapeFormulaKey;
        TriggeredShapeAvailable = ($null -ne $mapped); TriggeredShapeReason = $reason;
        TargetMode = $(if ($mapped) { [int]$mapped.TargetMode } else { $null });
        AreaShapeMode = $(if ($mapped) { [int]$mapped.AreaShapeMode } else { $null });
        ActualNativeRegistration = $null; Accepted = $false }
    $view.RawFingerprintSha256 = Json-Hash ([ordered]@{ ClientKey = $view.ClientKey; SourceRow = $view.SourceRow; RawFields = $view.RawFields })
    $spellDefinitions.Add($Id, $view)
    return $view
}
function New-Probe([uint32]$Mask, [int16]$Side, [uint16]$Level) {
    $profile = Copy-Record ([Impact.Server.Domain.CharacterInitialProfile]::Create($Mask)) @{ Level = $CharacterLevel }
    $state = $experts.Initialize($CharacterLevel, $Mask, $profile.WeaponExpert)
    $branch = Copy-Record $state.Weapons[$Mask][$Side] @{ Level = $Level }
    $state = $state.Replace($Mask, $Side, $branch)
    $state = Copy-Record $state @{ SelectedBranch = $Side }
    return ,(Copy-Record $profile @{ WeaponExpert = $state })
}
function Project-Probe($Profile) {
    return ,$projections.Project($Profile, [Impact.Server.Domain.PlayerAttributeFactory]::new(
        [uint32]1, [Impact.Server.Domain.PlayerAttributeMacroFactory]::QualifiedDefinitions))
}
function Swap-View($Projection) {
    return @($Projection.SwappedSkills.GetEnumerator() | Sort-Object Key | ForEach-Object { [ordered]@{ From = [int]$_.Key; To = [int]$_.Value } })
}
function Add-Context([uint32]$Mask, [string]$Profession, [int]$Side, [uint16]$Id, $Origin) {
    $key = "$($Mask):$($Side):$Id"
    if (-not $contexts.ContainsKey($key)) {
        $spell = Spell-View $Id
        $contexts[$key] = [ordered]@{ Key = $key; OwnerClassMask = $Mask; Profession = $Profession; Branch = $Side;
            SkillId = [int]$Id; Name = $spell.Name; RawClassMask = $spell.RawFields[33]; RegistrationNominationOnly = $true;
            DirectInputAcceptance = $false; NativeRegisteredValue = $null; Sources = [System.Collections.Generic.List[object]]::new() }
    }
    $fingerprint = Json-Hash $Origin
    if (@($contexts[$key].Sources | Where-Object { (Json-Hash $_) -ceq $fingerprint }).Count -eq 0) { $contexts[$key].Sources.Add($Origin) }
}
function Add-Linked([uint32]$Mask, [string]$Profession, [int]$Side, $Range, [uint16]$Seed, [uint16]$Parent, [uint16[]]$Path) {
    if ($Path.Count -ge 12) { $diagnostics.Add([ordered]@{ RangeId=$Range.RangeId; Skill=$Parent; Reason='linked-depth-budget'; SkillPath=@($Path) }); return }
    $parentSpell = Spell-View $Parent
    $raw = $parentSpell.RawFields[52]
    if (-not $raw) { return }
    $match = [regex]::Match($raw, '^([0-9]+)\$([0-9]+)\$([01])$')
    if (-not $match.Success -or [uint64]$match.Groups[1].Value -lt 1 -or [uint64]$match.Groups[1].Value -gt 65535 -or
        [uint64]$match.Groups[2].Value -lt 1 -or [uint64]$match.Groups[2].Value -gt 65535) {
        $diagnostics.Add([ordered]@{ RangeId=$Range.RangeId; Skill=$Parent; RawLink=$raw; Reason='unqualified-original-link' }); return
    }
    [uint16]$child = $match.Groups[1].Value
    if ($Path -contains $child) { $diagnostics.Add([ordered]@{ RangeId=$Range.RangeId; Skill=$Parent; Reason='linked-cycle'; SkillPath=@($Path + $child) }); return }
    try { $childSpell = Spell-View $child; $parentRoots = @(Read-RootIds $parentSpell.RawFields[62]); $childRoots = @(Read-RootIds $childSpell.RawFields[62]) }
    catch { $diagnostics.Add([ordered]@{ RangeId=$Range.RangeId; Skill=$Parent; RawLink=$raw; Reason=$_.Exception.Message }); return }
    $key = "$($Mask):$($Side):$child"
    if (-not $linkedContexts.ContainsKey($key)) {
        $linkedContexts[$key] = [ordered]@{ Key=$key; OwnerClassMask=$Mask; Profession=$Profession; Branch=$Side;
            ChildSkillId=[int]$child; Name=$childSpell.Name; RawClassMask=$childSpell.RawFields[33]; DirectInput=$false;
            Accepted=$false; Sources=[System.Collections.Generic.List[object]]::new() }
    }
    $family = if (-not $childSpell.TriggeredShapeAvailable) { 'shape-unavailable' }
        elseif ($match.Groups[3].Value -eq '1') { 'linked-target-anchor-candidate' }
        elseif ($childSpell.AreaShapeMode -eq 14) { 'linked-ground-field-candidate' }
        elseif ($childSpell.AreaShapeMode -eq 11) { 'linked-orbit-candidate' }
        elseif ($childSpell.AreaShapeMode -eq 1) { 'linked-projectile-candidate' }
        elseif ($childSpell.AreaShapeMode -eq 0 -and $childSpell.TargetMode -eq 1) { 'linked-self-command-candidate' }
        else { 'linked-family-unclassified' }
    $linkedContexts[$key].Sources.Add([ordered]@{ RangeId=$Range.RangeId; FromLevel=$Range.FromLevel; ToLevel=$Range.ToLevel;
        SeedSkillId=[int]$Seed; ParentSkillId=[int]$Parent; ChildSkillId=[int]$child; SkillPath=@($Path + $child);
        RawLink=$raw; MaximumTriggers=[int]$match.Groups[2].Value; Control=[int]$match.Groups[3].Value;
        ParentRootEffectIds=$parentRoots; ChildRootEffectIds=$childRoots; FamilyCandidate=$family;
        AcceptanceContract='Not qualified by this source export; dedicated complete typed/native review still required.' })
    Add-Linked $Mask $Profession $Side $Range $Seed $child ([uint16[]]@($Path + $child))
}

foreach ($class in $classes) {
    [uint32]$mask = $class.ClassMask
    foreach ($side in 0, 1) {
        $route = @($experts.Route($mask, [int16]$side))
        $bounds = [System.Collections.Generic.SortedSet[int]]::new(); [void]$bounds.Add($terminalLevel)
        foreach ($definition in $route) {
            if (-not $expertDefinitions.ContainsKey([uint32]$definition.Id)) {
                $raw = @($resources.GetByClientId('C_WeaponExpert.ini', [uint32]$definition.Id))
                if ($raw.Count -ne 1 -or $raw[0].Fields.Count -ne 18 -or $raw[0].ClientKey -cne [string]$definition.Id) { throw 'Exact current expert identity/layout unavailable.' }
                $lanes = @(for ($lane = 0; $lane -lt $definition.Effects.Count; $lane++) {
                    [ordered]@{ Lane=$lane; Tiers=@($definition.Effects[$lane] | ForEach-Object { [ordered]@{ UpperLevel=[int]$_.UpperLevel; EffectIds=@($_.EffectIds) } }) }
                })
                $view = [ordered]@{ DefinitionId=$definition.Id; ClassMask=$mask; Branch=$side; ClientKey=$raw[0].ClientKey;
                    SourceRow=$raw[0].SourceRow; SourceSha256=$expertSource.Sha256; ResourceHash=$expertSource.ResourceHash;
                    RawFields=@($raw[0].Fields); Lanes=$lanes }
                $view.RawFingerprintSha256 = Json-Hash ([ordered]@{ ClientKey=$view.ClientKey; SourceRow=$view.SourceRow; RawFields=$view.RawFields })
                $expertDefinitions.Add([uint32]$definition.Id, $view)
            }
            foreach ($lane in $definition.Effects) { foreach ($tier in $lane) {
                if ($tier.UpperLevel -lt 1 -or $tier.UpperLevel -gt 255) { throw 'Expert upper level lies outside the current state domain.' }
                [void]$bounds.Add([Math]::Min([int]$tier.UpperLevel, $terminalLevel))
            } }
        }
        $from = 1
        foreach ($to in $bounds) {
            if ($to -lt $from) { continue }
            if ($ranges.Count -ge 4096) { throw 'Expert level-range budget exceeded.' }
            $rangeId = "$($mask):$($side):$from-$to"
            $roots = @($route | ForEach-Object { [ordered]@{ DefinitionId=$_.Id; EffectIds=@($_.EffectsAt([uint16]$from)) } })
            $endRoots = @($route | ForEach-Object { [ordered]@{ DefinitionId=$_.Id; EffectIds=@($_.EffectsAt([uint16]$to)) } })
            if ((Json-Hash $roots) -cne (Json-Hash $endRoots)) { throw 'Joint lane boundaries failed to retain a constant full route.' }
            foreach ($id in @($roots | ForEach-Object { $_.EffectIds } | Sort-Object -Unique)) { [void](Effect-View ([uint32]$id)) }
            $range = [ordered]@{ RangeId=$rangeId; OwnerClassMask=$mask; Profession=$class.Name; Branch=$side;
                FromLevel=$from; ToLevel=$to; ProbeCharacterLevel=[int]$CharacterLevel; ProbeOppositeBranchLevel=1;
                CommonAllocationEmpty=$true; ProbeOnly=$true; BothEndpointsProjected=$false; Qualified=$false; Diagnostic=$null;
                DefinitionRoots=$roots; RootSelectionFingerprintSha256=(Json-Hash $roots); GrantedSkills=@(); Swaps=@(); EffectiveRegistrationCandidates=@() }
            $probeStage = 'public-projection'
            try {
                $profile = New-Probe $mask ([int16]$side) ([uint16]$from)
                $projection = Project-Probe $profile
                $endProjection = Project-Probe (New-Probe $mask ([int16]$side) ([uint16]$to))
                $probeStage = 'export-provenance'
                $granted = @($projection.GrantedSkills | Sort-Object)
                $swaps = @(Swap-View $projection)
                if ((Json-Hash $granted) -cne (Json-Hash @($endProjection.GrantedSkills | Sort-Object)) -or
                    (Json-Hash $swaps) -cne (Json-Hash @(Swap-View $endProjection))) { throw 'Full public Project changes inside a supposedly constant tier.' }
                $normal = @($skills.GetLevelAbilities($profile) | ForEach-Object { [int]$_.SkillId } | Sort-Object -Unique)
                $effective = @(@($normal | Where-Object { -not $projection.SwappedSkills.ContainsKey([uint16]$_) }) + $granted | Sort-Object -Unique)
                $range.Qualified=$true; $range.BothEndpointsProjected=$true; $range.GrantedSkills=$granted; $range.Swaps=$swaps; $range.EffectiveRegistrationCandidates=$effective
                foreach ($id in $normal | Where-Object { $_ -in $effective }) {
                    Add-Context $mask $class.Name $side ([uint16]$id) ([ordered]@{ RangeId=$rangeId; FromLevel=$from; ToLevel=$to;
                        SourceKind='current-level-ability-candidate'; ProbeCharacterLevel=[int]$CharacterLevel; RequiresActualNativeRegistration=$true })
                }
                $originGrants = [System.Collections.Generic.HashSet[uint16]]::new()
                $originSwaps = [System.Collections.Generic.Dictionary[uint16, uint16]]::new()
                foreach ($update in $projection.Sources) {
                    [uint32]$definitionId = 0
                    if (-not [uint32]::TryParse($update.Source.Instance.Split('/')[-1], [ref]$definitionId) -or
                        @($route | Where-Object Id -eq $definitionId).Count -ne 1) { throw 'Projected source does not match an exact selected Route definition.' }
                    $definitionRoots = @(($roots | Where-Object DefinitionId -eq $definitionId).EffectIds)
                    foreach ($marker in $update.Contributions | Where-Object { $_.MacroKind -in 2301, 2304 }) {
                        $effect = Effect-View $marker.EffectId
                        $rawDefinition = $effects.Get([uint32]$marker.EffectId).Definition
                        $macros = @($rawDefinition.Macros | Where-Object { $_.SourceSlot -eq $marker.SourceSlot -and $_.Kind -eq $marker.MacroKind })
                        if ($macros.Count -ne 1) { throw 'Exact public grant marker lost its original macro.' }
                        $macroGrants = [System.Collections.Generic.HashSet[uint16]]::new()
                        $macroSwaps = [System.Collections.Generic.Dictionary[uint16, uint16]]::new()
                        $exists = [Func[uint16, bool]]{ param($id) $effects.HasCurrentSpell($id) }
                        [Impact.Server.Persistence.ClientData.ClientPassiveSkillGrants]::Accumulate($macros[0], $exists, $macroGrants, $macroSwaps)
                        $paths = @(foreach ($id in $definitionRoots) { Effect-Paths ([uint32]$id) ([uint32]$marker.EffectId) })
                        if ($paths.Count -eq 0) { throw 'Grant marker lacks an exact current permanent-child root path.' }
                        foreach ($id in $macroGrants) {
                            [void]$originGrants.Add($id)
                            foreach ($path in $paths) {
                                Add-Context $mask $class.Name $side $id ([ordered]@{ RangeId=$rangeId; FromLevel=$from; ToLevel=$to;
                                    SourceKind=$(if ($marker.MacroKind -eq 2304) { 'weapon-expert-replacement' } else { 'weapon-expert-grant' });
                                    DefinitionId=$definitionId; RootEffectIds=$definitionRoots; EffectPath=@($path);
                                    TerminalEffectId=$marker.EffectId; MacroKind=$marker.MacroKind; SourceSlot=$marker.SourceSlot;
                                    RawParameters=@($macros[0].Command.Parameters);
                                    ReplacedFrom=@($macroSwaps.GetEnumerator() | Where-Object Value -eq $id | ForEach-Object { [int]$_.Key });
                                    DefinitionSourceSha256=$expertSource.Sha256; EffectSourceSha256=$enchantSource.Sha256;
                                    RequiresActualNativeRegistration=$true })
                            }
                        }
                        foreach ($pair in $macroSwaps.GetEnumerator()) {
                            if ($originSwaps.ContainsKey($pair.Key) -and $originSwaps[$pair.Key] -ne $pair.Value) { throw 'Conflicting public source origins.' }
                            $originSwaps[$pair.Key]=$pair.Value
                        }
                    }
                }
                if ((Json-Hash @($originGrants | Sort-Object)) -cne (Json-Hash $granted) -or
                    (Json-Hash @($originSwaps.GetEnumerator() | Sort-Object Key | ForEach-Object { [ordered]@{ From=[int]$_.Key; To=[int]$_.Value } })) -cne (Json-Hash $swaps)) {
                    throw 'Public marker provenance does not cover the exact complete Project grant/swap result.'
                }
                foreach ($id in $effective) { Add-Linked $mask $class.Name $side $range ([uint16]$id) ([uint16]$id) ([uint16[]]@($id)) }
            } catch {
                # A public Project refusal is source evidence. Exporter/provenance
                # mistakes must fail the export instead of becoming false refusals.
                if ($probeStage -ne 'public-projection') { throw }
                # Preserve raw route/roots and exact refusal; nomination is not acceptance.
                $range.Qualified=$false; $range.Diagnostic=$_.Exception.Message
                $diagnostics.Add([ordered]@{ RangeId=$rangeId; Reason=$_.Exception.Message })
                foreach ($key in @($contexts.Keys)) { $contexts[$key].Sources.RemoveAll([Predicate[object]]{ param($item) $item.RangeId -eq $rangeId }) | Out-Null }
                foreach ($key in @($linkedContexts.Keys)) { $linkedContexts[$key].Sources.RemoveAll([Predicate[object]]{ param($item) $item.RangeId -eq $rangeId }) | Out-Null }
            }
            $ranges.Add($range); $from=$to+1
        }
    }
}
foreach ($entry in $preserved) { if ((File-Hash $entry.Path) -cne $entry.Sha256) { throw 'An original input/helper changed during the read-only export.' } }
if ((File-Hash $corePath) -cne $coreHash) { throw 'Pinned Core changed during export.' }
$contextRows = @($contexts.Values | Where-Object { $_.Sources.Count -gt 0 } | Sort-Object OwnerClassMask, Branch, SkillId)
$linkedRows = @($linkedContexts.Values | Where-Object { $_.Sources.Count -gt 0 } | Sort-Object OwnerClassMask, Branch, ChildSkillId)
$summary = [ordered]@{ Classes=$classes.Count; Branches=$classes.Count*2; ExpertDefinitions=$expertDefinitions.Count;
    TerminalExpertLevel=$terminalLevel; LevelRanges=$ranges.Count; QualifiedRanges=@($ranges | Where-Object Qualified).Count;
    UnqualifiedRanges=@($ranges | Where-Object { -not $_.Qualified }).Count; RegistrationContexts=$contextRows.Count;
    LinkedContexts=$linkedRows.Count; SpellDefinitions=$spellDefinitions.Count; EffectDefinitions=$effectDefinitions.Count; Diagnostics=$diagnostics.Count }
$boundary = 'Read-only static current21 selected-Route tier probes with empty common allocations and level-based abilities. No Road/gear/temporary entitlement closure, actor/account, native rank, XP/learning grant, runtime graph execution or acceptance promotion. Linked shape labels are candidates; full typed/native review and actual saved branch level remain mandatory. Original inventory/ledger/view/XLSX and denominator are untouched.'
$export = [ordered]@{ SchemaVersion=1; Kind='weapon-expert-level-range-input-source-nominations'; ReadOnly=$true;
    GeneratedAtUtc=[DateTimeOffset]::UtcNow.ToString('o'); CoreSha256=$coreHash; CorePath=$corePath; CatalogDirectory=$catalogPath;
    GameSha256=$resources.GameSha256; PackageIndexSha256=$resources.PackageIndexSha256; Database=$databasePath;
    Inventory=[ordered]@{ Path=$inventoryPath; Sha256=$inventoryHash }; FleetEvidence=$fleetProof; SourceInfo=$sourceInfo;
    CharacterLevelProbe=[int]$CharacterLevel; ShapeFormulaKey=[int]$ShapeFormulaKey; TerminalExpertLevel=$terminalLevel;
    ExpertDefinitions=@($expertDefinitions.Values | Sort-Object DefinitionId); LevelRanges=@($ranges);
    RegistrationContexts=$contextRows; LinkedContexts=$linkedRows;
    SpellDefinitions=@($spellDefinitions.Values | Sort-Object SkillId); EffectDefinitions=@($effectDefinitions.Values | Sort-Object EffectId);
    Diagnostics=@($diagnostics); Summary=$summary; Boundary=$boundary }
Write-NewJson $outputPath $export
$proof = [ordered]@{ SchemaVersion=1; ReadOnly=$true; Completed=$true; Output=$outputPath; OutputSha256=File-Hash $outputPath;
    ToolPath=$PSCommandPath; ToolSha256=File-Hash $PSCommandPath; CorePath=$corePath; CoreSha256=$coreHash;
    GameSha256=$resources.GameSha256; PackageIndexSha256=$resources.PackageIndexSha256; SourceInfo=$sourceInfo;
    PreservedInputsBeforeAfter=$preserved; Summary=$summary; Boundary=$boundary }
Write-NewJson $proofPath $proof
[ordered]@{ Output=$outputPath; Sha256=File-Hash $outputPath; Proof=$proofPath; ProofSha256=File-Hash $proofPath; Summary=$summary } | ConvertTo-Json -Depth 5
