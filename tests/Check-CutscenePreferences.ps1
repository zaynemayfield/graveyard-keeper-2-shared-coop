function Wait-Preference([int]$seconds, [scriptblock]$condition) {
    $deadline = [DateTime]::UtcNow.AddSeconds($seconds)
    do {
        if (& $condition) { return $true }
        Start-Sleep -Milliseconds 200
    } while ([DateTime]::UtcNow -lt $deadline)
    return $false
}

function Set-Preference([int]$peer, [string]$name, [bool]$on) {
    $before = if ($on) { 'Off' } else { 'On' }
    $after = if ($on) { 'On' } else { 'Off' }
    Probe $peer close-windows | Out-Null
    Probe $peer 'pause-coop|open' | Out-Null
    Probe $peer 'pause-coop|click|Co-op' | Out-Null
    Check (Wait-Preference 6 { (Probe $peer 'pause-coop') -match 'open=True.*Cutscenes' }) "Player $peer can open Co-op and find Cutscenes"
    Probe $peer 'pause-coop|choose|Cutscenes' | Out-Null
    Check (Wait-Preference 6 { (Probe $peer 'pause-coop') -match [regex]::Escape("$name · $before") }) "Player $peer sees $name set to $before"
    Check ((Probe $peer "cutscene-control|inspect|$name · $before") -match 'usable=True fits=True') "Player $peer can use the full $name button"
    Check ((Probe $peer "cutscene-control|activate|$name · $before") -match 'clicked=True') "Player $peer activates the $name button"
    Check (Wait-Preference 6 { (Probe $peer 'pause-coop') -match [regex]::Escape("$name · $after") }) "Player $peer turns $name $after"
    Probe $peer 'pause-coop|choose|Back' | Out-Null
    Probe $peer 'pause-coop|choose|Close' | Out-Null
    Probe $peer close-windows | Out-Null
}

function Read-SceneX([string]$message) {
    [double]::Parse([regex]::Match($message, '\bx=(-?\d+\.\d+)').Groups[1].Value, [Globalization.CultureInfo]::InvariantCulture)
}

function At-SceneX([int]$peer, [double]$x) {
    [Math]::Abs((Read-SceneX (Probe $peer 'scene-teleport-position')) - $x) -lt 0.20
}

function End-TestScene([int]$id) {
    Probe 0 "scene-teleport-fixture|$id|completed" | Out-Null
    Probe 1 'scene-stop-button' | Out-Null
    Check (Wait-Preference 12 {
        (Probe 1 'scene-share') -match 'watching=hidden' -and (Probe 1 'sleep-state') -match 'flow=True.*teleport=True'
    }) 'The guest releases the scene and can play again'
}

Set-Preference 1 'Stay if the timer runs out' $true
$start = Read-SceneX (Probe 1 'scene-teleport-position')
Probe 0 'scene-teleport-fixture|8104|offer' | Out-Null
Check (Wait-Preference 4 { (Probe 1 'scene-share') -match 'Asking' }) 'Leaving the timeout enabled shows an unanswered invitation'
Probe 0 'scene-teleport-fixture|8104|end' | Out-Null
Start-Sleep -Seconds 6
Check ((At-SceneX 1 $start) -and (Probe 1 'scene-share') -match 'watching=hidden') 'An expired invitation leaves the guest in place'
Set-Preference 1 'Stay if the timer runs out' $false

Set-Preference 1 'Never teleport for cutscenes' $true
Probe 0 'scene-teleport-fixture|8105|offer' | Out-Null
Start-Sleep -Seconds 2
Check ((At-SceneX 1 $start) -and (Probe 1 'scene-share') -notmatch 'offer from|watching=TeleportHost') 'Never teleport skips a distant scene without a prompt'
Probe 0 'scene-teleport-fixture|8105|end' | Out-Null
Start-Sleep -Seconds 2
Check (At-SceneX 1 $start) 'Never teleport also blocks following a distant ending'

$anchor = [regex]::Match((Probe 0 'meeting-state'), 'x=([-\d.]+) y=([-\d.]+) z=([-\d.]+)')
Check $anchor.Success 'The nearby scene has a shared world location'
Probe 1 "body-to|$($anchor.Groups[1].Value)|$($anchor.Groups[3].Value)|$($anchor.Groups[2].Value)" | Out-Null
Probe 1 'nudge|-1.5|0' | Out-Null
$near = Read-SceneX (Probe 1 'scene-teleport-position')
Probe 0 'scene-teleport-fixture|8106|offer-here' | Out-Null
Check (Wait-Preference 6 { (Probe 1 'scene-share') -match 'watching=TeleportHost' }) 'A nearby offer can play with Never teleport enabled'
Check (At-SceneX 1 $near) 'The nearby replay does not gather the guest on the speaker'
End-TestScene 8106
Check ([Math]::Abs((Read-SceneX (Probe 1 'scene-teleport-position')) - $near) -lt 0.75 -and
    !(At-SceneX 1 ([double]$anchor.Groups[1].Value))) 'Ending the nearby replay does not teleport the guest to the owner'
Set-Preference 1 'Never teleport for cutscenes' $false

