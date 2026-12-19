. "$PSScriptRoot/GameplayProbe/AnimationEvidence.ps1"

function Bag-Count([int]$peer, [string]$item) {
    [int][regex]::Match((Probe $peer "count|$item"), 'player=(\d+)').Groups[1].Value
}

foreach ($peer in 0..($PlayerCount - 1)) {
    Probe $peer close-windows | Out-Null
    Probe $peer 'scene-test-offer|ask' | Out-Null
    $logFile = Join-Path $paths[$peer] 'BepInEx/LogOutput.log'
    Check ((Get-Content $logFile -Raw) -match 'UDP packet queue from \d+ to 4096') "Peer $peer starts UDP with space for 4096 packets"
}

$stones = Probe 0 'session-repair|waystones'
$source = [regex]::Match($stones, '(?m)^WAYSTONE (\S+) teleport_milestone_6_home\b').Groups[1].Value
$destination = [regex]::Match($stones, '(?m)^WAYSTONE (\S+) teleport_milestone_7_career\b').Groups[1].Value
Check ($source -and $destination) 'The world has the native Home and Career waystones'
foreach ($actor in 0,1) {
    $observer = 1 - $actor
    Probe $actor "reliability-near|$source" | Out-Null
    Start-Sleep -Seconds 3
    $actorBefore = Probe $actor 'scene-teleport-position'
    $observerBefore = Probe $observer 'scene-teleport-position'
    Check ((Probe $actor "session-repair|open-waystone|$source|$destination") -match 'opened=True') "Peer $actor opens the native map at a waystone"
    Check ((Probe $actor "session-repair|press-waystone|$destination") -match 'selected=True') "Peer $actor selects the destination in the native map"
    Check (Wait-AnimationEvidence 12 { (Probe $actor 'scene-teleport-position') -ne $actorBefore -and
        (Probe $actor 'sleep-state') -match 'flow=True teleport=True' }) "Peer $actor travels and regains control"
    Start-Sleep -Seconds 6
    Check ((Probe $observer 'scene-teleport-position') -eq $observerBefore -and
        (Probe $observer 'scene-share') -notmatch 'teleport_milestone') "Peer $observer stays put without answering a scene prompt"
}
foreach ($peer in 0..($PlayerCount - 1)) {
    $logFile = Join-Path $paths[$peer] 'BepInEx/LogOutput.log'
    Check ((Get-Content $logFile -Raw) -notmatch 'offers teleport_milestone|offered teleport_milestone') "Peer $peer logged no waystone invitation"
}

$chest = [regex]::Match((Probe 0 'repair-fixture|chest_rough'), 'REPAIR ([0-9a-f-]+)').Groups[1].Value
Check (Wait-AnimationEvidence 12 { (Probe 1 'reliability-objects|chest_rough') -match $chest }) 'Both peers see the same test chest'
Probe 1 "session-repair|container-limit|$chest" | Out-Null
Check ((Probe 0 "container-add|$chest|wood|1") -match 'ADD True') 'The host adds a first stack to the chest'
Check ((Probe 0 "container-add|$chest|flower_rhod|18") -match 'ADD True') 'The host adds 18 rhododendrons as a second stack'
Check (Wait-AnimationEvidence 12 { (Probe 1 "session-repair|container|$chest") -match 'fill=2' -and
    (Probe 1 "inv|$chest") -match 'flower_rhodx18' -and (Probe 1 "inv|$chest") -match 'woodx1' }) 'The guest receives both host stacks despite a stale one-slot limit'

