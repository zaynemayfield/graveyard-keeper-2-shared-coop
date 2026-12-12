. "$PSScriptRoot/GameplayProbe/AnimationEvidence.ps1"

function Hair-View([int]$peer, [string]$owner) {
    ((Probe $peer hair-state) -split '\r?\n' | Where-Object { $_ -match "^HAIR owner=$owner " }) -join ''
}

function Check-Hair([int]$actor, [int]$viewer) {
    $owner = Animation-Owner $actor
    $before = Hair-View $actor $owner
    $log = Join-Path $paths[$actor] 'BepInEx/LogOutput.log'
    $marker = '^\[Info\s+:Graveyard Keeper 2 Shared Co-op\] Appearance sync: the local player chose a new look\.'
    $previousApplies = @(Select-String -Path $log -Pattern $marker).Count
    Probe $actor 'hair-edit|style|cancel' | Out-Null
    Check ((Hair-View $actor $owner) -eq $before) "Player $actor cancels a native preview without changing their look"
    foreach ($edit in 'color','style') {
        Probe $actor "hair-edit|$edit" | Out-Null
        $applied = Hair-View $actor $owner
        $field = if ($edit -eq 'color') { 'palette' } else { 'rig' }
        Check ($applied -and [regex]::Match($applied, "$field=\S+").Value -ne
            [regex]::Match($before, "$field=\S+").Value) "Player $actor changes their visible hair $edit"
        Check (Wait-AnimationEvidence 20 { (Hair-View $viewer $owner) -eq $applied }) "Player $viewer sees player $actor's hair $edit and palette"
        if ($PlayerCount -eq 3) {
            Check (Wait-AnimationEvidence 15 { (Hair-View 0 $owner) -eq $applied }) "The host sees the same guest hair $edit"
        }
        $first = Join-Path $evidence "hair-$actor-$edit-actor.png"
        $second = Join-Path $evidence "hair-$actor-$edit-viewer.png"
        Probe $actor "screenshot|$first" | Out-Null
        Probe $viewer "screenshot|$second" | Out-Null
        Check (Wait-AnimationEvidence 8 { (Test-Path $first) -and (Test-Path $second) }) "Both views of player $actor's hair $edit were captured"
        Join-AnimationViews $first $second (Join-Path $evidence "hair-$actor-$edit-pair.png") -CloseUp
        $before = $applied
    }
    Check (Wait-AnimationEvidence 6 { @(Select-String -Path $log -Pattern $marker).Count -ge $previousApplies + 2 }) 'Both Apply presses reached the native callback log'
    Check (@(Select-String -Path $log -Pattern $marker).Count -eq $previousApplies + 2) 'Each Apply press runs once after the canceled preview'
}

function Observe-Action([int]$actor, [int]$viewer, [string]$label, [string]$capture, [string]$start,
    [string]$stop, [scriptblock]$active, [scriptblock]$cleared) {
    $trace = Start-AnimationEvidence $actor $viewer "$actor-$label" $capture
    Probe $actor $start | Out-Host
    if ($stop) {
        Start-Sleep -Milliseconds 2100
        Probe $actor $stop | Out-Host
    }
    $trace = Read-AnimationEvidence $trace
    Check (@($trace.ActorRows | Where-Object $active).Count -gt 0) "Player $actor renders $label" | Out-Host
    Check (@($trace.ViewerRows | Where-Object $active).Count -gt 0) "Player $viewer renders the same $label" | Out-Host
    Check ($trace.ActorRows.Count -gt 0 -and $trace.ViewerRows.Count -gt 0 -and
        @($trace.ActorRows[-1] | Where-Object $cleared).Count -eq 1 -and
        @($trace.ViewerRows[-1] | Where-Object $cleared).Count -eq 1) "$label clears on both screens" | Out-Host
    return $trace
}

function Check-Walk([int]$actor, [int]$viewer) {
    $walk = Observe-Action $actor $viewer 'walking' '^Walk .*walk' 'animation-fixture|walk' '' { $_.view -eq 'Walk' } { $_.view -eq 'Idle' }
    Check ($walk.ActorRows[0].x -ne $walk.ActorRows[-1].x -and
        [Math]::Abs([double]$walk.ActorRows[-1].x - [double]$walk.ViewerRows[-1].x) -lt 0.1) 'Walking moves the actor and both screens converge on the same position'
}

