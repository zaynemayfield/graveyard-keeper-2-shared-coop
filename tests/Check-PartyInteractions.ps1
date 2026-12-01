# Three actual processes; no live installation or personal save writes.
$partyPeers=@('Host','Client','Third') | Select-Object -First $PlayerCount
Probe Host 'party-rule|true' | Out-Null
$paidReady=Probe Host 'inspiration-ready|paid'
$paidId=[regex]::Match($paidReady,'id=(\S+)').Groups[1].Value
$paidLevel=[int][regex]::Match($paidReady,'level=(\d+)').Groups[1].Value
$paidPrice=[int][regex]::Match($paidReady,'price=(\d+)').Groups[1].Value
Probe Client ('give|faith|'+($paidPrice+10)) | Out-Null
Start-Sleep -Seconds 3
Probe Client ('inspiration-get|'+$paidId) | Out-Null
Start-Sleep -Seconds 3
Check ((Probe Host ('inspiration-state|'+$paidId)) -match 'bought=[1-9]') 'A guest paid inspiration is accepted by the host'
Check ((Probe Third ('inspiration-state|'+$paidId)) -match 'bought=[1-9]') 'The same claim reaches the third player'
$claimState=Probe Host ('inspiration-state|'+$paidId)
Probe Client ('give|faith|'+$paidPrice) | Out-Null
Probe Client ('inspiration-stale|'+$paidId+'|'+$paidLevel) | Out-Null
Start-Sleep -Seconds 3
Check ((Probe Host ('inspiration-state|'+$paidId)) -eq $claimState) 'An already claimed inspiration level cannot award experience twice'
Check ((Probe Client ('inspiration-state|'+$paidId)) -match ('faith='+($paidPrice+10)+'$')) 'A stale Get request refunds exactly the reserved faith'
Probe Client personal-tools-acquire | Out-Null
Probe Client profile-upload-now | Out-Null
Start-Sleep -Seconds 5
foreach($peer in $partyPeers) { Check ((Probe $peer personal-tools) -match 'hammer_0=1,shovel_0=1') ($peer+' has one personal hammer and shovel') }
Probe Host 'party-night-rule|Everyone' | Out-Null
foreach($peer in $partyPeers) { Probe $peer 'rest-energy|0|true' | Out-Null }
Probe Host party-sleep-save | Out-Null
Probe Client sleep | Out-Null
Start-Sleep -Seconds 3
Check ((Probe Host speed) -match 'SPEED 1 asleep=True') 'Shared rest waits for the third connected player'
Probe Third sleep | Out-Null
$deadline=(Get-Date).AddSeconds(35)
do { Start-Sleep -Seconds 2; $restState=Probe Host rest-state } while($restState -notmatch 'local asleep=False' -and (Get-Date) -lt $deadline)
foreach($peer in $partyPeers) { Check ((Probe $peer rest-state) -match 'full=True tired=False.*local asleep=False') ($peer+' wakes fully rested with tiredness removed') }
foreach($peer in $partyPeers) { Probe $peer 'teleport-wgo|builder_yard' | Out-Null }
Start-Sleep -Seconds 4
. "$PSScriptRoot\Check-BodyDelivery.ps1"
