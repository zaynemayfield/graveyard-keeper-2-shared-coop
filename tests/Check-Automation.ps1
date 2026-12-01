for($i=0;$i -lt $PlayerCount;$i++){Probe $i close-windows | Out-Null}
$f=Probe 1 'repair-fixture|furnace_1'
$station=[regex]::Match($f,'REPAIR ([0-9a-f-]+)').Groups[1].Value
# Unlock the actual native glass recipe and supply its mastery on isolated test saves.
for($i=0;$i -lt 12;$i++){Probe 0 learn | Out-Null}
foreach($branch in 'talent_orange','talent_red','talent_green','talent_yellow','talent_blue'){Probe 0 "party-talent-value|$branch|10" | Out-Null}
Start-Sleep -Seconds 3
Probe 1 "reliability-near|$station" | Out-Null
Probe 0 "container-add|$station|sand|3" | Out-Null
Probe 0 "container-add|$station|fire|10" | Out-Null
Probe 0 'teleport-wgo|scene:Prison' | Out-Null
Start-Sleep -Seconds 4
Check ((Probe 0 where) -match 'scene=Prison') 'The host is elsewhere when the guest explicitly starts production'
$stockDeadline=(Get-Date).AddSeconds(15)
do {
    $guestStock=Probe 1 "inv|$station"
    if($guestStock -match 'sandx3' -and $guestStock -match 'firex10'){break}
    Start-Sleep -Milliseconds 350
} while((Get-Date) -lt $stockDeadline)
Check ($guestStock -match 'sandx3' -and $guestStock -match 'firex10') 'The guest has received the shared furnace stock'
Check ((Probe 1 "start-craft|$station|glass") -match 'check=OK started=True') 'The guest uses the native Start craft action'
$limit=(Get-Date).AddSeconds(25)
do{Start-Sleep -Seconds 2;$h=Probe 0 stations;$line=($h -split "`n" | Where-Object {$_ -match $station}) -join ''}while($line -notmatch 'status=(Started|ReadyToFinishAutoCraft|Finished|WaitingForWorkerPickUp)' -and (Get-Date) -lt $limit)
Check ($line -match 'status=(Started|ReadyToFinishAutoCraft|Finished|WaitingForWorkerPickUp)') 'The host starts the guest automatic recipe instead of leaving it queued'
$limit=(Get-Date).AddSeconds(120)
do{Start-Sleep -Seconds 5;$h=Probe 0 stations;$line=($h -split "`n" | Where-Object {$_ -match $station}) -join ''}while($line -notmatch 'status=(ReadyToFinishAutoCraft|Finished|WaitingForWorkerPickUp)' -and (Get-Date) -lt $limit)
Check ($line -match 'status=(ReadyToFinishAutoCraft|Finished|WaitingForWorkerPickUp)') 'Native automatic production reaches completion while the host is elsewhere'
$c=Probe 1 stations
$clientLine=($c -split "`n" | Where-Object {$_ -match $station}) -join ''
Check ($line -eq $clientLine) 'The guest sees the same completed production state'
Check ((Probe 0 "inv|$station") -notmatch '(sand|fire)x') 'Automatic production consumes its station ingredients once'

$chest=Probe 1 'repair-fixture|chest_rough'
$chestId=[regex]::Match($chest,'REPAIR ([0-9a-f-]+)').Groups[1].Value
Start-Sleep -Seconds 2
Probe 0 "container-add|$chestId|nails_copper|1" | Out-Null
Start-Sleep -Seconds 2
Check ((Probe 1 "tx-move|$chestId|take|nails_copper|1") -match 'busy=True') 'Root chest moves still use host approval'
Start-Sleep -Seconds 3
Check ((Probe 1 tx-state) -match 'busy=False.*nails_copperx1') 'The approved root chest item reaches the guest exactly once'