function New-CarryDrop([string]$item) {
    [regex]::Match((Probe 0 "spawn|$item|1|0.75"), 'SPAWN ([0-9a-f-]+)').Groups[1].Value
}

function Check-Carry([int]$actor, [int]$viewer, [string]$item, [int]$count) {
    $icon = [regex]::Match((Probe $actor "animation-fixture|carry-icon|$item"), 'CARRY ICON (\S+)').Groups[1].Value
    Check ([bool]$icon) "$item has an authored carry icon"
    Probe $actor "animation-fixture|carry-limit|$count" | Out-Null
    $ids = @()
    for ($index = 0; $index -lt $count; $index++) {
        $id = New-CarryDrop $item
        Check ($id -and (Wait-AnimationEvidence 15 { (Probe $actor "gather-drops|$item") -match "DROP $id " })) "The actor sees the shared $item drop"
        Probe $actor "gather-near|$id" | Out-Null
        Probe $viewer "gather-near|$id" | Out-Null
        Probe $viewer 'nudge|-1.5|0' | Out-Null
        Probe $actor "gather-big|$id" | Out-Null
        Check (Wait-AnimationEvidence 15 {
            (Probe $actor gather-held) -match "HELD True item=$item\b" -and
            (Probe 0 "gather-drops|$item") -notmatch "DROP $id " -and
            (Probe $viewer "gather-drops|$item") -notmatch "DROP $id "
        }) "One carrier takes shared drop $id on both copies"
        $ids += $id
    }
    $icons = (@($icon) * $count) -join '+'
    $capture = 'True ' + [regex]::Escape($icons) + '$'
    $trace = Start-AnimationEvidence $actor $viewer "$actor-carry-$item-$count" $capture
    Start-Sleep -Seconds 2
    for ($index = 0; $index -lt $count; $index++) { Probe $actor gather-set-down | Out-Null }
    $trace = Read-AnimationEvidence $trace
    foreach ($rows in $trace.ActorRows,$trace.ViewerRows) {
        Check (@($rows | Where-Object { $_.overhead -eq 'True' -and $_.carried -eq $icons }).Count -gt 0) "$item uses the carry layer and shows all $count items"
        Check ($rows[-1].overhead -eq 'False') "$item clears the overhead pose after dropping"
    }
    foreach ($id in $ids) {
        Check (Wait-AnimationEvidence 15 {
            (Probe 0 "gather-drops|$item") -match "DROP $id " -and (Probe $viewer "gather-drops|$item") -match "DROP $id "
        }) "Setting down $item restores the same drop ID for both players"
    }
}

function Observe-Garden([int]$actor, [int]$viewer) {
    Probe 0 'party-talent-value|talent_green|10' | Out-Null
    $bed = [regex]::Match((Probe 0 'repair-fixture|garden_empty'), 'REPAIR ([0-9a-f-]+)').Groups[1].Value
    Check ($bed -and (Wait-AnimationEvidence 15 { (Probe $actor "work-progress|state|$bed") -match 'type=garden_empty' })) 'Both peers load the empty plot'
    foreach ($peer in $actor,$viewer) { Probe $peer "reliability-near|$bed" | Out-Null }
    $null = Observe-Action $actor $viewer 'planting' 'planting' "garden|use|$bed|beet_seed|supply" '' { $_.clip -match 'planting' } { $_.clip -notmatch 'planting' }
    Check (Wait-AnimationEvidence 15 {
        (Probe 0 "garden|state|$bed") -match 'beet' -and (Probe $viewer "garden|state|$bed") -match 'beet'
    }) 'The game state on both copies has the planted beet'
}

