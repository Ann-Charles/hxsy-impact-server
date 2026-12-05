param(
    [Parameter(Mandatory)][string]$Inventory,
    [Parameter(Mandatory)][string]$CatalogDirectory,
    [Parameter(Mandatory)][ValidatePattern('^[0-9a-fA-F]{64}$')][string]$ExpectedCoreSha256,
    [Parameter(Mandatory)][string]$Output,
    [string]$Database,
    [ValidateRange(1, 65535)][uint16]$ShapeFormulaKey = 1
)
# Catalog-only evidence for the legal branch parent -> explicit-link closure.
# The FormulaKey is a static shape probe, never an observed registration/rank.
# This script neither augments inventory nor grants or accepts any skill.
$ErrorActionPreference = 'Stop'
$taskRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
function Resolve-TaskPath([string]$Value) {
    if ([IO.Path]::IsPathRooted($Value)) { return [IO.Path]::GetFullPath($Value) }
    return [IO.Path]::GetFullPath((Join-Path $taskRoot $Value))
}
$inventoryPath = Resolve-TaskPath $Inventory
$catalogPath = Resolve-TaskPath $CatalogDirectory
$outputPath = Resolve-TaskPath $Output
$workPath = [IO.Path]::GetFullPath((Join-Path $taskRoot 'work')) + [IO.Path]::DirectorySeparatorChar
if (-not $outputPath.StartsWith($workPath, [StringComparison]::OrdinalIgnoreCase) -or
    [IO.Path]::GetExtension($outputPath) -ne '.json' -or (Test-Path -LiteralPath $outputPath)) {
    throw 'Catalog evidence must be a new JSON file under work; preserve all existing artifacts.'
}
$inventoryHash = (Get-FileHash -LiteralPath $inventoryPath -Algorithm SHA256).Hash.ToLowerInvariant()
$original = Get-Content -LiteralPath $inventoryPath -Raw | ConvertFrom-Json
if ($original.Classes.Count -ne 21 -or $original.LinkedContextSchemaVersion) {
    throw 'Use the unchanged original 21-profession inventory, not a previous linked derivative.'
}
if (-not $Database) { $Database = $original.Database }
$databasePath = Resolve-TaskPath $Database
$corePath = Join-Path $catalogPath 'Impact.Gameplay.Core.dll'
$coreHash = (Get-FileHash -LiteralPath $corePath -Algorithm SHA256).Hash.ToLowerInvariant()
if ($coreHash -ne $ExpectedCoreSha256.ToLowerInvariant()) { throw 'Frozen Catalog Core pin differs.' }
# Deliberately require an explicit frozen directory; no implicit work/build load.
if ($catalogPath.StartsWith((Join-Path $taskRoot 'work/build') + [IO.Path]::DirectorySeparatorChar,
        [StringComparison]::OrdinalIgnoreCase)) { throw 'Use an explicit frozen/published Catalog directory.' }
$env:PATH = (Join-Path $catalogPath 'runtimes/win-x64/native') + ';' + $env:PATH
[void][System.Runtime.InteropServices.NativeLibrary]::Load((Join-Path $catalogPath 'runtimes/win-x64/native/e_sqlite3.dll'))
foreach ($assembly in Get-ChildItem -LiteralPath $catalogPath -File -Filter '*.dll') {
    [void][System.Runtime.Loader.AssemblyLoadContext]::Default.LoadFromAssemblyPath($assembly.FullName)
}
[SQLitePCL.Batteries_V2]::Init()
$resources = [Impact.Server.Persistence.ClientData.ClientResourceCatalog]::new(
    $databasePath, $original.GameSha256, $original.PackageIndexSha256)
