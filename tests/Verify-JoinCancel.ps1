[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$PreSpawnSave,
    [Parameter(Mandatory)][string]$PrisonSave,
    [int]$Port = 8966
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
. "$PSScriptRoot/GameplayProbe/TestSafety.ps1"
$launcher = "$root/scripts/GK2Server.ps1"
$hostGame = "$root/testbed/GK2Coop-Peer6"
$guestGame = "$root/testbed/GK2Coop-Peer7"
Assert-TestInstall $hostGame
Assert-TestInstall $guestGame
if (Get-TestGameProcesses @($hostGame, $guestGame)) { throw 'A private test copy is already running.' }
if (Get-NetUDPEndpoint -LocalPort $Port, ($Port + 1) -ErrorAction SilentlyContinue) { throw 'A test port is occupied.' }

$evidence = Join-Path $root ('artifacts/join-cancel-' + (Get-Date -Format yyyyMMdd-HHmmss))
New-Item -ItemType Directory -Path "$evidence/pre-spawn", "$evidence/prison", "$evidence/guest" | Out-Null
foreach ($ext in 'dat', 'info') {
    Copy-Item -LiteralPath (Join-Path $PreSpawnSave "Steam_1.$ext") -Destination "$evidence/pre-spawn"
    Copy-Item -LiteralPath (Join-Path $PrisonSave "Steam_1.$ext") -Destination "$evidence/prison"
}

function Probe([string]$Peer, [string]$Command) {
    $response = & "$PSScriptRoot/GameplayProbe/Invoke-Probe.ps1" -Peer $Peer -Command $Command -TimeoutSeconds 20
    if ($response -match '(?m)^ERROR ') { throw $response }
    return ($response -split "\n", 2)[1].Trim()
}
function Require([bool]$Condition, [string]$Message) {
    if (!$Condition) { throw $Message }
}
function Wait-For([int]$Seconds, [string]$Description, [scriptblock]$Check) {
    $deadline = (Get-Date).AddSeconds($Seconds)
    do {
        if (& $Check) { return }
        Start-Sleep -Milliseconds 350
    } while ((Get-Date) -lt $deadline)
    throw "Timed out waiting for $Description."
}
function Record([string]$Message) {
    $Message | Tee-Object -FilePath "$evidence/results.txt" -Append
}
function Write-ServerConfig([string]$Folder) {
    $path = "$evidence/$Folder.cfg"
    @"
[Server]
SaveSlot = Steam_1
DataDirectory = $Folder
ListenAddress = 127.0.0.1
Port = $Port
PauseWhenEmpty = true
AutosaveSeconds = 0
BackupSeconds = 0
"@ | Set-Content -LiteralPath $path
    return $path
}
function Cancel-Join([string]$Heading, [switch]$CloseCross) {
    Wait-For 15 "$Heading and its Cancel button" {
        (Probe Client 'status-ui|describe') -match ("Working \[" + $Heading + "\].*button=Cancel")
    }
    if ($CloseCross) {
        Require ((Probe Client 'server-operator|header-close|status|click') -match 'clickable=True') 'The progress window X was unavailable.'
    } else {
        Probe Client 'status-ui|ok' | Out-Null
    }
    Wait-For 10 'the pending join to disconnect' {
        (Probe Client 'menu-status') -match 'listening=False connected=False gameState=MainMenu' -and
        (Probe Client 'status-ui|describe') -eq 'STATUS-UI hidden'
    }
    Require ((Probe Client 'menu-ui|describe') -match 'page=Join') 'Cancel did not return to the Join page.'
    Require (!(Get-ChildItem -LiteralPath "$evidence/guest" -Filter 'GK2Coop_*' -File)) 'Cancel left a world-copy file.'
}
function Click-Join {
    Require ((Probe Client 'menu-ui|click|Join') -eq 'MENU-UI clicked Join') 'The Join button was unavailable.'
}

$prefs = Save-GamePrefs
$processes = @()
$env:GK2COOP_TEST_HOST_PATH = $hostGame
$env:GK2COOP_TEST_CLIENT_PATH = $guestGame
$env:GK2COOP_TEST_MENU_CONNECT = '1'
$guestConfig = "$guestGame/BepInEx/config/com.fabio.gk2coop.cfg"
Copy-Item -LiteralPath $guestConfig -Destination "$evidence/guest-config.before"
try {
    foreach ($game in $hostGame, $guestGame) {
        Copy-Item -LiteralPath "$root/src/GK2Coop/bin/Release/net472/GK2Coop.dll" -Destination "$game/BepInEx/plugins/GK2Coop" -Force
    }
    $invalid = Write-ServerConfig 'pre-spawn'
    $before = (Get-FileHash -LiteralPath "$evidence/pre-spawn/Steam_1.dat").Hash
    $badServer = & $launcher -Action Start -ConfigPath $invalid -GamePath $hostGame
    $processes += $badServer
    Require ($badServer.WaitForExit(100000)) 'The pre-spawn server failed to exit.'
    $outcome = & $launcher -Action Status -ConfigPath $invalid
    Require ($outcome.State -eq 'failed' -and $outcome.Detail -match 'before the player spawned in the prison') "Unexpected startup status: $($outcome.State) $($outcome.Detail)"
    Require ($before -eq (Get-FileHash -LiteralPath "$evidence/pre-spawn/Steam_1.dat").Hash) 'The startup check changed the rejected save.'
    Record 'PASS Dedicated startup rejected the actual pre-spawn save before the listener opened.'

    $valid = Write-ServerConfig 'prison'
    $server = & $launcher -Action Start -ConfigPath $valid -GamePath $hostGame
    $processes += $server
    Wait-For 120 'the playable server' {
        if ($server.HasExited) {
            $status = & $launcher -Action Status -ConfigPath $valid
            throw "The playable server exited: $($status.Detail)"
        }
        (Test-Path -LiteralPath "$valid.status") -and
            (& $launcher -Action Status -ConfigPath $valid).State -eq 'ready'
    }

    $cfg = [IO.File]::ReadAllText($guestConfig)
    $cfg = $cfg -replace '(?m)^StartupMode = .*?(?=\r?$)','StartupMode = None' -replace '(?m)^AutoStartNewGame = .*?(?=\r?$)','AutoStartNewGame = false'
    $cfg = $cfg -replace '(?m)^Address = .*?(?=\r?$)','Address = 127.0.0.1' -replace '(?m)^Port = .*?(?=\r?$)',"Port = $($Port + 1)"
    [IO.File]::WriteAllText($guestConfig,$cfg)
    $guestLog = "$guestGame/BepInEx/LogOutput.log"
    if (Test-Path -LiteralPath $guestLog) {
        Move-Item -LiteralPath $guestLog -Destination "$evidence/client-before.log"
    }
    $env:GK2COOP_TEST_SAVE_FOLDER = "$evidence/guest"
    $guest = Start-TestGame $guestGame
    $processes += $guest
    Wait-For 100 'the guest main menu and networking' {
        $log = Get-Content "$guestGame/BepInEx/LogOutput.log" -Raw -ErrorAction SilentlyContinue
        $log -match 'Co-op button added to the main menu' -and $log -match 'Automatic native initialization completed'
    }
    Wait-For 20 'the guest to be in the native main menu' { (Probe Client 'menu-status') -match 'gameState=MainMenu' }
    Probe Client 'menu-ui|open|WorldSettings' | Out-Null
    Wait-For 10 'the World settings page' { (Probe Client 'menu-ui|describe') -match 'page=WorldSettings.*<Resources>' }
    Require ((Probe Client 'server-operator|header-close|main|click') -match 'clickable=True') 'The main-menu X was unavailable.'
    Wait-For 10 'the co-op window to close' { (Probe Client 'menu-ui|describe') -match 'page=Closed.*window=hidden' }
    Record 'PASS The main-menu X closed nested World settings in one click.'
    Probe Client 'menu-ui|open|Join' | Out-Null
    Wait-For 10 'the co-op join form' { (Probe Client 'menu-ui|describe') -match 'Join by LAN' }
    Require ((Probe Client 'menu-ui|click|Join by LAN') -eq 'MENU-UI clicked Join by LAN') 'Could not open the LAN fields.'
    Click-Join
    Cancel-Join 'Connecting' -CloseCross
    Click-Join
    Wait-For 12 'the same address and port to be retained' {
        (Probe Client 'status-ui|describe') -match ("127\.0\.0\.1:" + ($Port + 1))
    }
    Cancel-Join 'Connecting'
    Record 'PASS Cancel returned from an unanswered port to the join form with the address and port retained.'

    Require ((Probe Host 'stability-hold-bootstrap|true') -eq 'BOOTSTRAP hold=True') 'Could not hold the world copy open.'
    Probe Client "menu-host-port|$Port" | Out-Null
    Click-Join
    Cancel-Join 'Copying the world' -CloseCross
    Probe Host 'stability-hold-bootstrap|false' | Out-Null
    Record 'PASS The progress window X stopped the world transfer and left no copied slot.'

    Click-Join
    Wait-For 120 'the guest to join on retry' { (Get-Content "$guestGame/BepInEx/LogOutput.log" -Raw) -match 'accepted the connection' }
    Wait-For 25 'the guest to regain control in the prison' { (Probe Client 'prison-status') -match 'scene=Prison.*control=True' }
    Require (@(Get-ChildItem -LiteralPath "$evidence/guest" -Filter 'GK2Coop_*.info' -File).Count -eq 1) 'Retry created an unexpected number of world copies.'
    Record 'PASS The same client joined successfully and regained control in the prison after both cancellations.'
    & $launcher -Action Stop -ConfigPath $valid | Out-Null
    Require ($server.WaitForExit(40000)) 'The test server did not finish saving and stop.'
} finally {
    foreach ($process in $processes) {
        if (!$process.HasExited) { Stop-Process -Id $process.Id; $process.WaitForExit(5000) | Out-Null }
    }
    Copy-Item -LiteralPath "$evidence/guest-config.before" -Destination $guestConfig -Force
    Copy-Item -LiteralPath "$guestGame/BepInEx/LogOutput.log" -Destination "$evidence/client.log" -ErrorAction SilentlyContinue
    Restore-GamePrefs $prefs | Out-Null
    Write-Host "Evidence $evidence"
}
