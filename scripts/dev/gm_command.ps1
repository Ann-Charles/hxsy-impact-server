param(
    [Parameter(Position=0)]
    [ValidateSet('help','online','status','god','hp','hppct','heal','damage','kill','revive','exp','level','spawn','killtarget')]
    [string]$Command='help',
    [Parameter(Position=1)]
    [Nullable[long]]$Value,
    [long]$CharacterId=0,
    [ValidateRange(1,20)]
    [int]$Count=1
)

$ErrorActionPreference='Stop'
if ($Command -eq 'help') {
    Write-Output @'
Local test GM (PowerShell / task gm -- <command> [value]):
  online       List online characters and their IDs
  status       Show HP, max HP, level and position
  god [0/1]    Toggle damage immunity; 1 enables, 0 disables; resets on relogin
  hp 100       Set current HP to 100 (0 = death; cannot exceed max HP)
  hppct 20     Set current HP to 20% of max HP (0..100)
  heal         Restore to max HP; living characters only
  damage 50    Subtract 50 HP; may cause death
  kill         Set HP to 0 using the ordinary death notification path
  revive       Ordinary nearby revive at the configured point, 1 HP
  exp 543      Add experience through the ordinary reward/growth policy
  level 20     Set level (1..100), reset XP, rebuild attributes and heal
  spawn 9007   Spawn a monster by original C_Biology ID at your position
               Add -Count 2 to spawn 2 monsters (maximum 20)
  killtarget   Kill the selected visible monster; optional value is scene actor ID
Add -CharacterId <id> when several characters are online.
With one ready character online it is selected automatically.
Dead characters must use revive before heal/hp.
'@
    exit 0
}
try {
    if ($Command -eq 'online') {
        $gmResponse=Invoke-RestMethod -Uri 'http://127.0.0.1:6545/api/gm/online' -TimeoutSec 15
        if (@($gmResponse.characters).Count -eq 0) { Write-Output 'No characters online. Log in and enter the scene first.';exit 0 }
        $gmResponse.characters | Format-Table characterId,name,ready,hp,maxHp,level,experience,godMode,scene,x,y -AutoSize
        exit 0
    }
    $gmBody=@{command=$Command}
    if ($Count -ne 1) { $gmBody.count=$Count }
    if ($null -ne $Value) { $gmBody.value=[long]$Value }
    if ($CharacterId -lt 0) { throw 'CharacterId must be positive.' }
    if ($CharacterId -gt 0) { $gmBody.characterId=$CharacterId }
    $gmResponse=Invoke-RestMethod -Uri 'http://127.0.0.1:6545/api/gm/command' -Method Post -ContentType 'application/json' -Headers @{'X-Impact-Local-Gm'='1'} -Body ($gmBody | ConvertTo-Json -Compress) -TimeoutSec 15
    $gmResponse.character | Format-Table characterId,name,ready,hp,maxHp,level,experience,godMode,scene,x,y -AutoSize
    if ($gmResponse.actorIds) {
        Write-Output ('Scene actor IDs: ' + (($gmResponse.actorIds | ForEach-Object { '0x{0:X8}' -f [uint32]$_ }) -join ', '))
    }
} catch {
    if ($_.ErrorDetails.Message) { Write-Error $_.ErrorDetails.Message }
    else { Write-Error $_.Exception.Message }
    exit 1
}