$targeted = [Impact.Server.Persistence.ClientData.ClientTargetedSkillCatalog]::new($resources)
$spellSource = $resources.GetSourceInfo('C_Spell.ini')
$originalSpellSources = @($original.Sources | Where-Object Name -eq 'C_Spell.ini')
if ($originalSpellSources.Count -ne 1 -or $spellSource.Version -ne 'V.16' -or $spellSource.ColumnCount -ne 87) {
    throw 'Current original Spell source/layout identity is unavailable.'
}
foreach ($property in 'Name', 'Version', 'ColumnCount', 'Sha256', 'ResourceHash') {
    if ($spellSource.$property -cne $originalSpellSources[0].$property) {
        throw ('Current Catalog Spell differs from original inventory: ' + $property)
    }
}
$queue = [System.Collections.Generic.Queue[uint16]]::new()
$definitions = [System.Collections.Generic.Dictionary[uint16, object]]::new()
function Read-OriginalSpell([uint16]$Id) {
    $rows = @($resources.GetByClientId('C_Spell.ini', [uint32]$Id))
    if ($Id -eq 0 -or $rows.Count -ne 1 -or $rows[0].ClientKey -cne [string]$Id -or
        $rows[0].Fields.Count -ne 87 -or $rows[0].Fields[0] -cne [string]$Id) {
        throw ('No unique original 87-field Spell client identity: ' + $Id)
    }
    return $rows[0]
}
foreach ($profession in $original.Classes) {
    $own = @{}
    foreach ($skill in $profession.Skills) {
        if ($own.ContainsKey([int]$skill.SkillId)) { throw 'Duplicate original class skill.' }
        $own[[int]$skill.SkillId] = $skill
    }
    foreach ($branch in $profession.Branches) {
        if ($branch.Qualified -ne $true) { continue }
        if ($branch.Branch -notin 0, 1) { throw 'Invalid original legal branch.' }
        $seenParents = [System.Collections.Generic.HashSet[int]]::new()
        $replaced = @($branch.Swaps | ForEach-Object { [int]$_.From })
        foreach ($parentId in $branch.EffectiveRegistrationCandidates) {
            if (-not $seenParents.Add([int]$parentId) -or -not $own.ContainsKey([int]$parentId) -or
                [int]$parentId -in $replaced -or [int]$parentId -le 0 -or [int]$parentId -gt 65535) {
                throw 'Original legal parent set has duplicates, absent skills or replaced parents.'
            }
        }
        # These are the current Catalog-exported controller choices, never a
        # grant performed by this tool. Require both original directions and
        # reachability from this branch's actual registration candidate set.
        $settled = $false
        for ($depth = 0; $depth -lt 12; $depth++) {
            $discovered = $false
            foreach ($controllerId in @($seenParents | Sort-Object)) {
                foreach ($choiceId in $own[$controllerId].ControllerChoices) {
                    if ([int]$choiceId -le 0 -or [int]$choiceId -gt 65535 -or -not $own.ContainsKey([int]$choiceId) -or
                        [int]$controllerId -notin @($own[[int]$choiceId].ControllerParents)) {
                        throw 'Current controller choice lacks a bidirectional original source.'
                    }
                    if ([int]$choiceId -notin $replaced -and $seenParents.Add([int]$choiceId)) { $discovered = $true }
                }
            }
            if (-not $discovered) { $settled = $true; break }
        }
        if (-not $settled) { throw 'Bounded legal controller seed depth exceeded.' }
        foreach ($parentId in $seenParents | Sort-Object) {
            $source = $own[[int]$parentId]
            if (-not $source.LinkedRaw) { continue }
            $raw = Read-OriginalSpell ([uint16]$parentId)
            if ($raw.Fields[52] -cne $source.LinkedRaw -or
                $raw.Fields[33] -cnotin @('0', [string]$profession.ClassMask)) {
                throw ('Original branch parent source differs: ' + $profession.ClassMask + '/' + $branch.Branch + '/' + $parentId)
            }
            $queue.Enqueue([uint16]$parentId)
        }
    }
}
while ($queue.Count -gt 0) {
    $id = $queue.Dequeue()
    if ($definitions.ContainsKey($id)) { continue }
    if ($definitions.Count -ge 8192) { throw 'Bounded linked definition budget exceeded.' }
    $row = Read-OriginalSpell $id
    $rawLink = $row.Fields[52]
    if ($rawLink) {
        $link = [regex]::Match($rawLink, '^([0-9]+)\$([0-9]+)\$([01])$')
        if (-not $link.Success -or [uint64]$link.Groups[1].Value -lt 1 -or [uint64]$link.Groups[1].Value -gt 65535 -or
            [uint64]$link.Groups[2].Value -lt 1 -or [uint64]$link.Groups[2].Value -gt 65535) {
            throw ('Unqualified original explicit link: ' + $id + '/' + $rawLink)
        }
        $queue.Enqueue([uint16]$link.Groups[1].Value)
    }
    [string]$reason = $null
    $definition = $targeted.GetTriggered($id, $ShapeFormulaKey, [ref]$reason, $false)
    $mapped = [ordered]@{ Available = ($null -ne $definition); Reason = $reason }
    if ($definition) {
        $mapped.TargetMode = [int]$definition.TargetMode
        $mapped.AreaShapeMode = [int]$definition.AreaShapeMode
        $mapped.AnimationSelector = [int]$definition.AnimationSelector
        $mapped.Damage = $definition.Damage
        $mapped.FormulaKey = [int]$definition.FormulaKey
        $mapped.FormulaSha256 = $definition.FormulaSha256
        $mapped.SpellSha256 = $definition.SpellSha256
        $mapped.EffectIds = @($definition.EffectIds)
        $mapped.AdditionalRootEffects = $definition.AdditionalRootEffects
    }
    $names = @($resources.GetByClientId('T_Spell_cn.ini', [uint32]$id))
    $displayName = if ($names.Count -eq 1 -and $names[0].Fields.Count -gt 1) { $names[0].Fields[1] } else { $row.Fields[26] }
    $definitions.Add($id, [ordered]@{ SkillId = [int]$id; ClientKey = $row.ClientKey;
        SourceRow = $row.SourceRow; SourceSha256 = $spellSource.Sha256; ShapeFormulaKey = [int]$ShapeFormulaKey;
        Name = $displayName; RawFields = @($row.Fields); Catalog = $mapped })
}
if ((Get-FileHash -LiteralPath $inventoryPath -Algorithm SHA256).Hash.ToLowerInvariant() -ne $inventoryHash -or
    (Get-FileHash -LiteralPath $corePath -Algorithm SHA256).Hash.ToLowerInvariant() -ne $coreHash) {
    throw 'Input inventory or pinned Core changed during the read-only export.'
}
$proof = [ordered]@{ SchemaVersion = 1; ReadOnly = $true; InventorySha256 = $inventoryHash;
    GameSha256 = $original.GameSha256; PackageIndexSha256 = $original.PackageIndexSha256;
    CoreSha256 = $coreHash; CorePath = $corePath; CatalogDirectory = $catalogPath;
    SpellSource = $spellSource; FormulaSource = $resources.GetSourceInfo('C_SpellFormula.ini');
    LinkedDefinitions = @($definitions.Keys | Sort-Object | ForEach-Object { $definitions[$_] });
    HelperSha256 = (Get-FileHash -LiteralPath $PSCommandPath -Algorithm SHA256).Hash.ToLowerInvariant();
    Boundary = 'Read-only original legal branch seed -> current explicit C_Spell[52] closure. FormulaKey is a static shape probe only; no native registration, graph execution, grants, PG, services, build or acceptance promotion. Family candidates still require current full typed reviewer and real native evidence.' }
$json = ($proof | ConvertTo-Json -Depth 32) + "`n"
[void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($outputPath))
$stream = [IO.File]::Open($outputPath, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
try {
    $bytes = [Text.UTF8Encoding]::new($false).GetBytes($json)
    $stream.Write($bytes, 0, $bytes.Length)
} finally { $stream.Dispose() }
[ordered]@{ Output = $outputPath; Definitions = $definitions.Count; CoreSha256 = $coreHash;
    Sha256 = (Get-FileHash -LiteralPath $outputPath -Algorithm SHA256).Hash.ToLowerInvariant() } | ConvertTo-Json
