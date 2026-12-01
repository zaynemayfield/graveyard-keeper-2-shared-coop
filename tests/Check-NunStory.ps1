param([switch]$Crossroads)

function Wait-NunStory([int]$seconds, [scriptblock]$condition) {
    $until = (Get-Date).AddSeconds($seconds)
    do {
        if (& $condition) { return $true }
        Start-Sleep -Milliseconds 250
    } while ((Get-Date) -lt $until)
    return $false
}

function NunQuestOnBoth([string]$quest, [string]$state) {
    $query = "story-quests|^$([regex]::Escape($quest))$"
    (Probe 0 $query) -match "=$state\s*$" -and (Probe 1 $query) -match "=$state\s*$"
}

function Watch-NunStory([string]$script) {
    $name = [regex]::Escape($script)
    Check (Wait-NunStory 18 {
        $scene = Probe 0 scene-share
        if ($scene -match "watching=.*:${name}:") { return $true }
        if ($scene -match "offer from .*\(${name}\)") {
            Probe 0 'scene-answer|watch' | Out-Null
        }
        return $false
    }) "The host watches the guest's $script scene"
}

function Complete-NunStory([string]$quest, [int]$seconds) {
    Check (Wait-NunStory $seconds {
        if ((NunQuestOnBoth $quest Completed) -and
            (Probe 0 sleep-state) -match 'control=True.*flow=True.*teleport=True' -and
            (Probe 1 sleep-state) -match 'control=True.*flow=True.*teleport=True' -and
            (Probe 0 scene-share) -match 'watching=hidden') { return $true }

        $answer = [regex]::Match((Probe 1 answers), '(?m)^ANSWERS (.+)').Groups[1].Value.Trim()
        $choices = $answer -split ' ; '
        $choice = [Array]::IndexOf($choices, 'common_leave')
        if ($choice -lt 0 -and $answer -match '^(16_foreman_letter|17_village_nun)_\w+$') { $choice = 0 }
        if ($choice -ge 0) { Probe 1 "answer-click|$choice" | Out-Null }
        Probe 1 story-advance | Out-Null
        Probe 0 story-advance | Out-Null
        return $false
    }) "Both players complete $quest and regain controls"
}

