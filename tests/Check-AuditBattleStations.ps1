param(
    [Parameter(Mandatory)][string]$EvidencePath,
    [Parameter(Mandatory)][string]$Checklist,
    [string[]]$Station,
    [switch]$CheckDisplaced
)

$ErrorActionPreference = 'Stop'
New-Item -ItemType Directory -Force -Path $EvidencePath | Out-Null
$trace = Join-Path $EvidencePath 'battle-stations.txt'
$report = Join-Path $EvidencePath 'station-interaction-results.tsv'
$probe = Join-Path $PSScriptRoot 'GameplayProbe/Invoke-Probe.ps1'
$rows = Import-Csv -LiteralPath $Checklist -Delimiter "`t" | Where-Object {
    $_.Category -eq 'Station or interaction' -and $_.Status -eq 'Partial' -and $_.NativePath -eq 'Barricade' -and
        (!$Station -or $_.Id -in $Station)
}

function Read-Game([string]$role, [string]$command) {
    $reply = & $probe -Peer $role -Command $command -TimeoutSeconds 20
    Add-Content -LiteralPath $trace -Value "$role $reply"
    $payload = $reply.Substring($command.Length + 1).TrimEnd()
    if ($payload -match '(?m)^ERROR(?:\s|$)') { throw $payload }
    return $payload
}

function Await-Game([scriptblock]$check, [int]$seconds = 6) {
    $deadline = [DateTime]::UtcNow.AddSeconds($seconds)
    do {
        if (& $check) { return $true }
        Start-Sleep -Milliseconds 100
    } while ([DateTime]::UtcNow -lt $deadline)
    return $false
}

function Require([bool]$condition, [string]$errorMessage) {
    if (!$condition) { throw $errorMessage }
}

function Use-Station([string]$role, [string]$guid) {
    $null = Read-Game $role "reliability-near|$guid"
    Require (Await-Game { (Read-Game $role "audit-station|state|$guid") -match 'view=True .*controls=True' }) "$role could not reach the loaded station"
    # An isolated test teleport moves farther than natural interaction range. Let the host's
    # copy of the guest finish the teleport before pressing the native interaction.
    if ($role -eq 'Client') { Start-Sleep -Milliseconds 1400 }
    Require ((Read-Game $role "audit-station|interact|$guid") -match '(?m)^available=True handled=True error=\s*$') "$role could not use the native rally interaction"
}

function Result([string]$id, [string]$status, [string]$notes) {
    [pscustomobject]@{Id=$id; Status=$status; Notes=$notes; Trace='battle-stations.txt'} |
        Export-Csv -LiteralPath $report -Delimiter "`t" -Encoding UTF8 -NoTypeInformation -Append
    "$status $id $notes"
}

$level = 'fight_A1_1'
if ((Read-Game Host 'fight-state') -notmatch "state=InPreFight level=$level") {
    $null = Read-Game Host "audit-station|rally-prepare|$level"
}
Require (Await-Game { (Read-Game Host 'fight-state') -match "state=InPreFight level=$level" -and
    (Read-Game Client 'fight-state') -match "state=InPreFight level=$level" } 40) 'Both copies must enter native battle preparation'
foreach ($role in 'Host','Client') { $null = Read-Game $role 'close-windows' }
$original = [regex]::Match((Read-Game Host 'battle-banners'), '(?m)^STAND ([\da-f-]+) flag=([\da-f-]+) ')
Require $original.Success 'The selected native squad must have a starting banner and stand'
$startingStand = $original.Groups[1].Value
$flag = $original.Groups[2].Value
Require (Await-Game { (Read-Game Client "audit-station|rally-state|$startingStand") -match "flag=$flag " }) 'Both copies must see the starting stand and exact banner'

