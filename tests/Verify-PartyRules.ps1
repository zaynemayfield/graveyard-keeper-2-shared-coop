[CmdletBinding()]
param([int]$BootSeconds = 240, [ValidateRange(2,3)][int]$PlayerCount = 3, [switch]$Extended, [switch]$InteractionsOnly, [switch]$BodyOnly, [switch]$Hold)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
. "$PSScriptRoot\GameplayProbe\TestSafety.ps1"
$paths = @((Join-Path $root 'testbed\GK2Coop-FullHost'), (Join-Path $root 'testbed\GK2Coop-FullClient'))
if ($PlayerCount -eq 3) { $paths += Join-Path $root 'testbed\GK2Coop-Third'; $env:GK2COOP_TEST_THIRD_PATH = $paths[2] }
foreach ($path in $paths) { Assert-TestInstall $path }
if (@(Get-TestGameProcesses $paths).Count) { throw 'Test copies are already running.' }
$resultPath = Join-Path $root ('artifacts\party-' + (Get-Date -Format 'yyyyMMdd-HHmmss'))
New-Item -ItemType Directory -Path $resultPath -Force | Out-Null
$prefs = Save-GamePrefs
$realSaveFolder = Join-Path $env:USERPROFILE 'AppData\LocalLow\Lazy Bear Games\Graveyard Keeper 2'
function Save-Fingerprint {
    if (Test-Path -LiteralPath $realSaveFolder) {
        Get-ChildItem -LiteralPath $realSaveFolder -File | Where-Object { $_.Extension -in '.dat','.info' } |
            Get-FileHash | Sort-Object Path | ForEach-Object { $_.Path + ':' + $_.Hash }
    }
}
$before = @(Save-Fingerprint)
$started = @()
function Probe([string]$peer, [string]$command) {
    $answer = & "$PSScriptRoot\GameplayProbe\Invoke-Probe.ps1" -Peer $peer -Command $command -TimeoutSeconds 20
    Add-Content -LiteralPath (Join-Path $resultPath 'results.txt') -Value ($peer + ' ' + $answer)
    if ($answer -match '(?m)^ERROR') { throw $answer }
    return $answer
}
function Check([bool]$ok, [string]$name) {
    Add-Content -LiteralPath (Join-Path $resultPath 'checks.txt') -Value ($(if ($ok) { 'PASS: ' } else { 'FAIL: ' }) + $name)
    if (-not $ok) { throw ('FAILED: ' + $name) }
    Write-Output ('PASS: ' + $name)
}
try {
    & dotnet build "$root\src\GK2Coop\GK2Coop.csproj" -c Release --nologo -v:q
    if ($LASTEXITCODE) { throw 'Mod build failed.' }
    & dotnet build "$root\tests\GameplayProbe\GameplayProbe.csproj" -c Release --nologo -v:q
    if ($LASTEXITCODE) { throw 'Probe build failed.' }
    for ($i = 0; $i -lt $paths.Count; $i++) {
        $path = $paths[$i]
        $plugin = Join-Path $path 'BepInEx\plugins\GK2Coop'
        New-Item -ItemType Directory -Path $plugin -Force | Out-Null
        Copy-Item -LiteralPath "$root\src\GK2Coop\bin\Release\net472\GK2Coop.dll" -Destination $plugin -Force
        Copy-Item -LiteralPath "$root\tests\GameplayProbe\bin\Release\net472\GameplayProbe.dll" -Destination $plugin -Force
        $mode = if ($i -eq 0) { 'Host' } else { 'Connect' }
        $config = "[Network]`nStartupMode = $mode`nAddress = 127.0.0.1`nPort = 8897`nTransport = IP`nMaxPlayers = 8`nNightPasses = Everyone`n[Session]`nPlayerName = Party$i`n[Testing]`nAutoStartNewGame = true`nAutoStartSkipIntro = true`nRelaxStartupGate = true`n[Coop]`nLeaderOnlyProgression = false`nSkipTutorialForNewGames = true`n[Diagnostics]`nDetailedLogs = false`n"
        Set-Content -LiteralPath (Join-Path $path 'BepInEx\config\com.fabio.gk2coop.cfg') -Value $config
        # A previous run's acceptance line must never count as this boot being ready.
        $oldLog = Join-Path $path 'BepInEx\LogOutput.log'
        if (Test-Path -LiteralPath $oldLog) { Remove-Item -LiteralPath $oldLog }
        $env:GK2COOP_TEST_SAVE_FOLDER = Join-Path $path 'GK2Coop-Saves'
        $env:GK2COOP_TEST_HOST_PATH = $paths[0]
        $started += Start-TestGame $path
        Write-Output ('Started test peer ' + $i)
    }
    $deadline = (Get-Date).AddSeconds($BootSeconds)
    do {
        Start-Sleep -Seconds 3
        if ($started.Where({ $_.HasExited }).Count) { throw 'A test game exited during boot.' }
        $probeReady = $paths.Where({ Test-Path -LiteralPath (Join-Path $_ 'BepInEx\LogOutput.log') }).Count -eq $paths.Count
        if (-not $probeReady) { continue }
        $hostLog = Get-Content -LiteralPath (Join-Path $paths[0] 'BepInEx\LogOutput.log') -Raw
        $allAccepted = @($paths | Select-Object -Skip 1 | Where-Object { (Get-Content -LiteralPath (Join-Path $_ 'BepInEx\LogOutput.log') -Raw) -notmatch 'accepted the connection' }).Count -eq 0
        if ($hostLog -match 'joined as.*protocol v' -and $allAccepted) { break }
    } while ((Get-Date) -lt $deadline)
    $hostState = Probe Host 'party-state'
    $guestState = Probe Client 'party-state'
    Check ($hostState -match 'host=True' -and $guestState -match 'connected=True.*welcomed=True') 'Host and guest connected in separate processes'
    foreach ($peer in @('Host','Client','Third') | Select-Object -First $PlayerCount) { Probe $peer 'party-clear-intro' | Out-Null }
    Start-Sleep -Seconds 2
    if ($BodyOnly) { . "$PSScriptRoot\Check-BodyDelivery.ps1"; Write-Output ('Evidence: '+$resultPath); return }
    if ($InteractionsOnly) { . "$PSScriptRoot\Check-PartyInteractions.ps1"; Write-Output ('Evidence: '+$resultPath); return }
    Write-Output (Probe Host 'party-values')
    Write-Output (Probe Host 'fight-levels')
    # The remaining commands use actual game state rather than message counters.
    $values = Probe Host 'party-values'
    $talent = [regex]::Match($values, '(?m)^([A-Za-z0-9_]+)=(-?\d+)').Groups[1].Value
    Check (-not [string]::IsNullOrEmpty($talent)) 'A real talent branch is available'
    Probe Client ('party-talent-value|' + $talent + '|3') | Out-Null
    Start-Sleep -Seconds 3
    $hostValues = (Probe Host 'party-values').Split("`n",2)[1].Trim()
    $guestValues = (Probe Client 'party-values').Split("`n",2)[1].Trim()
    Check ($hostValues -eq $guestValues) 'A guest talent gain reaches both players'
    if ($PlayerCount -eq 3) { Check (((Probe Third 'party-values').Split("`n",2)[1].Trim()) -eq $hostValues) 'The first guest talent gain also reaches the third player' }
    Probe Host 'party-rule|true' | Out-Null
    Start-Sleep -Seconds 3
    Check ((Probe Client 'party-state') -match 'leaderOnly=True') 'The host progression setting reaches the guest'
    Probe Host 'party-rule|false' | Out-Null
    Probe Host 'fight-start|fight_C1_1' | Out-Null
    $fightDeadline = (Get-Date).AddSeconds(60)
    do {
        Start-Sleep -Seconds 3
        $combatHost = Probe Host 'party-state'
        $combatGuest = Probe Client 'party-state'
        if ($combatHost -match 'active=True' -and $combatGuest -match 'active=True') { break }
    } while ((Get-Date) -lt $fightDeadline)
    Check ($combatHost -match 'active=True' -and $combatGuest -match 'active=True') 'Both players participate in the same fight'
    $target = [regex]::Match((Probe Host 'party-spawn-target'), 'TARGET ([0-9a-fA-F-]+)').Groups[1].Value
    Start-Sleep -Seconds 3
    Check ((Probe Client 'party-targets') -match ($target + ' hp=1000')) 'A host combat target exists with matching HP on the guest'
    Probe Client ('party-near-target|' + $target) | Out-Null
    Start-Sleep -Seconds 3
    Probe Client ('party-hit|' + $target) | Out-Null
    Start-Sleep -Seconds 3
    $hostTargets = Probe Host 'party-targets'
    $guestTargets = Probe Client 'party-targets'
    $hostHp = [regex]::Match($hostTargets, $target + ' hp=(\d+)').Groups[1].Value
    $guestHp = [regex]::Match($guestTargets, $target + ' hp=(\d+)').Groups[1].Value
    Check ($hostHp -and [int]$hostHp -lt 1000 -and $hostHp -eq $guestHp) 'A guest attack damages the host target and converges on both peers'
    Probe Host 'fight-stop|hard' | Out-Null
    Start-Sleep -Seconds 4
    Check ((Probe Client 'party-state') -match 'active=False') 'Ending the host fight ends it for the guest'
    foreach ($peer in @('Host','Client','Third') | Select-Object -First $PlayerCount) { Probe $peer 'rest-energy|0|true' | Out-Null }
    Probe Host 'party-sleep-save' | Out-Null
    Start-Sleep -Seconds 3
    Check ((Probe Host 'speed') -match 'SPEED 1 asleep=True') 'The host stays in bed at normal speed while waiting'
    Probe Client 'sleep' | Out-Null
    Start-Sleep -Seconds 3
    if ($PlayerCount -eq 3) { Check ((Probe Host 'speed') -match 'SPEED 1 asleep=True') 'The night waits for the third player too'; Probe Third 'sleep' | Out-Null; Start-Sleep -Seconds 3 }
    Check ((Probe Host 'speed') -match 'SPEED 50 asleep=True') 'Everyone sleeping starts shared rest'
    Start-Sleep -Seconds 14
    Check ((Probe Host 'party-state') -match 'asleep=False') 'The host wakes after all energy is restored'
    Check ((Probe Client 'party-state') -match 'asleep=False') 'The guest wakes with the host'
    Check (@(Get-ChildItem -LiteralPath (Join-Path $paths[0] 'GK2Coop-Saves') -Filter '*.dat').Count -gt 0) 'The normal host sleep writes its isolated save'
    Probe Host 'fire-script-event|Event_124_Village_Money|124_village_money_chest_1' | Out-Null
    Start-Sleep -Seconds 7
    Check ((Probe Client 'scene-share') -match 'replays=[1-9]') 'A story scene automatically plays for the guest without accepting an offer'
    if ($PlayerCount -eq 3) { Check ((Probe Third 'scene-share') -match 'replays=[1-9]') 'The same story scene automatically plays for the third player' }
    if ($Extended) {
        foreach ($peer in @('Host','Client','Third') | Select-Object -First $PlayerCount) { Probe $peer 'party-clear-intro|Event_124_Village_Money' | Out-Null }
        Probe Host 'party-rule|true' | Out-Null
        Start-Sleep -Seconds 3
        $blockedQuest = Probe Client 'party-quest-probe'
        Check ($blockedQuest -match 'before=Available after=Available') 'Leader-only progression blocks a guest quest transition'
        $questId = [regex]::Match($blockedQuest, 'QUEST (\S+)').Groups[1].Value
        Check ((Probe Host ('party-quest-probe|' + $questId)) -match 'after=Awaiting') 'The leader can advance the same quest'
        $blockedTech = Probe Client 'learn'
        $techId = [regex]::Match($blockedTech, 'LEARN (\S+)').Groups[1].Value
        Check ((Probe Client ('knows|' + $techId)) -match 'tech=False') 'Leader-only progression blocks a guest technology unlock'
        Probe Host 'learn' | Out-Null
        Start-Sleep -Seconds 3
        Check ((Probe Client ('knows|' + $techId)) -match 'tech=True') 'The leader technology unlock still reaches the guest'
        Probe Host 'party-night-rule|Host' | Out-Null
        Probe Host 'time|0.26' | Out-Null
        foreach ($peer in @('Host','Client','Third') | Select-Object -First $PlayerCount) { Probe $peer 'rest-energy|0|true' | Out-Null }
    Probe Host 'party-sleep-save' | Out-Null
        Start-Sleep -Seconds 3
        Check ((Probe Client 'party-state') -match 'asleep=True') 'Leader sleep puts an awake guest to bed'
        if ($PlayerCount -eq 3) { Check ((Probe Third 'party-state') -match 'asleep=True') 'Leader sleep also puts the third player to bed' }
        Start-Sleep -Seconds 12
        Check ((Probe Host 'party-state') -match 'asleep=False') 'The leader-controlled rest finishes normally'
        foreach ($peer in @('Host','Client','Third') | Select-Object -First $PlayerCount) { Probe $peer 'party-clear-intro' | Out-Null }
        Probe Host 'teleport-wgo|npc_head_of_the_village' | Out-Null
        Start-Sleep -Seconds 6
        Probe Host 'party-talk|npc_head_of_the_village' | Out-Null
        Start-Sleep -Seconds 6
        Check ((Probe Client 'scene-share') -match 'replays=[2-9]') 'An NPC-attached conversation automatically plays for the guest'
        if ($PlayerCount -eq 3) { Check ((Probe Third 'scene-share') -match 'replays=[2-9]') 'The NPC conversation also reaches the third player' }
    }
    Write-Output ('Evidence: ' + $resultPath)
} catch {
    if ($Hold -and $started.Count -gt 0) {
        Write-Output ('Held test copies; create stop file: '+(Join-Path $resultPath stop))
        $holdDeadline=(Get-Date).AddMinutes(15)
        while(-not(Test-Path (Join-Path $resultPath stop)) -and (Get-Date) -lt $holdDeadline){Start-Sleep -Seconds 1}
    }
    throw
} finally {
    foreach ($process in $started) { if (-not $process.HasExited) { Stop-Process -Id $process.Id -Force } }
    Start-Sleep -Seconds 1
    for ($i = 0; $i -lt $paths.Count; $i++) {
        $log = Join-Path $paths[$i] 'BepInEx\LogOutput.log'
        if (Test-Path -LiteralPath $log) { Copy-Item -LiteralPath $log -Destination (Join-Path $resultPath ('peer' + $i + '.log')) }
    }
    Restore-GamePrefs $prefs | Out-Null
    Remove-Item Env:GK2COOP_TEST_SAVE_FOLDER -ErrorAction SilentlyContinue
    Remove-Item Env:GK2COOP_TEST_HOST_PATH -ErrorAction SilentlyContinue
    $after = @(Save-Fingerprint)
    if (($before -join "`n") -ne ($after -join "`n")) { throw 'Personal save hashes changed during verification.' }
    Add-Content -LiteralPath (Join-Path $resultPath 'checks.txt') -Value 'Personal save hashes verified unchanged.'
    Write-Output 'Personal save hashes verified unchanged.'
}