if ($Crossroads) {
    $hostLog = Join-Path $paths[0] 'BepInEx/LogOutput.log'
    $logOffset = @(Get-Content -LiteralPath $hostLog).Count
    Check (NunQuestOnBoth '42_crossroad_nun_writing' Completed) 'Both copies load the writing hand-in checkpoint'
    # Stage the Donkey complaint prerequisite. The conversation and its results are native.
    Probe 0 'quest-start|42_crossroad_nun_donkey' | Out-Null
    Check (Wait-NunStory 12 { NunQuestOnBoth '42_crossroad_nun_donkey' InProgress }) 'Both copies receive the staged Donkey complaint objective'
    Probe 1 'teleport-wgo|npc_nun' | Out-Null
    Check (Wait-NunStory 18 {
        (Probe 1 where) -match 'scene=RuinedTemple' -and (Probe 1 sleep-state) -match 'control=True.*flow=True.*teleport=True'
    }) 'The guest can move near the Nun'
    $actor = Probe 1 'story-prop|npc_nun'
    $pos = [regex]::Match($actor, 'position=\(([-\d.]+), ([-\d.]+), ([-\d.]+)\)')
    Check $pos.Success 'The native Nun has a position'
    $culture = [cultureinfo]::InvariantCulture
    $z = ([double]::Parse($pos.Groups[3].Value, $culture) - 0.8).ToString($culture)
    Probe 1 "body-to|$($pos.Groups[1].Value)|$z|$($pos.Groups[2].Value)" | Out-Null
    Probe 1 'party-talk|npc_nun' | Out-Null
    Watch-NunStory 'npc_nun'
    foreach ($phrase in '42_crossroad_nun_donkey_1', '42_crossroad_nun_donkey_12_a', '42_crossroad_nun_donkey_12_b') {
        Check (Wait-NunStory 55 {
            $answers = [regex]::Match((Probe 1 answers), '(?m)^ANSWERS (.+)').Groups[1].Value.Trim() -split ' ; '
            $index = [Array]::IndexOf($answers, $phrase)
            if ($index -ge 0) {
                return (Probe 1 "answer-click|$index") -match "(?m)^ANSWER-CLICK ${phrase}$"
            }
            Probe 1 story-advance | Out-Null
            Probe 0 story-advance | Out-Null
            return $false
        }) "The guest selects $phrase through the native UI"
    }
    Complete-NunStory '42_crossroad_nun_donkey' 85
    Check (NunQuestOnBoth '51_crossroad_fixed_graveyard' InProgress) 'The graveyard objective opens on both copies'
    Check (NunQuestOnBoth '51_crossroad_fixed_path_cleared' InProgress) 'The well repair opens on both copies'
    $naturalEnd = '(?s)following the answer "42_crossroad_nun_donkey_12_a".*?following the answer "42_crossroad_nun_donkey_12_b".*?control returned \[ByFlow\][^\n]*DisableCinematic.*?stopped watching Reliability1'
    Check (Wait-NunStory 5 {
        $replay = ((Get-Content -LiteralPath $hostLog | Select-Object -Skip $logOffset) |
            Where-Object { $_ -notmatch '\[guest ' }) -join "`n"
        $replay -match $naturalEnd
    }) 'The viewer follows both choices in order and the native flow returns control before replay cleanup'

    # Use the actual repair recipe with the guest's bag while the host is in another area.
    $well = [regex]::Match((Probe 1 'story-prop|base_well_nun_broken'), 'id=([a-f0-9-]+)').Groups[1].Value
    $recipe = 'repair_base_well_nun'
    Check ($well.Length -gt 0) 'The broken well is present in the native world'
    Probe 0 'teleport-wgo|scene:Prison' | Out-Null
    Check (Wait-NunStory 18 { (Probe 0 where) -match 'scene=Prison' }) 'The host leaves the area before the guest starts the repair'
    $wellState = Probe 1 'story-prop|base_well_nun_broken'
    $wellPos = [regex]::Match($wellState, 'position=\(([-\d.]+), ([-\d.]+), ([-\d.]+)\)')
    Check $wellPos.Success 'The native well has a position'
    $z = ([double]::Parse($wellPos.Groups[3].Value, $culture) - 0.65).ToString($culture)
    Probe 1 "body-to|$($wellPos.Groups[1].Value)|$z|$($wellPos.Groups[2].Value)" | Out-Null
    Probe 1 "work-progress|equip|$well" | Out-Null
    Check (Wait-NunStory 10 { (Probe 1 "work-progress|qualify|$well|$recipe") -match 'mastery=3/3' }) 'The guest meets the native well repair mastery requirement'
    Probe 1 'give|polished_bronze|2' | Out-Null
    Probe 1 'give|stone_plate_2|4' | Out-Null
    Check ((Probe 1 "work-progress|start|$well|$recipe|use-stock") -match 'start=True.*qualification=OK') 'The guest requests the native well repair'
    Check (Wait-NunStory 15 { (Probe 0 "work-progress|state|$well") -match "recipe=${recipe}\b" }) 'The host starts the guest repair with the guest supplies'
    Check (Wait-NunStory 15 { (Probe 1 "work-progress|state|$well") -match "recipe=${recipe}\b" }) 'The guest receives the active repair'
    Check (Wait-NunStory 30 {
        if (NunQuestOnBoth '51_crossroad_fixed_path_cleared' Completed) { return $true }
        if ((Probe 1 "work-progress|state|$well") -match "recipe=${recipe}\b") {
            Probe 1 "work-progress|swing|$well" | Out-Null
        }
        return $false
    }) 'The guest finishes the repair and both journals advance'
    Check ((Probe 1 'count|polished_bronze') -match 'player=0\b' -and (Probe 1 'count|stone_plate_2') -match 'player=0\b') 'The guest pays exactly one set of well materials'
    Check (NunQuestOnBoth '51_crossroad_fixed_path_completed' InProgress) 'Both copies unlock the report back to the Nun'
    return
}

# The post-boat checkpoint should resume the foreman's letter while the guest
# copies the host world. The Nun is a native spawn during that sequence.
Check (Wait-NunStory 20 {
    $hostNun = [regex]::Match((Probe 0 'story-prop|npc_nun'), 'id=([a-f0-9-]+)').Groups[1].Value
    $guestNun = [regex]::Match((Probe 1 'story-prop|npc_nun'), 'id=([a-f0-9-]+)').Groups[1].Value
    $hostNun -and ($hostNun -eq $guestNun)
}) 'The guest and host receive the same Nun across the world copy'

Probe 1 'teleport-wgo|tp_RT_tavern_exit' | Out-Null
Watch-NunStory 'Event_17_Village_Nun'
Complete-NunStory '17_village_nun_tavern' 100
Check (Wait-NunStory 12 {
    (NunQuestOnBoth '17_village_nun_meet' InProgress) -and
    (Probe 0 'story-prop|npc_nun') -match '17_village_nun_meeting_1:False' -and
    (Probe 1 'story-prop|npc_nun') -match '17_village_nun_meeting_1:False'
}) 'Both players have the Nun meeting prompt'

Probe 1 'body-to|-102.95|-102.98|0' | Out-Null
Check (Wait-NunStory 12 {
    (Probe 1 'village-story|state|npc_nun') -match 'view=True'
}) 'The guest reaches the Nun'
Probe 1 'prison-cue|npc_nun|consume' | Out-Null
Watch-NunStory 'npc_nun'
Complete-NunStory '17_village_nun_meet' 140
Check (Wait-NunStory 12 {
    (NunQuestOnBoth '19_base_ceremony_quality' InProgress) -and
    (NunQuestOnBoth '17_village_nun_leave' InProgress)
}) 'Both players unlock the church quality step and the Nun departure'
