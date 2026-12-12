[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Checkpoint,
    [int]$Port = 8928
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
. "$PSScriptRoot/GameplayProbe/TestSafety.ps1"
$game = "$root/testbed/GK2Coop-Peer6"
$launcher = "$root/scripts/GK2Server.ps1"
Assert-TestInstall $game
if (Get-TestGameProcesses @($game)) { throw 'The private startup test copy is busy.' }
if (Get-NetUDPEndpoint -LocalPort $Port -ErrorAction SilentlyContinue) { throw 'The test port is occupied.' }
$evidence = Join-Path $root ('artifacts/dedicated-startup-' + (Get-Date -Format yyyyMMdd-HHmmss))
$data = "$evidence/world"
New-Item -ItemType Directory -Path $data | Out-Null
foreach ($extension in 'dat','info') {
    Copy-Item -LiteralPath (Join-Path $Checkpoint "Steam_1.$extension") -Destination $data
}
Copy-Item -LiteralPath "$data/Steam_1.info" -Destination "$data/Steam_99.info"
Copy-Item -LiteralPath "$root/src/GK2Coop/bin/Release/net472/GK2Coop.dll" -Destination "$game/BepInEx/plugins/GK2Coop" -Force
$before = Get-ChildItem -LiteralPath $data -File | Get-FileHash
$prefs = Save-GamePrefs

function Check-Rejection([string]$Case, [string]$Config, [string]$Expected) {
    $file = "$evidence/$Case.cfg"
    Set-Content -LiteralPath $file -Value $Config
    $process = & $launcher -Action Start -ConfigPath $file -GamePath $game
    try {
        if (!$process.WaitForExit(120000)) { throw "$Case did not exit." }
        $status = & $launcher -Action Status -ConfigPath $file
        if ($status.State -ne 'failed' -or $status.Detail -notmatch $Expected) {
            throw "$Case returned $($status.State). $($status.Detail)"
        }
        "PASS $Case. $($status.Detail)" | Tee-Object -FilePath "$evidence/results.txt" -Append
    } finally {
        if (!$process.HasExited) { Stop-Process -Id $process.Id; $process.WaitForExit(5000) | Out-Null }
    }
}

$config = @"
[Server]
SaveSlot = Steam_1
DataDirectory = world
ListenAddress = 127.0.0.1
Port = $Port
PauseWhenEmpty = true
AutosaveSeconds = 0
"@
try {
    Check-Rejection 'invalid-port' ($config.Replace("Port = $Port", 'Port = broken')) '\[Server\] Port must be'
    Check-Rejection 'invalid-autosave' ($config.Replace('AutosaveSeconds = 0','AutosaveSeconds = broken')) '\[Server\] AutosaveSeconds must be'
    Check-Rejection 'invalid-backup-retention' ($config + "`nBackupRetention = 0") '\[Server\] BackupRetention must be'
    Check-Rejection 'invalid-idle' ($config.Replace('PauseWhenEmpty = true','PauseWhenEmpty = broken')) '\[Server\] PauseWhenEmpty must be'
    Check-Rejection 'invalid-rule' ($config + "`n[World]`nInventorySlots = broken") '\[World\] InventorySlots'
    Check-Rejection 'missing-save' ($config.Replace('Steam_1', 'Steam_99')) 'Both save files for slot Steam_99 must exist'
    $socket = [Net.Sockets.UdpClient]::new([Net.IPEndPoint]::new([Net.IPAddress]::Loopback, $Port))
    try { Check-Rejection 'busy-port' $config 'Could not bind to' }
    finally { $socket.Dispose() }
    $lock = [IO.File]::Open("$data/.Steam_1.gk2server.lock", 'OpenOrCreate', 'ReadWrite', 'None')
    try { Check-Rejection 'locked-save' $config 'Could not lock save slot Steam_1' }
    finally { $lock.Dispose() }
    $file = "$evidence/duplicate.cfg"
    Set-Content -LiteralPath $file -Value $config
    $lock = [IO.File]::Open("$file.lock", 'OpenOrCreate', 'ReadWrite', 'None')
    try {
        $message = try { & $launcher -Action Start -ConfigPath $file -GamePath $game } catch { $_.Exception.Message }
        if ($message -notmatch 'Check whether that server is already running') { throw 'The launcher accepted the active config lock.' }
        'PASS The duplicate-config launcher refused to start.' | Tee-Object -FilePath "$evidence/results.txt" -Append
    } finally { $lock.Dispose() }
    $interrupted = "$evidence/interrupted.cfg"
    Set-Content -LiteralPath $interrupted -Value $config
    Set-Content -LiteralPath "$interrupted.restoring" -Value 'private fixture'
    $message = try { & $launcher -Action Start -ConfigPath $interrupted -GamePath $game } catch { $_.Exception.Message }
    if ($message -notmatch 'restore was interrupted') { throw 'The launcher would start after an interrupted restore.' }
    'PASS The launcher refused to start after an interrupted restore.' | Tee-Object -FilePath "$evidence/results.txt" -Append
    foreach ($file in $before) {
        if ((Get-FileHash -LiteralPath $file.Path).Hash -ne $file.Hash) { throw "Startup rejection changed fixture $($file.Path)." }
    }
    'PASS Startup error cases left the save files unchanged.' | Tee-Object -FilePath "$evidence/results.txt" -Append
} finally {
    Restore-GamePrefs $prefs | Out-Null
    Write-Host "Evidence $evidence"
}
