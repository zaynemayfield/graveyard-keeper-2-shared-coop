function Wait-HostTools([int]$Seconds, [scriptblock]$Predicate) {
    $deadline = [datetime]::UtcNow.AddSeconds($Seconds)
    do {
        if (& $Predicate) { return $true }
        Start-Sleep -Milliseconds 500
    } while ([datetime]::UtcNow -lt $deadline)
    return $false
}

function Host-Menu([string]$Button, [string]$Destination) {
    Check (Wait-HostTools 12 {
        $menu = Probe Host 'world-ui|inspect'
        if ($menu -match $Destination) { return $true }
        if ($menu.Contains("<$Button>")) { Probe Host "server-operator|click|$Button" | Out-Null }
        return $false
    }) "The host can open the $Button action"
}

function Stick-Count([string]$Peer) {
    $match = [regex]::Match((Probe $Peer 'count|stick'), 'player=(\d+)')
    if (!$match.Success) { throw "Could not count sticks for $Peer." }
    return [int]$match.Groups[1].Value
}

foreach ($peer in 'Host','Client') { Probe $peer close-windows | Out-Null }
$hostBefore = Stick-Count Host
$guestBefore = Stick-Count Client
Check ((Probe Client 'server-operator|f4') -match 'story hotkey=False' -and
    (Probe Client 'server-operator|give-items|@self|stick|7') -match 'sent=False') 'A normal guest cannot use either host tool'

Probe Host 'pause-coop|open' | Out-Null
Probe Host 'pause-coop|click|entry' | Out-Null
Host-Menu 'World' '\[World\].*<Give items>'
Host-Menu 'Give items' '\[Give items\].*Choose a player.*<PrisonGuest>'
Host-Menu 'PrisonGuest' 'Find an item'
Probe Host 'server-operator|item-field|stick' | Out-Null
Host-Menu 'Stick' 'PrisonGuest.*Stick.*Quantity'
Probe Host 'server-operator|item-field|17' | Out-Null
Check (Wait-HostTools 10 { (Probe Host 'world-ui|inspect') -match '\{17\}' }) 'The quantity editor shows the requested count'
Check (Wait-HostTools 18 {
    $feedback = Probe Host 'server-operator|item-feedback'
    if ($feedback -match 'feedback=\s*$') { Probe Host 'server-operator|click|Give items' | Out-Null }
    $feedback -match 'Items delivered' -and (Stick-Count Client) -eq ($guestBefore + 17)
}) 'The guest receives exactly 17 sticks from the host picker'
Check ((Stick-Count Host) -eq $hostBefore) 'The item grant only changes the selected backpack'
Check ((Probe Host 'server-operator|give-items|PrisonGuest|intro_prison_kings_signet|1') -match 'sent=False') 'The host cannot create the protected signet'
Probe Host 'server-operator|give-items|PrisonGuest|stick|9999' | Out-Null
Check (Wait-HostTools 12 {
    (Probe Host 'server-operator|item-feedback') -match 'not have enough room' -and (Stick-Count Client) -eq ($guestBefore + 17)
}) 'A grant that will not fit does not change the guest inventory'
Check ((Probe Host 'server-operator|give-items|@self|stick|3') -match 'sent=True' -and
    (Stick-Count Host) -eq ($hostBefore + 3) -and (Stick-Count Client) -eq ($guestBefore + 17)) 'The host can choose their own backpack'

$quest = '5_intro_graveyard_search_pockets'
$table = '462fc087-68fe-46ec-a666-cabb94205ad8'
Check ((Probe Host "story-quests|^$quest`$") -match '=InProgress' -and
    (Probe Host "corpse-fixture|table-state|$table") -match 'ids=[0-9a-f-]+ .*body_certificate') 'The checkpoint contains the unfinished morgue objective and its body'
Probe Host 'world-ui|close' | Out-Null
Probe Host 'teleport-wgo|npc_head_of_the_village' | Out-Null
Check (Wait-HostTools 18 {
    if ((Probe Host intro-skip-state) -match 'control=True') { return $true }
    Probe Host close-windows | Out-Null
    return $false
}) 'The host can begin recovery away from the morgue'
Check ((Probe Host 'server-operator|f4') -match 'story hotkey=True') 'The normal host can use the F4 handler'
Host-Menu 'Advance quest step' '<Search Pockets>'
Host-Menu 'Search Pockets' 'Advance this step in the shared world'
Check (Wait-HostTools 12 {
    if ((Probe Host 'server-operator|story-feedback') -match 'stand nearby') { return $true }
    if ((Probe Host 'world-ui|inspect') -match 'Advance this step in the shared world') {
        Probe Host 'server-operator|click|Advance quest step' | Out-Null
    }
    return $false
}) 'F4 does not bypass the morgue objective from another location'

