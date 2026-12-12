function Wait-Listen([int]$Seconds, [scriptblock]$Predicate) {
    $deadline = [datetime]::UtcNow.AddSeconds($Seconds)
    do {
        if (& $Predicate) { return $true }
        Start-Sleep -Milliseconds 500
    } while ([datetime]::UtcNow -lt $deadline)
    return $false
}

function Choose-HostMenu([string]$Label) {
    Probe Host "pause-coop|choose|$Label" | Out-Null
    Start-Sleep -Milliseconds 350
}

foreach ($peer in 'Host','Client') {
    Probe $peer party-clear-intro | Out-Null
    Probe $peer close-windows | Out-Null
    Probe $peer 'server-operator|marker-fixture|intro_scout_chees|work|2_intro_scout_chees|Completed' | Out-Null
    Probe $peer 'server-operator|marker-fixture|intro_scout_bridge|work|2_intro_scout_bridge|InProgress' | Out-Null
}
Check ((Probe Client 'server-operator|marker-state|intro_scout_chees') -match 'eligible=True') 'The guest initially has the stale completed marker'
Probe Host 'pause-coop|open' | Out-Null
Probe Host 'pause-coop|click|entry' | Out-Null
Choose-HostMenu 'World'
Check (Wait-Listen 10 {
    $menu = Probe Host 'world-ui|inspect'
    if ($menu -match '\[Quest markers\]') { return $true }
    if ($menu -match '<Check quest markers>') { Choose-HostMenu 'Check quest markers' }
    return $false
}) 'The normal host can open the quest marker page from World'
Check (Wait-Listen 10 {
    if ((Probe Host 'server-operator|marker-state|intro_scout_chees') -notmatch 'eligible=False') {
        Choose-HostMenu 'Check quest markers'
        return $false
    }
    (Probe Client 'server-operator|marker-state|intro_scout_chees') -match 'eligible=False' -and
    (Probe Host 'server-operator|marker-state|intro_scout_bridge') -match 'eligible=True' -and
    (Probe Client 'server-operator|marker-state|intro_scout_bridge') -match 'eligible=True'
}) 'The normal host marker menu clears completed markers for both players and keeps the current one'
Check (Wait-Listen 10 {
    $menu = Probe Host 'world-ui|inspect'
    if ($menu -match '<Save world>') { return $true }
    if ($menu -match '\[Quest markers\].*<Back>') { Choose-HostMenu 'Back' }
    return $false
}) 'Back from the host marker page returns to World'

foreach ($peer in 'Host','Client') {
    Probe $peer close-windows | Out-Null
    Probe $peer 'teleport-wgo|scene:IntroScoutBuilding' | Out-Null
}
Check (Wait-Listen 20 {
    (Probe Host intro-skip-state) -match 'control=True' -and (Probe Client intro-skip-state) -match 'control=True' -and
    (Meeting Host).Scene -eq 'IntroScoutBuilding' -and (Meeting Client).Scene -eq 'IntroScoutBuilding'
}) 'Both players can enter the Abandoned House'
Probe Host 'scout-sleep-setup' | Out-Null
Probe Host 'fire-script-event|Event_02_Intro-Scout|131_history_start_before_1' | Out-Null
Check (Wait-Listen 125 {
    foreach ($peer in 'Host','Client') { Probe $peer story-advance | Out-Null }
    $hostState = Probe Host sleep-state
    $guestState = Probe Client sleep-state
    $hostState -match 'control=True.*sleepFade=False sceneFade=False' -and
    $guestState -match 'control=True.*sleepFade=False sceneFade=False' -and
    $hostState -match '2_intro_scout_wake_up Completed' -and $guestState -match '2_intro_scout_wake_up Completed'
}) 'The normal host finishes the Scout wake-up once and both players regain control with the shared quest completed'

$point = [regex]::Match((Probe Host 'story-point|intro_scout_bed_trash_02'), 'position=(\([^\r\n]+\))').Groups[1].Value
$candidate = (Probe Host 'nearby-harvest|broken_trash_04') -split "`n" | Where-Object { $_ -like "*pos=$point*" } | Select-Object -First 1
$pile = [regex]::Match($candidate, '^HARVEST ([a-f0-9-]+)').Groups[1].Value
Check ([bool]$pile -and (Probe Client "work-progress|state|$pile") -match 'hp=5/5') 'The normal host and guest see the same story-spawned pile'
foreach ($peer in 'Host','Client') { Probe $peer "work-progress|qualify-harvest|$pile" | Out-Null }
Check ((Probe Client "work-progress|stand|$pile") -match "selected=$pile control=True") 'The guest can approach the pile'
Probe Client "work-progress|harvest|$pile" | Out-Null
Check (Wait-Listen 10 {
    $damage = [regex]::Match((Probe Host "work-progress|state|$pile"), 'hp=([1-4])/5.*HpBarWidgetData')
    $damage.Success -and (Probe Client "work-progress|state|$pile") -match "hp=$($damage.Groups[1].Value)/5.*HpBarWidgetData"
}) 'The guest starts the pile and both players see the same progress'
Check ((Probe Host "work-progress|stand|$pile") -match "selected=$pile control=True") 'The host can take over the pile'
Probe Host 'hold-action|8' | Out-Null
Check (Wait-Listen 15 {
    (Probe Host "work-progress|state|$pile") -match 'WORK missing' -and
    (Probe Client "work-progress|state|$pile") -match 'WORK missing'
}) 'The host can finish the pile the guest started'

Probe Client 'notification-hud|reset' | Out-Null
Probe Host 'tech-drop-spawn|2|3|4' | Out-Null
Check (Wait-Listen 12 {
    (Probe Client tech-drop-state) -match '(?m)^TECH-DROP game_res_tech_blue 4 '
}) 'The guest receives the colored drops from the normal host'
foreach ($drop in [regex]::Matches((Probe Client tech-drop-state), '(?m)^TECH-DROP game_res_tech_\w+ \d+ ([a-f0-9-]+)')) {
    Probe Client "tech-drop-collect|$($drop.Groups[1].Value)" | Out-Null
}
Check (Wait-Listen 10 {
    (Probe Host tech-drop-state) -notmatch '(?m)^TECH-DROP game_res_tech_\w+ [234] ' -and
    (Probe Client tech-drop-state) -notmatch '(?m)^TECH-DROP game_res_tech_\w+ [234] '
}) 'The normal host and guest agree that the colored drops were collected'
Check ((Probe Client 'notification-hud|trace') -notmatch '(?m)^NOTICE UIMoneyChangedNotification money=0\b') 'Colored drops create no empty coin notice for the guest'
