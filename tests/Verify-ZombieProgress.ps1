[CmdletBinding()]
param([Parameter(Mandatory)][string]$Fixture, [switch]$Dedicated)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
. "$PSScriptRoot/GameplayProbe/TestSafety.ps1"
$paths = @{Host="$root/testbed/GK2Coop-FullHost";Client="$root/testbed/GK2Coop-FullClient";Third="$root/testbed/GK2Coop-Third"}
$peers = if ($Dedicated) { @('Host','Client','Third') } else { @('Host','Client') }
$guests = @($peers | Where-Object { $_ -ne 'Host' })
$port = 8895
if (@(Get-TestGameProcesses @($paths.Values)).Count) { throw 'Private copies are busy.' }
if (Get-NetUDPEndpoint -LocalPort $port -ErrorAction SilentlyContinue) { throw 'The test port is in use.' }
$run = Join-Path $root ('artifacts/zombie-points-' + (Get-Date -Format yyyyMMdd-HHmmss))
$null = New-Item -ItemType Directory -Path $run
$run
$prefs = Save-GamePrefs
$running = @{}
$slot = if ($Dedicated) { 'Steam_1' } else { 'GK2Coop_Test_ZombieProgress' }
$config = "$run/GK2Server.cfg"
$launcher = "$root/scripts/GK2Server.ps1"
$grantPeer = if ($Dedicated) { 'Client' } else { 'Host' }
$buyer = if ($Dedicated) { 'Third' } else { 'Client' }
$env:GK2COOP_TEST_MENU_CONNECT = '1'
$env:GK2COOP_TEST_QUIET = '1'
function Probe($peer, $command) {
    $reply = & "$PSScriptRoot/GameplayProbe/Invoke-Probe.ps1" -Peer $peer -Command $command -TimeoutSeconds 30
    "$peer $reply" | Add-Content -LiteralPath "$run/trace.txt"
    if ($reply -match '(?m)^ERROR') { throw "$peer $reply" }
    return ($reply -split "`n",2)[1].Trim()
}
function WaitFor([string]$label, [scriptblock]$test, [int]$seconds=15) {
    $deadline = (Get-Date).AddSeconds($seconds)
    do {
        if (& $test) { return }
        Start-Sleep -Milliseconds 500
    } while ((Get-Date) -lt $deadline)
    throw "Timed out waiting for $label"
}
function Pass($label) { "PASS $label" | Tee-Object -FilePath "$run/checks.txt" -Append }
function Require($ok,$label) { if (!$ok) { throw "FAIL $label" }; Pass $label }
function LogHas($peer,$line) {
    $log = "$($paths[$peer])/BepInEx/LogOutput.log"
    (Test-Path -LiteralPath $log) -and (Select-String -LiteralPath $log -SimpleMatch $line -Quiet)
}
function StartCopy($peer) {
    $install = $paths[$peer]
    Remove-Item -LiteralPath "$install/BepInEx/LogOutput.log","$install/BepInEx/GK2Coop.Probe.command" -ErrorAction SilentlyContinue
    Remove-Item Env:GK2COOP_TEST_CONTINUE_SLOT,Env:GK2COOP_TEST_SAVE_FOLDER -ErrorAction SilentlyContinue
    if ($Dedicated -and $peer -eq 'Host') {
        $running[$peer] = & $launcher -Action Start -ConfigPath $config -GamePath $install
        WaitFor 'headless host ready' {
            if ($running.Host.HasExited) { throw "Headless host exited. Check $config.unity.log." }
            if (!(Test-Path -LiteralPath "$config.status" -PathType Leaf)) { return $false }
            $status = & $launcher -Action Status -ConfigPath $config
            return $status.State -eq 'ready' -and $status.ProcessId -eq $running.Host.Id
        } 140
        return
    }
    $env:GK2COOP_TEST_SAVE_FOLDER = "$run/$peer"
    if ($peer -eq 'Host') { $env:GK2COOP_TEST_CONTINUE_SLOT = $slot }
    $running[$peer] = Start-TestGame $install
    if ($peer -eq 'Host') { WaitFor 'normal host ready' { LogHas Host 'Automatic host startup on normal game completed' } 140 }
}
function StopCopies($suffix) {
    foreach ($peer in $peers) {
        if (!$running.ContainsKey($peer)) { continue }
        $process = $running[$peer]
        if (!$process.HasExited) { Stop-Process -Id $process.Id; $process.WaitForExit(5000) | Out-Null }
        $running.Remove($peer)
        $log = "$($paths[$peer])/BepInEx/LogOutput.log"
        if (Test-Path -LiteralPath $log) { Copy-Item -LiteralPath $log -Destination "$run/$peer-$suffix.log" }
    }
}
function JoinGuests {
    foreach ($peer in $guests) {
        if (!$running.ContainsKey($peer)) { StartCopy $peer }
        WaitFor "$peer main menu" { (LogHas $peer 'Co-op button added to the main menu') -and
            (LogHas $peer 'Automatic native initialization completed') } 130
        $null = Probe $peer "menu-bootstrap|127.0.0.1|$port|$peer"
        WaitFor "$peer joined" { LogHas $peer 'accepted the connection' } 110
    }
}
function SaveWorld {
    if (!$Dedicated) { $null = Probe Host 'save-now'; return }
    $file = "$run/Host/$slot.dat"
    $old = (Get-FileHash -LiteralPath $file).Hash
    & $launcher -Action Save -ConfigPath $config | Out-Null
    WaitFor 'headless world save' { try { (Get-FileHash -LiteralPath $file).Hash -ne $old } catch { $false } } 25
}
function Progress($peer) { Probe $peer "zombie-progress|status|$id|$talent" }
function Matching([string]$pattern) {
    foreach ($peer in $peers) { if ((Progress $peer) -notmatch $pattern) { return $false } }
    return $true
}
function Click($peer,$name) {
    WaitFor "$peer clicked $name" { (Probe $peer "server-operator|click|$name") -match '^OP chose ' }
}