$oven = [regex]::Match((Probe 0 'repair-fixture|kitchen_oven'), 'REPAIR ([0-9a-f-]+)').Groups[1].Value
Check (Wait-AnimationEvidence 12 { (Probe 1 "work-progress|queue|$oven") -match 'type=kitchen_oven' }) 'The guest sees the test oven'
foreach ($peer in 0,1,2) {
    Probe $peer "work-progress|recipe|$oven|cook_baked_fish|learn" | Out-Null
    Probe $peer "work-progress|qualify|$oven|cook_baked_fish" | Out-Null
    Probe $peer "reliability-near|$oven" | Out-Null
}
Probe 0 "audit-craft|stock|$oven=cook_baked_fish" | Out-Null
$queued = Probe 1 "work-progress|queue-timed|$oven|cook_baked_fish|1"
Check ($queued -match 'queued=1 status=OK cost=(\S+)') 'The first guest orders a timed batch'
$costs = $Matches[1] -split ','
Check (Wait-AnimationEvidence 12 { (Probe 2 "work-progress|queue|$oven") -match 'started=False needsStart=True' }) 'The batch is waiting on the second guest screen'
$zombie = [regex]::Match((Probe 0 'zombie-make'), 'ZOMBIE-MAKE ([0-9a-f-]+)').Groups[1].Value
Check ($zombie -and (Wait-AnimationEvidence 12 { (Probe 2 'zombies') -match $zombie })) 'The guest sees a zombie without a workstation assignment'
Check ((Probe 2 "session-repair|zombie-indicator|$oven|$zombie") -match 'updated=True') 'The native widget checks the visible recipe with no attached zombie station'
Probe 1 go-to-menu | Out-Null
Check (Wait-AnimationEvidence 15 { (Probe 0 'party-state') -match "peers=$($PlayerCount - 1)\b" }) 'The orderer disconnects before the batch consumes ingredients'
$hostStock = @{}
$guestStock = @{}
foreach ($cost in $costs) {
    $item, $quantity = $cost -split ':'
    Probe 2 "give|$item|$quantity" | Out-Null
    $hostStock[$item] = Bag-Count 0 $item
    $guestStock[$item] = Bag-Count 2 $item
}
Probe 2 "work-progress|timed-action|$oven" | Out-Null
Check (Wait-AnimationEvidence 12 { (Probe 0 "work-progress|queue|$oven") -match 'status=Started started=True' -and
    (Probe 2 "work-progress|queue|$oven") -match 'status=Started started=True' }) 'The second guest starts the existing order on both copies'
foreach ($cost in $costs) {
    $item, $quantity = $cost -split ':'
    Check (Wait-AnimationEvidence 8 { (Bag-Count 0 $item) -eq $hostStock[$item] -and
        (Bag-Count 2 $item) -eq ($guestStock[$item] - [int]$quantity) }) "Only the guest taking over pays for $item"
}
Probe 0 "audit-craft|advance-timed|$oven=cook_baked_fish|25" | Out-Null
Check (Wait-AnimationEvidence 12 { (Probe 2 "work-progress|queue|$oven") -match 'ReadyToFinishAutoCraft' }) 'The transferred batch becomes ready to collect'
Probe 2 "work-progress|timed-action|$oven" | Out-Null
Check (Wait-AnimationEvidence 12 { (Probe 0 "work-progress|queue|$oven") -match 'recipe=none' }) 'The second guest collects the batch and clears the shared queue'

Check (Wait-AnimationEvidence 30 { (Probe 1 'menu-status') -match 'gameState=MainMenu' }) 'The disconnected guest returns to the main menu'
Probe 1 "menu-bootstrap|127.0.0.1|$joinPort|Reliability1" | Out-Null
Check (Wait-AnimationEvidence 150 { (Probe 1 'menu-status') -match 'gameState=InGame' -and
    (Probe 1 'party-state') -match 'welcomed=True' -and
    (Probe 0 'party-state') -match "peers=$PlayerCount\b" }) 'The full party reconnects over UDP'
Probe 0 'party-night-rule|Everyone' | Out-Null
foreach ($peer in 0..($PlayerCount - 1)) { Probe $peer 'rest-energy|0|true' | Out-Null }
foreach ($peer in 0..($PlayerCount - 1)) { Probe $peer sleep | Out-Null }
Check (Wait-AnimationEvidence 15 { (Probe 0 speed) -match 'SPEED 50 asleep=True' }) 'The full party enters shared fast rest'
Check (Wait-AnimationEvidence 45 { (Probe 0 speed) -match 'SPEED 1 asleep=False' }) 'The full party wakes from shared rest'
foreach ($peer in 0..($PlayerCount - 1)) {
    $logFile = Join-Path $paths[$peer] 'BepInEx/LogOutput.log'
    Check ((Get-Content $logFile -Raw) -notmatch 'send queue full|check queued craft not applied|Could not apply a container state') "Peer $peer logged no queue overflow, abandoned craft retry, or incomplete container"
}
