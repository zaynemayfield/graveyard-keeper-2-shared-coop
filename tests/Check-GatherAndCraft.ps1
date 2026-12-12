function Wait-Gather([int]$seconds, [scriptblock]$checkState) {
    $deadline = (Get-Date).AddSeconds($seconds)
    do {
        if (& $checkState) { return $true }
        Start-Sleep -Milliseconds 200
    } while ((Get-Date) -lt $deadline)
    return $false
}
function Fixture([string]$definition) {
    $objectId = [regex]::Match((Probe 0 "repair-fixture|$definition"), 'REPAIR ([0-9a-f-]+)').Groups[1].Value
    Check ($objectId -and (Wait-Gather 9 { (Probe 1 "work-progress|state|$objectId") -match "type=$definition\b" })) "Both players load $definition" | Out-Host
    $objectId
}
function Read-Work([int]$peer, [string]$id) {
    (Probe $peer "work-progress|state|$id").Split([char]10)[1]
}
function Player-Count([int]$peer, [string]$itemId) {
    $result = Probe $peer "count|$itemId"
    [int][regex]::Match($result, 'player=(\d+)').Groups[1].Value
}
function Has-Ground([int]$peer, [string]$itemId, [string]$dropId) {
    (Probe $peer "gather-drops|$itemId") -match "DROP $dropId "
}
function Total-Item([string]$itemId) {
    $ground = [int][regex]::Match((Probe 0 "drop-count|$itemId"), '=(\d+)').Groups[1].Value
    $stock = [int][regex]::Match((Probe 0 "count|$itemId"), 'containers=(\d+)').Groups[1].Value
    return (Player-Count 0 $itemId) + (Player-Count 1 $itemId) + $ground + $stock
}
function Stand([int]$peer, [string]$id) {
    Check ((Probe $peer "work-progress|stand|$id") -match "selected=$id control=True") "Player $peer can target the job with the native work controller"
}

for ($peer = 0; $peer -lt 2; $peer++) { Probe $peer close-windows | Out-Null }

# Native inventory pickup with two requests for the same physically shared stack.
$hostSticks = Player-Count 0 'stick'
$guestSticks = Player-Count 1 'stick'
$drop = [regex]::Match((Probe 0 'spawn|stick|4'), 'SPAWN ([0-9a-f-]+)').Groups[1].Value
Check ($drop -and (Wait-Gather 8 { Has-Ground 1 'stick' $drop })) 'The guest sees the same ordinary stack under the same ID'
$at = [DateTime]::UtcNow.AddSeconds(3).Ticks
Probe 0 "at|$at|collect|$drop" | Out-Null
Probe 1 "at|$at|collect|$drop" | Out-Null
Check (Wait-Gather 8 { !(Has-Ground 0 'stick' $drop) -and !(Has-Ground 1 'stick' $drop) }) 'Both copies remove the one contested stack'
$hostGain = (Player-Count 0 'stick') - $hostSticks
$guestGain = (Player-Count 1 'stick') - $guestSticks
Check (($hostGain -eq 4 -and $guestGain -eq 0) -or ($guestGain -eq 4 -and $hostGain -eq 0)) 'Exactly one inventory receives all four contested sticks'

function Verify-PickupNotice([int]$collector, [string]$itemId, [int]$quantity) {
    $observer = 1 - $collector
    $beforePickup = Player-Count $collector $itemId
    $dropId = [regex]::Match((Probe 0 "spawn|$itemId|$quantity"), 'SPAWN ([0-9a-f-]+)').Groups[1].Value
    Check ($dropId -and (Wait-Gather 8 { Has-Ground $collector $itemId $dropId })) "Player $collector can see the $itemId pickup"
    Probe $collector "collect|$dropId" | Out-Null
    Check (Wait-Gather 8 { (Player-Count $collector $itemId) -eq ($beforePickup + $quantity) }) "Player $collector receives $quantity $itemId"
    $notice = Probe $collector "pickup-hud|$itemId"
    $otherScreen = Probe $observer "pickup-hud|$itemId"
    Probe $collector "screenshot|$(Join-Path $evidence "pickup-$collector.png")" | Out-Null
    Check (($notice -match "(?m)^PICKUP $itemId qty=$quantity name=.+ count=\+$quantity visible=True icon=(?!none)\S+" -and
        @([regex]::Matches($notice, '(?m)^PICKUP ')).Count -eq 1 -and $otherScreen -notmatch '(?m)^PICKUP ')) "Only player $collector sees one native pickup notice with a name, icon and quantity"
}
Verify-PickupNotice 0 '1h_stone' 2
Verify-PickupNotice 1 'clay' 3

