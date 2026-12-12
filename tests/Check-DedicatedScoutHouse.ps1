$scriptName = 'Event_02_Intro-Scout'
foreach ($guest in 'Client','Third') {
    Probe $guest close-windows | Out-Null
    Assert ((Probe $guest 'teleport-wgo|scene:IntroScoutBuilding') -match 'started=True') "$guest could not enter the house."
}
Wait-For 20 'both guests inside the house with control' {
    @('Client','Third' | Where-Object {
        (Probe $_ scene-teleport-position) -notmatch 'scene=IntroScoutBuilding' -or
        (Probe $_ sleep-state) -notmatch 'control=True'
    }).Count -eq 0
}
Probe Client scout-sleep-setup | Out-Null
Probe Client "fire-script-event|$scriptName|131_history_start_before_1" | Out-Null
Wait-For 18 'the nearby guest watches the Scout scene' {
    (Probe Third scene-share) -match "watching=FirstGuest:$scriptName"
}
Wait-For 125 'both players wake and regain control' {
    foreach ($guest in 'Client','Third') { Probe $guest story-advance | Out-Null }
    $report = Probe Client sleep-state
    if ($report -notmatch 'control=True.*sleepFade=False sceneFade=False' -or
        $report -notmatch '2_intro_scout_wake_up Completed' -or
        (Probe Third sleep-state) -notmatch 'control=True.*sleepFade=False sceneFade=False') { return $false }
    return $true
}
foreach ($guest in 'Client','Third') {
    Record (Probe $guest scene-share)
    Record (Probe $guest scene-teleport-position)
}
foreach ($peer in $slots) {
    Assert ((Probe $peer 'story-quests|^2_intro_scout_wake_up$') -match '=Completed$') "$peer did not finish the Scout wake-up quest."
}
Assert ((Probe Third scene-share) -match '\breplays=1\b') 'The nearby guest started the Scout scene more than once.'
Record 'PASS the story leader completes the Scout wake-up and the nearby guest starts one replay; both regain control'

Probe Host "scene-teleport-fixture|8101|offer|$scriptName|131_history_start_before_1" | Out-Null
Start-Sleep -Seconds 2
foreach ($guest in 'Client','Third') {
    $share = Probe $guest scene-share
    Assert ($share -match 'running elsewhere=0' -and $share -match 'prompt=hidden watching=hidden') "$guest saw the delayed server copy of the finished scene."
}
Record 'PASS neither guest is offered the finished story when the server advertises a delayed copy'

$point = Probe Client 'story-point|intro_scout_bed_trash_02'
Record $point
$target = [regex]::Match($point, 'position=(\([^\r\n]+\))').Groups[1].Value
$candidates = (Probe Client 'nearby-harvest|broken_trash_04') -split "`n"
$line = $candidates | Where-Object { $_ -like "*pos=$target*" } | Select-Object -First 1
$pile = [regex]::Match($line, '^HARVEST ([a-f0-9-]+)').Groups[1].Value
Assert ([bool]$pile) 'The native wake-up did not spawn the expected pile.'
Record $line
foreach ($peer in $slots) { Record (Probe $peer "work-progress|state|$pile") }
Assert ((Probe Host "work-progress|state|$pile") -match 'hp=') 'The shared pile did not reach the headless server.'
Probe Client "work-progress|qualify-harvest|$pile" | Out-Null
Probe Third "work-progress|qualify-harvest|$pile" | Out-Null
Assert ((Probe Client "work-progress|stand|$pile") -match "selected=$pile control=True") 'The pile has no native work approach.'
Wait-For 12 'the server has a worker inside the house in range' {
    $check = Probe Host "server-operator|harvest-check|$pile|FirstGuest"
    $check -match 'guestScene=IntroScoutBuilding workScene=RuinedTemple.*interactable=True.*tool=hand_tool'
}
Record (Probe Host "server-operator|harvest-check|$pile|FirstGuest")
Probe Client "work-progress|harvest|$pile" | Out-Null
Wait-For 12 'the shared green bar appears in both guests' {
    (Probe Client "work-progress|state|$pile") -match 'HpBarWidgetData' -and
    (Probe Third "work-progress|state|$pile") -match 'HpBarWidgetData'
}
Probe Client "screenshot|$(Join-Path $evidence 'scout-house-progress.png')" | Out-Null
Assert ((Probe Third "work-progress|stand|$pile") -match "selected=$pile control=True") 'The second guest could not approach the shared pile.'
Probe Third 'hold-action|8' | Out-Null
Wait-For 16 'the second guest finishes the pile for everyone' {
    @($slots | Where-Object { (Probe $_ "work-progress|state|$pile") -notmatch 'missing' }).Count -eq 0
}
Record 'PASS the first guest reveals the same green bar on both screens and the second guest finishes the pile for the whole crew'

function Tech-DropIds([string]$Peer) {
    [regex]::Matches((Probe $Peer tech-drop-state), '(?m)^TECH-DROP game_res_tech_\w+ \d+ ([a-f0-9-]+)') |
        ForEach-Object { $_.Groups[1].Value }
}
$previousDrops = @(Tech-DropIds Host)
Probe Third 'notification-hud|reset' | Out-Null
Probe Client 'tech-drop-spawn|2|3|4' | Out-Null
Wait-For 12 'three new colored drops on the server and observing guest' {
    @(Tech-DropIds Host | Where-Object { $_ -notin $previousDrops }).Count -eq 3 -and
    @(Tech-DropIds Third | Where-Object { $_ -notin $previousDrops }).Count -eq 3
}
foreach ($drop in (Tech-DropIds Host | Where-Object { $_ -notin $previousDrops })) {
    Assert ((Probe Third "tech-drop-collect|$drop") -match 'requested=True') 'The guest could not collect the shared point.'
}
Wait-For 10 'all colored pickups are acknowledged' {
    @(Tech-DropIds Host | Where-Object { $_ -notin $previousDrops }).Count -eq 0 -and
    @(Tech-DropIds Third | Where-Object { $_ -notin $previousDrops }).Count -eq 0
}
Assert ((Probe Third 'notification-hud|trace') -notmatch '(?m)^NOTICE UIMoneyChangedNotification money=0\b') 'Collecting colored points created a blank coin notice.'
Probe Third 'notification-hud|coins|5' | Out-Null
Assert ((Probe Third 'notification-hud|state') -match '(?m)^NOTICE UIMoneyChangedNotification money=5 .*blankText=False') 'A genuine coin notice did not show its amount.'
Record 'PASS colored drops no longer draw a blank coin row, and a real coin change still renders'
Capture 'scout-house'
Stop-Server
