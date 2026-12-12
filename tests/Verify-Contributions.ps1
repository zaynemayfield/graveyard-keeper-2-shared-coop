[CmdletBinding()]
param([Parameter(Mandatory)][string]$Fixture)
$launchCount = 2
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
. "$root\tests\GameplayProbe\TestSafety.ps1"
$output = Join-Path $root ('artifacts/contributions-' + (Get-Date -Format 'yyyyMMdd-HHmmss'))
New-Item -ItemType Directory -Path $output | Out-Null
$paths = @("$root\testbed\GK2Coop-Peer7", "$root\testbed\GK2Coop-Peer8")
foreach ($path in $paths) { Assert-TestInstall $path }
if (@(Get-TestGameProcesses $paths).Count) { throw 'The private game copies are in use.' }
$env:GK2COOP_TEST_HOST_PATH = $paths[0]
$env:GK2COOP_TEST_CLIENT_PATH = $paths[1]
$env:GK2COOP_TEST_MENU_CONNECT = '1'
$env:GK2COOP_TEST_HEADLESS = '0'
$slot = 'GK2Coop_Test_Contributions'
$fixture = [IO.Path]::GetFullPath($Fixture)
$originalPaths = @("$fixture.dat", "$fixture.info")
$fingerprint = (Get-FileHash -LiteralPath $originalPaths).Hash -join ','

function Check([bool]$Condition,[string]$Name) {
    $line = $(if ($Condition) { 'PASS' } else { 'FAIL' }) + ' ' + $Name
    Add-Content -LiteralPath "$output\checks.txt" -Value $line
    Write-Host $line
    if (!$Condition) { throw $Name }
}

function Probe([string]$Peer,[string]$Command) {
    $result = & "$root\tests\GameplayProbe\Invoke-Probe.ps1" -Peer $Peer -Command $Command -TimeoutSeconds 20
    Add-Content -LiteralPath "$output\$Peer-probe.txt" -Value $result
    if ($result -match '(?m)^ERROR') { throw $result }
    $result
}

function Wait-Test([int]$Seconds,[scriptblock]$Condition) {
    $deadline = [DateTime]::UtcNow.AddSeconds($Seconds)
    do {
        if (& $Condition) { return $true }
        Start-Sleep -Milliseconds 500
    } while ([DateTime]::UtcNow -lt $deadline)
    return $false
}

$prefs = Save-GamePrefs
$processes = @()
$backups = @{}
try {
    for ($i = 0; $i -lt $launchCount; $i++) {
        $path = $paths[$i]
        $config = "$path\BepInEx\config\com.fabio.gk2coop.cfg"
        $plugin = "$path\BepInEx\plugins\GK2Coop"
        foreach ($file in $config, "$plugin\GK2Coop.dll", "$plugin\GameplayProbe.dll") {
            $backup = Join-Path $output "$i-$(Split-Path -Leaf $file)"
            Copy-Item -LiteralPath $file -Destination $backup
            $backups[$file] = $backup
        }
        $modDll = "$root\src\GK2Coop\bin\Release\net472\GK2Coop.dll"
        Copy-Item -LiteralPath $modDll -Destination $plugin -Force
        Copy-Item -LiteralPath "$root\tests\GameplayProbe\bin\Release\net472\GameplayProbe.dll" -Destination $plugin -Force
        $mode = if ($i -eq 0) { 'Host' } else { 'None' }
        Set-Content -LiteralPath $config -Value @('[Network]', "StartupMode = $mode", 'Transport = IP', 'Address = 127.0.0.1', 'Port = 8949', '[Testing]', 'RelaxStartupGate = true')
        foreach ($name in 'LogOutput.log','GK2Coop.Probe.command','GK2Coop.Probe.command.result') {
            $previous = "$path\BepInEx\$name"
            if (Test-Path -LiteralPath $previous) { Move-Item -LiteralPath $previous -Destination "$output\$i-previous-$name" }
        }
        $env:GK2COOP_TEST_SAVE_FOLDER = (New-Item -ItemType Directory -Path "$output\saves-$i").FullName
        $env:GK2COOP_TEST_CONTINUE_SLOT = if ($i -eq 0) { $slot } else { $null }
        if ($i -eq 0) {
            foreach ($extension in '.dat','.info') {
                Copy-Item -LiteralPath "$fixture$extension" -Destination "$env:GK2COOP_TEST_SAVE_FOLDER\$slot$extension"
            }
        }
        $processes += Start-TestGame $path
    }
    $hostLog = "$($paths[0])\BepInEx\LogOutput.log"
    $guestLog = "$($paths[1])\BepInEx\LogOutput.log"
    . "$PSScriptRoot\Check-Contributions.ps1"
    foreach ($game in $processes) {
        if (!$game.HasExited -and $game.Path -in ($paths | ForEach-Object { "$_\GraveyardKeeper2.exe" })) {
            Stop-Process -InputObject $game
            $game.WaitForExit()
        }
    }
    $processes = @()
    for ($i = 0; $i -lt 2; $i++) {
        Move-Item -LiteralPath "$($paths[$i])\BepInEx\LogOutput.log" -Destination "$output\$i-first-game.log"
        $env:GK2COOP_TEST_SAVE_FOLDER = "$output\saves-$i"
        $env:GK2COOP_TEST_CONTINUE_SLOT = if ($i -eq 0) { $slot } else { $null }
        $processes += Start-TestGame $paths[$i]
    }
    Check (Wait-Test 110 {
        (Test-Path -LiteralPath $hostLog) -and (Select-String -LiteralPath $hostLog -SimpleMatch 'Automatic host startup on normal game completed.' -Quiet) -and
        (Test-Path -LiteralPath $guestLog) -and (Select-String -LiteralPath $guestLog -SimpleMatch 'Co-op button added to the main menu' -Quiet)
    }) 'Both private copies are ready after a full restart'
    Probe Client 'menu-bootstrap|127.0.0.1|8949|ContributionGuest' | Out-Null
    Check (Wait-Test 120 { Select-String -LiteralPath $guestLog -SimpleMatch 'accepted the connection' -Quiet }) 'The same guest rejoins the saved world'
    Check (Wait-Test 12 { (Board Host all) -ceq $contributionBeforeRestart -and (Board Client all) -ceq $contributionBeforeRestart }) 'All-time counters reload identically for the host and reconnecting guest'
    Check (Wait-Test 10 {
        $session = Board Host
        $session -ceq (Board Client) -and $session -match 'CONTRIBUTION ContributionGuest' -and $session -notmatch '=([1-9]\d*)'
    }) 'The new hosting session starts with zero counters for both players'
    Check (((Get-FileHash -LiteralPath $originalPaths).Hash -join ',') -ceq $fingerprint) 'The source save pair remains byte-for-byte identical'
} finally {
    foreach ($game in $processes) {
        if (!$game.HasExited -and $game.Path -in ($paths | ForEach-Object { "$_\GraveyardKeeper2.exe" })) {
            Stop-Process -InputObject $game
            $game.WaitForExit()
        }
    }
    for ($i = 0; $i -lt $launchCount; $i++) {
        $path = $paths[$i]
        if (Test-Path -LiteralPath "$path\BepInEx\LogOutput.log") {
            Copy-Item -LiteralPath "$path\BepInEx\LogOutput.log" -Destination "$output\$i-game.log"
            Copy-Item -LiteralPath "$path\GK2Coop-Artifacts\Player-test.log" -Destination "$output\$i-unity.log"
        }
    }
    foreach ($file in $backups.Keys) { Copy-Item -LiteralPath $backups[$file] -Destination $file -Force }
    Restore-GamePrefs $prefs | Out-Null
}
