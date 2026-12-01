foreach ($peer in 0,1) {
    Probe $peer close-windows | Out-Null
    foreach ($suffix in '01','02') {
        Check ((Probe $peer "village-story|post|npc_village_guard_$suffix|intro_base_village_guard_$suffix") -match 'at=True hidden=False view=True') "Watchman $suffix is visible at the village entrance for player $peer after skipping the tutorial"
    }
}

function Wait-Story([int]$seconds, [scriptblock]$condition) {
    $until = (Get-Date).AddSeconds($seconds)
    do {
        if (& $condition) { return $true }
        Start-Sleep -Milliseconds 250
    } while ((Get-Date) -lt $until)
    return $false
}

function Confirm-SharedStory([int]$owner, [string]$script, [string]$event, [int]$seconds) {
    $viewer = 1 - $owner
    $sceneKey = [regex]::Escape("${script}:$event")
    Probe $owner "fire-script-event|$script|$event" | Out-Null
    Check (Wait-Story 12 { (Probe $viewer scene-share) -match "offer from Reliability$owner \($([regex]::Escape($script))\)" }) "The later story scene $script is offered to the other player"
    Check ((Probe $viewer 'scene-answer|watch') -match 'answered watch') "The other player can accept $script"
    Check (Wait-Story 18 { (Probe $viewer scene-share) -match "watching=.*:$sceneKey, arriving=False" }) "Both copies run the native scene $script"
    Check (Wait-Story $seconds {
        if ((Probe $owner sleep-state) -match 'flow=True teleport=True') { return $true }
        Probe $owner story-advance | Out-Null
        return $false
    }) "The owner regains control after $script"
    Check (Wait-Story 25 { (Probe $viewer sleep-state) -match 'flow=True teleport=True' -and (Probe $viewer scene-share) -match 'watching=hidden' }) "The viewer regains control after $script"
}

Confirm-SharedStory 0 'Event_25_Village_Watchmen' '25_village_watchmen_1' 35
Confirm-SharedStory 1 'Event_25_Village_Watchmen' '25_village_watchmen_2' 35

foreach ($peer in 0,1) {
    Probe $peer 'fire-script-event|Event_09_Village_Brothers|9_village_brothers_ready' | Out-Null
}
$hostActor = [regex]::Match((Probe 0 'teleport-wgo|npc_heffry'), 'npc_heffry ([0-9a-f-]+)').Groups[1].Value
$guestActor = [regex]::Match((Probe 1 'teleport-wgo|npc_heffry'), 'npc_heffry ([0-9a-f-]+)').Groups[1].Value
Check ($hostActor -and $guestActor -and $hostActor -ne $guestActor) 'The native spawns give Heffry different object IDs in the two worlds'
Check (Wait-Story 12 { (Probe 0 sleep-state) -match 'teleport=True' -and (Probe 1 sleep-state) -match 'teleport=True' }) 'Both players reach Heffry'
Probe 1 'party-talk|npc_heffry' | Out-Null
Check (Wait-Story 10 { (Probe 0 scene-share) -match 'offer from Reliability1 \(npc_heffry\)' }) 'The host receives the guest conversation with Heffry'
Probe 0 'scene-answer|watch' | Out-Null
Check (Wait-Story 12 { (Probe 0 scene-share) -match 'replaying.*watching=Reliability1:npc_heffry:interaction, arriving=False' }) 'The host replays Heffry using the local actor'
Check (Wait-Story 10 { (Probe 1 answers) -match 'ANSWERS common_leave' }) 'The guest owns the native conversation choices'
Probe 1 'answer-pick|0' | Out-Null
Check (Wait-Story 30 { (Probe 0 scene-share) -match 'answers followed=1.*watching=hidden' -and (Probe 0 sleep-state) -match 'flow=True teleport=True' }) 'The host follows the guest choice and regains control'

Confirm-SharedStory 0 'Event_40_Village_Fishing' '40_village_fishing_catfish_1' 36
Confirm-SharedStory 0 'Event_08_5_Village-Foreman' '8_5_base_foreman_boat_1' 85
foreach ($peer in 0,1) {
    Check (Wait-Story 8 { (Probe $peer 'wgo-count|village_boat_unfinished') -match 'village_boat_unfinished=1\s*$' }) "Player $peer has exactly one unfinished boat after the foreman scene"
}
$hostLanding = [regex]::Match((Probe 0 meeting-state), 'scene=(\S+) x=([\d.-]+) y=[\d.-]+ z=([\d.-]+)')
$guestLanding = [regex]::Match((Probe 1 meeting-state), 'scene=(\S+) x=([\d.-]+) y=[\d.-]+ z=([\d.-]+)')
$culture = [Globalization.CultureInfo]::InvariantCulture
Check ($hostLanding.Success -and $guestLanding.Success -and $hostLanding.Groups[1].Value -eq $guestLanding.Groups[1].Value -and
    [math]::Abs([double]::Parse($hostLanding.Groups[2].Value,$culture) - [double]::Parse($guestLanding.Groups[2].Value,$culture)) -lt 0.15 -and
    [math]::Abs([double]::Parse($hostLanding.Groups[3].Value,$culture) - [double]::Parse($guestLanding.Groups[3].Value,$culture)) -lt 0.15) 'Both players gather at the foreman scene ending'
