$bodyPeers=@('Host','Client','Third') | Select-Object -First $PlayerCount
foreach($peer in $bodyPeers) { Probe $peer 'party-clear-intro|Event_04_Intro-Base' | Out-Null }
Probe Host 'teleport-wgo|tp_RT_home_exit' | Out-Null
Start-Sleep -Seconds 4
# Complete the actual home visit first: it positions Larry for the wake-up dialogue.
$homeDeadline=(Get-Date).AddSeconds(50)
do {
    foreach($peer in $bodyPeers) { Probe $peer story-advance | Out-Null }
    Start-Sleep -Seconds 1
    $homeState=Probe Host intro-skip-state
} while($homeState -notmatch '4_intro_base_home=Completed' -and (Get-Date) -lt $homeDeadline)
Check ($homeState -match '4_intro_base_home=Completed') 'The guide finishes the native home visit before sleeping'
Start-Sleep -Seconds 2
Probe Host 'party-night-rule|Host' | Out-Null
Probe Host party-sleep-save | Out-Null
$wakeDeadline=(Get-Date).AddSeconds(40)
do {
    foreach($peer in $bodyPeers) { Probe $peer story-advance | Out-Null }
    Start-Sleep -Seconds 1
    $donkeyState=Probe Host 'wgo-count|npc_donkey'
} while($donkeyState -notmatch 'npc_donkey=1' -and (Get-Date) -lt $wakeDeadline)
Check ((Probe Host intro-skip-state) -match '4_intro_base_home=Completed') 'The skipped start continues through the native home visit and first sleep'
Check ((Probe Host 'wgo-count|npc_donkey') -match 'npc_donkey=1') 'The native wake-up creates one donkey on the host'
foreach($peer in $bodyPeers) { Probe $peer 'party-clear-intro|Event_04_Intro-Base' | Out-Null }
Probe Host 'teleport-wgo|tp_RT_morgue_enter' | Out-Null
Start-Sleep -Seconds 4
$deliveryBefore=Probe Host body-count
$deliveryBaseCount=@(($deliveryBefore -replace '^body-count\s*','' -replace '^BODIES\s*','').Trim().Split(',') | Where-Object {$_}).Count
Probe Host 'quest-start|5_intro_graveyard_come' | Out-Null
$deadline=(Get-Date).AddSeconds(45)
do {
    foreach($peer in $bodyPeers) { Probe $peer story-advance | Out-Null }
    Start-Sleep -Seconds 1
    $deliveryState=Probe Host body-count
    $deliveryCount=@(($deliveryState -replace '^body-count\s*','' -replace '^BODIES\s*','').Trim().Split(',') | Where-Object {$_}).Count
} while($deliveryCount -le $deliveryBaseCount -and (Get-Date) -lt $deadline)
Start-Sleep -Seconds 5
$deliveryState=Probe Host body-count
$deliveryCount=@(($deliveryState -replace '^body-count\s*','' -replace '^BODIES\s*','').Trim().Split(',') | Where-Object {$_}).Count
Check ($deliveryCount -eq ($deliveryBaseCount+1)) 'One native donkey delivery creates exactly one new corpse with three players'
Check ((Probe Client body-count) -eq $deliveryState -and (Probe Third body-count) -eq $deliveryState) 'Both viewers see the same corpse identifiers instead of generating more deliveries'
