param([switch]$PortOnly)

function Wait-Story([int]$seconds, [scriptblock]$condition) {
    $until = (Get-Date).AddSeconds($seconds)
    do {
        if (& $condition) { return $true }
        Start-Sleep -Milliseconds 250
    } while ((Get-Date) -lt $until)
    return $false
}

function Quest-Is([int]$peer, [string]$quest, [string]$status) {
    return (Probe $peer "story-quests|^$([regex]::Escape($quest))$") -match "=$status\s*$"
}

function Pick-StoryAnswer([int]$peer, [string]$answer) {
    $raw = [regex]::Match((Probe $peer answers), '(?m)^ANSWERS (.+)').Groups[1].Value.Trim()
    $index = [Array]::IndexOf(($raw -split ' ; '), $answer)
    if ($index -lt 0) { return $false }
    Probe $peer "answer-pick|$index" | Out-Null
    return $true
}

function Turn-In([int]$owner, [string]$quest, [string]$npc, [string]$answer) {
    $viewer = 1 - $owner
    foreach ($price in [regex]::Matches((Probe $owner "story-price|$quest"), '(?m)^PRICE (\S+) (\d+)')) {
        Probe $owner "give|$($price.Groups[1].Value)|$($price.Groups[2].Value)" | Out-Null
    }
    Probe $owner "party-talk|$npc" | Out-Null
    Check (Wait-Story 10 { Pick-StoryAnswer $owner $answer }) "Player $owner can use the native $quest turn-in"
    Probe $viewer 'scene-answer|decline' | Out-Null
    Check (Wait-Story 22 {
        if (Quest-Is $owner $quest Completed) { return $true }
        Probe $owner story-advance | Out-Null
        return $false
    }) "Native dialogue completes $quest on the owner"
    Check (Wait-Story 8 { Quest-Is $viewer $quest Completed }) "The other player gets credit for $quest"
    Check (Wait-Story 28 {
        if ((Probe $owner sleep-state) -match 'flow=True teleport=True') { return $true }
        Pick-StoryAnswer $owner 'common_leave' | Out-Null
        Probe $owner story-advance | Out-Null
        return $false
    }) "Player $owner can move after $quest"
}

function Test-PortReunion {
    foreach ($peer in 0,1) { Probe $peer close-windows | Out-Null }
    # Set up the next port quest at its native start. The intervening nun and combat
    # objectives are separate from this bridge and warehouse regression.
    Probe 0 'quest-start|26_port_foreman_reunite' | Out-Null
    Check (Wait-Story 10 { (Quest-Is 0 '26_port_foreman_reunite' InProgress) -and (Quest-Is 1 '26_port_foreman_reunite' InProgress) }) 'The port reunion is active for both players'
    $bridgeState = Probe 0 'story-prop|town_port_bridge'
    $bridgePosition = [regex]::Match($bridgeState, 'position=\((-?[\d.]+), (-?[\d.]+), (-?[\d.]+)\)')
    $invariant = [Globalization.CultureInfo]::InvariantCulture
    $bridgeX = [double]::Parse($bridgePosition.Groups[1].Value, $invariant)
    $bridgeY = [double]::Parse($bridgePosition.Groups[2].Value, $invariant)
    $bridgeZ = [double]::Parse($bridgePosition.Groups[3].Value, $invariant)
    $guestBridge = Probe 1 'story-prop|town_port_bridge'
    Check ($bridgeState -match 'variation=incomplete\s' -and $guestBridge -match 'variation=incomplete\s') 'Both copies start with an unfinished port bridge'
    if ($PortOnly) { Check ($guestBridge -match 'loadedVariations=0\s') 'The guest starts away from the bridge with its visuals unloaded' }
    # The bridge origin is over water when incomplete. Put the test player on the bank.
    $bankX = ($bridgeX - 1.30).ToString($invariant)
    $bankZ = ($bridgeZ - 0.10).ToString($invariant)
    $bankY = $bridgeY.ToString($invariant)
    Probe 0 "body-to|$bankX|$bankZ|$bankY" | Out-Null
    Check (Wait-Story 8 {
        $position = [regex]::Match((Probe 0 'meeting-state'), ' x=(-?[\d.]+) y=(-?[\d.]+) z=(-?[\d.]+)')
        $position.Success -and [Math]::Abs([double]::Parse($position.Groups[1].Value, $invariant) - $bridgeX) -lt 3 -and
            [Math]::Abs([double]::Parse($position.Groups[2].Value, $invariant) - $bridgeY) -lt 0.5 -and
            [Math]::Abs([double]::Parse($position.Groups[3].Value, $invariant) - $bridgeZ) -lt 3
    }) 'The host reaches solid ground by the port bridge'
    if (Quest-Is 0 '26_port_foreman_reunite' InProgress) { Probe 0 'story-trigger|PlayerEnterGDZone|GDZone_Bridge_To_Port' | Out-Null }
    Check (Wait-Story 12 { (Probe 1 scene-share) -match 'offer from Reliability0 \(Event_26_Port_Foreman\)' }) 'Crossing into the port offers the foreman reunion'
    Check ((Probe 1 'scene-answer|decline') -match 'answered decline') 'The guest declines the port replay'
    Check (Wait-Story 90 {
        if ((Probe 0 sleep-state) -match 'flow=True teleport=True' -and (Quest-Is 0 '26_port_foreman_reunite' Completed)) { return $true }
        Probe 0 story-advance | Out-Null
        return $false
    }) 'The host finishes the port reunion and returns to gameplay'
    Check ((Probe 0 'story-prop|town_port_bridge') -match 'variation=complete\s') 'The native reunion completes the bridge in the host world'
    Check (Wait-Story 8 { (Probe 1 'story-prop|town_port_bridge') -match 'variation=complete\s' }) 'The guest receives the completed bridge after declining the replay'
    Check (Wait-Story 30 { (Quest-Is 0 '26_port_foreman_warehouse' Completed) -and (Quest-Is 1 '26_port_foreman_warehouse' Completed) }) 'The foreman reaches the warehouse and advances both players'
    Check (Wait-Story 12 { (Quest-Is 0 '27_port_astrologer_meet' InProgress) -and (Quest-Is 1 '27_port_astrologer_meet' InProgress) }) 'The port reunion opens the astrologer story for both players'
}

