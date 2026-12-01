function Wait-Story([int]$seconds, [scriptblock]$condition) {
    $until = (Get-Date).AddSeconds($seconds)
    do {
        if (& $condition) { return $true }
        Start-Sleep -Milliseconds 250
    } while ((Get-Date) -lt $until)
    return $false
}

function Both-HaveQuest([string]$quest, [string]$status) {
    $command = "story-quests|^$([regex]::Escape($quest))$"
    return (Probe 0 $command) -match "=$status\s*$" -and (Probe 1 $command) -match "=$status\s*$"
}

function Pick-Topic([int]$peer, [string]$topic) {
    $shown = [regex]::Match((Probe $peer answers), '(?m)^ANSWERS (.+)').Groups[1].Value.Trim() -split ' ; '
    $index = [Array]::IndexOf($shown, $topic)
    if ($index -lt 0) { return $false }
    return (Probe $peer "answer-pick|$index") -match "ANSWER-PICK $([regex]::Escape($topic))\s*$"
}

Check (Both-HaveQuest '27_port_astrologer_meet' InProgress) 'Both peers load the unlocked Astrologer quest'
foreach ($peer in 0,1) { Probe $peer close-windows | Out-Null }
Probe 1 'teleport-wgo|tp_RT_astrologer_tower_exit' | Out-Null
Check (Wait-Story 20 { (Probe 0 scene-share) -match 'offer from Reliability1 \(Event_27_Port_Astrologer\)' }) 'The guest starts the native Astrologer meeting'
Check ((Probe 0 'scene-answer|watch') -match 'answered watch') 'The host chooses to watch the Astrologer meeting'
Check (Wait-Story 20 { (Probe 0 scene-share) -match 'watching=.*:Event_27_Port_Astrologer:.*arriving=False' }) 'The host begins the shared replay'

# The native graph offers all three topics through the same dialogue node.
# Let the guest get ahead while the host still hears the introductory lines.
$topics = [ordered]@{
    '27_port_astrologer_meeting_9_a' = '27_port_astrologer_tail'
    '27_port_astrologer_meeting_9_b' = '27_port_astrologer_zombie_ask'
    '27_port_astrologer_meeting_9_c' = '27_port_astrologer_favor'
}
foreach ($topic in $topics.Keys) {
    Check (Wait-Story 60 {
        if (Pick-Topic 1 $topic) { return $true }
        Probe 1 story-advance | Out-Null
        return $false
    }) "The guest chooses $topic in the native dialogue"
    Check (Wait-Story 12 { Both-HaveQuest $topics[$topic] Completed }) "Both players receive credit for $($topics[$topic])"
}

$hostLog = Join-Path $paths[0] 'BepInEx/LogOutput.log'
function Followed-Topics {
    return @(Select-String -LiteralPath $hostLog -Pattern 'Scene share: following the answer "(27_port_astrologer_meeting_9_[abc])"' |
        ForEach-Object { $_.Matches[0].Groups[1].Value })
}
Check (Wait-Story 40 {
    $played = @(Followed-Topics)
    if (($played -join ',') -eq ($topics.Keys -join ',')) { return $true }
    Probe 0 story-advance | Out-Null
    return $false
}) 'The slower host replay follows all three answers in the exact order'

Check (Wait-Story 30 {
    if (Pick-Topic 1 '27_port_astrologer_zombie_1') { return $true }
    Probe 1 story-advance | Out-Null
    Probe 0 story-advance | Out-Null
    return $false
}) 'The guest can accept the zombie delivery after the meeting'
Check (Wait-Story 12 { Both-HaveQuest '27_port_astrologer_zombie_home' InProgress }) 'The delivery objective becomes active for both players'
Check (Wait-Story 40 {
    if ((Probe 1 sleep-state) -match 'control=True.*flow=True') { return $true }
    Pick-Topic 1 common_leave | Out-Null
    Probe 1 story-advance | Out-Null
    Probe 0 story-advance | Out-Null
    return $false
}) 'The guest regains full controls after leaving the Astrologer'
if ((Probe 0 scene-share) -match 'watching=\[') { Probe 0 scene-stop-button | Out-Null }
Check (Wait-Story 12 { (Probe 0 scene-share) -match 'watching=hidden' }) 'The host finishes or leaves viewing before the delivery'
Check (Wait-Story 12 { (Probe 0 answers) -match 'ANSWERS none' -and (Probe 0 sleep-state) -match 'control=True.*flow=True' }) 'The Astrologer replay leaves no stale dialogue panel or input lock'

Probe 1 'teleport-wgo|tp_RT_home_exit' | Out-Null
Check (Wait-Story 18 {
    if ((Probe 0 scene-share) -match 'offer from Reliability1 \(Event_27_Port_Astrologer\)') {
        Probe 0 'scene-answer|decline' | Out-Null
    }
    Both-HaveQuest '27_port_astrologer_zombie_home' Completed
}) 'Returning home advances the delivery objective on both peers'
Check (Wait-Story 45 {
    if ((Probe 1 sleep-state) -match 'control=True.*flow=True') { return $true }
    Probe 1 story-advance | Out-Null
    return $false
}) 'The native delivery finishes and returns the guest to gameplay'

