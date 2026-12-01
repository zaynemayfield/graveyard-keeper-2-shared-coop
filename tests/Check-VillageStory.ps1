function Wait-Village([int]$seconds, [scriptblock]$condition) {
    $until = (Get-Date).AddSeconds($seconds)
    do {
        if (& $condition) { return $true }
        Start-Sleep -Milliseconds 250
    } while ((Get-Date) -lt $until)
    return $false
}
function Actor([int]$peer, [string]$name) {
    return (Probe $peer "village-story|state|$name").Split([char]10)[1]
}
function JackMatches {
    $hostActor = Actor 0 npc_workshop_foreman
    $guestActor = Actor 1 npc_workshop_foreman
    return $hostActor -match 'hidden=False.*moving=False' -and
        (($hostActor -replace ' view=.*','') -eq ($guestActor -replace ' view=.*',''))
}
function Advance-Owner([int]$limit, [scriptblock]$done) {
    return Wait-Village $limit {
        if (& $done) { return $true }
        $choices = Probe 0 answers
        if ($choices -match '(?m)^ANSWERS (?:8_village_trader|9_village_brothers)_[a-z0-9_]+\s*$') {
            Probe 0 'answer-pick|0' | Out-Null
        }
        Probe 0 story-advance | Out-Null
        return $false
    }
}
Probe 0 'script-graph|Event_08_Village_Trader' | Out-File (Join-Path $evidence 'trader-flow.txt') -Encoding utf8
Probe 0 'script-graph|Event_09_Village_Brothers' | Out-File (Join-Path $evidence 'brothers-flow.txt') -Encoding utf8
for ($peer = 0; $peer -lt 2; $peer++) { Probe $peer close-windows | Out-Null }
Probe 1 'village-story|stale|npc_workshop_foreman' | Out-Null
Probe 0 'fire-script-event|Event_08_Village_Trader|8_village_trader_foreman_ready' | Out-Null
Check (Wait-Village 8 { JackMatches }) 'The native trader setup restores the missing blacksmith on the guest'
$traderPosition = Actor 0 npc_workshop_foreman
Probe 0 'village-story|prerequisite' | Out-Null
if ((Probe 0 'village-story|quests') -match '8_village_trader_meet=Available') {
    Probe 0 'quest-start|8_village_trader_meet' | Out-Null
}
Probe 0 'teleport-wgo|npc_herm' | Out-Null
Check (Wait-Village 12 { (Probe 1 scene-share) -match 'Event_08_Village_Trader' }) 'Approaching the store triggers the native shared trader scene'
Check (Wait-Village 10 { (Probe 1 scene-share) -match 'watching=.*:Event_08_Village_Trader:8_village_trader_foreman_1' }) 'The guest joins the store scene after the countdown'
Check (Advance-Owner 36 { (Probe 0 'village-story|quests') -match '8_village_trader_talk=InProgress' -and (Probe 0 sleep-state) -match 'flow=True' }) 'The store scene returns control and unlocks speaking to Herm'
Check (Wait-Village 45 { JackMatches -and (Actor 0 npc_workshop_foreman) -ne $traderPosition }) 'The blacksmith departs the store and finishes at the same location on both copies'
Probe 0 'party-talk|npc_herm|8_village_trader_meeting_1' | Out-Null
Check (Wait-Village 10 { (Probe 1 scene-share) -match 'offer from Reliability0 \(npc_herm\)|watching=.*:npc_herm:8_village_trader_meeting_1' }) 'The direct Herm progression conversation is shared under its actual owner'
Check (Advance-Owner 60 { (Probe 0 'village-story|quests') -match '8_village_trader_talk=Completed' }) 'Herm completes the native trader quest and prepares the boat chapter'
$answers = [regex]::Match((Probe 0 answers), '(?m)^ANSWERS (.+)').Groups[1].Value -split ' ; '
$leave = [Array]::IndexOf($answers, 'common_leave')
if ($leave -ge 0) { Probe 0 "answer-pick|$leave" | Out-Null }
Check (Wait-Village 12 { (Actor 0 npc_heffry) -notmatch 'missing' -and (Actor 0 npc_jeffry) -notmatch 'missing' }) 'The native quest produces both brothers at the boat'
Probe 1 'village-story|stale|npc_workshop_foreman' | Out-Null
Probe 0 'teleport-wgo|npc_heffry' | Out-Null
Check (Wait-Village 14 { (Probe 1 scene-share) -match 'Event_09_Village_Brothers' }) 'Approaching the brothers triggers the boat scene through the shared quest'
Check (Wait-Village 10 { (Probe 1 scene-share) -match 'watching=.*:Event_09_Village_Brothers:9_village_brothers_foreman_1' }) 'The guest starts the native boat replay'
Check (Wait-Village 12 { JackMatches -and (Actor 1 npc_workshop_foreman) -match 'view=True' }) 'A guest who began with a missing blacksmith sees him during the boat scene'
Check (Advance-Owner 48 { (Probe 0 sleep-state) -match 'flow=True' }) 'The host regains control after the full boat scene'
Check (Wait-Village 28 { (Probe 1 sleep-state) -match 'flow=True teleport=True' -and (Probe 1 'village-story|quests') -match '9_village_brothers_discussion_end=Completed' }) 'The guest finishes the replay and receives the completed boat discussion'
for ($peer = 0; $peer -lt 2; $peer++) { Probe $peer close-windows | Out-Null }
Check ((Probe 0 sleep-state) -match 'control=True' -and (Probe 1 sleep-state) -match 'control=True') 'Both players can move again after closing the native tutorial window'
Probe 0 'village-story|quests' | Write-Output
Probe 1 'village-story|quests' | Write-Output