Probe Host 'world-ui|close' | Out-Null
Probe Host 'teleport-wgo|autopsy_table_1' | Out-Null
Check (Wait-HostTools 18 {
    if ((Probe Host where) -notmatch 'WHERE -7[0-9]\.[0-9]+ -38[0-9]\.') { return $false }
    if ((Probe Host intro-skip-state) -match 'control=True') { return $true }
    Probe Host close-windows | Out-Null
    return $false
}) 'The host arrives beside the tutorial table'
Probe Host 'server-operator|f4' | Out-Null
Host-Menu 'Advance quest step' '<Search Pockets>'
Host-Menu 'Search Pockets' 'Advance this step in the shared world'
Check (Wait-HostTools 15 {
    if ((Probe Host 'world-ui|inspect') -match 'Advance this step in the shared world') {
        Probe Host 'server-operator|click|Advance quest step' | Out-Null
    }
    (Probe Host 'server-operator|story-feedback') -match 'Quest step advanced' -and
    (Probe Host "story-quests|^$quest`$") -match '=Completed' -and (Probe Client "story-quests|^$quest`$") -match '=Completed'
}) 'F4 runs the native quest outcome and both journals advance'
Check ((Probe Host "corpse-fixture|table-state|$table") -match 'ids=[0-9a-f-]+ .*body_certificate') 'Quest recovery leaves the body and certificate available'
Check ((Probe Host "server-operator|recover-quest|$quest") -match 'sent=True' -and
    (Probe Host 'server-operator|story-feedback') -match 'already changed') 'An already completed step cannot be applied twice'

Probe Host 'world-ui|close' | Out-Null
Check (Wait-HostTools 65 {
    foreach ($peer in 'Host','Client') { Probe $peer story-advance | Out-Null }
    (Probe Host 'server-operator|story-landing') -match 'landing=True scene=RuinedTemple'
}) 'The native follow-up records the scene ending for regrouping'
$end = Meeting Host
Probe Client 'scene-stop-button' | Out-Null
Check (Wait-HostTools 18 {
    (Probe Client 'server-operator|story-viewing') -match 'OP viewing=False'
}) 'The guest regains control before regrouping'
foreach ($peer in 'Host','Client') { Probe $peer 'move-body|0|-4' | Out-Null }
Probe Host 'server-operator|f4' | Out-Null
Check (Wait-HostTools 16 {
    $menu = Probe Host 'world-ui|inspect'
    if ($menu.Contains('<Regroup at scene end>')) { Probe Host 'server-operator|click|Regroup at scene end' | Out-Null }
    (Together $end (Meeting Host)) -and (Together $end (Meeting Client))
}) 'The regular host and guest can regroup at the recorded scene ending'

$leaving = '5_intro_graveyard_after_morgue'
Check (Wait-HostTools 12 {
    @('Host','Client' | Where-Object { (Probe $_ intro-skip-state) -notmatch 'control=True' }).Count -eq 0
}) 'Both players regain control after the regroup'
Check ((Probe Host "server-operator|recover-quest|$leaving") -match 'sent=True' -and
    (Probe Host 'server-operator|story-feedback') -match 'Finish the original objective') 'Generic recovery checks that the native objective has happened'
Probe Host "server-operator|record-missed-objective|$leaving" | Out-Null
Check ((Probe Host "story-quests|^$leaving`$") -match '=InProgress') 'The generic fixture leaves the observed objective in progress'
Probe Host "server-operator|recover-quest|$leaving" | Out-Null
Check (Wait-HostTools 15 {
    (Probe Host 'server-operator|story-feedback') -match 'Quest step advanced' -and
    (Probe Host "story-quests|^$leaving`$") -match '=Completed' -and (Probe Client "story-quests|^$leaving`$") -match '=Completed'
}) 'A normal host can retry a recorded native quest objective for both players'
