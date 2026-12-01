$built=Probe 0 'build-place|chest_rough'
$chest=[regex]::Match($built,'BUILD-PLACE \S+ (\S+)').Groups[1].Value
Check (-not [string]::IsNullOrEmpty($chest)) 'Native chest fixture is shared'
Start-Sleep -Seconds 3
for($i=0;$i -lt $PlayerCount;$i++){Probe $i "reliability-near|$chest" | Out-Null}
Start-Sleep -Seconds 5
Probe 0 "container-clear|$chest" | Out-Null
Probe 0 "container-add|$chest|nails_copper|1" | Out-Null
Start-Sleep -Seconds 3
$at=[DateTime]::UtcNow.AddSeconds(4).Ticks
for($i=1;$i -lt $PlayerCount;$i++){Probe $i "at|$at|tx-move|$chest|take|nails_copper|1|twice" | Out-Null}
Start-Sleep -Seconds 7
$sum=0
for($i=1;$i -lt $PlayerCount;$i++){$sum += [int][regex]::Match((Probe $i 'count|nails_copper'),'player=(\d+)').Groups[1].Value}
Check ($sum -eq 1) 'Simultaneous native chest clicks award the final item exactly once'
for($i=1;$i -lt $PlayerCount;$i++){Check ((Probe $i tx-state) -match 'busy=False') "Peer $i receives its transfer receipt"}
Probe 1 tx-repeat | Out-Null
Start-Sleep -Seconds 2
$sum=0
for($i=1;$i -lt $PlayerCount;$i++){$sum += [int][regex]::Match((Probe $i 'count|nails_copper'),'player=(\d+)').Groups[1].Value}
Check ($sum -eq 1) 'Replaying an already acknowledged withdrawal cannot grant it again'
Probe 1 'give|nails_copper|10' | Out-Null
Probe 1 "tx-move|$chest|put|nails_copper|5" | Out-Null
Start-Sleep -Seconds 3
Check ((Probe 0 "reliability-objects|chest_rough") -match $chest) 'The host retains the shared chest'
Check ((Probe 0 "reliability-chest|$chest") -match 'nails_copperx5') 'A guest deposit commits the requested quantity on the host'
Probe 1 'tx-give|0|nails_copper|2' | Out-Null
Start-Sleep -Seconds 3
Check ((Probe 0 'count|nails_copper') -match 'player=2 ') 'A guest gives items directly to the host'
Probe 0 'tx-give|1|nails_copper|1' | Out-Null
Start-Sleep -Seconds 3
Check ((Probe 0 'count|nails_copper') -match 'player=1 ') 'A host gives items directly to a guest'
Check ((Probe 0 'tx-stale-upload|1') -match 'STALE unchanged=True') 'A delayed old profile cannot undo a committed transfer'
Check ((Probe 1 'tx-menu|nails_copper') -match 'Give to Reliability0=True') 'The native item menu exposes nearby party gifts'
Check ((Probe 1 'tx-menu|nails_copper|primary') -match 'PRIMARY gives=False') 'A primary inventory click never gives an item away'
Probe 0 party-map-open | Out-Null
Start-Sleep -Seconds 3
$map=Probe 0 party-map-state
Check ([regex]::Matches($map,'GK2CoopMap_\d+=True').Count -eq ($PlayerCount-1)) 'The native map shows every other connected party member'
Probe 0 party-map-close | Out-Null
Probe 1 'party-go|TeleportTo|0' | Out-Null
Start-Sleep -Seconds 4
Check ((Probe 1 where) -match 'scene=RuinedTemple') 'Guest travel uses the host scene'
Probe 1 'party-go|Unstuck' | Out-Null
Start-Sleep -Seconds 5
Check ((Probe 1 where) -match 'WHERE [12]\.\d+ 2[12]\.\d+ scene=RuinedTemple') 'Unstuck returns the guest to the home waypoint'
Probe 1 "reliability-near|$chest" | Out-Null
Start-Sleep -Seconds 4
if($PlayerCount -ge 3){Probe 1 'tx-give|2|nails_copper|1' | Out-Null;Start-Sleep -Seconds 3;Check ((Probe 2 'count|nails_copper') -match 'player=[12] ') 'A guest gives items directly to another guest'}
$profileBefore=Probe 0 'tx-profile|1'
Probe 1 go-to-menu | Out-Null
Start-Sleep -Seconds 3
Probe 1 'menu-bootstrap|127.0.0.1|8897|Reliability1' | Out-Null
$limit=(Get-Date).AddSeconds(150)
do{Start-Sleep -Seconds 3;$joining=Probe 1 menu-status}while($joining -notmatch 'gameState=InGame' -and (Get-Date) -lt $limit)
Start-Sleep -Seconds 6
$limit=(Get-Date).AddSeconds(100)
do{Start-Sleep -Seconds 2;$restored=Probe 1 tx-state}while($restored -notmatch 'settled=True' -and (Get-Date) -lt $limit)
Check ((Probe 1 tx-state) -match 'busy=False') 'A returning guest settles after committed transfers'
$returnedId=[regex]::Match((Probe 1 party-state),'host=False id=(\d+) welcomed=True').Groups[1].Value
Check ((Probe 0 "tx-profile|$returnedId") -match 'revision=[1-9]') 'The host retains the guest transfer revision across reconnect'
$expected=[regex]::Match($profileBefore,'nails_copperx(\d+)').Groups[1].Value
Check ((Probe 1 'count|nails_copper') -match "player=$expected ") 'The returning guest restores the committed item quantity'
for($i=0;$i -lt $PlayerCount;$i++){Probe $i party-clear-intro | Out-Null}
Probe 0 'fight-start|fight_C1_1' | Out-Null
$limit=(Get-Date).AddSeconds(70)
do{Start-Sleep -Seconds 3;$combat=Probe 0 party-state}while($combat -notmatch 'active=True' -and (Get-Date) -lt $limit)
for($i=0;$i -lt $PlayerCount;$i++){Check ((Probe $i party-state) -match 'active=True') "Peer $i enters the shared arena"}
$target=[regex]::Match((Probe 0 party-spawn-target),'TARGET ([0-9a-fA-F-]+)').Groups[1].Value
Start-Sleep -Seconds 3
for($i=1;$i -lt $PlayerCount;$i++){Check ((Probe $i party-targets) -match "$target hp=1000") "Peer $i receives authoritative combat units"}
Probe 1 "party-near-target|$target" | Out-Null
Start-Sleep -Seconds 2
Probe 1 "party-hit|$target" | Out-Null
Start-Sleep -Seconds 2
Check ((Probe 0 party-targets) -match "$target hp=99[0-9]") 'A guest attack reaches the authoritative enemy'
# Run the real wave timeline, clearing enemies through native damage so it can finish.
# This isolates network/wave/result plumbing from the test driver's combat skill.
$limit=(Get-Date).AddSeconds(600);$won=$false
do{
    Probe 0 battle-sweep | Out-Null
    Start-Sleep -Seconds 3
    $outcome=Probe 0 battle-confirm
    if($outcome -match 'win confirmed'){$won=$true;break}
}while((Get-Date) -lt $limit)
Check $won 'The native wave encounter reaches its victory screen'
Start-Sleep -Seconds 5
for($i=0;$i -lt $PlayerCount;$i++){Check ((Probe $i party-state) -match 'active=False') "Peer $i exits the completed fight"}