Set-Preference 1 'Regroup after cutscenes' $false
Set-Preference 1 'Ask before cutscene travel' $false
$destination = Read-SceneX (Probe 0 'scene-teleport-fixture|8103|offer|Event_124_Village_Money|')
Check (Wait-Preference 5 { At-SceneX 1 $destination }) 'Automatic joining travels to an active scene without waiting for the prompt'
Check ((Probe 1 'scene-share') -notmatch '\(Asking\)') 'The automatic join did not display a travel question'
End-TestScene 8103
Start-Sleep -Seconds 2
$ownerX = Read-SceneX (Probe 0 'scene-teleport-position')
$guestLog = Join-Path $paths[1] 'BepInEx/LogOutput.log'
$lastReturn = Select-String -LiteralPath $guestLog -SimpleMatch 'Scene share: viewing ended;' | Select-Object -Last 1
Check (!(At-SceneX 1 $ownerX) -and $lastReturn.Line -match 'staying at the scene') 'Turning off regroup skips the teleport to the final position'
Set-Preference 1 'Ask before cutscene travel' $true
Set-Preference 1 'Regroup after cutscenes' $true
Probe 0 'scene-teleport-fixture|8102|offer' | Out-Null
Check (Wait-Preference 4 { (Probe 1 'scene-share') -match 'Asking' }) 'Turning the question back on restores the travel prompt'
Probe 0 'scene-teleport-fixture|8102|completed' | Out-Null
Check (Wait-Preference 10 { At-SceneX 1 $ownerX }) 'The default timeout and regroup settings bring the guest to the completed ending'

Set-Preference 1 'Watch at my own pace' $true
Set-Preference 0 'Never teleport for cutscenes' $true
Check ((Get-Content -Raw (Join-Path $paths[1] 'BepInEx/config/com.fabio.gk2coop.cfg')) -match 'WatchScenesAtOwnPace = true') 'The guest preference is saved to their local config'
Check ((Get-Content -Raw (Join-Path $paths[0] 'BepInEx/config/com.fabio.gk2coop.cfg')) -match 'WatchScenesAtOwnPace = false') 'The guest preference does not change the host setting'
Probe 0 'world-option|LeaderOnly|1' | Out-Null
Check (Wait-Preference 8 { (Probe 1 'party-state') -match 'leaderOnly=True' }) 'The native replay test runs with the host as the story leader'

function Guest-Line {
    [regex]::Match((Probe 1 bubbles), '(?m)^BUBBLE UIDialogBubble text=(.*?) showTime=.*?disappearing=False').Groups[1].Value
}

Check ((Probe 0 'story-quests|^19_base_ceremony_sermon$') -match '=InProgress') 'The private world has the first sermon objective'
Probe 1 'body-to|67.92|-19.0|1.2' | Out-Null
Probe 0 'body-to|-100|-180.9|0.38' | Out-Null
Start-Sleep -Seconds 1
Check ((Probe 0 'prison-interact|church_tribune') -match 'has=True handled=True') 'The host opens the native sermon panel'
Check (Wait-Preference 15 { (Probe 0 'sermon-window|start|prayer_base:1') -match 'started=True' }) 'The host starts the native first sermon'
Check (Wait-Preference 20 { (Probe 1 'scene-share') -match 'offer from .*\(System_Pray\)' }) 'The guest receives the live sermon offer'
Probe 1 'scene-answer|watch' | Out-Null
Check (Wait-Preference 25 { (Probe 1 'scene-share') -match 'watching=.*:System_Pray:' -and (Guest-Line) }) 'The independent replay begins and displays a line of native dialogue'
$firstLine = Guest-Line
Check (Wait-Preference 90 {
    if ((Probe 0 'sermon-window|report') -match 'report closed') { return $true }
    Probe 0 story-advance | Out-Null
    return $false
}) 'The host skips through the native sermon and closes the report'
Start-Sleep -Seconds 16
Check ($firstLine -and (Guest-Line) -eq $firstLine -and (Probe 1 'scene-share') -match 'watching=.*:System_Pray:') 'The guest keeps the same dialogue after the owner ends the scene and the usual grace period passes'
Probe 1 story-advance | Out-Null
Check (Wait-Preference 12 { (Guest-Line) -ne $firstLine }) 'Advancing locally dismisses the line held on the guest screen'
Check (Wait-Preference 110 {
    if ((Probe 1 'scene-share') -notmatch 'watching=.*:System_Pray:') { return $true }
    Probe 1 story-advance | Out-Null
    return $false
}) 'The guest can advance through the remainder of the independent replay'
Check (Wait-Preference 75 {
    $scene = Probe 1 'scene-share'
    if ($scene -match 'offer from') { Probe 1 'scene-answer|decline' | Out-Null }
    if ($scene -match 'replaying, watching=.*:Event_19_Base_Ceremony:') { Probe 1 story-advance | Out-Null }
    Probe 0 story-advance | Out-Null
    (Probe 1 'sleep-state') -match 'control=True.*flow=True.*teleport=True' -and
    (Probe 1 'story-quests|^19_base_ceremony_sermon$') -match '=Completed' -and
    (Probe 0 'story-quests|^19_base_ceremony_sermon$') -match '=Completed'
}) 'The replay releases the guest and both copies share the completed quest'
