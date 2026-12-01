function Wait-ForestGate([int]$seconds, [scriptblock]$condition) {
    $until = (Get-Date).AddSeconds($seconds)
    do {
        if (& $condition) { return $true }
        Start-Sleep -Milliseconds 250
    } while ((Get-Date) -lt $until)
    return $false
}

function ForestQuest([int]$peer, [string]$quest, [string]$state) {
    (Probe $peer "story-quests|^$([regex]::Escape($quest))$") -match "=$state\s*$"
}

# Set up the foreman prerequisite without replaying the port quest. The guest
# crosses the actual collider while the host is still across town.
Probe 0 'quest-start|31_forest_guards_pass' | Out-Null
Check (Wait-ForestGate 10 {
    ForestQuest 1 '31_forest_guards_pass' InProgress
}) 'Both players have the forest entrance objective'

Probe 1 'body-to|46.48|-18.15|1.20' | Out-Null
Start-Sleep -Milliseconds 550
Probe 1 'stick|1|0|0.65' | Out-Null
Check (Wait-ForestGate 12 {
    (ForestQuest 1 '31_forest_guards_pass' Completed) -and
    (Probe 0 scene-share) -match 'offer from .*\(Event_31_Forest_Guards\)'
}) 'The guest starts the forest scene by crossing the native gate trigger'
Check ((Probe 0 sleep-state) -match 'control=True.*flow=True.*teleport=True') 'The remote avatar cannot lock the distant host'
Check ((Probe 0 'scene-answer|watch') -match 'answered watch') 'The host accepts the guest scene'
Check (Wait-ForestGate 15 {
    (Probe 0 scene-share) -match 'replaying.*watching=.*:Event_31_Forest_Guards:31_forest_guards_entrance_1'
}) 'The host arrives and watches the entrance scene'

Check (Wait-ForestGate 85 {
    if ((Probe 0 sleep-state) -match 'control=True.*flow=True.*teleport=True' -and
        (Probe 1 sleep-state) -match 'control=True.*flow=True.*teleport=True' -and
        (Probe 0 scene-share) -match 'watching=hidden' -and
        (Probe 1 scene-share) -match 'watching=hidden') { return $true }
    Probe 1 story-advance | Out-Null
    Probe 0 story-advance | Out-Null
    return $false
}) 'Both players regain control after the entrance and regrouping'

foreach ($peer in 0,1) {
    Check ((ForestQuest $peer '37_village_forest_pass' InProgress) -and
        (ForestQuest $peer '53_forest_pass_return' InProgress)) "Player $peer gets both forest pass objectives"
    $logPath = Join-Path $paths[$peer] 'BepInEx\LogOutput.log'
    Check (!(Select-String -LiteralPath $logPath 'Scene share: offered Event_31_Forest_Guards:31_forest_guards_block_1' -Quiet)) "Player $peer does not offer an extra blocker during the replay"
}

Probe 0 'body-to|-95.04|-103.9|0' | Out-Null
Probe 1 'body-to|46.48|-18.15|1.20' | Out-Null
Start-Sleep -Milliseconds 750
Probe 1 'stick|1|0|0.65' | Out-Null
Check (Wait-ForestGate 12 {
    (Probe 0 scene-share) -match 'offer from .*\(Event_31_Forest_Guards\)' -and
    (Select-String -LiteralPath (Join-Path $paths[1] 'BepInEx\LogOutput.log') 'Scene share: offered Event_31_Forest_Guards:31_forest_guards_block_1' -Quiet)
}) 'A deliberate second crossing without a pass still starts the native blocker'
Check ((Probe 0 'scene-answer|decline') -match 'answered decline') 'The host can decline the legitimate blocker scene'
Check (Wait-ForestGate 30 {
    if ((Probe 1 sleep-state) -match 'control=True.*flow=True.*teleport=True' -and
        (Probe 0 sleep-state) -match 'control=True.*flow=True.*teleport=True') { return $true }
    Probe 1 story-advance | Out-Null
    return $false
}) 'The guard blocks entry without holding the other player in a scene'