$tree = Fixture tree_linden_clr1_xs_v4_onetime
for ($peer = 0; $peer -lt 2; $peer++) { Probe $peer "work-progress|equip|$tree" | Out-Null }
$treeSticks = Total-Item 'stick'
Stand 0 $tree
Probe 0 'hold-action|1.15' | Out-Null
Check (Wait-Gather 8 { (Read-Work 1 $tree) -match 'hp=1/3.*HpBarWidgetData' }) 'Normal F input chops once and the guest sees the same partly filled chopping bar'
Probe 0 'nudge|-4|0' | Out-Null
Stand 1 $tree
Probe 1 'hold-action|2.4' | Out-Null
Check (Wait-Gather 10 { (Read-Work 0 $tree) -match 'missing' -and (Read-Work 1 $tree) -match 'missing' }) 'The guest finishes the host tree with F after the host steps away'
Check ((Total-Item 'stick') -gt $treeSticks) 'Completing the tree produces harvest items'

$mine = Fixture common_stones_01
$stonesBefore = Total-Item '1h_stone'
Probe 0 "work-progress|qualify-harvest|$mine" | Out-Null
Stand 1 $mine
Start-Sleep -Seconds 2
for ($hit = 0; $hit -lt 12; $hit++) {
    Probe 1 "work-progress|harvest|$mine" | Out-Null
    if ((Read-Work 0 $mine) -match 'missing') { break }
    Start-Sleep -Milliseconds 300
}
Check (Wait-Gather 8 { (Read-Work 0 $mine) -match 'missing' -and (Read-Work 1 $mine) -match 'missing' }) 'A guest can mine a stone pile through the native tool activity'
Check (Wait-Gather 5 { (Total-Item '1h_stone') -eq ($stonesBefore + 4) }) 'The guest mines four stones through one shared reward'

$mushroom = Fixture mushroom_brown_01
Probe 0 "work-progress|qualify-harvest|$mushroom" | Out-Null
Probe 1 "reliability-near|$mushroom" | Out-Null
Start-Sleep -Seconds 2
for ($hit = 0; $hit -lt 3; $hit++) {
    Probe 1 "work-progress|harvest|$mushroom" | Out-Null
    Start-Sleep -Milliseconds 350
}
Check (Wait-Gather 8 { (Read-Work 0 $mushroom) -match 'missing' -and (Read-Work 1 $mushroom) -match 'missing' }) 'Gathering a mushroom removes the same plant on both PCs'

$horse = Fixture sawhorse
foreach ($peer in 0,1) {
    Probe $peer "work-progress|recipe|$horse|flitch|learn" | Out-Null
    Probe $peer "reliability-near|$horse" | Out-Null
}
Start-Sleep -Seconds 2
Probe 0 "work-progress|qualify|$horse|flitch" | Out-Null
$recipeInfo = Probe 0 "work-progress|recipe|$horse|flitch"
Check ($recipeInfo -match 'auto=False.*output=flitch:[1-9].*supported=True shared=True') 'The sawhorse has a shared manual production recipe'
$recipeYield = [int][regex]::Match($recipeInfo,'output=flitch:(\d+)').Groups[1].Value
$flitchTotal = Total-Item 'flitch'
Check ((Probe 0 "work-progress|stock|$horse|wood|1") -match 'stocked=True') 'The sawhorse is stocked with one log'
$woodTotal = Total-Item 'wood'
Check ((Probe 1 "work-progress|start|$horse|flitch|use-stock") -match 'start=True') 'The guest starts regular sawhorse production'
Check (Wait-Gather 10 {
    (Read-Work 1 $horse) -match 'recipe=flitch ticks=0/[1-9]' -and
    (Read-Work 0 $horse) -match 'recipe=flitch ticks=0/[1-9].*UICraftHintWidgetData'
}) 'The guest and host see the queued recipe icon and empty bars'
Probe 1 "work-progress|swing|$horse" | Out-Null
Check (Wait-Gather 8 { (Read-Work 0 $horse) -match 'recipe=flitch ticks=[1-9]\d*/[1-9].*UICraftHintWidgetData' }) 'The host sees progress from the guest at the sawhorse'
Probe 1 'nudge|-4|0' | Out-Null
for ($hit = 0; $hit -lt 30; $hit++) {
    Probe 0 "work-progress|swing|$horse" | Out-Null
    if ((Read-Work 0 $horse) -match 'recipe=none') { break }
    Start-Sleep -Milliseconds 260
}
Check (Wait-Gather 10 { (Read-Work 0 $horse) -match 'recipe=none' -and (Read-Work 1 $horse) -match 'recipe=none' }) 'The host finishes the guest production job and both progress widgets clear'
Check ((Total-Item 'flitch') -eq ($flitchTotal + $recipeYield)) 'One completed sawhorse job produces exactly the native recipe output'
Check ((Total-Item 'wood') -eq ($woodTotal - 1)) 'The sawhorse consumes exactly one log'

