function Wait-Overlap([int]$seconds, [scriptblock]$condition) {
    $deadline = (Get-Date).AddSeconds($seconds)
    do {
        if (& $condition) { return $true }
        Start-Sleep -Milliseconds 200
    } while ((Get-Date) -lt $deadline)
    return $false
}

function Play-OverlapScene([string]$script, [int]$seconds) {
    Check (Wait-Overlap 24 {
        $state = Probe 0 scene-share
        if ($state -match "watching=Reliability1:${script}:.*arriving=False") { return $true }
        if ($state -match "offer from Reliability1 \(${script}\)") { Probe 0 'scene-answer|watch' | Out-Null }
        Probe 1 story-advance | Out-Null
        return $false
    }) "The host starts the native replay of $script"

    Check (Wait-Overlap $seconds {
        if ((Probe 0 scene-share) -match 'watching=hidden' -and
            (Probe 0 sleep-state) -match 'control=True.*flow=True.*teleport=True') { return $true }
        $answer = [regex]::Match((Probe 1 answers), '(?m)^ANSWERS (.+)').Groups[1].Value.Trim()
        if ($answer -match '^(55_|5_intro_graveyard)\w+$') { Probe 1 'answer-click|0' | Out-Null }
        Probe 1 story-advance | Out-Null
        Probe 0 story-advance | Out-Null
        return $false
    }) "The host finishes watching $script and regains control"
}

foreach ($peer in 0,1) {
    Check ((Probe $peer 'story-quests|^55_base_strike_donkey$') -match '=InProgress') "Player $peer loads the checkpoint before the strike"
}
Probe 1 'teleport-wgo|tp_RT_morgue_enter' | Out-Null
Check (Wait-Overlap 16 { (Probe 1 where) -match 'scene=RuinedTemple' -and (Probe 1 sleep-state) -match 'teleport=True' }) 'Guest reaches the morgue entrance'
if ((Probe 1 'story-quests|^55_base_strike_donkey$') -match '=InProgress') {
    Probe 1 'story-trigger|PlayerEnterGDZone|GDZone_Intro_Graveyard_Morgue' | Out-Null
}
Play-OverlapScene 'Event_55_Base_Strike' 90
Play-OverlapScene 'Event_05_Intro-Graveyard' 90

Check (Wait-Overlap 25 {
    (Probe 0 'story-quests|^55_base_strike_donkey') -match '55_base_strike_donkey=Completed, 55_base_strike_donkey_corpses=Completed' -and
    (Probe 1 'story-quests|^55_base_strike_donkey') -match '55_base_strike_donkey=Completed, 55_base_strike_donkey_corpses=Completed'
}) 'Both copies credit the strike and the Donkey departure'
foreach ($peer in 0,1) {
    Check ((Probe $peer 'sleep-state') -match 'control=True.*flow=True.*teleport=True') "Player $peer can move after both scenes"
    Check ((Probe $peer 'story-quests|^84_astrologer_necronomicon_ask$') -match '=InProgress') "Player $peer can continue the Astrologer quest"
}
$pose = 'scene=\S+.*?hidden=\w+ position=\([^)]+\)'
Check (Wait-Overlap 20 {
    $hostPose = [regex]::Match((Probe 0 'story-prop|npc_donkey'), $pose).Value
    $guestPose = [regex]::Match((Probe 1 'story-prop|npc_donkey'), $pose).Value
    $hostPose -and ($hostPose -eq $guestPose)
}) 'Both worlds agree on the Donkey visibility and final position'

$missing = 'Event_GK2Coop_MissingReplayFixture'
$guestLog = Join-Path $paths[1] 'BepInEx/LogOutput.log'
Probe 0 "scene-teleport-fixture|8100|offer|$missing" | Out-Null
Check (Wait-Overlap 10 { (Probe 1 scene-share) -match "offer from TeleportHost \(${missing}\)" }) 'The guest receives the missing-scene fixture'
Probe 1 'scene-answer|watch' | Out-Null
Check (Wait-Overlap 15 {
    (Get-Content -LiteralPath $guestLog -Raw) -match 'Scene share: could not play the scene: The scene script could not load' -and
    (Probe 1 scene-share) -match 'watching=hidden' -and
    (Probe 1 'sleep-state') -match 'control=True.*sleepFade=False sceneFade=False flow=True teleport=True'
}) 'A failed replay startup restores the guest controls and clears the scene fades'
Probe 0 'scene-teleport-fixture|8100|end' | Out-Null
