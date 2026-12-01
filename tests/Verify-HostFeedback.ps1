[CmdletBinding()]
param([switch]$OnlyFailure)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
. "$PSScriptRoot\GameplayProbe\TestSafety.ps1"
$install = Join-Path $root 'testbed\GK2Coop-FullHost'
Assert-TestInstall $install
if (@(Get-TestGameProcesses @($install)).Count) { throw 'The test copy is already running.' }
$evidence = Join-Path $root ('artifacts\host-feedback-' + (Get-Date -Format yyyyMMdd-HHmmss))
New-Item -ItemType Directory -Path $evidence | Out-Null
$prefs = Save-GamePrefs
$saveFolder = Join-Path $env:USERPROFILE 'AppData\LocalLow\Lazy Bear Games\Graveyard Keeper 2'
function Fingerprint {
    Get-ChildItem -LiteralPath $saveFolder -File | Where-Object Extension -in '.dat','.info' |
        Get-FileHash | Sort-Object Path | ForEach-Object { $_.Path + ':' + $_.Hash }
}
$before = @(Fingerprint)
$process = $null
$blocker = $null
function Probe([string]$command) {
    $answer = & "$PSScriptRoot\GameplayProbe\Invoke-Probe.ps1" -Peer Host -Command $command -TimeoutSeconds 20
    Add-Content -LiteralPath (Join-Path $evidence 'results.txt') -Value $answer
    if ($answer -match '(?m)^ERROR') { throw $answer }
    return $answer
}
function Check([bool]$ok, [string]$name) {
    $line = $(if ($ok) { 'PASS: ' } else { 'FAIL: ' }) + $name
    Add-Content -LiteralPath (Join-Path $evidence 'checks.txt') -Value $line
    Write-Output $line
    if (-not $ok) { throw $line }
}
function Click([string]$text) {
    $reply = Probe ('menu-ui|click|' + $text)
    Check ($reply -match 'clicked ') ('Click ' + $text)
    Start-Sleep -Seconds 1
}
try {
    & dotnet build "$root\src\GK2Coop\GK2Coop.csproj" -c Release --nologo -v:q
    if ($LASTEXITCODE) { throw 'Mod build failed.' }
    & dotnet build "$root\tests\GameplayProbe\GameplayProbe.csproj" -c Release --nologo -v:q
    if ($LASTEXITCODE) { throw 'Probe build failed.' }
    Copy-Item -LiteralPath "$root\src\GK2Coop\bin\Release\net472\GK2Coop.dll" -Destination "$install\BepInEx\plugins\GK2Coop" -Force
    Copy-Item -LiteralPath "$root\tests\GameplayProbe\bin\Release\net472\GameplayProbe.dll" -Destination "$install\BepInEx\plugins\GK2Coop" -Force
    $env:GK2COOP_TEST_HOST_PATH = $install
    $env:GK2COOP_TEST_MENU_CONNECT = '1'
    $env:GK2COOP_TEST_SAVE_FOLDER = Join-Path $evidence 'saves'
    New-Item -ItemType Directory $env:GK2COOP_TEST_SAVE_FOLDER | Out-Null
    foreach ($scenario in $(if ($OnlyFailure) { @('occupied') } else { @('ready','bound','continue','occupied') })) {
        $listenAddress = if ($scenario -in 'bound','continue') { '127.0.0.1' } else { '' }
        if ($scenario -ne 'continue') {
            Set-Content -LiteralPath "$install\BepInEx\config\com.fabio.gk2coop.cfg" -Value "[Network]`nStartupMode = None`nTransport = IP`nListenAddress = $listenAddress`nPort = 8896`nMaxPlayers = 8`n[Coop]`nSkipTutorialForNewGames = true`n[Testing]`nAutoStartNewGame = false`nRelaxStartupGate = true`n"
        }
        Remove-Item -LiteralPath "$install\BepInEx\LogOutput.log" -ErrorAction SilentlyContinue
        if ($scenario -eq 'occupied') {
            $blocker = [Net.Sockets.Socket]::new([Net.Sockets.AddressFamily]::InterNetwork,[Net.Sockets.SocketType]::Dgram,[Net.Sockets.ProtocolType]::Udp)
            $blocker.ExclusiveAddressUse = $true
            $blocker.Bind([Net.IPEndPoint]::new([Net.IPAddress]::Any,8896))
        }
        $process = Start-TestGame $install
        $deadline = (Get-Date).AddSeconds(120)
        do {
            Start-Sleep -Seconds 2
            $log = Get-Content -LiteralPath "$install\BepInEx\LogOutput.log" -Raw -ErrorAction SilentlyContinue
        } while ([string]$log -notmatch 'Co-op button added to the main menu' -and (Get-Date) -lt $deadline -and -not $process.HasExited)
        Check ([string]$log -match 'Co-op button added to the main menu') 'Fresh main menu is ready'
        Probe 'menu-ui|open|Root' | Out-Null
        Start-Sleep -Seconds 1
        Click 'Host a game'
        Click 'LAN'
        if ($scenario -eq 'ready') {
            $menu = Probe 'menu-ui'
            if ($menu -match '<Steam>') {
                Click 'Steam'
                Check ((Probe 'menu-ui') -notmatch '\| Port \||IP Address:') 'Steam selection hides the LAN connection fields'
                Click 'LAN'
                Check ((Probe 'menu-ui') -match '\| Port \|.*(?:IP Address:|No usable address found)') 'LAN selection reveals the port and reports the local address'
                Click 'LAN'
                Check ((Probe 'menu-ui') -match '\| Port \|') 'Selecting LAN hosting again keeps it selected'
            }
            # Opening the native menu can trigger initial resolution changes. Wait for the launch row to settle.
            Start-Sleep -Seconds 3
            foreach ($badPort in @('0','65536','abc')) {
                Probe ('menu-host-port|' + $badPort) | Out-Null
                Click 'Host New Game'
                Check ((Probe 'menu-ui') -match 'page=HostResult.*Could not start hosting: Enter a port from 1 to 65535') ('Visible error for invalid port ' + $badPort)
                Check ((Probe 'menu-status') -match 'listening=False') 'Invalid configuration never starts a listener'
                Click 'Back'
            }
        }
        if ($scenario -eq 'bound') {
            $addresses = [regex]::Matches((Probe 'menu-ui'), 'IP Address:\s*\|\s*([0-9.]+)')
            Check ($addresses.Count -eq 1 -and $addresses[0].Groups[1].Value -eq $listenAddress) 'The LAN menu advertises only the configured IPv4 address'
        }
        Probe 'menu-host-port|8896' | Out-Null
        $result = Probe 'menu-ui'
        Check ($result -match '<Host New Game>.*<Continue Hosted Game>.*<Host Saved Game>') 'The three hosting options are visible'
        Check ((Probe 'menu-status') -match 'listening=False') 'The menu leaves the listener closed until a world starts'
        if ($scenario -eq 'bound') {
            Click 'Host Saved Game'
            Check ((Probe 'menu-ui') -match 'page=HostSaves.*<Day ') 'The saved-game picker lists the previously hosted world'
            Click 'Day 1'
        } elseif ($scenario -eq 'continue') {
            Click 'Continue Hosted Game'
        } else {
            Click 'Host New Game'
        }
        $deadline = (Get-Date).AddSeconds(150)
        do {
            Start-Sleep -Seconds 3
            $feedback = Probe 'host-feedback'
        } while ($feedback -notmatch 'Friends can now join|Could not start hosting:' -and (Get-Date) -lt $deadline)
        if ($scenario -ne 'occupied') {
            Check ($feedback -match 'Hosting on port 8896. Friends can now join') 'Successful host startup reports readiness'
            Check ((Probe 'menu-status') -match 'listening=True') 'The host is actually listening'
            $endpoints = @(Get-NetUDPEndpoint -OwningProcess $process.Id -LocalPort 8896 -ErrorAction SilentlyContinue)
            if ($listenAddress) {
                Check ($endpoints.Count -eq 1 -and $endpoints[0].LocalAddress -eq $listenAddress) 'UDP listens only on the displayed IPv4 address'
            } else {
                Check (@($endpoints | Where-Object LocalAddress -eq '0.0.0.0').Count -gt 0) 'UDP listens on all IPv4 adapters, including LAN and Tailscale'
            }
        } else {
            Check ($feedback -match 'HOST-FEEDBACK Failed.*Could not start hosting:') 'A real occupied-port failure is shown to the player'
            Check ($feedback -match 'hud=Something went wrong') 'The failed startup has persistent HUD feedback'
            Start-Sleep -Seconds 1
            Check ((Probe 'hud-ui') -match 'status=\[Something went wrong') 'The actual rendered status plate shows the startup failure'
        }
        Copy-Item -LiteralPath "$install\BepInEx\LogOutput.log" -Destination (Join-Path $evidence ($scenario + '.log'))
        Stop-Process -Id $process.Id -Force
        $process = $null
        if ($blocker) { $blocker.Dispose(); $blocker = $null }
        Start-Sleep -Seconds 1
    }
    Write-Output ('Evidence: ' + $evidence)
} finally {
    if ($process -and -not $process.HasExited) { Stop-Process -Id $process.Id -Force }
    if ($blocker) { $blocker.Dispose() }
    Restore-GamePrefs $prefs | Out-Null
    Remove-Item Env:GK2COOP_TEST_HOST_PATH,Env:GK2COOP_TEST_MENU_CONNECT,Env:GK2COOP_TEST_SAVE_FOLDER -ErrorAction SilentlyContinue
    if (($before -join "`n") -ne (@(Fingerprint) -join "`n")) { throw 'Personal save hashes changed.' }
    Add-Content -LiteralPath (Join-Path $evidence 'checks.txt') -Value 'Personal save hashes verified unchanged.'
    Write-Output 'Personal save hashes verified unchanged.'
}