$flitchTotal = Total-Item 'flitch'
Check ((Probe 0 "work-progress|stock|$horse|wood|1") -match 'stocked=True') 'The sawhorse has one log for the reverse handoff'
Probe 0 "reliability-near|$horse" | Out-Null
Probe 1 "reliability-near|$horse" | Out-Null
Start-Sleep -Seconds 2
Check ((Probe 0 "work-progress|start|$horse|flitch|use-stock") -match 'start=True') 'The host starts another sawhorse job'
Probe 0 "work-progress|swing|$horse" | Out-Null
Check (Wait-Gather 8 { (Read-Work 1 $horse) -match 'recipe=flitch ticks=[1-4]/5.*UICraftHintWidgetData' }) 'The guest sees partial sawhorse progress from the host'
for ($hit = 0; $hit -lt 12; $hit++) {
    Probe 1 "work-progress|swing|$horse" | Out-Null
    if ((Read-Work 0 $horse) -match 'recipe=none') { break }
    Start-Sleep -Milliseconds 300
}
Check (Wait-Gather 9 { (Read-Work 0 $horse) -match 'recipe=none' -and (Read-Work 1 $horse) -match 'recipe=none' }) 'The guest finishes the host sawhorse job'
Check ((Total-Item 'flitch') -eq ($flitchTotal + $recipeYield)) 'The reverse handoff also produces exactly one recipe yield'

# Large logs use the overhead-item interaction instead of a bag pickup.
$logDrop = [regex]::Match((Probe 0 'spawn|wood|1'), 'SPAWN ([0-9a-f-]+)').Groups[1].Value
Check ($logDrop -and (Wait-Gather 8 { Has-Ground 1 'wood' $logDrop })) 'Both players see the same large log'
foreach ($peer in 0,1) { Probe $peer "gather-near|$logDrop" | Out-Null }
Start-Sleep -Seconds 2
$at = [DateTime]::UtcNow.AddSeconds(3).Ticks
Probe 0 "at|$at|gather-big|$logDrop" | Out-Null
Probe 1 "at|$at|gather-big|$logDrop" | Out-Null
Start-Sleep -Seconds 4
$holders = @(0,1 | Where-Object { (Probe $_ gather-held) -match 'HELD True item=wood\b' })
Check ($holders.Count -eq 1 -and !(Has-Ground 0 'wood' $logDrop) -and !(Has-Ground 1 'wood' $logDrop)) 'A contested log ends up with one carrier and leaves both ground views'

$holder = $holders[0]
$otherPlayer = 1 - $holder
Check (Wait-Gather 8 { (Probe $otherPlayer gather-held) -match 'HELD False item= remote=1' }) 'The other player sees the log in the carrier animation'
Probe $holder gather-set-down | Out-Null
Check (Wait-Gather 8 { (Has-Ground 0 'wood' $logDrop) -and (Has-Ground 1 'wood' $logDrop) }) 'Setting the log down restores the same log on both screens'
Probe $otherPlayer "gather-near|$logDrop" | Out-Null
Start-Sleep -Seconds 2
Probe $otherPlayer "gather-big|$logDrop" | Out-Null
Check (Wait-Gather 8 { (Probe $otherPlayer gather-held) -match 'HELD True item=wood' }) 'The other player can take the same log after it is set down'
