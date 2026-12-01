# Dot-sourced after native host/guest startup. All state lives in this run's private saves.
for($i=0;$i -lt $PlayerCount;$i++){Probe $i close-windows | Out-Null}
function NailsTotal {
    $sum=0
    for($peer=0;$peer -lt $PlayerCount;$peer++){$sum += [int][regex]::Match((Probe $peer 'count|nails_copper'),'player=(\d+)').Groups[1].Value}
    $sum += [int][regex]::Match((Probe 0 'drop-count|nails_copper'),'nails_copper=(\d+)').Groups[1].Value
    return $sum
}
Probe 0 'give|nails_copper|2' | Out-Null
$beforeOverflow=NailsTotal
Probe 1 tx-arm-overflow | Out-Null
Probe 0 'tx-give|1|nails_copper|2' | Out-Null
Start-Sleep -Seconds 6
$hostLog=Get-Content (Join-Path $paths[0] 'BepInEx\LogOutput.log') -Raw
Check ($hostLog -match 'Transfer overflow: host dropped 2 nails_copper') 'The host creates overflow only after committing the recipient receipt'
Check ((Probe 1 tx-state) -match 'busy=False') 'An overflow delivery does not leave the recipient waiting'
Check ((NailsTotal) -eq $beforeOverflow) 'Overflow conserves the total across bags and shared drops'
Probe 0 party-map-open | Out-Null
Start-Sleep -Seconds 2
Check ((Probe 0 party-map-state) -match 'GK2CoopMap_1=True') 'Native map markers render in a normal graphics player'
Probe 0 ('shot|'+(Join-Path $evidence party-map.png)) | Out-Null
Probe 0 party-map-close | Out-Null
Probe 0 'give|nails_copper|5' | Out-Null
Probe 1 'give|nails_copper|5' | Out-Null
Check ((Probe 1 'tx-menu|nails_copper|primary') -match 'PRIMARY gives=False') 'Primary inventory clicks keep their normal action'
Check ((Probe 1 'tx-menu|nails_copper') -match 'Give to Reliability0=True') 'The explicit native context menu offers gifts'

# A synthetic payload in a real corpse inventory isolates the nested native move path.
$table=Probe 0 'repair-fixture|autopsy_table_1'
$tableId=[regex]::Match($table,'REPAIR ([0-9a-f-]+)').Groups[1].Value
Probe 0 "tx-nested-fixture|$tableId" | Out-Null
Start-Sleep -Seconds 3
Probe 1 "reliability-near|$tableId" | Out-Null
Start-Sleep -Seconds 3
Probe 1 "work-lock|interact|$tableId" | Out-Null
Start-Sleep -Seconds 2
$nestedBefore=[int][regex]::Match((Probe 1 'count|nails_copper'),'player=(\d+)').Groups[1].Value
$nestedMove=Probe 1 "tx-nested-move|$tableId|take|nails_copper|1"
Start-Sleep -Seconds 4
$nestedAfter=[int][regex]::Match((Probe 1 'count|nails_copper'),'player=(\d+)').Groups[1].Value
Check ($nestedMove -match 'busy=False' -and $nestedAfter -eq $nestedBefore) 'Autopsy contents require the native extraction action'
$hostCorpse=Probe 0 "inv|$tableId"
$guestCorpse=Probe 1 "inv|$tableId"
Check ((($hostCorpse -split "`n" | Where-Object {$_ -match '^  '}) -join "`n") -eq (($guestCorpse -split "`n" | Where-Object {$_ -match '^  '}) -join "`n")) 'Both peers keep the authoritative corpse contents'
Probe 1 'work-lock|close' | Out-Null

$fixture=Probe 1 repair-fixture
$repair=[regex]::Match($fixture,'REPAIR ([0-9a-f-]+)').Groups[1].Value
Check (-not [string]::IsNullOrEmpty($repair)) 'A real repairable object is shared with its native definition'
Start-Sleep -Seconds 3
Probe 1 "reliability-near|$repair" | Out-Null
Probe 0 'teleport-wgo|scene:Prison' | Out-Null
Start-Sleep -Seconds 5
Check ((Probe 0 where) -match 'scene=Prison') 'The host is in a different game scene while the guest repairs'
Probe 1 "finish|$repair|repair_power_switch_table_broken" | Out-Null
Start-Sleep -Seconds 4
Check ((Probe 1 "repair-state|$repair") -match "REPAIR $repair power_switch_table ") 'The guest repair retains its canonical object identity'
Check ((Probe 0 "repair-state|$repair") -match "REPAIR $repair power_switch_table ") 'The repair reaches host world data while the host is in another scene'
Probe 0 "reliability-near|$repair" | Out-Null
Start-Sleep -Seconds 4
Check ((Probe 0 "repair-state|$repair") -match 'power_switch_table view=True') 'Returning to the repaired area loads its finished view'

Probe 1 go-to-menu | Out-Null
Start-Sleep -Seconds 3
Probe 1 'menu-bootstrap|127.0.0.1|8897|Reliability1' | Out-Null
$limit=(Get-Date).AddSeconds(150)
do{Start-Sleep -Seconds 3;$loading=Probe 1 menu-status}while($loading -notmatch 'gameState=InGame' -and (Get-Date) -lt $limit)
$limit=(Get-Date).AddSeconds(100)
do{Start-Sleep -Seconds 2;$loaded=Probe 1 tx-state}while($loaded -notmatch 'settled=True' -and (Get-Date) -lt $limit)
Check ((Probe 1 "repair-state|$repair") -match "REPAIR $repair power_switch_table ") 'A reconnect restores the completed repair under the same identity'

Probe 0 'fire-script-event|Event_124_Village_Money|124_village_money_chest_1' | Out-Null
Start-Sleep -Seconds 4
Write-Output (Probe 1 scene-share)
Probe 1 ('shot|'+(Join-Path $evidence scene-owner.png)) | Out-Null
# Leave the native source running but expire its viewer heartbeat to exercise recovery
# without killing a game or fabricating quest completion.
Probe 1 scene-expire-owner | Out-Null
Start-Sleep -Seconds 2
Check ((Probe 1 scene-share) -match 'stopped=[1-9]') 'An unresponsive scene owner releases the guest replay'
for($i=0;$i -lt $PlayerCount;$i++){Probe $i 'party-clear-intro|Event_124_Village_Money' | Out-Null}

if($PlayerCount -ge 3){
    for($i=0;$i -lt $PlayerCount;$i++){Probe $i "reliability-near|$repair" | Out-Null}
    Start-Sleep -Seconds 4
    # Opposing gifts are submitted in the same frame on two independent players.
    Probe 2 'give|nails_copper|5' | Out-Null
    $beforeOpposing=NailsTotal
    $firstId=[regex]::Match((Probe 1 party-state),'host=False id=(\d+) welcomed=True').Groups[1].Value
    $secondId=[regex]::Match((Probe 2 party-state),'host=False id=(\d+) welcomed=True').Groups[1].Value
    $start=[DateTime]::UtcNow.AddSeconds(4).Ticks
    Probe 1 "at|$start|tx-give|$secondId|nails_copper|2" | Out-Null
    Probe 2 "at|$start|tx-give|$firstId|nails_copper|2" | Out-Null
    Start-Sleep -Seconds 9
    Check ((Probe 1 tx-state) -match 'busy=False') 'The first simultaneous giver settles'
    Check ((Probe 2 tx-state) -match 'busy=False') 'The second simultaneous giver settles'
    Check ((NailsTotal) -eq $beforeOpposing) 'Opposing gifts conserve every item while reservations overlap'
}
