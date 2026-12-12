function Leader-Id([string]$Peer) {
    [regex]::Match((Probe $Peer party-state), '\bid=(\d+)').Groups[1].Value
}
function Same-Landing([string]$First, [string]$Second) {
    $pattern = 'scene=(\S+) x=(-?\d+\.\d+)'
    $a = [regex]::Match($First, $pattern)
    $b = [regex]::Match($Second, $pattern)
    $culture = [Globalization.CultureInfo]::InvariantCulture
    $a.Success -and $b.Success -and $a.Groups[1].Value -eq $b.Groups[1].Value -and
        [Math]::Abs([double]::Parse($a.Groups[2].Value, $culture) - [double]::Parse($b.Groups[2].Value, $culture)) -lt 0.3
}

$first = Leader-Id Client
$second = Leader-Id Third
Assert ($first -and $second -and $first -ne $second) 'Expected two distinct play clients.'
Wait-For 10 'assignment to the first guest' {
    (Probe Client story-leader) -eq "LEADER id=$first restricted=False" -and
    (Probe Third story-leader) -eq "LEADER id=$first restricted=True"
}
Record 'PASS headless server elects the first guest as the one story leader'

$transition = Probe Third party-quest-probe
$questId = [regex]::Match($transition, 'QUEST (\S+)').Groups[1].Value
Assert ($questId -and $transition -match 'before=Available after=Available') 'The follower advanced a local quest.'
Assert ((Probe Client "party-quest-probe|$questId") -match 'before=Available after=Awaiting') 'The story leader could not advance the quest.'
Wait-For 10 'leader quest transition on server and follower' {
    (Probe Host "story-quests|^$questId$") -match '=Awaiting$' -and
    (Probe Third "story-quests|^$questId$") -match '=Awaiting$'
}
Record 'PASS the story leader advances the quest on the dedicated server and the follower'

$grant = & $launcher -Action GrantOperator -Operator FirstGuest -Permissions Save -ConfigPath $config
Wait-For 10 'owner pairing to be processed' { !(Test-Path -LiteralPath "$config.operator-command") }
Set-Content -LiteralPath (Join-Path $evidence 'Client/pairing-test.txt') -Value $grant.PairingCode
Remove-Variable grant
Wait-For 15 'operator challenge' { (Probe Client 'server-operator|state') -eq 'OP available=True operator=False' }
Probe Client 'server-operator|pair' | Out-Null
Wait-For 10 'save permission' { (Probe Client 'server-operator|permissions') -eq 'OP permissions=1' }
Assert ((Probe Client "server-operator|story-leader-without-permission|$second") -eq 'OP sent=True') 'Expected signed request.'
Start-Sleep -Seconds 2
Assert ((Probe Third story-leader) -eq "LEADER id=$first restricted=True") 'A save-only operator changed the leader.'
Set-ClientPermissions 'ManagePlayers' 4

$script = 'Event_05_Intro-Graveyard'
$event = "fire-script-event|$script|5_intro_graveyard_autopsy_12"
foreach ($peer in 'Client','Third') {
    Probe $peer close-windows | Out-Null
    Probe $peer 'teleport-wgo|npc_head_of_the_village' | Out-Null
}
Start-Sleep -Seconds 5
Probe Third $event | Out-Null
Start-Sleep -Seconds 2
Assert ((Probe Third scene-share) -match 'announced=0' -and (Probe Third intro-skip-state) -match 'control=True') 'The follower started their own autopsy scene.'
Probe Client $event | Out-Null
Wait-For 12 'one autopsy replay on the follower' {
    (Probe Client scene-share) -match "owning=$script" -and
    (Probe Third scene-share) -match "replays=1.*watching=FirstGuest:$script"
}
Probe Client 'server-operator|menu|ServerPlayers' | Out-Null
Choose-OperatorButton 'Make SecondGuest story leader'
Start-Sleep -Seconds 2
Assert ((Probe Third story-leader) -eq "LEADER id=$first restricted=True") 'The story leader changed during a scene.'
Record 'PASS only the designated guest starts the native autopsy scene, the nearby follower plays one replay, and an active scene keeps its owner'

foreach ($peer in 'Client','Third') { Probe $peer "party-clear-intro|$script" | Out-Null }
Probe Client close-windows | Out-Null
Probe Third 'teleport-wgo|autopsy_table_1' | Out-Null
Start-Sleep -Seconds 5
$observerStartingPosition = Probe Third scene-teleport-position
$ending = Probe Client scene-teleport-position
Assert (!(Same-Landing $observerStartingPosition $ending)) 'The observer needs to begin away from the leader.'
Probe Third 'scene-test-offer|ask' | Out-Null
Probe Client 'scene-teleport-fixture|8101|offer' | Out-Null
Wait-For 4 'endpoint offer' { (Probe Third scene-share) -match 'Follow FirstGuest when the scene ends' }
Start-Sleep -Seconds 6
Assert (Same-Landing $observerStartingPosition (Probe Third scene-teleport-position)) 'The observer was teleported into the scene.'
Probe Client 'scene-teleport-fixture|8101|completed' | Out-Null
Wait-For 12 'one trip to the completed scene' { Same-Landing $ending (Probe Third scene-teleport-position) }
Assert ((Probe Third scene-share) -match 'replays=1') 'The observer replayed the scene from the start.'
Probe Third 'teleport-wgo|autopsy_table_1' | Out-Null
Start-Sleep -Seconds 5
$observerStartingPosition = Probe Third scene-teleport-position
Probe Client 'scene-teleport-fixture|8102|offer' | Out-Null
Wait-For 4 'second endpoint offer' { (Probe Third scene-share) -match 'Follow FirstGuest when the scene ends' }
Assert ((Probe Third 'scene-answer|decline') -match 'answered decline') 'The observer could not opt out.'
Probe Client 'scene-teleport-fixture|8102|completed' | Out-Null
Start-Sleep -Seconds 4
Assert (Same-Landing $observerStartingPosition (Probe Third scene-teleport-position)) 'The observer moved despite declining.'
Record 'PASS distant observer travels only to the completed scene, and can decline without moving'

Probe Client 'server-operator|menu|ServerPlayers' | Out-Null
Choose-OperatorButton 'Make SecondGuest story leader'
Wait-For 10 'operator changed leader' {
    (Probe Client story-leader) -eq "LEADER id=$second restricted=True" -and
    (Probe Third story-leader) -eq "LEADER id=$second restricted=False"
}
Probe Third menu-disconnect | Out-Null
Wait-For 12 'automatic reassignment after the leader disconnects' {
    (Probe Client story-leader) -eq "LEADER id=$first restricted=False"
}
Record 'PASS permission-gated reassignment and automatic failover when the leader disconnects'
Capture 'story-leader'
Stop-Server