try {
    foreach ($peer in $peers) {
        $install = $paths[$peer]
        Assert-TestInstall $install
        $null = New-Item -ItemType Directory -Path "$run/$peer"
        [Environment]::SetEnvironmentVariable("GK2COOP_TEST_$($peer.ToUpperInvariant())_PATH", $install)
        Copy-Item -LiteralPath "$root/src/GK2Coop/bin/Release/net472/GK2Coop.dll","$PSScriptRoot/GameplayProbe/bin/Release/net472/GameplayProbe.dll" -Destination "$install/BepInEx/plugins/GK2Coop" -Force
        $mode = if (!$Dedicated -and $peer -eq 'Host') { 'Host' } else { 'None' }
        Set-Content -LiteralPath "$install/BepInEx/config/com.fabio.gk2coop.cfg" -Value "[Network]`nStartupMode = $mode`nTransport = IP`nPort = $port`n[Testing]`nAutoStartNewGame = false`nRelaxStartupGate = $($Dedicated.ToString().ToLowerInvariant())`n"
    }
    foreach ($ext in 'dat','info') { Copy-Item -LiteralPath "$Fixture.$ext" -Destination "$run/Host/$slot.$ext" }
    $fixtureHash = (Get-FileHash -LiteralPath "$Fixture.dat").Hash
    if ($Dedicated) { Set-Content -LiteralPath $config -Value "[Server]`nSaveSlot = $slot`nDataDirectory = Host`nListenAddress = 127.0.0.1`nPort = $port`nPauseWhenEmpty = true`nAutosaveSeconds = 0`nBackupSeconds = 1800`nBackupRetention = 2" }
    foreach ($peer in $guests) { StartCopy $peer }
    StartCopy Host
    $fixtureState = Probe Host 'zombie-progress|fixture'
    $match = [regex]::Match($fixtureState, 'id=(\S+) talent=(\S+) cost=(\d+)/(\d+)/(\d+)')
    if (!$match.Success) { throw $fixtureState }
    $id = $match.Groups[1].Value
    $talent = $match.Groups[2].Value
    $cost = @(3..5 | ForEach-Object { [int]$match.Groups[$_].Value })
    SaveWorld
    JoinGuests
    foreach ($peer in $peers) {
        if ($Dedicated -and $peer -eq 'Host') { continue }
        $null = Probe $peer 'server-operator|keep-resolution'
        $null = Probe $peer 'resolution|1280|720'
    }
    WaitFor 'fixture in every world' { Matching 'points=0/0/0 bought=0' }
    Require ((Probe $buyer "zombie-progress|grant|$id|1|1|1") -eq 'ZOMBIE sent=False') 'Ordinary guests cannot grant points'
    if ($Dedicated) {
        $pairing = & $launcher -Action GrantOperator -Operator Client -Permissions Save -ConfigPath $config
        # GrantOperator queues a command. The guest can already have a challenge before the host reads it.
        WaitFor 'host to enable pairing' { LogHas Host 'Owner enabled operator pairing for Client for 10 minutes.' }
        Set-Content -LiteralPath "$run/Client/pairing-test.txt" -Value $pairing.PairingCode
        WaitFor 'operator challenge' { (Probe Client 'server-operator|state') -eq 'OP available=True operator=False' }
        $null = Probe Client 'server-operator|pair'
        WaitFor 'save-only permission' { (Probe Client 'server-operator|permissions') -eq 'OP permissions=1' }
        Require ((Probe Client "zombie-progress|grant-request|$id|1|1|1") -eq 'ZOMBIE sent=True') 'A signed request reached the host'
        WaitFor 'signed request denied' { (Probe Client 'zombie-progress|feedback') -match 'Could not grant' }
        Require (Matching 'points=0/0/0 bought=0') 'The server refused a save-only operator grant'
        $operator = & $launcher -Action Operators -ConfigPath $config
        & $launcher -Action SetOperatorPermissions -ConfigPath $config -OperatorId $operator.Id -Permissions Save,GrantZombiePoints | Out-Null
        WaitFor 'zombie grant permission' { (Probe Client 'server-operator|permissions') -eq 'OP permissions=65' }
    }
    $null = Probe $buyer "zombie-progress|near|$id"
    $null = Probe $buyer "zombie-progress|open|$id"
    $panel = if ($Dedicated) { 'Server' } else { 'World' }
    $null = Probe $grantPeer "server-operator|menu|$panel"
    Click $grantPeer 'Grant zombie points'
    WaitFor 'picker search' { (Probe $grantPeer 'world-ui|inspect') -match 'Find a zombie' }
    $null = Probe $grantPeer 'zombie-progress|field|Moss Fixture'
    $label = ''
    WaitFor 'filtered worker' {
        $found = [regex]::Match((Probe $grantPeer 'world-ui|inspect'), '<(Moss Fixture[^>]*)>')
        if (!$found.Success) { return $false }
        $script:label = $found.Groups[1].Value
        return $true
    }
    Click $grantPeer $label
    WaitFor 'three color controls' { (Probe $grantPeer 'world-ui|inspect') -match 'Red points.*Green points.*Blue points' }
    $null = Probe $grantPeer 'zombie-progress|field|500|600|700'
    WaitFor 'all preview totals' { (Probe $grantPeer 'world-ui|inspect') -match '0 → 500.*0 → 600.*0 → 700' }
    Require ((Probe $grantPeer 'zombie-progress|submit') -eq 'ZOMBIE grant button enabled=True clicked=True') 'The grant button accepted the submitted values'
    try { WaitFor 'matching grants' { Matching 'points=500/600/700 bought=0' } }
    catch {
        Probe $grantPeer 'zombie-progress|feedback' | Write-Host
        Probe $grantPeer 'world-ui|inspect' | Write-Host
        throw
    }
    Require ((Progress $buyer) -match 'visible=500/600/700') 'Grant through the picker updates all peers and the open native zombie window'

    $remaining = "$((500-$cost[0]))/$((600-$cost[1]))/$((700-$cost[2]))"
    $null = Probe $buyer "zombie-progress|buy-twice|$id|$talent"
    try { WaitFor 'one charged purchase on all peers' { Matching "points=$remaining bought=1" } }
    catch {
        foreach ($peer in $peers) { Probe $peer "zombie-progress|wire|$id|$talent" | Write-Host }
        throw
    }
    Require ((Progress $buyer) -match "visible=$remaining") 'Two purchase attempts charge once and refresh the visible point balance'
    $null = Probe $buyer 'close-windows'
    $null = Probe $buyer "zombie-progress|pickup|$id"
    WaitFor 'synchronized pickup' { Matching "points=$remaining bought=1 .*placed=False" }
    $null = Probe $buyer "zombie-progress|place|$id"
    WaitFor 'synchronized placement' { Matching "points=$remaining bought=1 .*placed=True" }
    Pass 'The same zombie keeps its points and purchased talent through pickup and placement'
    SaveWorld
    if ($Dedicated) {
        & $launcher -Action Stop -ConfigPath $config | Out-Null
        WaitFor 'headless save and stop' { $running.Host.HasExited } 40
    }
    StopCopies before-restart
    foreach ($peer in $guests) { StartCopy $peer }
    StartCopy Host
    JoinGuests
    WaitFor 'host and guests restore purchase' { Matching "points=$remaining bought=1 .*placed=True" } 35
    Pass 'Points and the purchased talent survive a host restart and guest rejoin'
    Require ((Get-FileHash -LiteralPath "$Fixture.dat").Hash -eq $fixtureHash) 'Original fixture hash matches'
} finally {
    StopCopies last
    Restore-GamePrefs $prefs | Out-Null
}
