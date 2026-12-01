# Exercise the native Doctor scenes in the disposable post-boat checkpoint.
# Seed the encounter and fire the two craft-completion triggers because the checkpoint
# omits the Fairy prerequisites and the mastery needed to work the basement obstruction.
function Wait-Story([int]$seconds, [scriptblock]$condition) {
    $until = (Get-Date).AddSeconds($seconds)
    do {
        if (& $condition) { return $true }
        Start-Sleep -Milliseconds 250
    } while ((Get-Date) -lt $until)
    return $false
}

function Quest-Is([int]$peer, [string]$quest, [string]$status) {
    (Probe $peer "story-quests|^$([regex]::Escape($quest))$") -match "=$status\s*$"
}

function Pick-StoryAnswer([int]$peer, [string]$answer) {
    $raw = [regex]::Match((Probe $peer answers), '(?m)^ANSWERS (.+)').Groups[1].Value.Trim()
    $index = [Array]::IndexOf(($raw -split ' ; '), $answer)
    if ($index -lt 0) { return $false }
    Probe $peer "answer-pick|$index" | Out-Null
    return $true
}

function Finish-DoctorScene([int]$owner, [string]$quest, [string]$state, [string[]]$choices, [int]$timeout = 155) {
    $viewer = 1 - $owner
    Check (Wait-Story $timeout {
        if ((Quest-Is $owner $quest $state) -and (Quest-Is $viewer $quest $state) -and
            (Probe $owner sleep-state) -match 'flow=True teleport=True' -and
            (Probe $viewer sleep-state) -match 'flow=True teleport=True') {return $true}
        foreach ($choice in $choices) {
            if (Pick-StoryAnswer $owner $choice) { break }
        }
        Probe $owner story-advance | Out-Null
        Probe $viewer story-advance | Out-Null
        return $false
    }) "$quest = $state for both players and the scene releases scripted control"
}

function Watch-DoctorScene([int]$owner, [string]$script) {
    $viewer = 1 - $owner
    Check (Wait-Story 18 { (Probe $viewer scene-share) -match "offer from .*[(]$script[)]" }) "Player $owner shares $script"
    Check ((Probe $viewer 'scene-answer|watch') -match 'answered watch') "Player $viewer accepts $script"
}

function Get-DoctorActor([int]$peer) {
    (Probe $peer 'reliability-objects|npc_plague_doctor') -split '\r?\n' |
        Where-Object { $_ -match '^OBJ \S+ npc_plague_doctor ' }
}

function Check-SharedDoctor {
    $hostActors = @(Get-DoctorActor 0)
    $guestActors = @(Get-DoctorActor 1)
    $hostActors
    $guestActors
    Check ($hostActors.Count -eq 1 -and $guestActors.Count -eq 1 -and
        ($hostActors[0] -split ' ')[1] -eq ($guestActors[0] -split ' ')[1]) 'Both copies have one Doctor with the same ID'
}

Probe 0 'quest-start|18_base_doctor_encounter'
Check (Wait-Story 8 { (Quest-Is 0 '18_base_doctor_encounter' InProgress) -and (Quest-Is 1 '18_base_doctor_encounter' InProgress) }) 'Disposable checkpoint begins at the Doctor encounter'
Probe 1 'teleport-wgo|tp_RT_home_basement_exit'
Watch-DoctorScene 1 Event_18_Doctor_Encounter
Finish-DoctorScene 1 '18_base_doctor_talk' Completed
Check-SharedDoctor
Probe 0 'finish|9cf57428-53f9-4528-9e2a-a9cfce4a5515|quest_base_blockage_1'
Check (Wait-Story 8 { (Probe 1 'story-prop|base_blockage_1') -match 'missing' }) 'The basement blockage clears for the guest'
Probe 0 'story-trigger|CraftFinish|quest_base_blockage_1'
Watch-DoctorScene 0 Event_20_Doctor_Meeting
Finish-DoctorScene 0 '20_doctor_meeting_code' Completed '20_doctor_meeting_door_knocking_4'
Probe 0 'teleport-wgo|tp_RT_home_enter'
Finish-DoctorScene 0 '20_doctor_meeting_tower' Completed
Check ((Probe 0 'story-prop|base_locked_door_tower') -match 'events=work:True' -and (Probe 1 'story-prop|base_locked_door_tower') -match 'events=work:True') 'The tower door shows the work marker for both'
Check (Wait-Story 12 { (Probe 1 scene-share) -match 'running elsewhere=0' }) 'Guest is ready after the basement departure'
Probe 1 'story-trigger|CraftFinish|quest_base_locked_door_tower'
Watch-DoctorScene 1 Event_22_Doctor_Tower
Finish-DoctorScene 1 '22_doctor_tower_door' Completed
Probe 0 'teleport-wgo|tp_RT_basement_exit'
Watch-DoctorScene 0 Event_22_Doctor_Tower
Finish-DoctorScene 0 '22_doctor_tower_hatch' InProgress
Check ((Probe 1 'story-prop|base_locked_tower_hatch') -match 'events=work:True') 'The guest receives the tower hatch work marker'
Probe 1 'wgo-kill|7c682a15-0f1a-4e71-8ab2-1701f7d50045'
Watch-DoctorScene 1 Event_22_Doctor_Tower
Finish-DoctorScene 1 '22_doctor_tower_powder' InProgress '22_doctor_tower_hatch_opening_4'
Check (Wait-Story 8 {
    (Get-DoctorActor 0) -match '\(-99\.84, 0\.00, -152\.00\)' -and
    (Get-DoctorActor 1) -match '\(-99\.84, 0\.00, -152\.00\)'
}) 'The basement Doctor moves to the tower on both copies after a guest-owned scene'
Check-SharedDoctor

Check ((Probe 1 'prison-interact|npc_plague_doctor') -match 'has=True handled=True') 'The guest can interact with the Doctor in the tower'
Check (Wait-Story 18 { Pick-StoryAnswer 1 '22_doctor_tower_asking_1' }) 'The guest can ask about the powder'
Watch-DoctorScene 1 npc_plague_doctor
Finish-DoctorScene 1 '22_doctor_tower_powder' Completed common_leave
foreach ($peer in 0,1) { Probe $peer close-windows | Out-Null }

Probe 0 'party-talk|npc_plague_doctor'
Check (Wait-Story 30 { Pick-StoryAnswer 0 '24_doctor_zombies_showing_1' }) 'The host can show the powder'
Watch-DoctorScene 0 npc_plague_doctor
Finish-DoctorScene 0 '24_doctor_zombies_powder' Completed common_leave
foreach ($peer in 0,1) { Probe $peer close-windows | Out-Null }

Probe 1 'teleport-wgo|tp_RT_lab_to_basement'
Watch-DoctorScene 1 Event_24_Doctor_Zombies
Finish-DoctorScene 1 '24_doctor_zombies_lab' Completed @('24_doctor_zombies_asking_8', '24_doctor_zombies_asking_21') 175
foreach ($peer in 0,1) {
    Probe $peer close-windows | Out-Null
    Check ((Probe $peer sleep-state) -match 'control=True') "Player $peer can move after dismissing the zombie tutorial"
    Check (Quest-Is $peer '137_base_resurrection_home' InProgress) "The resurrection quest starts for player $peer"
    Check ((Probe $peer 'story-prop|basement_lab_darkness') -match 'missing') "The lab obstruction clears for player $peer"
}
Check-SharedDoctor