if ($PortOnly) { Test-PortReunion; return }

foreach ($peer in 0,1) {
    Probe $peer close-windows | Out-Null
    Check ((Probe $peer 'wgo-count|village_boat_unfinished') -match 'village_boat_unfinished=1\s*$') "Player $peer loads the shared unfinished boat"
    Probe $peer 'teleport-wgo|npc_workshop_foreman' | Out-Null
}
Check (Wait-Story 12 { (Probe 0 sleep-state) -match 'teleport=True' -and (Probe 1 sleep-state) -match 'teleport=True' }) 'Both players reach the foreman after the original boat scene'
Probe 0 'quest-start|12_village_boat_wood' | Out-Null
Turn-In 1 '12_village_boat_wood' 'npc_workshop_foreman' '12_village_boat_wood_1'
Turn-In 0 '12_village_boat_tools' 'npc_workshop_foreman' '12_village_boat_tools_1'
Turn-In 1 '12_village_boat_brothers' 'npc_heffry' '12_village_boat_brothers_1'
Turn-In 0 '12_village_boat_ready' 'npc_workshop_foreman' '12_village_boat_finally_1'

function Rest-Party {
    foreach ($peer in 0,1) {
        Probe $peer 'rest-energy|0.35' | Out-Null
        Probe $peer party-sleep-save | Out-Null
    }
}

foreach ($peer in 0,1) { Probe $peer 'teleport-wgo|tp_RT_home_exit' | Out-Null }
Check (Wait-Story 85 {
    $hostControls = Probe 0 sleep-state
    $guestControls = Probe 1 sleep-state
    if ($hostControls -match 'flow=True teleport=True' -and $guestControls -match 'flow=True teleport=True' -and
        (Probe 1 scene-share) -notmatch 'offer from|watching=(?!hidden)') { return $true }
    Probe 0 story-advance | Out-Null
    return $false
}) 'Both players complete the first home scene before using the bed'
foreach ($peer in 0,1) { Probe $peer close-windows | Out-Null }
Probe 1 'rest-energy|0.35' | Out-Null
Probe 1 party-sleep-save | Out-Null
Check (Wait-Story 8 { (Probe 1 sleep-state) -match 'local asleep=True.*transition=False' }) 'The guest is waiting in bed'
Probe 0 'scene-teleport-fixture|8100|offer' | Out-Null
Probe 0 'scene-teleport-fixture|8100|end' | Out-Null
Check ((Probe 1 'scene-answer|watch') -match 'answered watch') 'The sleeping guest can accept the queued scene'
Check (Wait-Story 4 { (Probe 1 sleep-state) -match 'local asleep=True.*transition=False' -and (Probe 1 'stability-sequence-state') -match 'waiting=8100:True' }) 'A queued scene keeps the accepted answer without waking the guest'
Probe 0 'rest-energy|0.35' | Out-Null
Probe 0 party-sleep-save | Out-Null
Check (Wait-Story 34 { (Quest-Is 0 '12_village_boat_left' Completed) -and (Quest-Is 1 '12_village_boat_left' Completed) }) 'Both players get the departure quest after shared sleep'
foreach ($peer in 0,1) {
    Check (Wait-Story 12 { (Probe $peer 'wgo-count|village_boat_unfinished') -match 'village_boat_unfinished=0\s*$' }) "The departed boat disappears for player $peer"
}

Check (Wait-Story 12 { (Quest-Is 0 '16_foreman_letter_wake' InProgress) -and (Quest-Is 1 '16_foreman_letter_wake' InProgress) }) 'Departure unlocks the foreman letter on both players'
Check (Wait-Story 12 { (Probe 0 sleep-state) -match 'local asleep=False.*flow=True' -and (Probe 1 sleep-state) -match 'local asleep=False.*flow=True' }) 'Both players finish the first sleep'
Check (Wait-Story 12 { (Probe 1 'stability-sequence-state') -match 'waiting=none' }) 'The guest resolves the queued scene after waking'
Rest-Party
Check (Wait-Story 32 { (Probe 1 scene-share) -match 'offer from Reliability0 \(Event_16_Village_Foreman_Letter\)|watching=.*:Event_16_Village_Foreman_Letter:' }) 'The second sleep starts the native letter scene'
Probe 1 'scene-answer|watch' | Out-Null
Check (Wait-Story 125 {
    if ((Probe 0 sleep-state) -match 'flow=True teleport=True' -and (Quest-Is 0 '16_foreman_letter_wake' Completed)) { return $true }
    if ((Probe 0 answers) -match '(?m)^ANSWERS 16_[\w.]+\s*$') { Probe 0 'answer-pick|0' | Out-Null }
    Probe 0 story-advance | Out-Null
    return $false
}) 'The host wakes and returns from the letter scene'
Check (Wait-Story 30 { (Probe 1 sleep-state) -match 'flow=True teleport=True' -and (Quest-Is 1 '16_foreman_letter_wake' Completed) }) 'The guest wakes and receives the letter progression'

Test-PortReunion