$guestRecords = [regex]::Matches((Probe 1 story-zombie-records), '(?m)^ZOMBIE-DROP ([\da-f-]+) registered=True\s*$')
Check ($guestRecords.Count -eq 3) 'The native delivery creates three zombie records on the guest who triggered it'
Check (Wait-Story 12 {
    $hostRecords = [regex]::Matches((Probe 0 story-zombie-records), '(?m)^ZOMBIE-DROP ([\da-f-]+) registered=True\s*$')
    (($hostRecords | ForEach-Object { $_.Groups[1].Value }) -join ',') -eq (($guestRecords | ForEach-Object { $_.Groups[1].Value }) -join ',')
}) 'The host receives all three matching zombie records with the drops'

$zombie = $guestRecords[0].Groups[1].Value
Probe 0 'teleport-wgo|tp_RT_home_exit' | Out-Null
Start-Sleep -Seconds 3
Probe 0 "gather-near|$zombie" | Out-Null
Check (Wait-Story 10 {
    if ((Probe 0 gather-held) -match 'HELD True item=body_zombie') { return $true }
    Probe 0 "gather-big|$zombie" | Out-Null
    return $false
}) 'The host can pick up the guest-delivered zombie'
Check ((Probe 0 story-zombie-place) -match "ZOMBIE-PLACE $zombie\s*$") 'The host can place that same zombie through the native placement path'
Check (Wait-Story 12 { (Probe 1 "has|$zombie") -match "HAS $zombie True" }) 'The guest sees the zombie placed with the same identity'

foreach ($peer in 0,1) { Probe $peer close-windows | Out-Null }
Probe 0 'teleport-wgo|tp_RT_port_tavern_exit' | Out-Null
Check (Wait-Story 22 { (Probe 1 scene-share) -match 'offer from Reliability0 \(Event_29_Port_Linda\)' }) 'The host starts the native Linda tavern scene'
Check ((Probe 1 'scene-answer|watch') -match 'answered watch') 'The guest accepts the host-owned tavern scene'
Check (Wait-Story 20 { (Probe 1 scene-share) -match 'watching=.*:Event_29_Port_Linda:.*arriving=False' }) 'The guest begins the tavern replay'
Check (Wait-Story 70 {
    if (Pick-Topic 0 '29_port_linda_cards_1') { return $true }
    Probe 0 story-advance | Out-Null
    Probe 1 story-advance | Out-Null
    return $false
}) 'The host reaches the native Linda choice without an old dialogue panel in the way'
Check (Wait-Story 15 { Both-HaveQuest '29_port_linda_meet' Completed }) 'Both journals complete the Linda meeting'
Check (Wait-Story 40 {
    if ((Probe 0 sleep-state) -match 'control=True.*flow=True') { return $true }
    Pick-Topic 0 common_leave | Out-Null
    Probe 0 story-advance | Out-Null
    Probe 1 story-advance | Out-Null
    return $false
}) 'The host regains control after the Linda conversation'
Check (Wait-Story 36 {
    (Probe 1 answers) -match 'ANSWERS none' -and (Probe 1 sleep-state) -match 'control=True.*flow=True'
}) 'The guest regains control with no loose dialogue window after the tavern replay'
Probe 0 'story-prop|repair_sign_1208' | Out-Null
Probe 1 'story-prop|repair_sign_1208' | Out-Null
Probe 0 'teleport-wgo|tp_RT_port_tavern_enter' | Out-Null
Check (Wait-Story 16 { (Probe 1 scene-share) -match 'offer from Reliability0 \(Event_29_Port_Linda\)' }) 'The guest receives the tavern exit scene offer'
Check ((Probe 1 'scene-answer|decline') -match 'answered decline') 'The guest declines the tavern exit scene'
Check (Wait-Story 20 { Both-HaveQuest '29_port_linda_meet_complete' Completed }) 'Leaving the tavern advances the follow-up for both players'
Check (Wait-Story 25 {
    if ((Probe 0 sleep-state) -match 'control=True.*flow=True') { return $true }
    Probe 0 story-advance | Out-Null
    return $false
}) 'The repair scene ends and returns control to the host'
Check (Wait-Story 10 { Both-HaveQuest '35_port_pop_repair' InProgress }) 'The repair quest becomes active for both players'
foreach ($peer in 0,1) {
    Check (Wait-Story 8 { (Probe $peer 'story-prop|repair_sign_1208') -match 'events=(?:[^\s]+,)?work:True(?:,|\s|$)' }) "Player $peer receives the port repair marker"
}
