param([Parameter(Mandatory)][string]$EvidencePath, [switch]$GuestStartsResurrection)

$ErrorActionPreference = 'Stop'
$trace = Join-Path $EvidencePath 'resurrection-well-trace.txt'
$report = Join-Path $EvidencePath 'special-recipe-results.tsv'

function Station-Probe([string]$peer, [string]$command) {
    $reply = & (Join-Path $PSScriptRoot 'GameplayProbe/Invoke-Probe.ps1') -Peer $peer -Command $command -TimeoutSeconds 22
    "$peer $reply" | Add-Content $trace
    $reply.Substring($command.Length + 1).TrimEnd()
}

function Wait-Station([scriptblock]$condition) {
    $deadline = (Get-Date).AddSeconds(10)
    do {
        if (& $condition) { return $true }
        Start-Sleep -Milliseconds 200
    } while ((Get-Date) -lt $deadline)
    return $false
}

function Report-Station([string]$station, [string]$recipe, [string]$status, [string]$note) {
    [pscustomobject]@{ Station=$station; Id=$recipe; Status=$status; Notes=$note; Trace='resurrection-well-trace.txt' } |
        Export-Csv $report -Append -NoTypeInformation -Delimiter "`t" -Encoding utf8
    "$station $status $note"
}

function Place-Station([string]$station, [string]$recipe) {
    $fixture = Station-Probe Host "audit-craft|fixture|$station=$recipe"
    $id = @($fixture | ConvertFrom-Csv -Delimiter "`t")[0].object
    if (!$id -or !(Wait-Station { (Station-Probe Client "audit-town|near|$id") -eq "Near $id" })) {
        throw "$station fixture unavailable. $fixture"
    }
    foreach ($role in 'Host','Client') {
        $null = Station-Probe $role "audit-town|near|$id"
        $null = Station-Probe $role "audit-craft|learn|$id=$recipe"
    }
    return $id
}

function Available-Water {
    $floor = [int]((Station-Probe Host 'drop-count|water') -replace '^DROP-COUNT water=','')
    $hostBag = [int][regex]::Match((Station-Probe Host 'count|water'), 'player=(\d+)').Groups[1].Value
    $guestBag = [int][regex]::Match((Station-Probe Client 'count|water'), 'player=(\d+)').Groups[1].Value
    return $floor + $hostBag + $guestBag
}

$null = Station-Probe Host 'audit-craft|anchor|none'
foreach ($branch in 'orange','red','green','yellow','blue') { $null = Station-Probe Host "party-talent-value|talent_$branch|20" }

$resurrection = 'corpse_zombie_transition'
$table = Place-Station 'resurrection_table_1' $resurrection
$null = Station-Probe Client "audit-special|corpse|$table|complete"
$null = Station-Probe Client "audit-special|interact|$table"
$inserted = Wait-Station {
    $h = Station-Probe Host "audit-special|resurrection-state|$table"
    $g = Station-Probe Client "audit-special|resurrection-state|$table"
    $h -match 'prepared=0 body=body_corpse:[\da-f-]{36}' -and $h -ceq $g
}
$prepared = $false
$finished = $false
$collected = $false
$starter = if ($GuestStartsResurrection) { 'Client' } else { 'Host' }
if ($inserted) {
    $null = Station-Probe Client "audit-special|resurrection-prepare|$table"
    $prepared = Wait-Station {
        $h = Station-Probe Host "audit-special|resurrection-state|$table"
        $g = Station-Probe Client "audit-special|resurrection-state|$table"
        $h -match 'prepared=1 body=body_zombie:[\da-f-]{36} registered=True' -and $h -ceq $g
    }
    if ($prepared) {
        $null = Station-Probe $starter "audit-special|resurrection-start|$table"
        $null = Wait-Station {
            (Station-Probe Client "audit-special|resurrection-state|$table") -match "job=$resurrection state=Started"
        }
        $null = Station-Probe Host "audit-craft|advance-timed|$table=$resurrection|300"
        $finished = Wait-Station {
            $h = Station-Probe Host "audit-special|resurrection-state|$table"
            $g = Station-Probe Client "audit-special|resurrection-state|$table"
            $h -match 'prepared=0 body=body_zombie:[\da-f-]{36} registered=True job=none' -and
                ($h -replace ' state=(None|Finished)$','') -ceq ($g -replace ' state=(None|Finished)$','')
        }
        if ($finished) {
            $null = Station-Probe Host "audit-special|interact|$table"
            $collected = Wait-Station {
                @('Host','Client' | Where-Object { (Station-Probe $_ "audit-special|resurrection-state|$table") -notmatch 'body=empty:none' }).Count -eq 0
            }
        }
    }
}
Report-Station 'resurrection_table_1' $resurrection $(if ($collected) {'Pass'} else {'Investigate'}) `
    "Guest supplied the corpse and prepared the table. Same corpse=$inserted. Shared registered zombie=$prepared. $starter activated the native start, shared finish=$finished. Host took the resulting zombie=$collected."
$null = Station-Probe Host "audit-craft|remove-fixture|$table=$resurrection"

$refill = 'well_garden_water_respawn'
$well = Place-Station 'well_garden_2' $refill
$null = Station-Probe Host "audit-special|well-start|$well"
$cycles = 0
foreach ($collector in 'Client','Host') {
    $before = Available-Water
    $null = Station-Probe Host "audit-craft|advance-timed|$well=$refill|300"
    $recharged = Wait-Station {
        $h = Station-Probe Host "audit-special|state|$well"
        $g = Station-Probe Client "audit-special|state|$well"
        $h -match 'stored=waterx1 ' -and $h -ceq $g
    }
    if (!$recharged) { break }
    $null = Station-Probe $collector "audit-special|interact|$well"
    $collected = Wait-Station {
        $h = Station-Probe Host "audit-special|state|$well"
        $g = Station-Probe Client "audit-special|state|$well"
        $h -match 'stored= craft=' -and $h -ceq $g -and (Available-Water) -eq ($before + 1)
    }
    if (!$collected) { break }
    $cycles++
}
Report-Station 'well_garden_2' $refill $(if ($cycles -eq 2) {'Pass'} else {'Investigate'}) `
    "Completed $cycles of 2 native recharge cycles. Both copies showed one available water item before collection and both cleared it afterward. Guest collected first and host collected second."
$null = Station-Probe Host "audit-craft|remove-fixture|$well=$refill"
