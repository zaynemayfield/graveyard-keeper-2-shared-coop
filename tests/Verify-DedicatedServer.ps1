[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Checkpoint,
    [int]$Port = 8929,
    [switch]$OperatorUiOnly,
    [switch]$ItemGrantsOnly,
    [switch]$StoryRecoveryOnly,
    [switch]$QuestRecoveryOnly,
    [switch]$StoryMarkersOnly,
    [switch]$TownHarvestOnly,
    [switch]$StoryLeaderOnly,
    [switch]$ScoutHouseOnly
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
. "$PSScriptRoot\GameplayProbe\TestSafety.ps1"
$launcher = "$root\scripts\GK2Server.ps1"
$slots = @('Host', 'Client', 'Third')
$copies = @{
    Host = "$root\testbed\GK2Coop-Peer6"
    Client = "$root\testbed\GK2Coop-Peer7"
    Third = "$root\testbed\GK2Coop-Peer8"
}
$guests = @{ Client = 'FirstGuest'; Third = 'SecondGuest' }
$game = @{}
$evidence = Join-Path $root ('artifacts\dedicated-' + (Get-Date -Format yyyyMMdd-HHmmss))
$data = Join-Path $evidence 'world'
$config = Join-Path $evidence 'GK2Server.cfg'
$quest = '28_base_fairy_swamp_map'

function Record([string]$Line) {
    Add-Content -LiteralPath (Join-Path $evidence 'results.txt') -Value $Line
    Write-Host $Line
}
function Assert([bool]$Condition, [string]$Message) {
    if (!$Condition) { throw $Message }
}
function Wait-For([int]$Seconds, [string]$Message, [scriptblock]$Condition) {
    $deadline = [datetime]::UtcNow.AddSeconds($Seconds)
    do {
        if (& $Condition) { return }
        Start-Sleep -Milliseconds 500
    } while ([datetime]::UtcNow -lt $deadline)
    throw "Timed out: $Message"
}
function Log([string]$Peer) { Join-Path $copies[$Peer] 'BepInEx\LogOutput.log' }
function Probe([string]$Peer, [string]$Command) {
    $reply = & "$PSScriptRoot\GameplayProbe\Invoke-Probe.ps1" -Peer $Peer -Command $Command -TimeoutSeconds 20
    if ($reply -match '(?m)^ERROR') { throw $reply }
    return ($reply -split "\n", 2)[1].Trim()
}
function Choose-OperatorButton([string]$Label) {
    Assert ((Probe Client "server-operator|click|$Label") -match 'chose') "Could not choose '$Label'."
}
function Set-ClientPermissions([string[]]$Permissions, [int]$Mask) {
    $entry = & $launcher -Action Operators -ConfigPath $config | Where-Object Operator -eq FirstGuest
    Assert ($null -ne $entry) 'Operator is missing from the registry.'
    & $launcher -Action SetOperatorPermissions -ConfigPath $config -OperatorId $entry.Id -Permissions $Permissions | Out-Null
    Wait-For 15 'live operator permission change' { (Probe Client 'server-operator|permissions') -eq "OP permissions=$Mask" }
}
function Capture-OperatorPage([string]$Name) {
    if (!$OperatorUiOnly -and !$ItemGrantsOnly -and !$StoryRecoveryOnly -and !$QuestRecoveryOnly -and !$StoryMarkersOnly) { return }
    Start-Sleep -Milliseconds 650
    $path = Join-Path $evidence "ui-$Name.png"
    Probe Client "screenshot|$path" | Out-Null
    Wait-For 10 "operator capture $Name" { Test-Path -LiteralPath $path }
}
function Start-Server {
    Remove-Item Env:GK2COOP_TEST_SAVE_FOLDER -ErrorAction SilentlyContinue
    $game.Host = & $launcher -Action Start -ConfigPath $config -GamePath $copies.Host
    Wait-For 185 'the selected save to start hosting' {
        if ($game.Host.HasExited) { throw "Server exited. See $(Log Host) and $config.unity.log" }
        if (Test-Path "$config.status") {
            $status = & $launcher -Action Status -ConfigPath $config
            return $status.State -eq 'ready' -and $status.ProcessId -eq $game.Host.Id
        }
        return $false
    }
    Assert ((Get-Content -LiteralPath "$config.unity.log" -Raw) -match 'Renderer:\s+Null Device') 'Unity did not use the null graphics device.'
    Wait-For 10 'the empty world to pause' { (Probe Host speed) -eq 'SPEED 0 asleep=False' }
}
function Start-Guest([string]$Peer) {
    Remove-Item -LiteralPath (Log $Peer) -ErrorAction SilentlyContinue
    $env:GK2COOP_TEST_SAVE_FOLDER = Join-Path $evidence $Peer
    $game[$Peer] = Start-TestGame $copies[$Peer]
}
function Join-Guest([string]$Peer) {
    Wait-For 120 "$Peer main menu" {
        if ($game[$Peer].HasExited) { throw "$Peer exited. See $(Log $Peer)." }
        $log = Get-Content -LiteralPath (Log $Peer) -Raw -ErrorAction SilentlyContinue
        $log -match 'Co-op button added to the main menu' -and $log -match 'Automatic native initialization completed'
    }
    Wait-For 25 "$Peer at the menu" { (Probe $Peer menu-status) -match 'gameState=MainMenu' }
    Probe $Peer "menu-bootstrap|127.0.0.1|$Port|$($guests[$Peer])" | Out-Null
    Wait-For 120 "$Peer join" {
        (Get-Content -LiteralPath (Log $Peer) -Raw -ErrorAction SilentlyContinue) -match 'accepted the connection'
    }
    Wait-For 30 "$Peer welcome" { (Probe $Peer party-state) -match 'welcomed=True' }
}
function Stop-Copies {
    foreach ($process in $game.Values) {
        if (!$process.HasExited) { Stop-Process -Id $process.Id; $process.WaitForExit(5000) | Out-Null }
    }
}
function Capture([string]$Stage) {
    foreach ($peer in $slots) {
        if (Test-Path -LiteralPath (Log $peer)) {
            Copy-Item -LiteralPath (Log $peer) -Destination (Join-Path $evidence "$Stage-$peer.log")
        }
    }
    if (Test-Path -LiteralPath "$config.unity.log") {
        Copy-Item -LiteralPath "$config.unity.log" -Destination (Join-Path $evidence "$Stage-server-unity.log")
    }
}
function Stop-Server {
    & $launcher -Action Stop -ConfigPath $config | Out-Null
    Wait-For 45 'server save and stop' { $game.Host.HasExited }
    $status = & $launcher -Action Status -ConfigPath $config
    Assert ($status.State -eq 'stopped') 'Server did not finish saving before exit.'
}
function Quest-Is([string]$State) {
    foreach ($peer in $slots) {
        if ((Probe $peer "story-quests|^$quest$") -notmatch "=$State$") { return $false }
    }
    return $true
}
function Get-Sticks([string]$Peer) {
    $count = Probe $Peer 'count|stick'
    if ($count -notmatch 'player=(\d+)') { throw $count }
    return [int]$Matches[1]
}
function Check-Settings {
    foreach ($peer in $slots) {
        Assert ((Probe $peer 'world-option|InventorySlots') -eq 'OPTION InventorySlots=24') "$peer inventory rule disagreed."
        Assert ((Probe $peer 'inventory-rules|backpack') -match 'slots=24') "$peer inventory size disagreed."
        Assert ((Probe $peer 'inventory-rules|stack|stick') -match 'live=120$') "$peer stick stack limit disagreed."
    }
}
function Personal-SaveHashes {
    Get-ChildItem -LiteralPath $script:SharedGameFolder -File |
        Where-Object { $_.Extension -in '.dat', '.info' -and $_.Name -notlike 'GK2Coop_*' } |
        Get-FileHash | Sort-Object Path | ForEach-Object { $_.Path + ':' + $_.Hash }
}
function Assert-Locked([string]$Path) {
    Assert (Test-Path -LiteralPath $Path -PathType Leaf) "Expected a lock file at $Path."
    try {
        $stream = [IO.File]::Open($Path, [IO.FileMode]::Open, [IO.FileAccess]::ReadWrite, [IO.FileShare]::None)
    } catch [IO.IOException] { return }
    $stream.Dispose()
    throw "A second process could acquire $Path."
}

foreach ($copy in $copies.Values) { Assert-TestInstall $copy }
Assert (!(Get-TestGameProcesses @($copies.Values))) 'Close the disposable game copies before testing.'
Assert (!(Get-NetUDPEndpoint -LocalPort $Port -ErrorAction SilentlyContinue)) 'The test port is already in use.'
New-Item -ItemType Directory -Path $data | Out-Null
foreach ($ext in 'dat', 'info') {
    Copy-Item -LiteralPath (Join-Path $Checkpoint "Steam_1.$ext") -Destination $data
}
@"
[Server]
SaveSlot = Steam_1
DataDirectory = world
ListenAddress = 127.0.0.1
Port = $Port
PauseWhenEmpty = true
AutosaveSeconds = 0
BackupSeconds = 1800
BackupRetention = 2

[World]
InventorySlots = 24
StackLimits = stick=120
"@ | Set-Content -LiteralPath $config
if ($OperatorUiOnly) { Add-Content -LiteralPath $config -Value 'CrewMeals = 1' }
$before = @(Personal-SaveHashes)
$prefs = Save-GamePrefs
$env:GK2COOP_TEST_MENU_CONNECT = '1'
$env:GK2COOP_TEST_QUIET = '1'
if ($ScoutHouseOnly) { $env:GK2COOP_TEST_TRACE_HUD = '1' }
Remove-Item Env:GK2COOP_TEST_CONTINUE_SLOT, Env:GK2COOP_TEST_HEADLESS -ErrorAction SilentlyContinue
try {
    foreach ($peer in $slots) {
        $copy = $copies[$peer]
        $envKey = if ($peer -eq 'Host') { 'HOST' } elseif ($peer -eq 'Client') { 'CLIENT' } else { 'THIRD' }
        [Environment]::SetEnvironmentVariable("GK2COOP_TEST_${envKey}_PATH", $copy)
        $plugin = Join-Path $copy 'BepInEx\plugins\GK2Coop'
        Copy-Item -LiteralPath "$root\src\GK2Coop\bin\Release\net472\GK2Coop.dll",
            "$PSScriptRoot\GameplayProbe\bin\Release\net472\GameplayProbe.dll" -Destination $plugin -Force
        Remove-Item -LiteralPath (Log $peer), (Join-Path $copy 'BepInEx\GK2Coop.Probe.command'),
            (Join-Path $copy 'BepInEx\GK2Coop.Probe.command.result') -ErrorAction SilentlyContinue
        Set-Content -LiteralPath (Join-Path $copy 'BepInEx\config\com.fabio.gk2coop.cfg') -Value @"
[Network]
StartupMode = None
Transport = IP
[Coop]
LeaderOnlyProgression = $(($StoryLeaderOnly -or $ScoutHouseOnly).ToString().ToLowerInvariant())
[Testing]
RelaxStartupGate = true
"@
        if ($peer -ne 'Host') { New-Item -ItemType Directory -Path (Join-Path $evidence $peer) | Out-Null }
    }

    Start-Server
    Assert-Locked "$config.lock"
    Assert-Locked (Join-Path $data '.Steam_1.gk2server.lock')
    $clock = Probe Host world-day
    Start-Sleep -Seconds 4
    Assert ((Probe Host world-day) -eq $clock) 'The empty clock advanced.'
    Record 'PASS unattended startup, selected save, null graphics device and paused empty clock'
    Start-Guest Client
    Start-Guest Third
    Join-Guest Client
    Join-Guest Third
    Wait-For 15 'the occupied world to resume' { (Probe Host speed) -eq 'SPEED 1 asleep=False' }
    Check-Settings
    Record 'PASS two rendered guests copied the world, joined and received inventory and item stack rules'

    Probe Client 'server-operator|keep-resolution' | Out-Null
    Probe Client 'resolution|1280|720' | Out-Null
    Start-Sleep -Milliseconds 800

    if ($StoryLeaderOnly) {
        . "$PSScriptRoot\Check-DedicatedStoryLeader.ps1"
        return
    }
    if ($StoryMarkersOnly) {
        . "$PSScriptRoot\Check-DedicatedStoryMarkers.ps1"
        return
    }
    if ($TownHarvestOnly) {
        . "$PSScriptRoot\Check-DedicatedTownHarvest.ps1"
        return
    }
    if ($ScoutHouseOnly) {
        . "$PSScriptRoot\Check-DedicatedScoutHouse.ps1"
        return
    }

    if ($QuestRecoveryOnly) {
        $pockets = '5_intro_graveyard_search_pockets'
        $leaving = '5_intro_graveyard_after_morgue'
        $table = '462fc087-68fe-46ec-a666-cabb94205ad8'
        Assert ((Probe Host "story-quests|^${pockets}$") -match '=InProgress$') 'Choose a checkpoint with Search Pockets in progress.'
        Assert ((Probe Host "corpse-fixture|table-state|$table") -match 'ids=[0-9a-f-]+ .*body_certificate') 'The checkpoint needs the body and certificate on the tutorial table.'
        $grant = & $launcher -Action GrantOperator -Operator FirstGuest -Permissions Save -ConfigPath $config
        Wait-For 10 'owner pairing to be processed' { !(Test-Path -LiteralPath "$config.operator-command") }
        Set-Content -LiteralPath (Join-Path $evidence 'Client/pairing-test.txt') -Value $grant.PairingCode
        Remove-Variable grant
        Wait-For 15 'operator challenge' { (Probe Client 'server-operator|state') -eq 'OP available=True operator=False' }
        Probe Client 'server-operator|pair' | Out-Null
        Wait-For 10 'save-only permission' { (Probe Client 'server-operator|permissions') -eq 'OP permissions=1' }
        Assert ((Probe Client "server-operator|story-without-permission|RecoverQuest|$pockets") -eq 'OP sent=True') 'The signed permission request was not sent.'
        Wait-For 8 'server rejection' { (Probe Client 'server-operator|story-feedback') -match 'permission is required' }
        Set-ClientPermissions 'StoryRecovery' 32
        Probe Client 'server-operator|menu|ServerStory' | Out-Null
        Wait-For 8 'quest recovery menu' { (Probe Client 'world-ui|inspect') -match '<Advance quest step>' }
        Choose-OperatorButton 'Advance quest step'
        Wait-For 8 'active tutorial quest' { (Probe Client 'world-ui|inspect') -match '<Search Pockets>' }
        Capture-OperatorPage 'active-quests'
        Choose-OperatorButton 'Search Pockets'
        Wait-For 8 'shared quest confirmation' { (Probe Client 'world-ui|inspect') -match 'Advance this step in the shared world' }
        Choose-OperatorButton 'Advance quest step'
        Wait-For 12 'table proximity refusal' { (Probe Client 'server-operator|story-feedback') -match 'have a player stand nearby' }
        Probe Third 'teleport-wgo|autopsy_table_1' | Out-Null
        Wait-For 20 'guest arrival at the morgue table' { (Probe Third where) -match 'WHERE -7[0-9]\.[0-9]+ -38[0-9]\.' }
        Start-Sleep -Seconds 2
        Choose-OperatorButton 'Advance quest step'
        Wait-For 8 'Search Pockets in game' { (Probe Client 'world-ui|inspect') -match '<Search Pockets>' }
        Choose-OperatorButton 'Search Pockets'
        Wait-For 8 'quest confirmation ready' { (Probe Client 'world-ui|inspect') -match 'Advance this step in the shared world' }
        Choose-OperatorButton 'Advance quest step'
        Wait-For 20 'native quest recovery and travel' {
            $feedback = Probe Client 'server-operator|story-feedback'
            if ($feedback -match 'Finish the original|stand nearby|recovery is busy|already changed') { throw $feedback }
            $feedback -match 'Quest step advanced'
        }
        foreach ($peer in $slots) {
            Wait-For 20 "$peer shared journal" { (Probe $peer "story-quests|^${pockets}$") -match '=Completed$' }
        }
        Assert ((Probe Host "corpse-fixture|table-state|$table") -match 'ids=[0-9a-f-]+ .*body_certificate') 'Recovery consumed the certificate or moved the body.'
        Assert ((Probe Client "server-operator|recover-quest|$pockets") -eq 'OP sent=True') 'The repeat event was not sent.'
        Wait-For 8 'stale recovery refusal' { (Probe Client 'server-operator|story-feedback') -match 'already changed' }
        $deadline = (Get-Date).AddSeconds(65)
        do {
            if ((Probe Host bubbles) -match 'canSkip=True') { Probe Client 'server-operator|story-action|ContinueScene' | Out-Null }
            $landed = (Probe Host 'server-operator|story-landing') -match 'landing=True scene=RuinedTemple at=\(-7[0-9]\.'
        } until ($landed -or (Get-Date) -gt $deadline)
        Assert $landed 'The native morgue follow-up did not yield a landing in the morgue.'
        $endpoint = [regex]::Match((Probe Host 'server-operator|story-landing'),
            'at=\((-?\d+\.\d+), -?\d+\.\d+, (-?\d+\.\d+)\)')
        Assert $endpoint.Success 'The server did not report the morgue endpoint.'
        $endX = [double]$endpoint.Groups[1].Value
        $endZ = [double]$endpoint.Groups[2].Value
        foreach ($peer in 'Client','Third') {
            Probe $peer 'scene-stop-button' | Out-Null
            Wait-For 18 "$peer released replay" { (Probe $peer 'server-operator|story-viewing') -eq 'OP viewing=False' }
            Probe $peer 'move-body|0|-4' | Out-Null
        }
        Choose-OperatorButton 'Regroup at scene end'
        Wait-For 12 'regroup accepted' { (Probe Client 'server-operator|story-feedback') -match 'Regroup sent' }
        foreach ($peer in 'Client','Third') {
            Wait-For 15 "$peer regrouped in the morgue" {
                $where = [regex]::Match((Probe $peer where), 'WHERE (-?\d+\.\d+) (-?\d+\.\d+) scene=RuinedTemple')
                $where.Success -and [math]::Abs([double]$where.Groups[1].Value - $endX) -lt 0.75 -and
                    [math]::Abs([double]$where.Groups[2].Value - $endZ) -lt 0.75
            }
        }
        Record 'PASS F4 quest picker, morgue prerequisite, native progression, shared journal, and two guests at the morgue scene endpoint'

        Probe Client "server-operator|recover-quest|$leaving" | Out-Null
        Wait-For 10 'unperformed exit refused' { (Probe Client 'server-operator|story-feedback') -match 'Finish the original objective' }
        Probe Host "server-operator|record-missed-objective|$leaving" | Out-Null
        Assert ((Probe Host "story-quests|^${leaving}$") -match '=InProgress$') 'The missed objective fixture already completed.'
        Probe Client "server-operator|recover-quest|$leaving" | Out-Null
        Wait-For 15 'generic recovery using an observed native trigger' { (Probe Client 'server-operator|story-feedback') -match 'Quest step advanced' }
        foreach ($peer in $slots) {
            Wait-For 20 "$peer generic objective" { (Probe $peer "story-quests|^${leaving}$") -match '=Completed$' }
        }
        Record 'PASS the generic recovery refuses an unfinished action and retries a recorded native quest event'
        $deadline = (Get-Date).AddSeconds(45)
        do {
            if ((Probe Host bubbles) -match 'canSkip=True') { Probe Client 'server-operator|story-action|ContinueScene' | Out-Null }
            $landed = (Probe Host 'server-operator|story-landing') -match 'landing=True'
        } until ($landed -or (Get-Date) -gt $deadline)
        Stop-Server
        Stop-Copies
        Start-Server
        Assert ((Probe Host "story-quests|^${pockets}$") -match '=Completed$') 'Search Pockets did not survive restart.'
        Assert ((Probe Host "story-quests|^${leaving}$") -match '=Completed$') 'The generic recovery did not survive restart.'
        Stop-Server
        Record 'PASS both recovered objectives survived saving and restarting the headless server'
        return
    }

    if ($StoryRecoveryOnly) {
        $gate = 'story-quests|^3_intro_base_town_gate$'
        Assert ((Probe Host $gate) -match '=InProgress$') 'Choose a checkpoint from the stalled town gate.'
        $grant = & $launcher -Action GrantOperator -Operator FirstGuest -Permissions Save -ConfigPath $config
        Wait-For 10 'owner pairing to be processed' { !(Test-Path -LiteralPath "$config.operator-command") }
        Set-Content -LiteralPath (Join-Path $evidence 'Client/pairing-test.txt') -Value $grant.PairingCode
        Remove-Variable grant
        Wait-For 15 'operator challenge' { (Probe Client 'server-operator|state') -eq 'OP available=True operator=False' }
        Probe Client 'server-operator|pair' | Out-Null
        Wait-For 10 'save-only permission' { (Probe Client 'server-operator|permissions') -eq 'OP permissions=1' }
        Probe Client 'server-operator|menu|Server' | Out-Null
        Wait-For 10 'operator menu' { (Probe Client 'world-ui|inspect') -match 'Operator access active' }
        Assert ((Probe Client 'world-ui|inspect') -notmatch '<Story recovery>') 'The save-only operator saw story recovery.'
        foreach ($action in 'RecoverGate', 'RegroupParty', 'ContinueScene') {
            Assert ((Probe Client "server-operator|story-without-permission|$action") -eq 'OP sent=True') 'The signed test request was not sent.'
            Wait-For 8 'the server to deny access' { (Probe Client 'server-operator|story-feedback') -match 'permission is required' }
        }
        Assert ((Probe Host $gate) -match '=InProgress$') 'Recovery changed the quest without permission.'
        Set-ClientPermissions 'StoryRecovery' 32
        Choose-OperatorButton 'Story recovery'
        Wait-For 10 'story menu' { (Probe Client 'world-ui|inspect') -match '<Continue server dialogue>.*<Recover town gate>.*<Regroup at scene end>' }
        Capture-OperatorPage 'story-recovery'
        Choose-OperatorButton 'Regroup at scene end'
        Wait-For 8 'regroup without a destination to be refused' { (Probe Client 'server-operator|story-feedback') -match 'completed scene must provide a destination' }
        Choose-OperatorButton 'Recover town gate'
        Wait-For 8 'checkpoint confirmation' { (Probe Client 'world-ui|inspect') -match '<Advance town gate quest>' }
        Capture-OperatorPage 'recover-gate-confirmation'
        Choose-OperatorButton 'Advance town gate quest'
        Wait-For 8 'authored gate recovery' { (Probe Client 'server-operator|story-feedback') -match 'Gate quest advanced' }
        Assert ((Probe Host $gate) -match '=Completed$') 'The server did not complete the gate.'
        $pressed = $false
        $deadline = (Get-Date).AddSeconds(100)
        do {
            if ((Probe Host 'bubbles') -match 'canSkip=True') {
                Choose-OperatorButton 'Continue server dialogue'
                Wait-For 8 'dialogue response' { (Probe Client 'server-operator|story-feedback') -notmatch 'Waiting for the server' }
                if ((Probe Client 'server-operator|story-feedback') -match 'advanced the dialogue') { $pressed = $true }
            }
            $settled = (Probe Host 'server-operator|story-landing') -match 'landing=True scene=RuinedTemple.*70\.[0-9]+, [0-9.]+, 15\.[0-9]+' -and
                (Probe Host 'story-quests|^4_intro_base_crossroad') -match '4_intro_base_crossroad=Completed, 4_intro_base_crossroad_after=Completed'
        } until ($settled -or (Get-Date) -gt $deadline)
        Assert $settled 'The crossroads did not produce a completed scene landing.'
        Assert $pressed 'The operator did not advance a line through native dialogue.'
        foreach ($peer in $slots) {
            Wait-For 22 "$peer gate and crossroads journal" {
                (Probe $peer $gate) -match '=Completed$' -and
                    (Probe $peer 'story-quests|^4_intro_base_crossroad') -match '4_intro_base_crossroad=Completed, 4_intro_base_crossroad_after=Completed'
            }
        }
        Record 'PASS the signed permission check, native town gate transition, subsequent dialogue and matching journals'
        Probe Client 'world-ui|close' | Out-Null
        foreach ($peer in 'Client','Third') {
            Probe $peer 'scene-stop-button' | Out-Null
            Wait-For 22 "$peer ready to travel" {
                (Probe $peer 'server-operator|story-viewing') -eq 'OP viewing=False' -and
                    (Probe $peer 'sleep-state') -match 'control=True'
            }
            Assert ((Probe $peer 'move-body|0|-4') -match 'MOVE-BODY \(') "Could not move $peer away from the crossroads."
        }
        Probe Third 'stability-flow|false' | Out-Null
        Probe Client 'server-operator|menu|ServerStory' | Out-Null
        Wait-For 8 'regroup button' { (Probe Client 'world-ui|inspect') -match '<Regroup at scene end>' }
        $landingState = Probe Host 'server-operator|story-landing'
        Assert ($landingState -match 'landing=True') "Regroup destination unavailable after both viewers left. $landingState"
        Choose-OperatorButton 'Regroup at scene end'
        Wait-For 8 'regroup reply' { (Probe Client 'server-operator|story-feedback') -match 'Regroup sent|Finish the current scene first' }
        $regroupReply = Probe Client 'server-operator|story-feedback'
        Assert ($regroupReply -match 'Regroup sent') "The server declined to regroup. $regroupReply"
        Wait-For 10 'a waiting regroup for the busy guest' { (Probe Third 'server-operator|story-regroup-pending') -eq 'OP regroup pending=True' }
        Wait-For 14 'operator to reach the scene endpoint' { (Probe Client where) -match 'WHERE 70\.[0-9]+ 15\.[0-9]+ scene=RuinedTemple' }
        Probe Third 'stability-flow|true' | Out-Null
        Wait-For 14 'second guest to reach the same endpoint' { (Probe Third where) -match 'WHERE 70\.[0-9]+ 15\.[0-9]+ scene=RuinedTemple' }
        Assert ((Probe Third 'sleep-state') -match 'control=True') 'Regroup left the second guest without control.'
        Choose-OperatorButton 'Recover town gate'
        Wait-For 8 'repeat confirmation' { (Probe Client 'world-ui|inspect') -match '<Advance town gate quest>' }
        Choose-OperatorButton 'Advance town gate quest'
        Wait-For 8 'completed quest retry to be refused' { (Probe Client 'server-operator|story-feedback') -match 'before the gate quest is complete' }
        Record 'PASS both guests regrouped at the scene endpoint, busy guest waited, completed quest was not replayed'
        Stop-Server
        Stop-Copies
        Start-Server
        Assert ((Probe Host $gate) -match '=Completed$') 'The recovered gate did not survive a restart.'
        Stop-Server
        Record 'PASS completed gate survived graceful save and restart'
        return
    }

    if ($ItemGrantsOnly) {
        $firstCount = Get-Sticks Client
        $secondCount = Get-Sticks Third
        $grant = & $launcher -Action GrantOperator -Operator FirstGuest -Permissions Save -ConfigPath $config
        Wait-For 10 'the owner pairing request to be processed' { !(Test-Path -LiteralPath "$config.operator-command") }
        Set-Content -LiteralPath (Join-Path $evidence 'Client/pairing-test.txt') -Value $grant.PairingCode
        Remove-Variable grant
        Wait-For 15 'the operator challenge' { (Probe Client 'server-operator|state') -eq 'OP available=True operator=False' }
        Probe Client 'server-operator|pair' | Out-Null
        Wait-For 10 'save-only operator access' { (Probe Client 'server-operator|permissions') -eq 'OP permissions=1' }
        Probe Client 'server-operator|menu|Server' | Out-Null
        Wait-For 10 'operator menu' { (Probe Client 'world-ui|inspect') -match 'Operator access active' }
        Assert ((Probe Client 'world-ui|inspect') -notmatch '<Give items>') 'The save-only operator could see item grants.'
        Assert ((Probe Client 'server-operator|give-without-permission|SecondGuest|stick|4') -eq 'OP sent=True') 'The permission regression did not send a request.'
        Wait-For 10 'server rejection of the unauthorized grant' { (Probe Client 'server-operator|item-feedback') -match 'Could not give items' }
        Assert ((Get-Sticks Third) -eq $secondCount) 'A save-only operator gave items.'
        Assert ((Probe Client 'server-operator|give-without-permission|SecondGuest|box_fabric|2') -eq 'OP sent=True') 'Could not test unauthorized nearby delivery.'
        Wait-For 10 'server rejection of the unauthorized nearby grant' { (Probe Client 'server-operator|item-feedback') -match 'Could not give items' }
        Set-ClientPermissions 'GiveItems' 16
        Choose-OperatorButton 'Give items'
        Wait-For 10 'named recipients' {
            $menu = Probe Client 'world-ui|inspect'
            $menu -match 'Choose a player' -and $menu -match '<SecondGuest>' -and $menu -match '<FirstGuest>'
        }
        Choose-OperatorButton 'SecondGuest'
        Wait-For 10 'item search' { (Probe Client 'world-ui|inspect') -match 'Find an item' }
        Probe Client 'server-operator|item-field|stick' | Out-Null
        Wait-For 10 'the Stick result' { (Probe Client 'world-ui|inspect') -match '<Stick>' }
        Assert ((Probe Client 'world-ui|inspect') -notmatch 'test_stick') 'The item picker included a test item.'
        Choose-OperatorButton 'Stick'
        Wait-For 10 'quantity and confirmation' { (Probe Client 'world-ui|inspect') -match 'SecondGuest.*Stick.*Quantity.*<Give items>' }
        Probe Client 'server-operator|item-field|17' | Out-Null
        Wait-For 10 'the quantity to be applied' { (Probe Client 'world-ui|inspect') -match '\{17\}' }
        Capture-OperatorPage 'give-items'
        Choose-OperatorButton 'Give items'
        Wait-For 18 'receipt of 17 sticks' {
            (Probe Client 'server-operator|item-feedback') -match 'Items delivered' -and (Get-Sticks Third) -eq ($secondCount + 17)
        }
        Assert ((Get-Sticks Client) -eq $firstCount) 'The grant went to the operator instead of the selected player.'
        Record 'PASS live permission check, searchable in-game item picker, exact delivery to the selected guest'
        Assert ((Probe Client 'server-operator|give-items|SecondGuest|intro_prison_kings_signet|1') -eq 'OP sent=False') 'The operator could issue the protected signet.'
        Probe Client 'server-operator|item-field|9999' | Out-Null
        Wait-For 10 'the oversized quantity to be applied' { (Probe Client 'world-ui|inspect') -match '\{9999\}' }
        Choose-OperatorButton 'Give items'
        Wait-For 10 'insufficient backpack space' { (Probe Client 'server-operator|item-feedback') -match 'does not have enough room' }
        Assert ((Get-Sticks Third) -eq ($secondCount + 17)) 'The oversized request altered the inventory.'
        Record 'PASS an oversized grant was declined without changing the backpack'
        Probe Third 'medallion-remove' | Out-Null
        Probe Third 'profile-upload-now' | Out-Null
        Wait-For 10 'the recipient to be missing the medallion' { (Probe Third 'medallion-state') -match 'count=0\b' }
        Assert ((Probe Client 'server-operator|give-items|SecondGuest|intro_prison_medallion|2') -eq 'OP sent=False') 'The operator could grant two medallions at once.'
        Probe Client 'server-operator|give-items|SecondGuest|intro_prison_medallion|1' | Out-Null
        Wait-For 15 'the authorized medallion grant' { (Probe Third 'medallion-state') -match 'count=1 claim=1' }
        Wait-For 10 'medallion delivery acknowledgment' { (Probe Client 'server-operator|item-feedback') -match 'Items delivered' }
        Probe Client 'server-operator|give-items|SecondGuest|intro_prison_medallion|1' | Out-Null
        Wait-For 10 'duplicate medallion feedback' { (Probe Client 'server-operator|item-feedback') -match 'already has the Inquisitor' }
        Assert ((Probe Third 'medallion-state') -match 'count=1 claim=1') 'A repeat request duplicated the medallion.'
        Record 'PASS authorized medallion recovery and duplicate protection on the headless server'
        Probe Third 'teleport-wgo|scene:Prison' | Out-Null
        Wait-For 20 'recipient in a different scene from the operator' {
            (Probe Third 'meeting-state') -match 'scene=Prison ' -and (Probe Client 'meeting-state') -match 'scene=RuinedTemple '
        }
        $spot = [regex]::Match((Probe Third 'meeting-state'), 'MEETING scene=(\S+) x=(\S+) y=(\S+) z=(\S+)')
        Assert $spot.Success 'The recipient position is unavailable.'
        $nearby = "audit-harvest|nearby-drops|$($spot.Groups[1].Value);$($spot.Groups[2].Value);$($spot.Groups[3].Value);$($spot.Groups[4].Value)"
        $beforeCrates = @((Probe Third $nearby | ConvertFrom-Csv -Delimiter "`t") | Where-Object id -eq 'box_fabric').drop
        Assert ((Probe Client 'server-operator|give-items|SecondGuest|box_fabric|2') -eq 'OP sent=True') 'Could not send the nearby grant.'
        Wait-For 10 'nearby drop result' { (Probe Client 'server-operator|item-feedback') -match 'Items placed beside the player' }
        Wait-For 10 'same two new crates in all copies' {
            $dropIds = foreach ($peer in $slots) {
                $newCrates = @((Probe $peer $nearby | ConvertFrom-Csv -Delimiter "`t") |
                    Where-Object { $_.id -eq 'box_fabric' -and $_.count -eq 1 -and $_.size -eq 'Big' -and $_.drop -notin $beforeCrates })
                if ($newCrates.Count -eq 2) { ($newCrates.drop | Sort-Object) -join ',' }
            }
            @($dropIds).Count -eq 3 -and @($dropIds | Select-Object -Unique).Count -eq 1
        }
        Record 'PASS the headless operator placed two separate Supply: Fabric crates beside the selected guest in another scene'
        Stop-Server
        Stop-Copies
        Start-Server
        Start-Guest Third
        Join-Guest Third
        Wait-For 25 'the granted sticks to survive a server restart and rejoin' { (Get-Sticks Third) -eq ($secondCount + 17) }
        Assert ((Probe Third 'medallion-state') -match 'count=1 claim=1') 'The recovered medallion did not survive rejoin.'
        Record 'PASS restart and rejoin preserved the exact grant'
        Stop-Server
        return
    }

    foreach ($peer in 'Client', 'Third') {
        Wait-For 15 "$peer operator challenge" { (Probe $peer 'server-operator|state') -eq 'OP available=True operator=False' }
    }
    Probe Third 'server-operator|menu|WorldSettings' | Out-Null
    Wait-For 10 'read-only guest settings UI' { (Probe Third 'world-ui|inspect') -match 'These rules are set by the host' }
    Probe Third 'world-ui|close' | Out-Null
    Assert ((Probe Third 'server-operator|save') -eq 'OP sent=False') 'A regular guest could request a save.'
    Probe Third 'server-operator|force-option|BerryDays|5' | Out-Null
    Start-Sleep -Seconds 2
    Assert ((Probe Host 'world-option|BerryDays') -ne 'OPTION BerryDays=5') 'A regular guest changed a server setting.'
    $grant = if ($OperatorUiOnly) { @{ Permissions = 'Save' } } else { @{} }
    $issued = & $launcher -Action GrantOperator -Operator FirstGuest -ConfigPath $config @grant
    Wait-For 10 'owner pairing command to be read' { !(Test-Path -LiteralPath "$config.operator-command") }
    Probe Client 'world-ui|click' | Out-Null
    Choose-OperatorButton 'Server administration'
    Wait-For 10 'pairing UI' { (Probe Client 'world-ui|inspect') -match 'Pairing code.*Pair as operator' }
    Capture-OperatorPage 'pairing'
    Choose-OperatorButton 'Pair as operator'
    Wait-For 10 'short code explanation' { (Probe Client 'world-ui|inspect') -match 'Enter the 32-character code' }
    Set-Content -LiteralPath (Join-Path $evidence 'Client/pairing-test.txt') -Value ('0' * 32)
    Probe Client 'server-operator|paste-pair' | Out-Null
    Wait-For 10 'input received the invalid code' { (Probe Client 'server-operator|draft-length') -eq 'OP draft-length=32' }
    Choose-OperatorButton 'Pair as operator'
    Wait-For 10 'rejected code explanation' { (Probe Client 'world-ui|inspect') -match 'Invalid or expired code' }
    Capture-OperatorPage 'invalid-code'
    Set-Content -LiteralPath (Join-Path $evidence 'Client/pairing-test.txt') -Value $issued.PairingCode
    Probe Client 'server-operator|paste-pair' | Out-Null
    Wait-For 10 'input received the pairing code' { (Probe Client 'server-operator|draft-length') -eq 'OP draft-length=32' }
    Assert ((Probe Client 'world-ui|inspect') -notmatch [regex]::Escape($issued.PairingCode)) 'The UI diagnostic exposed the pairing code.'
    Choose-OperatorButton 'Pair as operator'
    Wait-For 10 'client operator authentication' { (Probe Client 'server-operator|state') -eq 'OP available=True operator=True' }
    Set-Content -LiteralPath (Join-Path $evidence 'Third/pairing-test.txt') -Value $issued.PairingCode
    Remove-Variable issued
    Probe Third 'server-operator|pair' | Out-Null
    Start-Sleep -Seconds 2
    Assert ((Probe Third 'server-operator|state') -eq 'OP available=True operator=False') 'Pairing code was accepted twice.'
    if ($OperatorUiOnly) {
        Assert ((Probe Client 'server-operator|permissions') -eq 'OP permissions=1') 'The save-only grant gave extra permissions.'
        $limitedMenu = Probe Client 'world-ui|inspect'
        Assert ($limitedMenu -match 'Save world.*World rules' -and
            $limitedMenu -notmatch 'World settings|Manage players|Save and stop server|Give items') 'The save-only menu showed an unavailable action.'
        Capture-OperatorPage 'save-only'
        Assert ((Probe Client 'server-operator|stop') -eq 'OP sent=False') 'The save-only operator could request shutdown.'
        Assert ((Probe Client 'server-operator|kick|SecondGuest') -eq 'OP sent=False') 'The save-only operator could remove a player.'
        Probe Client 'server-operator|force-option|BerryDays|5' | Out-Null
        Start-Sleep -Seconds 2
        Assert ((Probe Host 'world-option|BerryDays') -ne 'OPTION BerryDays=5') 'The server accepted a settings request from a save-only operator.'
        Set-ClientPermissions 'All' 127
        $second = & $launcher -Action GrantOperator -Operator SecondGuest -Permissions All -ConfigPath $config
        Wait-For 10 'second owner pairing command' { !(Test-Path -LiteralPath "$config.operator-command") }
        Set-Content -LiteralPath (Join-Path $evidence 'Third/pairing-test.txt') -Value $second.PairingCode
        Remove-Variable second
        Probe Third 'server-operator|pair' | Out-Null
        Wait-For 15 'second operator receives identical full permissions' { (Probe Third 'server-operator|permissions') -eq 'OP permissions=127' }
        Record 'PASS save-only UI and host checks, live promotion, and matching access for a second operator'
    }
    Wait-For 10 'operator server administration UI' { (Probe Client 'world-ui|inspect') -match 'Operator access active.*Save world.*World settings.*Manage players' }
    Capture-OperatorPage 'overview'
    Choose-OperatorButton 'World settings'
    Wait-For 10 'editable operator settings UI' { (Probe Client 'world-ui|inspect') -match 'Changes apply to everyone on this server' }
    if ($OperatorUiOnly) {
        Choose-OperatorButton 'Party'
        Wait-For 10 'pinned Crew rule visible in the Party tab' {
            (Probe Client 'crew-settings-ui|inspect|Meals for the crew') -match 'fits=True values=\[On,Set in server config\] buttons=\[\]'
        }
        Assert ((Probe Client 'crew-settings-ui|click|Meals for the crew|Off') -eq 'CREW-UI no button') 'A pinned Party rule offered an edit.'
        Assert ((Probe Client 'crew-settings-ui|click|Help with active work|On') -eq 'CREW-UI clicked') 'The operator could not choose a crew rule.'
        Wait-For 15 'crew rule update on server and both guests' {
            @($slots | Where-Object { (Probe $_ 'world-option|HelpWithWork') -ne 'OPTION HelpWithWork=1' }).Count -eq 0
        }
        Capture-OperatorPage 'party-settings'
        Record 'PASS Party rule editing for the operator and read-only server pin'
    }
    Choose-OperatorButton 'Player'
    Wait-For 10 'pinned inventory setting' { (Probe Client 'world-ui|inspect') -match 'Inventory slots.*Set in server config' }
    Capture-OperatorPage 'settings'
    if ($OperatorUiOnly) {
        Probe Client 'ui-box|330|245' | Out-Null
        Capture-OperatorPage 'settings-compact'
        Probe Client 'ui-box|full' | Out-Null
    }
    Choose-OperatorButton 'Item stack limits'
    Wait-For 10 'stack catalog' { (Probe Client 'world-ui|inspect') -match 'Find an item' }
    if ($OperatorUiOnly) {
        Probe Client 'inventory-rules|filter|stick' | Out-Null
        Wait-For 10 'pinned item visible' { (Probe Client 'world-ui|inspect') -match '×120.*Set in server config' }
        Choose-OperatorButton '2×  v'
        Wait-For 10 'stack multiplier list' { (Probe Client 'world-ui|inspect') -match '<10×>' }
        Choose-OperatorButton '10×'
        Wait-For 10 'selected stack multiplier' { (Probe Client 'world-ui|inspect') -match '<10×  v>' }
        Choose-OperatorButton 'Apply to all'
        Wait-For 20 'operator bulk limits including the server pin' {
            @($slots | Where-Object { (Probe $_ 'inventory-rules|audit-multiplier|10|stick|120') -notmatch 'incorrect=0' }).Count -eq 0
        }
        Record 'PASS bulk stack limits reach the headless server and both guests while the pinned stick limit stays at 120'
        Wait-For 8 'fixed stack amount typed by the operator' {
            (Probe Client 'pause-coop|draft|100') -match 'draft entered'
        }
        Choose-OperatorButton 'Apply amount to all'
        Wait-For 20 'operator fixed amount including the server pin' {
            @($slots | Where-Object { (Probe $_ 'inventory-rules|audit-amount|100|stick|120') -notmatch 'incorrect=0' }).Count -eq 0
        }
        Record 'PASS the fixed limit reaches the headless server and both guests while the pinned stick limit stays at 120'
    }
    Choose-OperatorButton 'Back'
    Wait-For 10 'back to player settings' { (Probe Client 'world-ui|inspect') -match 'Inventory slots.*Item stack limits' }
    Assert ((Probe Client 'pad|Xbox_XboxController') -match 'active=True') 'The controller fixture did not activate.'
    Start-Sleep -Milliseconds 650
    Probe Client 'pad-button|B' | Out-Null
    Wait-For 10 'controller back to server administration' { (Probe Client 'world-ui|inspect') -match 'Operator access active.*Manage players' }
    Probe Client 'pad|off' | Out-Null
    Choose-OperatorButton 'Manage players'
    Wait-For 10 'player management' { (Probe Client 'world-ui|inspect') -match 'Remove SecondGuest' }
    Choose-OperatorButton 'Remove SecondGuest'
    Wait-For 10 'confirmation with player name and cancel' { (Probe Client 'world-ui|inspect') -match 'Disconnect SecondGuest.*Cancel.*Remove player' }
    Capture-OperatorPage 'remove-confirmation'
    Choose-OperatorButton 'Cancel'
    Wait-For 10 'cancel returns to the player list' { (Probe Client 'world-ui|inspect') -match 'Remove SecondGuest' }
    Assert ((Probe Host 'party-state') -match 'peers=3\b') 'Cancel disconnected the other player.'
    Choose-OperatorButton 'Back'
    Wait-For 10 'player list back to server administration' { (Probe Client 'world-ui|inspect') -match 'Operator access active.*Manage players' }
    Probe Client 'server-operator|option|BerryDays|4' | Out-Null
    Wait-For 15 'live rule update on server and both guests' {
        @($slots | Where-Object { (Probe $_ 'world-option|BerryDays') -ne 'OPTION BerryDays=4' }).Count -eq 0
    }
    Probe Client 'server-operator|force-option|InventorySlots|27' | Out-Null
    Start-Sleep -Seconds 2
    Check-Settings
    Assert ((Probe Client 'server-operator|stack|stick|128') -eq 'OP sent=False') 'A pinned item looked editable.'
    Probe Client 'world-ui|close' | Out-Null
    Record 'PASS operator UI, one-time pairing, ordinary guest denied, live rule broadcast and pinned options enforced'

    if ($OperatorUiOnly) {
        Probe Client 'server-operator|menu|Server' | Out-Null
        Probe Host 'server-operator|hold-save|true' | Out-Null
        Choose-OperatorButton 'Save world'
        Wait-For 10 'queued save visible in operator menu' { (Probe Client 'world-ui|inspect') -match 'Server save queued' }
        Capture-OperatorPage 'save-queued'
        Assert ((Probe Client 'server-operator|save') -eq 'OP sent=False') 'A pending save could be queued again.'
        Probe Host 'server-operator|hold-save|false' | Out-Null
        Wait-For 45 'operator save button' { (& $launcher -Action Status -ConfigPath $config).State -eq 'saved' }
        Wait-For 10 'save completion visible in operator menu' {
            $menu = Probe Client 'world-ui|inspect'
            $menu -match 'World saved just now' -and $menu -notmatch 'Server save queued'
        }
        Capture-OperatorPage 'save-complete'
        Choose-OperatorButton 'Manage players'
        Choose-OperatorButton 'Remove SecondGuest'
        Choose-OperatorButton 'Remove player'
        Wait-For 15 'operator confirmation disconnects the selected player' { (Probe Host 'party-state') -match 'peers=2\b' }
        Wait-For 10 'empty list after removing the only other player' { (Probe Client 'world-ui|inspect') -match 'No other players are connected' }
        Record 'PASS queued and completed save feedback, confirmed removal, and empty player list'
        Set-ClientPermissions 'StopServer' 8
        Probe Client 'server-operator|menu|Server' | Out-Null
        Wait-For 10 'shutdown-only operator menu' {
            $menu = Probe Client 'world-ui|inspect'
            $menu -match 'World rules.*Save and stop server' -and $menu -notmatch 'Save world|Manage players|World settings'
        }
        Assert ((Probe Client 'server-operator|save') -eq 'OP sent=False') 'A shutdown-only operator could request a standalone save.'
        Choose-OperatorButton 'Save and stop server'
        Wait-For 10 'shutdown confirmation' { (Probe Client 'world-ui|inspect') -match 'Everyone will disconnect.*Cancel.*Stop server' }
        Capture-OperatorPage 'stop-confirmation'
        Choose-OperatorButton 'Cancel'
        Wait-For 10 'cancel returns to operator menu' { (Probe Client 'world-ui|inspect') -match 'Operator access active' }
        Assert ((& $launcher -Action Status -ConfigPath $config).State -eq 'saved') 'Cancel stopped the server.'
        Probe Host 'server-operator|hold-save|true' | Out-Null
        Choose-OperatorButton 'Save and stop server'
        Wait-For 10 'shutdown confirmation reopened' { (Probe Client 'world-ui|inspect') -match 'Everyone will disconnect' }
        Choose-OperatorButton 'Stop server'
        Wait-For 10 'shutdown queued with save pending' {
            (& $launcher -Action Status -ConfigPath $config).State -eq 'stopping' -and
                (Probe Client 'world-ui|inspect') -match 'Saving before shutdown'
        }
        Capture-OperatorPage 'stop-queued'
        Assert (!$game.Host.HasExited) 'The server exited before the save could run.'
        Probe Host 'server-operator|hold-save|false' | Out-Null
        Wait-For 45 'in-game graceful shutdown' { $game.Host.HasExited }
        Assert ((& $launcher -Action Status -ConfigPath $config).State -eq 'stopped') 'The in-game shutdown did not finish saving.'
        Record 'PASS in-game confirmation, cancellation and graceful stop after a deferred save'
        Capture first
        Stop-Copies
        $registry = "$config.operators"
        # SecondGuest keeps their original ID and credential in a pre-permission record.
        $legacy = Get-Content -LiteralPath $registry | ForEach-Object { $_ -replace '(\|SecondGuest\|[^|]+)\|127$', '$1' }
        [IO.File]::WriteAllLines($registry, [string[]]$legacy)
        Start-Server
        Start-Guest Client
        Start-Guest Third
        Join-Guest Client
        Join-Guest Third
        Wait-For 15 'stored operator permissions on rejoin' { (Probe Client 'server-operator|permissions') -eq 'OP permissions=8' }
        Wait-For 15 'legacy operator permissions on rejoin' { (Probe Third 'server-operator|permissions') -eq 'OP permissions=7' }
        Assert ((Probe Client 'world-option|HelpWithWork') -eq 'OPTION HelpWithWork=1') 'The rule change was lost after restarting.'
        Record 'PASS server restart and reconnect preserve reduced permissions, legacy permissions and saved rules'
        Stop-Server
        return
    }

    foreach ($peer in 'Client', 'Third') { Probe $peer 'rest-energy|0.1' | Out-Null }
    $restStart = @(Select-String -LiteralPath (Log Host) -Pattern 'shared rest completed').Count
    Probe Client sleep | Out-Null
    Wait-For 15 'the first sleep vote' {
        (Probe Host 'sleep-state') -match 'waiting, local asleep=False.*FirstGuest=asleep'
    }
    Probe Third sleep | Out-Null
    Wait-For 60 'two guests to finish shared rest' {
        @(Select-String -LiteralPath (Log Host) -Pattern 'shared rest completed').Count -gt $restStart
    }
    foreach ($peer in 'Client', 'Third') {
        Wait-For 20 "$peer full energy and recovered controls" {
            ((Probe $peer 'rest-state') -match 'full=True.*local asleep=False') -and
                ((Probe $peer 'sleep-state') -match 'control=True')
        }
    }
    Wait-For 20 'automatic save after shared rest' {
        (Get-Content -LiteralPath (Log Host) -Raw) -match "Saved the co-op world to host slot 'Steam_1'"
    }
    Wait-For 15 'a rotating backup after shared rest' { @(& $launcher -Action Backups -ConfigPath $config).Count -eq 1 }
    Record 'PASS the first guest waited, both guests slept to full energy and both regained control'

    Assert (Quest-Is 'Available') 'Choose a checkpoint before the Fairy swamp map objective starts.'
    Probe Client "quest-start|$quest" | Out-Null
    Wait-For 25 'shared objective to start' { Quest-Is 'InProgress' }
    Probe Third 'story-trigger|SpeechSaid|28_base_fairy_25' | Out-Null
    Wait-For 25 'shared objective to finish' { Quest-Is 'Completed' }
    Record 'PASS one guest started a native objective, the other completed it, and all three journals agreed'

    $inventory = @{}
    $increments = @{ Client = 7; Third = 11 }
    foreach ($peer in 'Client', 'Third') {
        $inventory[$peer] = (Get-Sticks $peer) + $increments[$peer]
        Probe $peer "give|stick|$($increments[$peer])" | Out-Null
        Assert ((Get-Sticks $peer) -eq $inventory[$peer]) "$peer test inventory disagreed."
        Probe $peer 'profile-upload-now' | Out-Null
    }
    $profileFolder = Join-Path $data 'GK2Coop\players\Steam_1'
    Wait-For 30 'both guest profile files' {
        @(Get-ChildItem -LiteralPath $profileFolder -File -ErrorAction SilentlyContinue).Count -ge 2
    }
    Probe Client 'server-operator|menu|Server' | Out-Null
    Wait-For 10 'server save button' { (Probe Client 'world-ui|inspect') -match 'Save world' }
    Assert ((Probe Client 'world-ui|choose|Save world') -match 'chose') 'Save world was not usable.'
    Wait-For 45 'operator save command completed' { (& $launcher -Action Status -ConfigPath $config).State -eq 'saved' }
    Probe Client 'world-ui|close' | Out-Null
    $initialBackups = @(& $launcher -Action Backups -ConfigPath $config)
    foreach ($number in 1, 2) {
        $last = (& $launcher -Action Backups -ConfigPath $config | Select-Object -First 1).Name
        & $launcher -Action Backup -ConfigPath $config | Out-Null
        Wait-For 45 "owner backup $number" {
            (& $launcher -Action Backups -ConfigPath $config | Select-Object -First 1).Name -ne $last
        }
    }
    $backups = @(& $launcher -Action Backups -ConfigPath $config)
    Assert ($backups.Count -eq 2 -and $initialBackups[0].Name -notin $backups.Name) 'The backup retention did not rotate.'
    $restoredName = $backups[0].Name
    $restoreWhileRunning = $false
    try { & $launcher -Action Restore -ConfigPath $config -BackupName $restoredName | Out-Null }
    catch { if ($_ -match 'Stop the server') { $restoreWhileRunning = $true } else { throw } }
    Assert $restoreWhileRunning 'Restoring was allowed while the server had the world open.'
    Stop-Server
    Capture first
    Stop-Copies

    $rules = Join-Path $data 'GK2Coop/world-rules/Steam_1.txt'
    [IO.File]::WriteAllText($rules, '0')
    $previous = & $launcher -Action Restore -ConfigPath $config -BackupName $restoredName
    Assert (([IO.File]::ReadAllText((Join-Path $previous.PreviousFiles 'GK2Coop/world-rules/Steam_1.txt'))) -eq '0') 'Pre-restore files were lost.'
    Assert (([IO.File]::ReadAllText($rules)) -ne '0') 'The backed-up world settings were not restored.'
    Record 'PASS in-game save, backups after saves, rotation, live-restore refusal and offline restore with rollback files'

    Get-Content -LiteralPath $config | Where-Object { $_ -notmatch '^InventorySlots|^StackLimits' } |
        Set-Content -LiteralPath "$config.next"
    Move-Item -LiteralPath "$config.next" -Destination $config -Force
    $registry = "$config.operators"
    $legacy = Get-Content -LiteralPath $registry | ForEach-Object { $_ -replace '\|7$', '' }
    [IO.File]::WriteAllLines($registry, [string[]]$legacy)
    Start-Server
    Start-Guest Client
    Start-Guest Third
    Join-Guest Client
    Join-Guest Third
    Check-Settings
    Assert (Quest-Is 'Completed') 'The completed objective did not survive a restart.'
    foreach ($peer in 'Client', 'Third') {
        Wait-For 25 "$peer inventory restoration" { (Get-Sticks $peer) -eq $inventory[$peer] }
    }
    Record 'PASS save, graceful stop, restart and rejoin restored the quest, each guest inventory and saved rules'
    Assert ((Probe Third 'world-option|BerryDays') -eq 'OPTION BerryDays=4') 'Operator setting did not survive restore and server restart.'
    Wait-For 15 'operator access after full server and guest restart' {
        (Probe Client 'server-operator|permissions') -eq 'OP permissions=7'
    }
    Probe Client 'server-operator|stack|stick|128' | Out-Null
    Wait-For 15 'an unpinned item change on both guests' {
        @($slots | Where-Object { (Probe $_ 'inventory-rules|stack|stick') -notmatch 'live=128$' }).Count -eq 0
    }
    Assert ((Probe Client 'server-operator|kick|SecondGuest') -eq 'OP sent=True') 'The operator could not remove a player.'
    Wait-For 15 'the second guest to disconnect' {
        ((Probe Host 'party-state') -match 'peers=2\b') -and
            ((Get-Content -LiteralPath (Log Host) -Raw) -match 'removed guest')
    }
    $operator = & $launcher -Action Operators -ConfigPath $config
    Assert ($operator.Operator -eq 'FirstGuest') 'Unexpected operator registry.'
    & $launcher -Action RevokeOperator -OperatorId $operator.Id -ConfigPath $config | Out-Null
    Wait-For 15 'online revocation to remove operator controls' { (Probe Client 'server-operator|state') -eq 'OP available=True operator=False' }
    Assert (!(& $launcher -Action Operators -ConfigPath $config)) 'The revoked operator remains in the registry.'
    Assert ((Probe Client 'server-operator|save') -eq 'OP sent=False') 'The revoked operator could still request a save.'
    Record 'PASS legacy operator access, reconnect authentication, live item limits, player removal and live revocation'
    Stop-Server
} finally {
    Stop-Copies
    Capture last
    Restore-GamePrefs $prefs | Out-Null
    Assert (($before -join "`n") -eq (@(Personal-SaveHashes) -join "`n")) 'Personal save hashes changed.'
    Record 'PASS personal save hashes unchanged'
    Write-Host "Evidence $evidence"
}
