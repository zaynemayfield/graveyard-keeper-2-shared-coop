if($PlayerCount -lt 3){throw 'Stability checks require a host and two guests'}
for($i=0;$i -lt 3;$i++){Probe $i close-windows | Out-Null}

function Until([int]$seconds,[scriptblock]$condition){
    $until=(Get-Date).AddSeconds($seconds)
    do{if(& $condition){return $true};Start-Sleep -Milliseconds 500}while((Get-Date) -lt $until)
    return $false
}

Probe 1 'stability-flow|false' | Out-Null
Probe 2 'stability-flow|false' | Out-Null
Probe 0 'stability-sequence|first' | Out-Null
Check (Until 8 { (Probe 1 'stability-sequence-state') -match 'waiting=8102:False.*missed=8101:True' }) 'A late end only finishes the matching scene instance'
Probe 0 'stability-end-second' | Out-Null
Check (Until 8 { (Probe 1 'stability-sequence-state') -match 'missed=8102:True' }) 'The busy guest retains the latest host landing'
Probe 1 'stability-flow|true' | Out-Null
Probe 2 'stability-flow|true' | Out-Null
Check (Until 8 { (Probe 1 'stability-sequence-state') -match 'missed=none' }) 'The guest applies the deferred landing after releasing its input lock'
Check ((Probe 1 'scene-share') -match 'returned=[1-9]') 'The deferred landing uses normal scene return'

$table=[regex]::Match((Probe 0 'repair-fixture|autopsy_table_1'),'REPAIR ([0-9a-f-]+)').Groups[1].Value
Probe 0 "tx-nested-fixture|$table" | Out-Null
Probe 1 "reliability-near|$table" | Out-Null
Probe 2 "reliability-near|$table" | Out-Null
Start-Sleep -Seconds 3
Check ((Probe 1 "inv|$table") -match 'nails_copper') 'Both guests receive the table contents before the ownership race'
Probe 1 "tx-nested-move|$table|take|nails_copper|1" | Out-Null
Check ((Probe 1 'count|nails_copper') -match 'player=0') 'An autopsy edit without host permission cannot take the nested item'
foreach ($peer in 1,2) { Probe $peer "work-lock|interact|$table" | Out-Null }
Check (Until 8 {
    (Probe 1 "corpse-fixture|table-state|$table") -match 'window=True' -and
    (Probe 2 "corpse-fixture|table-state|$table") -match 'window=True'
}) 'Both guests can open the same autopsy table'
foreach ($peer in 1,2) { Probe $peer 'work-lock|close' | Out-Null }

$chest=[regex]::Match((Probe 0 'repair-fixture|chest_rough'),'REPAIR ([0-9a-f-]+)').Groups[1].Value
Probe 1 "reliability-near|$chest" | Out-Null
Probe 1 'give|nails_copper|2' | Out-Null
$initial=[int][regex]::Match((Probe 1 'count|nails_copper'),'player=(\d+)').Groups[1].Value
Probe 0 'stability-hold-transfer|true' | Out-Null
Check ((Probe 1 "tx-move|$chest|put|nails_copper|1") -match 'busy=True') 'The guest reserves the item during a delayed transfer'
Check (Until 10 { (Probe 0 'recovery-state') -match 'Waiting for item receipts|No pending operations' }) 'The host remains responsive while the guest retries'
Check (Until 24 { (Probe 1 'tx-state') -match 'busy=False' }) 'The guest unlocks inventory after the host confirms cancellation'
Check ((Probe 1 'count|nails_copper') -match "player=$initial\b") 'Cancellation restores exactly the reserved item'
Check ((Probe 0 "inv|$chest") -notmatch 'nails_copper') 'The cancelled deposit never changes the host chest'
Probe 0 'stability-hold-transfer|false' | Out-Null
Probe 1 tx-repeat | Out-Null
Start-Sleep -Seconds 2
Check ((Probe 0 "inv|$chest") -notmatch 'nails_copper') 'A late retry cannot execute a cancelled ticket'
Probe 0 'stability-hold-receipt|true' | Out-Null
Check ((Probe 1 "tx-move|$chest|put|nails_copper|1") -match 'busy=True') 'Inventory can start a fresh transfer after recovery'
Check (Until 9 { (Probe 0 recovery-state) -match 'Waiting for item receipts: Reliability1 \([1-9][0-9]* s\)' }) 'Host recovery shows how long the committed receipt has been waiting'
Start-Sleep -Seconds 12
Check ((Probe 0 "inv|$chest") -match 'nails_copperx1') 'Receipt retries leave one committed item in the chest'
Probe 0 'stability-hold-receipt|false' | Out-Null
Check (Until 8 { (Probe 1 'tx-state') -match 'busy=False' }) 'The fresh transfer receives a committed receipt'
Check ((Probe 1 'count|nails_copper') -match ('player=' + ($initial-1) + '\b')) 'A replayed receipt does not refund the committed deposit'

