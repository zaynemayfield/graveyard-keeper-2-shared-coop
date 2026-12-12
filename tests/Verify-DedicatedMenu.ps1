[CmdletBinding()]
param([Parameter(Mandatory)][string]$Checkpoint, [int]$Port = 8931)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
. "$PSScriptRoot\GameplayProbe\TestSafety.ps1"
$copies = @{ Host = "$root\testbed\GK2Coop-Peer6"; Client = "$root\testbed\GK2Coop-Peer7" }
$games = @{}
$run = Join-Path $root ('artifacts\dedicated-menu-' + (Get-Date -Format yyyyMMdd-HHmmss))
$ownerSaves = Join-Path $run 'owner'
$guestSaves = Join-Path $run 'guest'
$config = Join-Path $ownerSaves 'GK2Coop\dedicated\GK2Server.cfg'
$statusFile = "$config.status"
$sourceSlot = 'Steam_1'

function Record([string]$Message) {
    Add-Content -LiteralPath (Join-Path $run 'results.txt') -Value $Message
    Write-Host $Message
}
function Personal-SaveHashes {
    Get-ChildItem -LiteralPath $script:SharedGameFolder -File | Where-Object Extension -in '.dat','.info' |
        Get-FileHash | Sort-Object Path | ForEach-Object { $_.Path + ':' + $_.Hash }
}
function Wait-For([int]$Seconds, [string]$Name, [scriptblock]$Condition) {
    $deadline = [datetime]::UtcNow.AddSeconds($Seconds)
    do {
        if (& $Condition) { return }
        Start-Sleep -Milliseconds 400
    } while ([datetime]::UtcNow -lt $deadline)
    throw "Timed out waiting for $Name."
}
function Probe([string]$Peer, [string]$Command) {
    $response = & "$PSScriptRoot\GameplayProbe\Invoke-Probe.ps1" -Peer $Peer -Command $Command -TimeoutSeconds 20
    if ($response -match '(?m)^ERROR') { throw $response }
    return ($response -split "\n", 2)[1].Trim()
}
function Menu([string]$Pattern) { (Probe Host 'menu-ui|describe') -match $Pattern }
function Click([string]$Label) {
    if ((Probe Host "menu-ui|click|$Label") -notmatch '^MENU-UI clicked ') { throw "No menu control named $Label." }
}
function Show([string]$Name) {
    $file = Join-Path $run "$Name.png"
    Start-Sleep -Milliseconds 400
    Probe Host "shot|$file" | Out-Null
    Wait-For 10 $Name { Test-Path -LiteralPath $file }
}
function State([string]$Expected) {
    (Test-Path -LiteralPath $statusFile) -and (Get-Content -LiteralPath $statusFile -TotalCount 1) -eq $Expected
}
function Start-Rendered([string]$Peer, [string]$SaveFolder) {
    $env:GK2COOP_TEST_SAVE_FOLDER = $SaveFolder
    $games[$Peer] = Start-TestGame $copies[$Peer]
    Wait-For 120 "$Peer main menu" {
        if ($games[$Peer].HasExited) { throw "$Peer exited early." }
        $log = Join-Path $copies[$Peer] 'BepInEx\LogOutput.log'
        if (!(Test-Path -LiteralPath $log)) { return $false }
        $entries = Get-Content -LiteralPath $log -Raw
        $entries -match 'Co-op button added to the main menu' -and $entries -match 'Automatic native initialization completed'
    }
    Wait-For 20 "$Peer menu state" { (Probe $Peer 'menu-status') -match 'gameState=MainMenu' }
}
function Wait-Joined([string]$Peer) {
    Wait-For 125 "$Peer to load the copied world and connect" {
        (Get-Content -LiteralPath (Join-Path $copies[$Peer] 'BepInEx\LogOutput.log') -Raw) -match 'accepted the connection'
    }
    Wait-For 30 "$Peer welcome" { (Probe $Peer 'party-state') -match 'welcomed=True' }
}
function Open-Dedicated {
    Click 'entry'
    Wait-For 12 'Co-op menu' { Menu 'page=Root' }
    Click 'Dedicated server'
    Wait-For 12 'dedicated server menu' { Menu 'page=Dedicated' }
}

