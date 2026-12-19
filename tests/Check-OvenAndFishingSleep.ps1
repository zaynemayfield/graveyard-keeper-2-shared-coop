function Wait-Check([int]$seconds, [scriptblock]$condition) {
    $deadline = (Get-Date).AddSeconds($seconds)
    do {
        if (& $condition) { return $true }
        Start-Sleep -Milliseconds 250
    } while ((Get-Date) -lt $deadline)
    return $false
}
function Count-Item([int]$peer, [string]$item) {
    [int][regex]::Match((Probe $peer "count|$item"), 'player=(\d+)').Groups[1].Value
}
function Both-Queue([string]$pattern) {
    (Probe 0 "work-progress|queue|$oven") -match $pattern -and (Probe 1 "work-progress|queue|$oven") -match $pattern
}

foreach ($peer in 0,1) { Probe $peer close-windows | Out-Null }
$oven = [regex]::Match((Probe 0 'repair-fixture|kitchen_oven'), 'REPAIR ([0-9a-f-]+)').Groups[1].Value
Check ($oven -and (Wait-Check 12 { Both-Queue 'type=kitchen_oven\b' })) 'Both players load the same oven'
foreach ($peer in 0,1) {
    Probe $peer "work-progress|recipe|$oven|cook_baked_fish|learn" | Out-Null
    Probe $peer "work-progress|qualify|$oven|cook_baked_fish" | Out-Null
    Probe $peer "reliability-near|$oven" | Out-Null
}
Probe 0 "audit-craft|stock|$oven=cook_baked_fish" | Out-Null
$queued = Probe 1 "work-progress|queue-timed|$oven|cook_baked_fish|2"
Check ($queued -match 'queued=2 status=OK cost=(\S+)') 'The guest queues two batches with the native ingredient requirements'
$costs = $Matches[1] -split ','
$guestStock = @{}
$hostStock = @{}
foreach ($cost in $costs) {
    $item = ($cost -split ':')[0]
    $guestStock[$item] = Count-Item 1 $item
    $hostStock[$item] = Count-Item 0 $item
}
Check (Wait-Check 10 { Both-Queue 'recipe=cook_baked_fish .*remaining=2 .*started=False needsStart=True' }) 'The shared oven waits for the F Work action'
Check ((Probe 1 "work-progress|timed-action|$oven") -match 'pressed=True') 'The guest presses the native F Work action at the oven'
Check (Wait-Check 10 { Both-Queue 'recipe=cook_baked_fish .*remaining=2 .*status=Started started=True' }) 'The guest starts one existing batch on both copies'
Probe 1 "work-progress|timed-action|$oven" | Out-Null
Check (Wait-Check 8 {
    $correct = $true
    foreach ($cost in $costs) {
        $item, $count = $cost -split ':'
        $correct = $correct -and ((Count-Item 0 $item) -eq $hostStock[$item]) -and
            ((Count-Item 1 $item) -eq ($guestStock[$item] - [int]$count))
    }
    $correct
}) 'One start charges the guest once and leaves the host inventory alone'
Probe 0 "audit-craft|advance-timed|$oven=cook_baked_fish|25" | Out-Null
Check (Wait-Check 10 { Both-Queue 'status=ReadyToFinishAutoCraft' }) 'Both players see the batch ready to collect'
Check ((Probe 1 "work-progress|timed-action|$oven") -match 'pressed=True') 'The guest can collect the timed batch'
Check (Wait-Check 10 { Both-Queue 'recipe=cook_baked_fish .*remaining=1 .*started=False needsStart=True' }) 'Collecting leaves the second batch ready to start'
Probe 1 "work-progress|timed-action|$oven" | Out-Null
Check (Wait-Check 10 { Both-Queue 'remaining=1 .*status=Started started=True' }) 'The guest can start the second batch'
Probe 0 "audit-craft|advance-timed|$oven=cook_baked_fish|25" | Out-Null
Check (Wait-Check 10 { Both-Queue 'status=ReadyToFinishAutoCraft' }) 'The second batch becomes ready to collect'
Probe 1 "work-progress|timed-action|$oven" | Out-Null
Check (Wait-Check 10 { Both-Queue 'recipe=none .*remaining=0' }) 'The guest collects the last batch'

Check ((Probe 0 "work-progress|queue-timed|$oven|cook_baked_fish|1") -match 'queued=1 status=OK') 'The host queues a batch'
Check (Wait-Check 10 { Both-Queue 'remaining=1 .*started=False needsStart=True' }) 'The guest sees the host batch waiting for F'
foreach ($cost in $costs) {
    $item, $count = $cost -split ':'
    Probe 1 "give|$item|$count" | Out-Null
    $guestStock[$item] = Count-Item 1 $item
    $hostStock[$item] = Count-Item 0 $item
}
Check ((Probe 1 "work-progress|timed-action|$oven") -match 'pressed=True') 'The guest presses F on the host batch'
Check (Wait-Check 10 { Both-Queue 'remaining=1 .*status=Started started=True' }) 'The guest can start the host batch'
foreach ($cost in $costs) {
    $item, $count = $cost -split ':'
    Check ((Count-Item 0 $item) -eq ($hostStock[$item] - [int]$count) -and
        (Count-Item 1 $item) -eq $guestStock[$item]) "The host batch charges $item to its original payer"
}

$spot = [regex]::Match((Probe 0 'reliability-objects|fishing_place_forest'),
    'OBJ ([0-9a-f-]+) fishing_place_forest ').Groups[1].Value
Check ([bool]$spot) 'The forest reservoir is present'
Probe 0 'party-night-rule|Host' | Out-Null
foreach ($peer in 0,1) { Probe $peer 'rest-energy|0|true' | Out-Null }
Probe 1 "world-fish|position|$spot" | Out-Null
Check (Wait-Check 10 {
    (Probe 1 "animation-fixture|fishing-start|$spot|wait") -match 'native cast'
}) 'The guest casts at the native fishing spot'
Check (Wait-Check 10 {
    (Probe 1 'animation-fixture|fishing-state') -match 'activity=True.*input=False'
}) 'The fishing minigame and input lock are active'
Probe 0 sleep | Out-Null
$guestLog = Join-Path $paths[1] 'BepInEx\LogOutput.log'
Check (Wait-Check 12 {
    (Get-Content -LiteralPath $guestLog -Raw) -match 'declined the host.s bed request while fishing'
}) 'The guest receives and declines the forced bed request while fishing'
Check ((Probe 1 'animation-fixture|fishing-state') -match 'activity=True.*input=False' -and
    (Probe 1 speed) -match 'SPEED 1 asleep=False' -and
    (Probe 0 speed) -match 'SPEED 1 asleep=True') 'The cast continues while the host waits at normal speed'
Probe 1 'animation-fixture|fishing-end' | Out-Null
Start-Sleep -Seconds 2
Check ((Probe 1 speed) -match 'SPEED 1 asleep=False') 'The same host request does not put the angler to bed after fishing'
Probe 1 sleep | Out-Null
Check (Wait-Check 8 { (Probe 0 speed) -match 'SPEED 50 asleep=True' }) 'The party can rest once the guest chooses to sleep'
