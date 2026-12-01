[CmdletBinding()]
param([switch]$Baseline)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
. "$PSScriptRoot\GameplayProbe\TestSafety.ps1"
$paths = @((Join-Path $root 'testbed\GK2Coop-FullHost'), (Join-Path $root 'testbed\GK2Coop-FullClient'))
foreach ($path in $paths) { Assert-TestInstall $path }
if (@(Get-TestGameProcesses $paths).Count) { throw 'Test copies are already running.' }
$evidence = Join-Path $root ('artifacts\fresh-join-' + (Get-Date -Format yyyyMMdd-HHmmss))
New-Item -ItemType Directory -Path $evidence | Out-Null
$prefs = Save-GamePrefs
$realSaves = Join-Path $env:USERPROFILE 'AppData\LocalLow\Lazy Bear Games\Graveyard Keeper 2'
function Fingerprint { Get-ChildItem -LiteralPath $realSaves -File | Where-Object Extension -in '.dat','.info' | Get-FileHash | Sort-Object Path | ForEach-Object { $_.Path + ':' + $_.Hash } }
$before = @(Fingerprint)
$processes = @()
function Probe([string]$peer, [string]$command) {
    $answer = & "$PSScriptRoot\GameplayProbe\Invoke-Probe.ps1" -Peer $peer -Command $command -TimeoutSeconds 25
    Add-Content -LiteralPath (Join-Path $evidence 'results.txt') -Value ($peer + ' ' + $answer)
    if ($answer -match '(?m)^ERROR') { throw $answer }
    return $answer
}
function Check([bool]$ok, [string]$name) {
    $line = $(if ($ok) { 'PASS: ' } else { 'FAIL: ' }) + $name
    Add-Content -LiteralPath (Join-Path $evidence 'checks.txt') -Value $line
    Write-Output $line
    if (-not $ok) { throw $line }
}
try {
    & dotnet build "$root\tests\GameplayProbe\GameplayProbe.csproj" -c Release --nologo -v:q
    if ($LASTEXITCODE) { throw 'Probe build failed.' }
    if ($Baseline) { $dll = Join-Path ((dotnet msbuild "$root\src\GK2Coop\GK2Coop.csproj" -getProperty:GamePath).Trim()) 'BepInEx\plugins\GK2SharedCoop\GK2Coop.dll' }
    else {
        & dotnet build "$root\src\GK2Coop\GK2Coop.csproj" -c Release --nologo -v:q
        if ($LASTEXITCODE) { throw 'Mod build failed.' }
        $dll = "$root\src\GK2Coop\bin\Release\net472\GK2Coop.dll"
    }
    $env:GK2COOP_TEST_HOST_PATH = $paths[0]
    $env:GK2COOP_TEST_CLIENT_PATH = $paths[1]
    $env:GK2COOP_TEST_MENU_CONNECT = '1'
    for ($i = 0; $i -lt 2; $i++) {
        $path = $paths[$i]
        Copy-Item -LiteralPath $dll -Destination "$path\BepInEx\plugins\GK2Coop" -Force
        Copy-Item -LiteralPath "$root\tests\GameplayProbe\bin\Release\net472\GameplayProbe.dll" -Destination "$path\BepInEx\plugins\GK2Coop" -Force
        $mode = if ($i -eq 0) { 'Host' } else { 'None' }
        $auto = if ($i -eq 0) { 'true' } else { 'false' }
        Set-Content -LiteralPath "$path\BepInEx\config\com.fabio.gk2coop.cfg" -Value "[Network]`nStartupMode = $mode`nTransport = IP`nAddress = 0.0.0.0`nPort = 8898`n[Testing]`nAutoStartNewGame = $auto`nAutoStartSkipIntro = true`nRelaxStartupGate = false`n"
        Remove-Item -LiteralPath "$path\BepInEx\LogOutput.log" -ErrorAction SilentlyContinue
        $env:GK2COOP_TEST_SAVE_FOLDER = Join-Path $evidence ('saves' + $i)
        New-Item -ItemType Directory -Path $env:GK2COOP_TEST_SAVE_FOLDER | Out-Null
        $processes += Start-TestGame $path
    }
    $deadline = (Get-Date).AddSeconds(150)
    do {
        Start-Sleep -Seconds 3
        $hostLog = [string](Get-Content -LiteralPath "$($paths[0])\BepInEx\LogOutput.log" -Raw -ErrorAction SilentlyContinue)
        $guestLog = [string](Get-Content -LiteralPath "$($paths[1])\BepInEx\LogOutput.log" -Raw -ErrorAction SilentlyContinue)
    } while (($hostLog -notmatch 'Scene loaded: Prison' -or $guestLog -notmatch 'Co-op button added to the main menu') -and (Get-Date) -lt $deadline)
    Start-Sleep -Seconds 3
    Probe Host 'party-clear-intro' | Out-Null
    $deadline = (Get-Date).AddSeconds(30)
    do {
        Start-Sleep -Seconds 2
        $hostLog = [string](Get-Content -LiteralPath "$($paths[0])\BepInEx\LogOutput.log" -Raw -ErrorAction SilentlyContinue)
    } while ($hostLog -notmatch 'Automatic host startup on normal game completed' -and (Get-Date) -lt $deadline)
    Check ($hostLog -match 'Automatic host startup on normal game completed') 'Fresh host started'
    Check ((Probe Client 'menu-status') -match 'gameState=MainMenu') 'Guest starts on the normal main menu'
    $hostFiles = @(Get-ChildItem -LiteralPath (Join-Path $evidence 'saves0') -Filter '*.dat')
    Check ($(if ($Baseline) { $hostFiles.Count -eq 0 } else { $hostFiles.Count -eq 1 })) $(if ($Baseline) { 'Baseline has no initial save' } else { 'Hosting created the first normal save automatically' })
    Probe Host 'party-clear-intro' | Out-Null
    Probe Client 'menu-bootstrap|127.0.0.1|8898|FreshJoinGuest' | Out-Null
    $deadline = (Get-Date).AddSeconds(110)
    do {
        Start-Sleep -Seconds 3
        $feedback = Probe Client 'host-feedback'
        $guestLog = [string](Get-Content -LiteralPath "$($paths[1])\BepInEx\LogOutput.log" -Raw -ErrorAction SilentlyContinue)
        if ($feedback -match 'HOST-FEEDBACK Failed' -or $guestLog -match 'accepted the connection') { break }
        if ($guestLog -match 'Invoked the game.s Continue button') { Probe Client 'party-clear-intro' | Out-Null }
    } while ((Get-Date) -lt $deadline)
    if ($Baseline) {
        Check ($feedback -match 'save files are missing|Save the game first') 'Baseline reproduces the unsaved-world join failure'
    } else {
        Check ($guestLog -match 'Verified and imported host save') 'The guest received and verified the new host save'
        Check ($guestLog -match 'accepted the connection') 'The guest loaded the copy and completed the co-op handshake'
        Check ((Probe Host 'party-state') -match 'peers=2') 'The host sees both accepted party members'
        Check ((Probe Client 'party-state') -match 'welcomed=True') 'The guest is actually in the hosted world'
        $hostLocation = Probe Host 'where'
        $guestLocation = Probe Client 'where'
        $hostScene = [regex]::Match($hostLocation, 'scene=(\S+)').Groups[1].Value
        $guestScene = [regex]::Match($guestLocation, 'scene=(\S+)').Groups[1].Value
        Check ($hostScene -eq 'Prison' -and $guestScene -eq $hostScene) 'The guest loads the host prison scene instead of the home area'
        Probe Client 'party-clear-intro' | Out-Null
        Start-Sleep -Seconds 2
        $hostState = Probe Host 'party-state'
        Check ($hostState -match 'day=1') 'Creating the first save did not advance the day'
    }
    Write-Output ('Evidence: ' + $evidence)
} finally {
    Start-Sleep -Seconds 1
    for ($i = 0; $i -lt $paths.Count; $i++) {
        $log = Join-Path $paths[$i] 'BepInEx\LogOutput.log'
        if (Test-Path -LiteralPath $log) { Copy-Item -LiteralPath $log -Destination (Join-Path $evidence ('peer' + $i + '.log')) }
    }
    foreach ($process in $processes) { if (-not $process.HasExited) { Stop-Process -Id $process.Id -Force } }
    Restore-GamePrefs $prefs | Out-Null
    Remove-Item Env:GK2COOP_TEST_HOST_PATH,Env:GK2COOP_TEST_CLIENT_PATH,Env:GK2COOP_TEST_MENU_CONNECT,Env:GK2COOP_TEST_SAVE_FOLDER -ErrorAction SilentlyContinue
    if (($before -join "`n") -ne (@(Fingerprint) -join "`n")) { throw 'Personal save hashes changed.' }
    Add-Content -LiteralPath (Join-Path $evidence 'checks.txt') -Value 'Personal save hashes verified unchanged.'
    Write-Output 'Personal save hashes verified unchanged.'
}