foreach ($path in $copies.Values) { Assert-TestInstall $path }
if (Get-TestGameProcesses @($copies.Values)) { throw 'Close the disposable game copies before testing.' }
if (Get-NetUDPEndpoint -LocalPort $Port -ErrorAction SilentlyContinue) { throw 'The test port is already occupied.' }
New-Item -ItemType Directory -Path $ownerSaves,$guestSaves -Force | Out-Null
foreach ($extension in 'dat','info') {
    Copy-Item -LiteralPath (Join-Path $Checkpoint "Steam_1.$extension") -Destination "$ownerSaves\$sourceSlot.$extension"
}
$original = Get-ChildItem -LiteralPath $ownerSaves -File | Get-FileHash
$boot = Join-Path $copies.Host 'GraveyardKeeper2_Data\boot.config'
$originalBoot = (Get-FileHash -LiteralPath $boot).Hash
$before = @(Personal-SaveHashes)
$prefs = Save-GamePrefs
$env:GK2COOP_TEST_MENU_CONNECT = '1'
Remove-Item Env:GK2COOP_TEST_CONTINUE_SLOT, Env:GK2COOP_TEST_HEADLESS -ErrorAction SilentlyContinue
try {
    foreach ($peer in $copies.Keys) {
        [Environment]::SetEnvironmentVariable("GK2COOP_TEST_$($peer.ToUpperInvariant())_PATH", $copies[$peer])
        $plugins = Join-Path $copies[$peer] 'BepInEx\plugins\GK2Coop'
        Copy-Item -LiteralPath "$root\src\GK2Coop\bin\Release\net472\GK2Coop.dll",
            "$PSScriptRoot\GameplayProbe\bin\Release\net472\GameplayProbe.dll" -Destination $plugins -Force
        foreach ($leaf in 'LogOutput.log','GK2Coop.Probe.command','GK2Coop.Probe.command.result') {
            Remove-Item -LiteralPath (Join-Path $copies[$peer] "BepInEx\$leaf") -ErrorAction SilentlyContinue
        }
        Set-Content -LiteralPath (Join-Path $copies[$peer] 'BepInEx\config\com.fabio.gk2coop.cfg') "[Network]`nStartupMode = None`nTransport = IP`n[Testing]`nRelaxStartupGate = true`n"
    }
    Start-Rendered Host $ownerSaves
    Probe Host 'dedicated-menu|keep-resolution' | Out-Null
    Probe Host 'resolution|1280|720' | Out-Null
    Open-Dedicated
    Show offline
    Click 'Server settings'
    Wait-For 10 'server settings form' { Menu 'Choose saved game.*Listen address' }
    Click 'Choose saved game'
    Wait-For 10 'saved game list' { Menu 'server uses its own copy.*Day ' }
    Click 'Day'
    Wait-For 10 'server copy and startup form' { Menu 'World settings.*Start server' }
    Probe Host "dedicated-menu|type|Port|$Port" | Out-Null
    Probe Host 'dedicated-menu|type|Listen address|127.0.0.1' | Out-Null
    Show settings
    Click 'World settings'
    Wait-For 10 'server rules tabs' { Menu 'Changes are saved to this server copy' }
    Click 'Party'
    Wait-For 10 'Party rules' { Menu 'Help with active work' }
    if ((Probe Host 'dedicated-menu|click|Help with active work|On') -ne 'DEDICATED-MENU clicked') { throw 'Did not change the server copy rule.' }
    Show rules
    Click 'Back'
    Wait-For 10 'server settings shown again' { Menu 'Listen address' }
    Click 'Start server'
    Wait-For 180 'server launched through the main menu' {
        if (State failed) { throw (Get-Content -LiteralPath $statusFile | Select-Object -Last 2) }
        State ready
    }
    Wait-For 10 'ready controls' { Menu 'Join server.*Save world.*Server operators.*Save and stop server' }
    Show ready
    if ((Get-Content -LiteralPath "$config.unity.log" -Raw) -notmatch 'Renderer:\s+Null Device') { throw 'The child used a graphics renderer.' }
    Record 'PASS main menu copied the save, edited world rules and started a graphics-free child on the configured endpoint'

    Click 'Server operators'
    Wait-For 10 'operator list' { Menu 'Add operator' }
    Click 'Add operator'
    Wait-For 10 'permission choices' { Menu 'Operator name.*Create pairing code' }
    Probe Host 'dedicated-menu|type|Operator name|Menu Keeper' | Out-Null
    Probe Host 'dedicated-menu|click|World settings|Off' | Out-Null
    Probe Host 'dedicated-menu|click|Manage players|Off' | Out-Null
    Show permissions
    Click 'Create pairing code'
    Wait-For 10 'pairing code created' { Menu 'Copy pairing code' }
    Probe Host "dedicated-menu|save-pairing|$guestSaves\pairing-test.txt" | Out-Null
    Start-Rendered Client $guestSaves
    Probe Client "menu-bootstrap|127.0.0.1|$Port|MenuGuest" | Out-Null
    Wait-Joined Client
    Wait-For 15 'guest received the configured crew rule' { (Probe Client 'world-option|HelpWithWork') -eq 'OPTION HelpWithWork=1' }
    Wait-For 15 'guest received operator challenge' { (Probe Client 'server-operator|state') -match 'available=True' }
    Probe Client 'server-operator|pair' | Out-Null
    Wait-For 15 'guest paired with selected access' { (Probe Client 'server-operator|permissions') -eq 'OP permissions=1' }
    Record 'PASS guest copied the world, received the edited rule, and paired with save-only access from the menu'

    Wait-For 12 'operator appeared in list' { Menu 'Menu Keeper' }
    Click 'Menu Keeper'
    Wait-For 10 'operator edit form' { Menu 'Revoke operator access' }
    Probe Host 'dedicated-menu|click|Save and stop server|On' | Out-Null
    Click 'Apply'
    Wait-For 15 'operator permissions changed live' { (Probe Client 'server-operator|permissions') -eq 'OP permissions=9' }
    Click 'Back'
    Wait-For 10 'back to running server' { Menu 'Join server.*Back up world' }
    Click 'Back up world'
    Wait-For 45 'requested backup' {
        (State saved) -and @(Get-ChildItem -LiteralPath "$config.backups" -Filter '*.zip' -ErrorAction SilentlyContinue).Count -gt 0
    }
    Click 'Save and stop server'
    Wait-For 10 'stop confirmation' { Menu 'Everyone will disconnect' }
    Show stop
    Click 'Cancel'
    Wait-For 10 'cancel returned to running server' { Menu 'Join server' }
    Click 'Save and stop server'
    Wait-For 10 'stop confirmation reopened' { Menu 'Everyone will disconnect' }
    Click 'Stop server'
    Wait-For 45 'graceful stop through the menu' { State stopped }
    Wait-For 12 'server copy is available to start' { Menu 'Server stopped.*Start server' }
    Record 'PASS menu changed permissions, requested a backup, canceled shutdown, and saved before stopping'
    Click 'Start server'
    Wait-For 180 'server restarted from the same saved copy' { State ready }
    Wait-For 15 'local join button available' { Menu 'Join server' }
    Click 'Join server'
    Wait-Joined Host
    if ((Probe Host 'world-option|HelpWithWork') -ne 'OPTION HelpWithWork=1') { throw 'The restarted server lost its world settings.' }
    Record 'PASS menu restarted the server and the same game installation joined its own background server'
    Probe Host 'dedicated-menu|stop-private-server' | Out-Null
    Wait-For 45 'second server stopped cleanly' { State stopped }
    foreach ($file in $original) {
        if ((Get-FileHash -LiteralPath $file.Path).Hash -ne $file.Hash) { throw 'The original save was modified.' }
    }
    if ((Get-FileHash -LiteralPath $boot).Hash -ne $originalBoot) { throw 'The installed boot config was modified.' }
    Record 'PASS original source save and installed boot configuration are byte-for-byte unchanged'
}
finally {
    foreach ($process in Get-TestGameProcesses @($copies.Values)) {
        Stop-Process -Id $process.Id
        $process.WaitForExit(5000) | Out-Null
    }
    Restore-GamePrefs $prefs | Out-Null
    if (@(Compare-Object $before @(Personal-SaveHashes)).Count) { throw 'Personal saves changed during testing.' }
    Record 'PASS personal saves unchanged'
    Write-Host "Evidence $run"
}