$index = 0
$liveStand = $false
$registered = @('barricade_2_fight','barricade_3_fight','barricade_spike_1_fight','barricade_spike_2_fight','barricade_spike_3_fight')
foreach ($row in $rows) {
    $id = $row.Id
    $giver = if ($index++ % 2) { 'Host' } else { 'Client' }
    $taker = if ($giver -eq 'Host') { 'Client' } else { 'Host' }
    $null = Read-Game Host "reliability-near|$startingStand"
    Require (Await-Game { (Read-Game Host "audit-station|state|$startingStand") -match 'view=True .*controls=True' }) 'The host must be at the native battle camp'
    $guid = if ($id -in $registered) {
        [regex]::Match((Read-Game Host "build-place-fight|$id"), 'BUILD-PLACE-FIGHT \S+ ([\da-f-]+)').Groups[1].Value
    } else {
        (Read-Game Host "audit-station|fixture|$id" | ConvertFrom-Csv -Delimiter "`t").guid
    }
    $movedBanner = $false
    try {
        Require ($guid -and (Await-Game { (Read-Game Client "audit-station|rally-state|$guid") -match 'present=True' })) 'The shared battle defense did not appear'
        $hostView = Read-Game Host "audit-station|rally-state|$guid"
        $guestView = Read-Game Client "audit-station|rally-state|$guid"
        if ($hostView -match 'point=False' -and $guestView -match 'point=False') {
            Result $id 'Partial' 'Both games loaded the fixture. This prefab has no native banner point.'
            continue
        }
        Use-Station $giver $startingStand
        $movedBanner = $true
        Require (Await-Game { (Read-Game $giver "audit-station|rally-state|$startingStand") -match "held=$flag$" }) "$giver did not take the squad's original banner"
        Use-Station $giver $guid
        Require (Await-Game { (Read-Game Host "audit-station|rally-state|$guid") -match "flag=$flag " -and
            (Read-Game Client "audit-station|rally-state|$guid") -match "flag=$flag " }) 'The defense did not receive the banner on both games'
        Use-Station $taker $guid
        Require (Await-Game { (Read-Game $taker "audit-station|rally-state|$guid") -match "flag= held=$flag$" }) "$taker could not take over the banner"
        Use-Station $taker $startingStand
        Require (Await-Game { (Read-Game Host "audit-station|rally-state|$startingStand") -match "flag=$flag " -and
            (Read-Game Client "audit-station|rally-state|$startingStand") -match "flag=$flag " }) 'The original banner did not return to its stand'
        Result $id 'Pass' "$giver placed the same squad banner on both copies. $taker removed it and restored it to its original flag stand."
        $liveStand = $true
    } catch {
        Result $id 'Investigate' ($_.Exception.Message -replace '\s+', ' ')
        if ($movedBanner) { throw }
    } finally {
        if ($guid -and (Read-Game Host "has|$guid") -match ' True$') {
            if ($id -in $registered) { $null = Read-Game Host "build-remove|$guid" }
            else { $null = Read-Game Host "audit-station|remove|$guid" }
        }
    }
}
if ($liveStand) {
    Result 'flag_stand' 'Pass' 'Both roles used the original battle stand. Both copies saw the same banner leave and return.'
}

if ($CheckDisplaced) {
    $kind = 'barricade_2_fight'
    $defense = [regex]::Match((Read-Game Host "build-place-fight|$kind"), 'BUILD-PLACE-FIGHT \S+ ([\da-f-]+)').Groups[1].Value
    Require ([bool]$defense) 'Native defense fixture was not placed'
    Use-Station Host $startingStand
    Use-Station Host $defense
    Require (Await-Game { (Read-Game Client "audit-station|rally-state|$defense") -match "flag=$flag " }) 'The guest must see the banner on the defense'
    $null = Read-Game Host "build-remove|$defense"
    $displaced = [regex]::Match((Read-Game Host 'battle-banners'), "(?m)^STAND ([\da-f-]+) flag=$flag ").Groups[1].Value
    Require ($displaced -and $displaced -ne $startingStand) 'The native removal must leave the banner on a new stand'
    Require (Await-Game { (Read-Game Client "audit-station|rally-state|$displaced") -match "present=True .*flag=$flag " }) 'The guest must see the host-created one-time stand'
    Use-Station Client $displaced
    Require (Await-Game { (Read-Game Host "audit-station|rally-state|$displaced") -match 'present=False' -and
        (Read-Game Client "audit-station|rally-state|$displaced") -match "present=False .*held=$flag$" }) 'The guest must take the original flag once and clear the temporary stand on both copies'
    Use-Station Client $startingStand
    Require (Await-Game { (Read-Game Host "audit-station|rally-state|$startingStand") -match "flag=$flag " }) 'The guest must be able to restore the original banner'
    Result 'flag_stand_one_time' 'Pass' 'Removing the host defense created one shared temporary stand. Guest pickup removed the stand on both games and the same banner returned to the original stand.'
}
