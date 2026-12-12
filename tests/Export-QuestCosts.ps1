[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Checkpoint,
    [ValidateRange(1, 65535)][int]$Port = 8938
)

$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot
. "$root/tests/GameplayProbe/TestSafety.ps1"
$game="$root/testbed/GK2Coop-Peer6"
Assert-TestInstall $game
if(Get-TestGameProcesses @($game)){throw 'The private test copy is in use.'}
if (Get-NetUDPEndpoint -LocalPort $Port -ErrorAction SilentlyContinue) { throw 'The test port is in use.' }
$evidence=Join-Path $root ('artifacts/quest-cost-audit-'+(Get-Date -Format yyyyMMdd-HHmmss))
$folder=Join-Path $evidence 'world'
New-Item -ItemType Directory -Path $folder | Out-Null
foreach ($extension in 'dat','info') {
    Copy-Item -LiteralPath (Join-Path $Checkpoint "Steam_1.$extension") -Destination $folder
}
$config=Join-Path $evidence 'GK2Server.cfg'
@"
[Server]
SaveSlot = Steam_1
DataDirectory = world
ListenAddress = 127.0.0.1
Port = $Port
PauseWhenEmpty = true
AutosaveSeconds = 0
BackupSeconds = 0
"@ | Set-Content -LiteralPath $config
$env:GK2COOP_TEST_SAVE_FOLDER=$folder
$env:GK2COOP_TEST_HOST_PATH=$game
$env:GK2COOP_TEST_QUIET='1'
$env:GK2COOP_TEST_MENU_CONNECT='1'
$plugins=Join-Path $game 'BepInEx/plugins/GK2Coop'
Copy-Item -LiteralPath "$root/tests/GameplayProbe/bin/Release/net472/GameplayProbe.dll",
    "$root/src/GK2Coop/bin/Release/net472/GK2Coop.dll" -Destination $plugins -Force
$commandPath=Join-Path $game 'BepInEx/GK2Coop.Probe.command'
[IO.File]::Delete($commandPath)
[IO.File]::Delete("$commandPath.result")
$prefs=Save-GamePrefs
$process=$null
try {
    $process=& "$root/scripts/GK2Server.ps1" -Action Start -ConfigPath $config -GamePath $game
    $deadline=[datetime]::UtcNow.AddSeconds(185)
    $ready = $false
    do {
        if($process.HasExited){throw 'The private test server exited while loading.'}
        $ready = (Test-Path -LiteralPath "$config.status") -and
            (& "$root/scripts/GK2Server.ps1" -Action Status -ConfigPath $config).State -eq 'ready'
        if ($ready) { break }
        Start-Sleep -Milliseconds 500
    } while ([datetime]::UtcNow -lt $deadline)
    if (!$ready) { throw 'The private test server did not finish loading.' }
    $result=& "$root/tests/GameplayProbe/Invoke-Probe.ps1" -Peer Host -Command 'quest-cost-audit|graphs' -TimeoutSeconds 180
    if ($result -match '(?m)^ERROR') { throw $result }
    Write-Output $result
} finally {
    try {
        if ($process -and !$process.HasExited) {
            try { & "$root/scripts/GK2Server.ps1" -Action Stop -ConfigPath $config | Out-Null }
            finally { if (!$process.WaitForExit(8000)) { $process.Kill() } }
        }
    } finally {
        Restore-GamePrefs $prefs | Out-Null
        Write-Output "Evidence $evidence"
    }
}