function Observe-Fishing([int]$actor, [int]$viewer, [switch]$ChangeRoom) {
    $spot = [regex]::Match((Probe 0 'reliability-objects|fishing_place_forest'), 'OBJ ([0-9a-f-]+) fishing_place_forest ').Groups[1].Value
    Check ([bool]$spot) 'The original forest fishing spot was found'
    foreach ($peer in $actor,$viewer) { Probe $peer "world-fish|position|$spot" | Out-Null }
    Start-Sleep -Seconds 2
    $null = Observe-Action $actor $viewer 'fishing' 'fishing.*True' "animation-fixture|fishing-start|$spot" 'animation-fixture|fishing-end' { $_.clip -match 'fishing' -and $_.line -eq 'True' } { $_.line -eq 'False' -and $_.clip -notmatch 'fishing' }
    if (!$ChangeRoom) { return }

    $scene = [regex]::Match((Probe $actor where), 'scene=([^\r\n]+)').Groups[1].Value
    $trace = Start-AnimationEvidence $actor $viewer 'fishing-room-change' 'fishing.*True' 15
    Probe $actor "animation-fixture|fishing-start|$spot" | Out-Null
    Check (Wait-AnimationEvidence 6 { Test-Path $trace.ViewerImage }) 'The observer sees the active cast before the room transition'
    Probe $actor 'teleport-wgo|scene:Prison' | Out-Null
    Check (Wait-AnimationEvidence 30 {
        (Probe $actor where) -match 'scene=Prison' -and (Probe $viewer remote-drawn) -match "body=0/\d+\[client=$($trace.Owner)\]"
    }) 'The observer hides the fisher when the actor enters another room'
    $trace = Read-AnimationEvidence $trace
    Check ($trace.ActorRows[-1].line -eq 'False' -and $trace.ActorRows[-1].clip -notmatch 'fishing' -and
        (Probe $actor 'animation-fixture|fishing-state') -match 'activity=False line=False window=False input=True') 'The actor clears their cast, fishing window, and input lock after travel'
    Check ($trace.ViewerRows[-1].line -eq 'False' -and $trace.ViewerRows[-1].clip -notmatch 'fishing') 'The room change clears the old remote pose and fishing line'
    Probe $actor "teleport-wgo|scene:$scene" | Out-Null
    Check (Wait-AnimationEvidence 30 {
        (Probe $actor where) -match "scene=$([regex]::Escape($scene))" -and
        (Probe $viewer remote-drawn) -match "body=[1-9]\d*/\d+\[client=$($trace.Owner)\]"
    }) 'The observer draws the actor again after they return to the original room'
    Check ((Probe $actor 'animation-fixture|fishing-state') -match 'window=False input=True pose=(?!Fishing)') 'Returning does not bring back the previous fishing pose or input lock'
    Probe $actor "world-fish|position|$spot" | Out-Null
    Probe $actor "animation-fixture|fishing-start|$spot" | Out-Null
    Check (Wait-AnimationEvidence 8 { (Probe $actor 'animation-fixture|fishing-state') -match 'line=True.*input=False' }) 'The actor can cast again after travel'
    Probe $actor 'animation-fixture|fishing-end' | Out-Null
}

function Check-RejoinDuringCarry([int]$actor, [int]$viewer) {
    $id = New-CarryDrop 'wood'
    $owner = Animation-Owner $actor
    $look = Hair-View $actor $owner
    Check ($id -and (Wait-AnimationEvidence 15 { (Probe $actor 'gather-drops|wood') -match "DROP $id " })) 'The delayed test has one shared log'
    Probe $actor "gather-near|$id" | Out-Null
    Probe $actor "gather-big|$id" | Out-Null
    Check (Wait-AnimationEvidence 15 { (Probe $actor gather-held) -match 'HELD True item=wood' }) 'The acting guest carries the log while the observer leaves'
    Probe $viewer go-to-menu | Out-Null
    Check (Wait-AnimationEvidence 60 { (Probe $viewer menu-status) -match 'gameState=MainMenu' }) 'The observer returns to the main menu while the other guest keeps carrying'
    Probe $viewer "menu-bootstrap|127.0.0.1|$joinPort|Reliability$viewer" | Out-Null
    Check (Wait-AnimationEvidence 180 {
        (Probe $viewer menu-status) -match 'gameState=InGame' -and
        (Probe $viewer party-state) -match 'welcomed=True' -and (Probe $viewer tx-state) -match 'settled=True'
    }) 'The observer rejoins through the same network delay'
    Check ((Probe $actor gather-held) -match 'HELD True item=wood') 'The other guest still carries the original log'
    Check (Wait-AnimationEvidence 20 { (Probe $viewer gather-held) -match 'remote=1' }) 'The returning guest sees the already active carry pose'
    Check ($look -and (Wait-AnimationEvidence 20 { (Hair-View $viewer $owner) -eq $look })) 'The returning guest receives the updated hairstyle and color'
    $at = [regex]::Match((Probe $viewer body-players), "BODY id=$owner pos=\(([-\d.]+), ([-\d.]+), ([-\d.]+)\)")
    if ($at.Success) {
        $nearbyX = [double]$at.Groups[1].Value - 1.5
        Probe $viewer "body-to|$nearbyX|$($at.Groups[3].Value)|$($at.Groups[2].Value)" | Out-Null
    }
    $icon = [regex]::Match((Probe $actor 'animation-fixture|carry-icon|wood'), 'CARRY ICON (\S+)').Groups[1].Value
    $trace = Start-AnimationEvidence $actor $viewer 'rejoin-carry' ('True ' + [regex]::Escape($icon) + '$')
    Start-Sleep -Seconds 3
    Probe $actor gather-set-down | Out-Null
    $trace = Read-AnimationEvidence $trace
    $visibleCarriers = @(Import-Csv $trace.ViewerCsv | Where-Object { $_.overhead -eq 'True' -and $_.carried -eq $icon } |
        Select-Object -ExpandProperty owner -Unique)
    Check ($visibleCarriers.Count -eq 1 -and $visibleCarriers[0] -eq $owner) 'Only the original carrier displays the log after the rejoin'
    Check ($trace.ViewerRows[-1].overhead -eq 'False' -and (Wait-AnimationEvidence 15 { (Probe $viewer 'gather-drops|wood') -match "DROP $id " })) 'The rejoined view clears the pose and shows the original shared log on the ground'
}