Probe 0 'pause-coop|click|entry' | Out-Null
Start-Sleep -Seconds 1
Probe 0 'pause-coop|choose|Help & Recovery' | Out-Null
Start-Sleep -Milliseconds 400
Probe 0 'pause-coop|choose|Export diagnostics' | Out-Null
Check (Until 8 { (Probe 0 'pause-coop') -match 'Open diagnostics folder.*Copy report path' }) 'Export displays both report shortcuts'
Probe 0 'pause-coop|choose|Back' | Out-Null
Start-Sleep -Milliseconds 400
Probe 0 'pause-coop|choose|Close' | Out-Null

for($i=1;$i -lt 3;$i++){Probe $i go-to-menu | Out-Null}
Check (Until 50 { ((Probe 1 menu-status) -match 'gameState=MainMenu') -and ((Probe 2 menu-status) -match 'gameState=MainMenu') }) 'Both guests leave to rejoin together'
Probe 0 'stability-hold-bootstrap|true' | Out-Null
$at=[DateTime]::UtcNow.AddSeconds(4).Ticks
Probe 1 "at|$at|menu-bootstrap|127.0.0.1|8897|Reliability1" | Out-Null
Probe 2 "at|$at|menu-bootstrap|127.0.0.1|8897|Reliability2" | Out-Null
Check (Until 16 { (Probe 0 recovery-state) -match 'Queue position 1 \([0-9]+ s\)' }) 'Simultaneous joins show queue position and elapsed time'
Probe 0 'stability-sequence|rejoin' | Out-Null
Probe 0 'stability-hold-bootstrap|false' | Out-Null
Check (Until 140 {
    ((Probe 1 menu-status) -match 'gameState=InGame') -and ((Probe 2 menu-status) -match 'gameState=InGame') -and
    ((Probe 1 tx-state) -match 'settled=True') -and ((Probe 2 tx-state) -match 'settled=True')
}) 'Both queued guests reconnect and restore their profiles'
for($i=1;$i -lt 3;$i++){
    $guestLog=Get-Content (Join-Path $paths[$i] 'BepInEx/LogOutput.log') -Raw
    Check ($guestLog -match 'ReconnectHost offers Event_124_Village_Money') "Reconnected guest $i receives the active scene"
}
Probe 0 'stability-end-second|8103' | Out-Null
Start-Sleep -Seconds 3

# Withhold acknowledgements entirely for the first arrival. The second guest should
# move up as soon as the real host timeout removes the stalled copy.
for($i=1;$i -lt 3;$i++){Probe $i go-to-menu | Out-Null}
Check (Until 50 { ((Probe 1 menu-status) -match 'gameState=MainMenu') -and ((Probe 2 menu-status) -match 'gameState=MainMenu') }) 'Both guests return to the menu for the stalled-copy check'
Probe 0 'stability-hold-bootstrap|true' | Out-Null
Probe 1 'menu-bootstrap|127.0.0.1|8897|Reliability1' | Out-Null
Check (Until 16 { (Probe 0 recovery-state) -match 'Sending world to' }) 'The first guest starts receiving the held world copy'
Probe 2 'menu-bootstrap|127.0.0.1|8897|Reliability2' | Out-Null
Check (Until 16 { (Probe 0 recovery-state) -match 'Queue position 1' }) 'The second guest waits behind the stalled copy'
$hostLog=Join-Path $paths[0] 'BepInEx/LogOutput.log'
Check (Until 32 { (Get-Content $hostLog -Raw) -match 'Expired a world copy with no acknowledged progress' }) 'A stalled world copy expires at the host'
Probe 0 'stability-hold-bootstrap|false' | Out-Null
Check (Until 115 { ((Probe 2 menu-status) -match 'gameState=InGame') -and ((Probe 2 tx-state) -match 'settled=True') }) 'The queued guest loads successfully after the stalled copy expires'
