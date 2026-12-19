function Wait-Work([int]$seconds, [scriptblock]$condition) {
    $deadline = (Get-Date).AddSeconds($seconds)
    do {
        if (& $condition) { return $true }
        Start-Sleep -Milliseconds 200
    } while ((Get-Date) -lt $deadline)
    return $false
}
function New-WorkFixture([string]$type) {
    $id = [regex]::Match((Probe 0 "repair-fixture|$type"), 'REPAIR ([0-9a-f-]+)').Groups[1].Value
    Check ($id -and (Wait-Work 10 { (Probe 1 "work-progress|state|$id") -match "type=$type\b" })) "Both players load $type" | Out-Host
    return $id
}
function Wait-Queue([int]$count) {
    (Probe 0 "work-progress|queue|$station") -match "remaining=$count\b" -and
    (Probe 1 "work-progress|queue|$station") -match "remaining=$count\b"
}
function Player-Item([int]$peer, [string]$id) {
    [int][regex]::Match((Probe $peer "count|$id"), 'player=(\d+)').Groups[1].Value
}

foreach ($peer in 0,1) {
    Probe $peer close-windows | Out-Null
    Check ((Probe $peer work-hold) -match 'key=F2 bound=False enabled=True active=False') "Player $peer has an unused F2 and a working native-input patch"
}

$station = New-WorkFixture 'sawhorse'
foreach ($peer in 0,1) {
    Probe $peer "work-progress|recipe|$station|flitch|learn" | Out-Null
    Probe $peer "work-progress|equip|$station" | Out-Null
    Probe $peer "work-progress|qualify|$station|flitch" | Out-Null
}
Probe 0 "work-progress|stand|$station" | Out-Null
Check ((Probe 0 'work-hold|toggle') -match 'active=False') 'An idle station cannot arm work hold'
$yieldPerCraft = [int][regex]::Match((Probe 0 "work-progress|recipe|$station|flitch"), 'output=flitch:(\d+)').Groups[1].Value
Check ($yieldPerCraft -gt 0) 'The test uses the native sawhorse output'

foreach ($peer in 0,1) {
    $observer = 1 - $peer
    $before = Player-Item $peer flitch
    $otherBefore = Player-Item $observer flitch
    Probe $observer 'nudge|-4|0' | Out-Null
    Check ((Probe 0 "work-progress|stock|$station|wood|1") -match 'stocked=True') 'The host loads the first log'
    Check ((Probe 0 "work-progress|start|$station|flitch|use-stock|2") -match 'start=True') 'The host queues two crafts'
    Check (Wait-Work 10 { Wait-Queue 2 }) 'Both copies see the two queued crafts'
    Check ((Probe 0 "work-progress|stock|$station|wood|1") -match 'stocked=True') 'The host loads the second log before work starts'
    Check ((Probe $peer "work-progress|face|$station") -match 'selected= control=True') "Player $peer faces the job without starting work"
    $started = Probe $peer 'work-hold|toggle'
    Check ($started -match "active=True target=$station") "Player $peer toggles work on at the sawhorse"
    $startEnergy = [double]::Parse([regex]::Match($started, 'energy=([\d.]+)').Groups[1].Value, [cultureinfo]::InvariantCulture)
    Check (Wait-Work 10 { (Probe $observer "work-progress|queue|$station") -match 'ticks=[1-9]\d*/[1-9]\d*.*UICraftHintWidgetData' }) 'The observer sees native crafting progress'
    Check (Wait-Work 22 { Wait-Queue 0 }) "One toggle completes both crafts for player $peer"
    $ended = Probe $peer work-hold
    $endEnergy = [double]::Parse([regex]::Match($ended, 'energy=([\d.]+)').Groups[1].Value, [cultureinfo]::InvariantCulture)
    Check ($ended -match 'active=False' -and $endEnergy -lt $startEnergy) 'The empty queue releases work hold and work costs energy'
    Check (Wait-Work 6 { (Player-Item $peer flitch) -eq ($before + 2 * $yieldPerCraft) -and (Player-Item $observer flitch) -eq $otherBefore }) 'Only the worker receives both recipe yields'
}

$tree = New-WorkFixture 'tree_linden_clr1_xs_v4_onetime'
Probe 0 "work-progress|qualify-harvest|$tree" | Out-Null
Probe 0 "work-progress|stand|$tree" | Out-Null
Check ((Probe 0 'work-hold|toggle') -match "active=True target=$tree") 'The shortcut also starts native chopping'
Check ((Probe 0 'work-hold|toggle') -match 'active=False') 'A second shortcut press releases the work input'
Check (Wait-Work 6 { (Probe 0 work-hold) -match 'active=False.*state=FreePlayerState' }) 'The player returns to free movement'
Probe 0 "work-progress|stand|$tree" | Out-Null
Check ((Probe 0 'work-hold|toggle') -match "active=True target=$tree") 'The same job can be resumed'
Probe 0 'work-hold|move' | Out-Null
Check (Wait-Work 6 { (Probe 0 work-hold) -match 'active=False.*state=FreePlayerState' }) 'Movement input cancels the hold'

Probe 0 "work-progress|stand|$tree" | Out-Null
Probe 0 'hold-action|2.4' | Out-Null
Check (Wait-Work 10 { (Probe 0 "work-progress|state|$tree") -match 'missing' -and (Probe 1 "work-progress|state|$tree") -match 'missing' }) 'Ordinary held F still finishes a tree on both copies'

# Keep these fixtures away from the opening church scene trigger on the other side of this yard.
foreach ($peer in 0,1) { Probe $peer 'nudge|5|0' | Out-Null }
foreach ($fixture in @(
    @{ Target = 'sand_pit'; Item = 'sand'; Peer = 0 },
    @{ Target = 'clay_spot'; Item = 'clay'; Peer = 1 }
)) {
    $deposit = New-WorkFixture $fixture.Target
    $peer = $fixture.Peer
    Probe $peer "work-progress|equip|$deposit" | Out-Null
    Probe $peer "work-progress|qualify-harvest|$deposit" | Out-Null
    Check ((Probe $peer "work-progress|stand|$deposit") -match "selected=$deposit control=True") "Player $peer can work at $($fixture.Target)"
    $before = Player-Item $peer $fixture.Item
    Check ((Probe $peer 'work-hold|toggle') -match "active=True target=$deposit") "F2 starts work at $($fixture.Target)"
    Check (Wait-Work 18 {
        (Player-Item $peer $fixture.Item) -ge ($before + 8) -and
            (Probe $peer work-hold) -match "active=True target=$deposit"
    }) "One F2 press keeps working past the first yield at $($fixture.Target)"
    Check ((Probe $peer 'work-hold|toggle') -match 'active=False') "F2 releases the repeating work at $($fixture.Target)"
    Probe $peer 'nudge|5|0' | Out-Null
    Probe (1 - $peer) 'nudge|5|0' | Out-Null
}