function Check-WorkHandoff([int]$actor, [int]$viewer) {
    Probe 0 'nudge|0|3' | Out-Null
    $bench = [regex]::Match((Probe 0 'repair-fixture|sawhorse'), 'REPAIR ([0-9a-f-]+)').Groups[1].Value
    Check ($bench -and (Wait-AnimationEvidence 15 { (Probe $viewer "work-progress|state|$bench") -match 'type=sawhorse' })) 'Both guests load the same sawhorse'
    foreach ($peer in $actor,$viewer) {
        Probe $peer "work-progress|recipe|$bench|flitch|learn" | Out-Null
        Probe $peer "work-progress|qualify|$bench|flitch" | Out-Null
        Probe $peer "work-progress|equip|$bench" | Out-Null
        Probe $peer "reliability-near|$bench" | Out-Null
    }
    Check ((Probe 0 "work-progress|stock|$bench|wood|1") -match 'stocked=True') 'The host stocks the sawhorse with one log'
    Check (Wait-AnimationEvidence 15 {
        (Probe $actor "work-progress|start|$bench|flitch|use-stock") -match 'start=True'
    }) 'The guest receives the stock and starts the native crafting recipe'
    Check (Wait-AnimationEvidence 15 {
        (Probe $actor "work-progress|state|$bench") -match 'recipe=flitch ticks=0/5' -and
        (Probe $viewer "work-progress|state|$bench") -match 'recipe=flitch ticks=0/5.*UICraftHintWidgetData'
    }) 'Both guests see the queued recipe and bars while delayed'
    Check (Wait-AnimationEvidence 8 {
        (Probe $actor "work-progress|stand|$bench") -match "selected=$bench control=True"
    }) 'The acting guest can target the native sawhorse work spot'
    Probe $viewer 'nudge|-1.25|0' | Out-Null
    $trace = Start-AnimationEvidence $actor $viewer 'guest-crafting-handoff' 'tool_hands_'
    Probe $actor 'hold-action|0.85' | Out-Null
    $trace = Read-AnimationEvidence $trace
    Check ($trace.ViewerRows[-1].view -eq 'Idle') 'The other guest sees the acting guest leave the craft pose'
    Check (Wait-AnimationEvidence 12 { (Probe $viewer "work-progress|state|$bench") -match 'recipe=flitch ticks=[1-4]/5.*UICraftHintWidgetData' }) 'The other guest sees the partly completed recipe and its native widget'
    Probe $actor 'nudge|-3.5|0' | Out-Null
    Probe $viewer "work-progress|stand|$bench" | Out-Null
    for ($hit = 0; $hit -lt 14; $hit++) {
        if ((Probe 0 "work-progress|state|$bench") -match 'recipe=none') { break }
        Probe $viewer "work-progress|swing|$bench" | Out-Null
        Start-Sleep -Milliseconds 260
    }
    Check (Wait-AnimationEvidence 15 {
        (Probe 0 "work-progress|state|$bench") -match 'recipe=none' -and
        (Probe $actor "work-progress|state|$bench") -match 'recipe=none' -and
        (Probe $viewer "work-progress|state|$bench") -match 'recipe=none'
    }) 'The observing guest finishes the existing craft for all three players'
}

