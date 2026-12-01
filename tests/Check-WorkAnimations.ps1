if ($PlayerCount -ne 2 -or $Headless) { throw 'Work animation checks use two rendered private peers.' }
. "$PSScriptRoot/GameplayProbe/AnimationEvidence.ps1"

function Wait-AnimationFixture([int]$seconds, [scriptblock]$condition) {
    $deadline = [DateTime]::UtcNow.AddSeconds($seconds)
    do {
        if (& $condition) { return $true }
        Start-Sleep -Milliseconds 250
    } while ([DateTime]::UtcNow -lt $deadline)
    return $false
}

function Read-WorkFrame([int]$peer, [string]$id) {
    (Probe $peer "work-progress|state|$id").Split([char]10)[1]
}

function Read-Position {
    $point = [regex]::Match((Probe 0 where), 'WHERE (-?[\d.]+) (-?[\d.]+)')
    if (!$point.Success) { throw 'Host position unavailable' }
    return [double]$point.Groups[1].Value, [double]$point.Groups[2].Value
}

function Observe-Work([int]$actor, [string]$title, [string]$definition, [string]$state, [string]$clip) {
    $viewer = 1 - $actor
    $role = if ($actor -eq 0) { 'Host to guest' } else { 'Guest to host' }
    $xOffset = switch ($title) { 'chopping' { 1 } 'mining' { 4 } 'gathering' { 6 } 'crafting' { 2 } }
    $x,$z = Read-Position
    $dx = $anchorX + $xOffset - $x
    $zOffset = if ($actor -eq 1 -and $definition -eq 'sawhorse') { 3 } else { -3 * $actor }
    $dz = $anchorZ + $zOffset - $z
    Probe 0 "nudge|$dx|$dz" | Out-Null
    $id = [regex]::Match((Probe 0 "repair-fixture|$definition"), 'REPAIR ([0-9a-f-]+)').Groups[1].Value
    Check ($id -and (Wait-AnimationFixture 10 { (Read-WorkFrame 1 $id) -match "type=$definition\b" })) "$role $title fixture is visible on both peers"
    Probe $actor "work-progress|equip|$id" | Out-Null

    if ($definition -eq 'sawhorse') {
        foreach ($peer in 0,1) { Probe $peer "work-progress|recipe|$id|flitch|learn" | Out-Null }
        Probe $actor "work-progress|qualify|$id|flitch" | Out-Null
        Probe 0 "work-progress|stock|$id|wood|1" | Out-Null
        Probe $actor "reliability-near|$id" | Out-Null
        Start-Sleep -Seconds 2
        Check ((Probe $actor "work-progress|start|$id|flitch|use-stock") -match 'start=True') "$role starts a native sawhorse recipe"
        Check (Wait-AnimationFixture 8 { (Read-WorkFrame $viewer $id) -match 'recipe=flitch' -and
            (Read-WorkFrame $actor $id) -match 'recipe=flitch' }) "$role both peers see the queued recipe before work starts"
    } else {
        Probe $actor "work-progress|qualify-harvest|$id" | Out-Null
    }

    Probe $viewer "reliability-near|$id" | Out-Null
    Probe $viewer 'nudge|-1.5|0' | Out-Null
    $stand = Probe $actor "work-progress|stand|$id"
    Check ($stand -match 'control=True') "$role $title is at the native work spot with controls enabled"
    $oldWork = Read-WorkFrame $viewer $id
    $trace = Start-AnimationEvidence $actor $viewer "$actor-$title" $clip
    Probe $actor 'hold-action|2.7' | Out-Null
    $trace = Read-AnimationEvidence $trace
    $local = $trace.ActorRows
    $remote = $trace.ViewerRows
    Check (@($local | Where-Object { $_.view -eq $state -and $_.clip -match $clip }).Count -gt 0) "$role $title plays its native clip on the actor"
    $actorClips = @($local | Where-Object { $_.view -eq $state -and $_.clip -match $clip } | ForEach-Object clip)
    $visible = @($remote | Where-Object { $_.view -eq $state -and $_.clip -in $actorClips })
    Check ($visible.Count -gt 0) "$role $title plays the same work clip on the observer"
    Check (@($visible | Where-Object record -match '^(Tool|Work)').Count -eq 0) "$role $title only changes the rendered work pose"
    Check ($remote[-1].view -eq 'Idle' -and $remote[-1].clip -match 'static_') "$role $title returns to idle on the observer"
    Check (Wait-AnimationFixture 6 { (Read-WorkFrame $viewer $id) -ne $oldWork }) "$role $title still updates shared work progress"
}

foreach ($peer in 0,1) { Probe $peer close-windows | Out-Null }
$anchorX,$anchorZ = Read-Position
foreach ($actor in 0,1) {
    Observe-Work $actor 'chopping' 'tree_linden_clr1_xs_v4_onetime' 'ToolAxe' 'tool_axe_'
    Observe-Work $actor 'mining' 'common_stones_01' 'ToolPickaxe' 'tool_pickaxe_'
    Observe-Work $actor 'gathering' 'mushroom_brown_01' 'WorkHands' 'tool_hands_'
    Observe-Work $actor 'crafting' 'sawhorse' 'WorkHands' 'tool_hands_'
}
