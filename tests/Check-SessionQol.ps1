function Wait-ForSessionUi([int]$seconds, [scriptblock]$condition) {
    $deadline = (Get-Date).AddSeconds($seconds)
    do {
        if (& $condition) { return $true }
        Start-Sleep -Milliseconds 300
    } while ((Get-Date) -lt $deadline)
    return $false
}

if ($PlayerCount -ne 3) { throw 'This scenario requires exactly three private peers.' }
$peers = 0,1,2
$saveInfo = Join-Path $evidence 'saves0\Steam_1.info'
$saveData = Join-Path $evidence 'saves0\Steam_1.dat'
$originalSaveTime = [IO.File]::GetLastWriteTimeUtc($saveInfo)
[IO.File]::SetLastWriteTimeUtc($saveInfo, [DateTime]::UtcNow.AddSeconds(-125))
foreach ($peer in $peers) { Probe $peer 'world-ui|click' | Out-Null }
foreach ($peer in $peers) {
    Check (Wait-ForSessionUi 5 { (Probe $peer 'world-ui|inspect') -match 'World saved 2 min ago' }) "Peer $peer sees the host save age"
}
Check ((Probe 1 'world-ui|choose|Save and quit') -match 'no Save and quit') 'Guests have no Save and quit button'
Probe 0 "shot|$evidence\save-menu.png" | Out-Null
foreach ($peer in $peers) { Probe $peer 'world-ui|close' | Out-Null }

Probe 0 'party-night-rule|Everyone' | Out-Null
foreach ($peer in $peers) { Probe $peer 'rest-energy|0' | Out-Null }
Probe 0 'rest-energy|1' | Out-Null
Probe 0 'party-sleep-save' | Out-Null
Probe 1 'sleep' | Out-Null
foreach ($peer in $peers) {
    Check (Wait-ForSessionUi 7 { (Probe $peer 'hud-ui') -match '2 of 3 asleep.*Waiting for Reliability2' }) "Peer $peer sees who is still awake"
}
Check ((Probe 1 'sleep-panel') -match '2 of 3 asleep.*Waiting for Reliability2') 'The wake panel also shows the shared waiting status'
Probe 2 "shot|$evidence\sleep-waiting.png" | Out-Null
Probe 1 'sleep-wake-button' | Out-Null
Check (Wait-ForSessionUi 7 { (Probe 2 'hud-ui') -match '1 of 3 asleep.*Reliability1.*Reliability2' }) 'Waking early updates the count and waiting names'

Probe 1 'sleep' | Out-Null
Probe 2 'sleep' | Out-Null
foreach ($peer in $peers) {
    Check (Wait-ForSessionUi 8 { (Probe $peer 'hud-ui') -match 'Restoring energy for Reliability1.*Reliability2' }) "Peer $peer sees whose energy is filling"
}
Probe 1 "shot|$evidence\sleep-resting.png" | Out-Null
Check (Wait-ForSessionUi 35 { (Probe 0 'rest-state') -match 'full=True.*local asleep=False' }) 'The host wakes after everyone is full'
foreach ($peer in $peers) {
    Check (Wait-ForSessionUi 8 { (Probe $peer 'hud-ui') -notmatch 'Restoring energy for|of 3 asleep' }) "Peer $peer clears the sleep status after rest"
    Probe $peer 'world-ui|click' | Out-Null
    Check (Wait-ForSessionUi 8 { (Probe $peer 'world-ui|inspect') -match 'World saved just now' }) "Peer $peer sees the new sleep save"
}
Check (([IO.File]::GetLastWriteTimeUtc($saveInfo)) -gt $originalSaveTime) 'Shared rest writes the native host save'

Probe 0 'world-ui|choose|World' | Out-Null
Start-Sleep -Milliseconds 400
Probe 0 'world-ui|choose|Save and quit' | Out-Null
Check (Wait-ForSessionUi 5 { (Probe 0 'world-ui|inspect') -match 'Everyone will disconnect' }) 'Save and quit asks for confirmation'
Probe 0 "shot|$evidence\save-confirm.png" | Out-Null
Probe 0 'world-ui|choose|Back' | Out-Null
Check (Wait-ForSessionUi 5 { (Probe 0 'world-ui|inspect') -match '\[World\].*<Save world>' }) 'Back returns from the confirmation to World while hosting'

Probe 0 'save-destination|block' | Out-Null
try {
    Probe 0 'world-ui|choose|Save and quit' | Out-Null
    Start-Sleep -Milliseconds 400
    Probe 0 'world-ui|choose|Save and quit' | Out-Null
    Check (Wait-ForSessionUi 10 { (Probe 0 'hud-ui') -match 'Could not save the world' }) 'A failed disk write gets a visible error'
    Check ((Probe 0 'game-state') -match 'InGame') 'A failed save keeps the host in the game'
} finally {
    Probe 0 'save-destination|restore' | Out-Null
}

$beforeQuit = [IO.File]::GetLastWriteTimeUtc($saveInfo)
Probe 0 'close-windows' | Out-Null
Probe 0 'world-ui|click' | Out-Null
Start-Sleep -Milliseconds 500
Probe 0 'world-ui|choose|World' | Out-Null
Start-Sleep -Milliseconds 400
Probe 0 'world-ui|choose|Save and quit' | Out-Null
Start-Sleep -Milliseconds 400
Probe 0 'world-ui|choose|Save and quit' | Out-Null
Check (Wait-ForSessionUi 18 { (Probe 0 'game-state') -match 'MainMenu' }) 'Save and quit returns the host to the main menu'
Check (([IO.File]::GetLastWriteTimeUtc($saveInfo)) -gt $beforeQuit -and
       ([IO.File]::GetLastWriteTimeUtc($saveData)) -gt $beforeQuit) 'Save and quit writes both parts of the host save'
foreach ($peer in 1,2) {
    Check (Wait-ForSessionUi 12 { (Probe $peer 'menu-status') -match '(?i)listening=False|connected=False' }) "Peer $peer disconnects when hosting ends"
}