function Check-ChangedTool([int]$actor, [int]$viewer) {
    $tree = [regex]::Match((Probe 0 'repair-fixture|tree_linden_clr1_xs_v4_onetime'), 'REPAIR ([0-9a-f-]+)').Groups[1].Value
    Check ($tree -and (Wait-AnimationEvidence 15 { (Probe $actor "work-progress|state|$tree") -match 'type=tree_linden' })) 'The actor has a native tree to test the tool change'
    Probe $actor "work-progress|equip|$tree" | Out-Null
    Probe $actor "work-progress|qualify-harvest|$tree" | Out-Null
    Probe $viewer "reliability-near|$tree" | Out-Null
    Probe $viewer 'nudge|-1.25|0' | Out-Null
    Probe $actor "work-progress|stand|$tree" | Out-Null
    $trace = Start-AnimationEvidence $actor $viewer 'tool-removed' 'tool_axe_'
    Probe $actor 'hold-action|4.0' | Out-Null
    Check (Wait-AnimationEvidence 3 { Test-Path $trace.ActorImage }) 'The native axe swing starts before the tool is removed'
    Check ((Probe $actor 'animation-fixture|remove-tool|Axe') -match 'TOOL REMOVED ') 'The actor changes their actual equipped tool'
    $trace = Read-AnimationEvidence $trace
    Check ($trace.ActorRows[-1].view -eq 'Idle' -and $trace.ViewerRows[-1].view -eq 'Idle') 'Changing the tool clears the old axe pose on both screens'
}

for ($peer = 0; $peer -lt $PlayerCount; $peer++) { Probe $peer close-windows | Out-Null }
Probe 0 'time|0.45' | Out-Null
Probe 1 'nudge|-1.25|0' | Out-Null
if ($PlayerCount -eq 3) {
    Check-Hair 1 2
    Check-Walk 1 2
    Check-WorkHandoff 1 2
    Check-RejoinDuringCarry 1 2
    Observe-Fishing 1 2
    Observe-Garden 1 2
} else {
    Probe 0 'world-option|SprintSpeed|180' | Out-Null
    foreach ($actor in 0,1) {
        $viewer = 1 - $actor
        Check-Hair $actor $viewer
        Check-Walk $actor $viewer
        Check (Wait-AnimationEvidence 12 { (Probe $actor 'world-option|SprintSpeed') -match 'SprintSpeed=180' }) "Player $actor uses the host's sprint speed"
        $speed = [regex]::Match((Probe $actor 'inventory-rules|sprint|true'), 'before=([\d.]+) during=([\d.]+) after=([\d.]+)')
        Check ($speed.Success -and [double]$speed.Groups[2].Value -gt [double]$speed.Groups[1].Value -and
            $speed.Groups[1].Value -eq $speed.Groups[3].Value) 'Shift scales the native movement multiplier and releasing it restores walking speed'
        $sprint = Observe-Action $actor $viewer 'sprinting' '^Walk .*walk' 'animation-fixture|sprint|-1' '' { $_.view -eq 'Walk' } { $_.view -eq 'Idle' }
        Check (@($sprint.ViewerRows | Where-Object { $_.view -eq 'Walk' -and [double]$_.pace -gt 1.6 }).Count -gt 0) "Player $viewer sees player $actor's faster gait"
        $ladder = Observe-Action $actor $viewer 'climbing' 'climb' 'animation-fixture|ladder|start' 'animation-fixture|ladder|stop' { $_.clip -match 'climb' } { $_.clip -notmatch 'climb' }
        Check (@($ladder.ViewerRows | Where-Object clip -Match 'climb' | Select-Object -ExpandProperty phase -Unique).Count -gt 1) 'The observer sees the climbing clip advance'
    }
    Check-Carry 0 1 'body_corpse' 1
    Check-Carry 1 0 'wood' 2
    Check-ChangedTool 1 0
    Observe-Garden 0 1
    Observe-Fishing 1 0 -ChangeRoom
}
for ($peer = 1; $peer -lt $PlayerCount; $peer++) {
    $log = Join-Path $paths[$peer] 'BepInEx/LogOutput.log'
    Check (!(Select-String -Path $log -Pattern 'GameSave\.GetClient.*CharMoveCommand\.Execute' -Quiet)) "Player $peer attaches its player records without an early movement exception"
}
