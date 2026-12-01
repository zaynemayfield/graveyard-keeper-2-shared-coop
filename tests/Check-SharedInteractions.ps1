# Invoked inside Verify-TutorialStart's isolated two-process fixture.
Probe Host 'party-rule|true' | Out-Null
Start-Sleep -Seconds 3
Check ((Probe Client party-state) -match 'leaderOnly=True') 'The inspiration test runs with leader-only story progression enabled'
$ready=Probe Host inspiration-ready
$inspiration=[regex]::Match($ready,'id=(\S+)').Groups[1].Value
Start-Sleep -Seconds 3
$inspirationBefore=Probe Host ('inspiration-state|'+$inspiration)
Probe Client ('inspiration-get|'+$inspiration) | Out-Null
Start-Sleep -Seconds 3
$inspirationAfter=Probe Host ('inspiration-state|'+$inspiration)
Check ($inspirationBefore -ne $inspirationAfter -and $inspirationAfter -match 'bought=[1-9]') 'Guest Get claims a completed inspiration under leader-only mode'
Check ((Probe Client ('inspiration-state|'+$inspiration)) -eq $inspirationAfter) 'Inspiration progress, experience and points agree on both peers'
Probe Client ('inspiration-get|'+$inspiration) | Out-Null
Start-Sleep -Seconds 2
Check ((Probe Host ('inspiration-state|'+$inspiration)) -eq $inspirationAfter) 'Repeating Get cannot claim an incomplete next level twice'
$perk=Probe Host talent-ready
$talent=[regex]::Match($perk,'id=(\S+)').Groups[1].Value
Start-Sleep -Seconds 3
Probe Client ('talent-get|'+$talent) | Out-Null
Start-Sleep -Seconds 3
Check ((Probe Host ('talent-state|'+$talent)) -match 'owned=1 perk=True') 'Guest perk purchase is validated and applied by the host'
Check ((Probe Client ('talent-state|'+$talent)) -eq (Probe Host ('talent-state|'+$talent))) 'The purchased perk and remaining points apply on the guest too'
$paidReady=Probe Host 'inspiration-ready|paid'
$paidId=[regex]::Match($paidReady,'id=(\S+)').Groups[1].Value
$price=[int][regex]::Match($paidReady,'price=(\d+)').Groups[1].Value
Probe Client ('give|faith|'+($price+10)) | Out-Null
Start-Sleep -Seconds 3
Probe Client ('inspiration-get|'+$paidId) | Out-Null
Start-Sleep -Seconds 3
Check ((Probe Host ('inspiration-state|'+$paidId)) -match 'bought=[1-9].*faith=0') 'A paid guest inspiration succeeds even though the host has no faith'
Check ((Probe Client ('inspiration-state|'+$paidId)) -match 'bought=[1-9].*faith=10') 'A paid guest claim charges exactly its own native faith price'
Check ((Probe Host personal-tools) -match 'hammer_0=0,shovel_0=0') 'The skipped opening does not award the later hammer and shovel early'
Probe Client personal-tools-acquire | Out-Null
Probe Client profile-upload-now | Out-Null
Start-Sleep -Seconds 6
Check ((Probe Host personal-tools) -match 'hammer_0=1,shovel_0=1') 'A guest tutorial hammer and shovel each give the host one personal copy'
Check ((Probe Client personal-tools) -match 'hammer_0=1,shovel_0=1') 'The original tool collector retains one copy of each tool'
foreach($peer in @('Host','Client')) {
    $collisions=Probe $peer player-collisions
    $match=[regex]::Match($collisions,'pairs=(\d+) ignored=(\d+)')
    Check ($match.Success -and [int]$match.Groups[1].Value -gt 0 -and $match.Groups[1].Value -eq $match.Groups[2].Value) ($peer+' ignores all solid collisions between player bodies')
}
Probe Host 'party-night-rule|Everyone' | Out-Null
Probe Client 'rest-energy|0.1|true' | Out-Null
Probe Host 'rest-energy|0.1|true' | Out-Null
Probe Client sleep | Out-Null
Start-Sleep -Seconds 3
Check ((Probe Client speed) -match 'SPEED 1 asleep=True') 'A guest can wait in bed while the host is awake without accelerating time'
Probe Client sleep-wake-button | Out-Null
Start-Sleep -Seconds 3
Check ((Probe Client sleep-state) -match 'control=True.*local asleep=False') 'The visible Wake up button releases the waiting guest and controls'
Check ((Probe Host speed) -match 'SPEED 1 asleep=False') 'Cancelling a waiting guest leaves the host at normal time'
Probe Host party-sleep-save | Out-Null
Start-Sleep -Seconds 3
Probe Host sleep-wake-button | Out-Null
Start-Sleep -Seconds 3
Check ((Probe Host sleep-state) -match 'control=True.*local asleep=False') 'The host can also leave a waiting bed'
foreach($peer in @('Host','Client')) { Probe $peer 'rest-energy|0|true' | Out-Null }
Probe Host party-sleep-save | Out-Null
Probe Client sleep | Out-Null
$deadline=(Get-Date).AddSeconds(10)
do { Start-Sleep -Milliseconds 500; $speed=Probe Host speed } while($speed -notmatch 'SPEED 50' -and (Get-Date) -lt $deadline)
Check ($speed -match 'SPEED 50 asleep=True') 'All sleeping players start accelerated shared rest'
Probe Client sleep-wake-button | Out-Null
Start-Sleep -Seconds 2
Check ((Probe Client speed) -match 'SPEED 1 asleep=False') 'A guest can cancel during accelerated rest'
Check ((Probe Host speed) -match 'SPEED 1 asleep=True') 'Early waking stops shared acceleration while other players remain in bed'
Probe Host 'time|0.4' | Out-Null
Probe Client sleep | Out-Null
$deadline=(Get-Date).AddSeconds(40)
do { Start-Sleep -Seconds 2; $rest=Probe Host rest-state } while($rest -notmatch 'local asleep=False' -and (Get-Date) -lt $deadline)
Check ($rest -match 'full=True tired=False.*local asleep=False') 'The host wakes with full energy and its tiredness removed'
Check ((Probe Client rest-state) -match 'full=True tired=False.*local asleep=False') 'The guest wakes with full energy and its tiredness removed'
Check ($rest -match 'time=0\.[4-9]') 'Shared rest ends with energy restored instead of waiting for next morning'
Check (@(Get-ChildItem (Join-Path $evidence saves0) -Filter '*.dat').Count -gt 0) 'The host retains its native sleep save'
Probe Host 'party-night-rule|Host' | Out-Null
foreach($peer in @('Host','Client')) { Probe $peer 'rest-energy|0|true' | Out-Null }
Probe Host party-sleep-save | Out-Null
$deadline=(Get-Date).AddSeconds(10)
do { Start-Sleep -Milliseconds 500; $speed=Probe Client speed } while($speed -notmatch 'asleep=True' -and (Get-Date) -lt $deadline)
Check ($speed -match 'asleep=True') 'The host sleep rule puts an awake guest to bed'
Probe Client sleep-wake-button | Out-Null
Start-Sleep -Seconds 3
Check ((Probe Client speed) -match 'SPEED 1 asleep=False') 'A guest can cancel host-requested sleep without being forced back into bed'
Probe Host sleep-wake-button | Out-Null
Start-Sleep -Seconds 2
Probe Client profile-upload-now | Out-Null
Probe Client go-to-menu | Out-Null
Start-Sleep -Seconds 4
Probe Client profile-test-new-key | Out-Null
$joinOffset=([string](Get-Content "$($paths[1])\BepInEx\LogOutput.log" -Raw)).Length
Probe Client 'menu-bootstrap|127.0.0.1|8897|LateTutorialGuest' | Out-Null
$deadline=(Get-Date).AddSeconds(130)
do {
    Start-Sleep -Seconds 3
    $joinLog=[string](Get-Content "$($paths[1])\BepInEx\LogOutput.log" -Raw)
    $joinLog=$joinLog.Substring([Math]::Min($joinOffset,$joinLog.Length))
} while($joinLog -notmatch 'Player profile: new player' -and (Get-Date) -lt $deadline)
Check ($joinLog -match 'Player profile: new player') 'A fresh player identity joins after the tutorial tools were earned'
Start-Sleep -Seconds 5
Check ((Probe Client personal-tools) -match 'hammer_0=1,shovel_0=1') 'A late player receives one earned hammer and shovel'
