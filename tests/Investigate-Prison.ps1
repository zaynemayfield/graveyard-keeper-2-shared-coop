[CmdletBinding()]
param([Parameter(Mandatory)][string]$Fixture,[switch]$Verify,[switch]$ScoutSleep,[switch]$ListenHost,[switch]$HostTools,[switch]$NpcHandoff,[switch]$Gear,[switch]$Medallion,[switch]$Escape,[switch]$SaveAndEnd,[switch]$Hold,[string]$BaselineDll)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
. "$PSScriptRoot\GameplayProbe\TestSafety.ps1"
$paths = @((Join-Path $root 'testbed\GK2Coop-FullHost'),(Join-Path $root 'testbed\GK2Coop-FullClient'))
foreach ($path in $paths) { Assert-TestInstall $path }
if (@(Get-TestGameProcesses $paths).Count) { throw 'Test copies already running.' }
$evidence = Join-Path $root ('artifacts\prison-run-' + (Get-Date -Format yyyyMMdd-HHmmss))
New-Item -ItemType Directory -Path $evidence | Out-Null
$prefs = Save-GamePrefs
$personal = Join-Path $env:USERPROFILE 'AppData\LocalLow\Lazy Bear Games\Graveyard Keeper 2'
function Fingerprint { Get-ChildItem -LiteralPath $personal -File | Where-Object Extension -in '.dat','.info' | Get-FileHash | Sort-Object Path | ForEach-Object { $_.Path + ':' + $_.Hash } }
$before = @(Fingerprint)
$started = @()
$testSlot = if ($Medallion) { 'GK2Coop_Test_Medallion_' + (Get-Date -Format yyyyMMdd_HHmmss) } else { 'GK2Coop_Test_PrisonPickaxe' }
function Probe([string]$peer,[string]$command) {
    $reply = & "$PSScriptRoot\GameplayProbe\Invoke-Probe.ps1" -Peer $peer -Command $command -TimeoutSeconds 30
    Add-Content -LiteralPath (Join-Path $evidence 'results.txt') -Value ($peer + ' ' + $reply)
    if ($reply -match '(?m)^ERROR') { throw $reply }
    return $reply
}
function Check([bool]$ok,[string]$message) {
    $line = $(if ($ok) { 'PASS: ' } else { 'FAIL: ' }) + $message
    Add-Content -LiteralPath (Join-Path $evidence checks.txt) -Value $line
    Write-Output $line
    if (-not $ok) { throw $line }
}
function Meeting([string]$peer) {
    $m = [regex]::Match((Probe $peer 'meeting-state'), 'MEETING scene=(\S+) x=(\S+) y=(\S+) z=(\S+)')
    if (-not $m.Success) { throw 'Meeting state unavailable for ' + $peer }
    return @{Scene=$m.Groups[1].Value;X=[double]::Parse($m.Groups[2].Value,[cultureinfo]::InvariantCulture);Y=[double]::Parse($m.Groups[3].Value,[cultureinfo]::InvariantCulture);Z=[double]::Parse($m.Groups[4].Value,[cultureinfo]::InvariantCulture)}
}
# Native teleport/movement keeps characters a body width apart in crowded workspaces.
function Together($a,$b) { return $a.Scene -eq $b.Scene -and [math]::Sqrt([math]::Pow($a.X-$b.X,2)+[math]::Pow($a.Y-$b.Y,2)+[math]::Pow($a.Z-$b.Z,2)) -lt 1.25 }
try {
    & dotnet build "$root\tests\GameplayProbe\GameplayProbe.csproj" -c Release --nologo -v:q
    if ($LASTEXITCODE) { throw 'Probe build failed.' }
    & dotnet build "$root\src\GK2Coop\GK2Coop.csproj" -c Release --nologo -v:q
    if ($LASTEXITCODE) { throw 'Mod build failed.' }
    $env:GK2COOP_TEST_HOST_PATH = $paths[0]
    $env:GK2COOP_TEST_CLIENT_PATH = $paths[1]
    $env:GK2COOP_TEST_MENU_CONNECT = '1'
    if ($ListenHost) { $env:GK2COOP_TEST_TRACE_HUD = '1' }
    for ($i=0; $i -lt 2; $i++) {
        $path = $paths[$i]
        $modDll = if ($BaselineDll) { (Resolve-Path -LiteralPath $BaselineDll).Path } else { "$root\src\GK2Coop\bin\Release\net472\GK2Coop.dll" }
        Copy-Item -LiteralPath $modDll,"$root\tests\GameplayProbe\bin\Release\net472\GameplayProbe.dll" -Destination "$path\BepInEx\plugins\GK2Coop" -Force
        $mode = if ($i -eq 0) { 'Host' } else { 'None' }
        Set-Content -LiteralPath "$path\BepInEx\config\com.fabio.gk2coop.cfg" -Value "[Network]`nStartupMode = $mode`nTransport = IP`nPort = 8895`n[Testing]`nAutoStartNewGame = false`nRelaxStartupGate = false`n"
        Remove-Item -LiteralPath "$path\BepInEx\LogOutput.log" -ErrorAction SilentlyContinue
        $env:GK2COOP_TEST_SAVE_FOLDER = Join-Path $evidence ('saves' + $i)
        New-Item -ItemType Directory -Path $env:GK2COOP_TEST_SAVE_FOLDER | Out-Null
        if ($i -eq 0) {
            Copy-Item -LiteralPath (Join-Path $Fixture 'Steam_3.dat') -Destination (Join-Path $env:GK2COOP_TEST_SAVE_FOLDER ($testSlot + '.dat'))
            Copy-Item -LiteralPath (Join-Path $Fixture 'Steam_3.info') -Destination (Join-Path $env:GK2COOP_TEST_SAVE_FOLDER ($testSlot + '.info'))
            $env:GK2COOP_TEST_CONTINUE_SLOT = $testSlot
        } else { Remove-Item Env:GK2COOP_TEST_CONTINUE_SLOT -ErrorAction SilentlyContinue }
        $started += Start-TestGame $path
    }
    $deadline = (Get-Date).AddSeconds(150)
    do {
        Start-Sleep -Seconds 3
        $hostLog = [string](Get-Content "$($paths[0])\BepInEx\LogOutput.log" -Raw -ErrorAction SilentlyContinue)
        $guestLog = [string](Get-Content "$($paths[1])\BepInEx\LogOutput.log" -Raw -ErrorAction SilentlyContinue)
    } while (($hostLog -notmatch 'Automatic host startup on normal game completed' -or $guestLog -notmatch 'Co-op button added to the main menu') -and (Get-Date) -lt $deadline)
    if ($hostLog -notmatch 'Automatic host startup on normal game completed') { throw 'Host fixture did not start.' }
    Probe Client 'menu-bootstrap|127.0.0.1|8895|PrisonGuest' | Out-Null
    $deadline = (Get-Date).AddSeconds(120)
    do {
        Start-Sleep -Seconds 3
        $guestLog = [string](Get-Content "$($paths[1])\BepInEx\LogOutput.log" -Raw -ErrorAction SilentlyContinue)
    } while ($guestLog -notmatch 'accepted the connection' -and (Get-Date) -lt $deadline)
    if ($guestLog -notmatch 'accepted the connection') { throw 'Guest did not join fixture.' }
    Probe Host 'prison-status|definitions' | Set-Content -LiteralPath (Join-Path $evidence 'host-before.txt')
    Probe Client 'prison-status' | Set-Content -LiteralPath (Join-Path $evidence 'guest-before.txt')
    Probe Host 'script-graph|Event_01_Intro-Prison' | Set-Content -LiteralPath (Join-Path $evidence 'intro-graph.txt')
    Write-Output ('PRISON READY: ' + $evidence)
    New-Item -ItemType File -Path (Join-Path $evidence ready) | Out-Null
    if ($HostTools) {
        . "$PSScriptRoot\Check-HostTools.ps1"
        return
    }
    if ($ListenHost) {
        . "$PSScriptRoot\Check-ListenHost.ps1"
        return
    }
    if ($SaveAndEnd) {
        Probe Host 'party-clear-intro' | Out-Null
        Probe Client 'party-clear-intro' | Out-Null
        Probe Client 'close-windows' | Out-Null
        Probe Client 'pause-coop|open' | Out-Null
        Probe Client 'pause-coop|click|entry' | Out-Null
        Start-Sleep -Seconds 1
        Check ((Probe Client 'pause-coop') -match 'Export diagnostics' -and (Probe Client 'pause-coop') -notmatch 'Save world') 'Only the host can save the co-op world'
        Probe Client 'pause-coop|choose|Close' | Out-Null
        Probe Host 'close-windows' | Out-Null
        Probe Host 'pause-coop|open' | Out-Null
        Probe Host 'pause-coop|click|entry' | Out-Null
        Start-Sleep -Seconds 1
        Probe Host 'pause-coop|choose|World' | Out-Null
        Start-Sleep -Milliseconds 400
        Check ((Probe Host 'pause-coop') -match 'Save world') 'The host has Save world in the tutorial pause menu'
        $saveFile = Join-Path $evidence "saves0\$testSlot.dat"
        $beforeSave = (Get-FileHash -LiteralPath $saveFile).Hash
        $countBefore = [int]([regex]::Match((Probe Host 'count|wood'),'player=(\d+)').Groups[1].Value)
        Probe Host 'give|wood|1' | Out-Null
        $woodCount = $countBefore + 1
        Check ((Probe Host 'count|wood') -match "player=$woodCount\b") 'The test adds a distinguishable inventory change before saving'
        $savedAt = Meeting Host
        Probe Host 'pause-coop|choose|Save world' | Out-Null
        $deadline = (Get-Date).AddSeconds(20)
        do {
            Start-Sleep -Milliseconds 300
            $confirmed = Select-String -LiteralPath "$($paths[0])\BepInEx\LogOutput.log" -SimpleMatch 'World saved. Use Continue'
        } while (-not $confirmed -and (Get-Date) -lt $deadline)
        Check ($confirmed -and (Get-FileHash -LiteralPath $saveFile).Hash -ne $beforeSave) 'Save world writes the current host slot and confirms success'
        Probe Host 'pause-coop|choose|Back' | Out-Null
        Start-Sleep -Milliseconds 400
        Probe Host 'pause-coop|choose|Close' | Out-Null
        Probe Host 'fire-script-event|Event_02_Intro-Scout|131_history_start_before_1' | Out-Null
        $deadline = (Get-Date).AddSeconds(30)
        do { Start-Sleep -Seconds 1; $state = Probe Client 'sleep-state' } while ($state -notmatch 'sleepFade=True' -and (Get-Date) -lt $deadline)
        Check ($state -match 'sleepFade=True' -and (Probe Client 'scene-share') -match ', watching=') 'The guest is still replaying the host tutorial cutscene with its real fade'
        Probe Host 'host-finish-scene|Event_02_Intro-Scout' | Out-Null
        $deadline = (Get-Date).AddSeconds(10)
        do {
            Start-Sleep -Milliseconds 350
            $view = Probe Client 'scene-share'
            $state = Probe Client 'sleep-state'
        } while (($view -match ', watching=' -or $state -notmatch 'control=True.*sleepFade=False sceneFade=False') -and (Get-Date) -lt $deadline)
        Check ($view -notmatch ', watching=' -and $state -match 'control=True.*sleepFade=False sceneFade=False') 'Host completion stops the guest replay before the old grace period and releases control and fades'
        Check (Together (Meeting Host) (Meeting Client)) 'The guest gathers at the host cutscene end position'
        Stop-Process -Id $started[0].Id -Force
        $started[0].WaitForExit()
        Move-Item -LiteralPath "$($paths[0])\BepInEx\LogOutput.log" -Destination (Join-Path $evidence 'host-before-relaunch.log')
        $env:GK2COOP_TEST_SAVE_FOLDER = Join-Path $evidence 'saves0'
        $env:GK2COOP_TEST_CONTINUE_SLOT = $testSlot
        $started += Start-TestGame $paths[0]
        $deadline = (Get-Date).AddSeconds(120)
        do {
            Start-Sleep -Seconds 2
            $resumed = Select-String -LiteralPath "$($paths[0])\BepInEx\LogOutput.log" -SimpleMatch 'Automatic host startup on normal game completed' -ErrorAction SilentlyContinue
        } while (-not $resumed -and (Get-Date) -lt $deadline)
        Check ([bool]$resumed) 'Continue reopens the manually saved tutorial world after a full restart'
        Check ((Together $savedAt (Meeting Host)) -and (Probe Host 'count|wood') -match "player=$woodCount\b") 'Continue restores the saved tutorial position and inventory'
        New-Item -ItemType File -Path (Join-Path $evidence stop) -Force | Out-Null
    }
    if ($Escape) {
        Probe Host 'party-clear-intro' | Out-Null
        Probe Client 'party-clear-intro' | Out-Null
        Probe Host 'fire-script-event|Event_02_Intro-Scout|131_history_start_before_1' | Out-Null
        $deadline = (Get-Date).AddSeconds(30)
        do { Start-Sleep -Seconds 1; $viewing = Probe Client 'scene-share' } while ($viewing -notmatch ', watching=' -and (Get-Date) -lt $deadline)
        Check ($viewing -match ', watching=') 'The guest is watching the actual shared history scene'
        Start-Sleep -Seconds 2
        Check ((Probe Client 'sleep-state') -match 'sleepFade=True') 'The replay has the real black sleep fade before cancellation'
        Probe Client 'scene-stop-button' | Out-Null
        Start-Sleep -Seconds 2
        Check ((Probe Client 'scene-share') -notmatch ', watching=') 'The watching panel X button is consumed and stops the replay'
        Check ((Probe Client 'sleep-state') -match 'control=True.*sleepFade=False sceneFade=False') 'Cancelling restores guest control and clears both fade layers'
        Check ((Probe Host 'sleep-state') -match 'control=False') 'The local escape does not finish or advance the host story'
        Probe Host 'party-clear-intro|Event_02_Intro-Scout' | Out-Null
        Probe Client 'party-clear-intro|Event_02_Intro-Scout' | Out-Null
        if (-not $Hold) { New-Item -ItemType File -Path (Join-Path $evidence stop) -Force | Out-Null }
    }
    if ($NpcHandoff) {
        Probe Host 'starter-catalog' | Set-Content -LiteralPath (Join-Path $evidence starter-catalog.txt)
        Probe Host 'party-clear-intro' | Out-Null
        Probe Client 'party-clear-intro' | Out-Null
        Probe Host 'teleport-wgo|npc_workshop_foreman' | Out-Null
        Probe Client 'teleport-wgo|npc_workshop_foreman' | Out-Null
        Start-Sleep -Seconds 6
        Probe Client 'prison-event|npc_workshop_foreman|3_intro_defence_armour_1' | Out-Null
        Start-Sleep -Seconds 2
        Check ((Probe Client 'sleep-state') -match 'control=False') 'The actual foreman dialogue takes the guest controls'
        Check ((Probe Client 'scene-share') -match 'local NPC dialogue=npc_workshop_foreman') 'The native NPC dialogue is tracked independently of shared replays'
        $deadline = (Get-Date).AddSeconds(25)
        do {
            $hostScene = Probe Host 'scene-share'
            if ($hostScene -match 'offer from .*npc_workshop_foreman') {
                Probe Host 'scene-answer|watch' | Out-Null
            }
            if ($hostScene -match 'watching=.*:npc_workshop_foreman:3_intro_defence_armour_1') { break }
            Start-Sleep -Seconds 1
        } while ((Get-Date) -lt $deadline)
        Check ($hostScene -match 'watching=.*:npc_workshop_foreman:3_intro_defence_armour_1') 'The host is replaying the Foreman dialogue when the armor finishes'
        Probe Host 'fire-script-event|Event_03_Intro-Defence|3_intro_defence_armour_craft_complete' | Out-Null
        $deadline = (Get-Date).AddSeconds(120)
        do {
            Start-Sleep -Seconds 1
            Probe Host 'story-advance' | Out-Null
            Probe Client 'story-advance' | Out-Null
            $hostState = Probe Host 'sleep-state'; $guestState = Probe Client 'sleep-state'
            $guestLog = Get-Content "$($paths[1])\BepInEx\LogOutput.log" -Raw
            if ($guestLog -match 'released local NPC dialogue npc_workshop_foreman' -and $guestLog -match 'viewing ended; gathering' -and $hostState -match 'control=True' -and $guestState -match 'control=True' -and
                $hostState -match 'sleepFade=False sceneFade=False' -and $guestState -match 'sleepFade=False sceneFade=False') { break }
        } while ((Get-Date) -lt $deadline)
        Check ($guestLog -match 'released local NPC dialogue npc_workshop_foreman') 'The shared completion releases the obsolete local foreman dialogue'
        Check ($guestLog -match 'watching .*Event_03_Intro-Defence:3_intro_defence_armour_craft_complete') 'The guest plays the actual shared armour completion scene'
        Check ($hostState -match 'control=True' -and $guestState -match 'control=True') 'Host and guest regain controls after the workshop handoff'
        Check (Together (Meeting Host) (Meeting Client)) 'The workshop handoff leaves the group at the source final position'
        if (-not $Hold) { New-Item -ItemType File -Path (Join-Path $evidence stop) -Force | Out-Null }
    }
    if ($Medallion) {
        Probe Host 'party-clear-intro' | Out-Null
        Probe Client 'party-clear-intro' | Out-Null
        Probe Host 'tutorial-gear-ready' | Out-Null
        Start-Sleep -Seconds 3
        Check ((Probe Host 'medallion-state') -match 'count=0 claim=0 earned=0') 'Equipment progression does not invent an unearned medallion'
        Check ((Probe Client 'medallion-state') -match 'count=0 claim=0 earned=0') 'The guest has no medallion before anyone acquires it'
        Probe Client 'medallion-acquire' | Out-Null
        Probe Client 'profile-upload-now' | Out-Null
        Start-Sleep -Seconds 6
        Check ((Probe Host 'medallion-state') -match 'count=1 claim=1 earned=1') 'A guest medallion gives the host a personal backpack copy'
        Check ((Probe Client 'medallion-state') -match 'count=1 claim=1 earned=1') 'The original collector keeps exactly one medallion'
        Probe Client 'profile-upload-now' | Out-Null
        Start-Sleep -Seconds 3
        Probe Client 'go-to-menu' | Out-Null
        Start-Sleep -Seconds 4
        Probe Host 'medallion-legacy-fixture' | Out-Null
        Start-Sleep -Seconds 5
        Check ((Probe Host 'medallion-state') -match 'count=1 claim=1 earned=1') 'An offline recorded owner recovers the medallion in an existing world'
        foreach ($fresh in @($false,$true)) {
            if ($fresh) { Probe Client 'profile-test-new-key' | Out-Null }
            $logBefore = (Get-Content "$($paths[1])\BepInEx\LogOutput.log" -Raw).Length
            Probe Client 'menu-bootstrap|127.0.0.1|8895|PrisonGuest' | Out-Null
            $deadline = (Get-Date).AddSeconds(130)
            do {
                Start-Sleep -Seconds 3
                $allLog = Get-Content "$($paths[1])\BepInEx\LogOutput.log" -Raw
                $rejoinLog = $allLog.Substring([Math]::Min($logBefore,$allLog.Length))
            } while ($rejoinLog -notmatch 'Player profile: (restored|new player)' -and (Get-Date) -lt $deadline)
            Check ($rejoinLog -match $(if($fresh){'Player profile: new player'}else{'Player profile: restored'})) $(if($fresh){'A new player joins after the medallion was earned'}else{'The original collector restores the stored profile'})
            Start-Sleep -Seconds 4
            Check ((Probe Client 'medallion-state') -match 'count=1 claim=1 earned=1') $(if($fresh){'A late new player receives one medallion from shared earned state'}else{'The collector reconnects without duplicating their medallion'})
            if (-not $fresh) { Probe Client 'go-to-menu' | Out-Null; Start-Sleep -Seconds 4 }
        }
        Probe Host 'medallion-remove' | Out-Null
        Start-Sleep -Seconds 5
        Check ((Probe Host 'medallion-state') -match 'count=0 claim=1 earned=1') 'A consumed or transferred personal medallion is not endlessly regenerated'
        Check ((Probe Client 'medallion-state') -match 'count=1 claim=1 earned=1') 'One player spending their copy preserves the other personal copy'
        New-Item -ItemType File -Path (Join-Path $evidence stop) -Force | Out-Null
    }
    if ($Gear) {
        Probe Host 'party-clear-intro|Event_03_Intro-Defence' | Out-Null
        Probe Client 'party-clear-intro|Event_03_Intro-Defence' | Out-Null
        Check ((Probe Client 'tutorial-gear-state') -match 'sword=0 armor=0') 'A guest has no equipment grant before the tutorial milestone'
        Probe Client 'tutorial-axe-acquire' | Out-Null
        Probe Client 'profile-upload-now' | Out-Null
        Start-Sleep -Seconds 6
        Check ((Probe Host 'tutorial-gear-state') -match 'axe=1') 'A guest acquiring the story axe gives a personal copy to the host'
        Check ((Probe Client 'tutorial-gear-state') -match 'axe=1') 'The original axe collector does not receive a duplicate'
        Probe Host 'tutorial-gear-upgrades' | Out-Null
        Probe Host 'tutorial-gear-ready' | Out-Null
        Probe Client 'tutorial-gear-ready' | Out-Null
        Start-Sleep -Seconds 3
        Check ((Probe Host 'tutorial-gear-state') -match 'sword=0 armor=0.*equipped=sword_1/armor_1 marks=1/1') 'The grant preserves the host existing upgraded equipment'
        $granted = Probe Client 'tutorial-gear-state'
        Check ($granted -match 'sword=1 armor=1 pickaxe=1 axe=1 bag=1/1.*marks=1/1') 'A guest receives one personal story pickaxe, axe, sword and armour, with new gear in the backpack'
        Start-Sleep -Seconds 3
        Check ((Probe Client 'tutorial-gear-state') -match 'sword=1 armor=1.*marks=1/1') 'Further updates do not duplicate the tutorial equipment'
        Probe Client 'profile-upload-now' | Out-Null
        Start-Sleep -Seconds 3
        Probe Client 'go-to-menu' | Out-Null
        Start-Sleep -Seconds 6
        $logBefore = (Get-Content "$($paths[1])\BepInEx\LogOutput.log" -Raw).Length
        Probe Client 'menu-bootstrap|127.0.0.1|8895|PrisonGuest' | Out-Null
        $deadline = (Get-Date).AddSeconds(130)
        do {
            Start-Sleep -Seconds 3
            $allLog = Get-Content "$($paths[1])\BepInEx\LogOutput.log" -Raw
            $rejoinLog = $allLog.Substring([Math]::Min($logBefore,$allLog.Length))
        } while ($rejoinLog -notmatch 'Player profile: restored\.' -and (Get-Date) -lt $deadline)
        Check ($rejoinLog -match 'Player profile: restored\.') 'The returning guest restores the same personal profile'
        Check ((Probe Client 'tutorial-gear-state') -match 'sword=1 armor=1 pickaxe=1 axe=1.*marks=1/1') 'Tutorial gear and one-time markers persist after reconnect'
        Check ((Probe Host 'armor-view-enable') -match 'active=True') 'The native battle appearance can be reproduced outside combat'
        Start-Sleep -Seconds 4
        Check ((Probe Host 'armor-view-state') -match 'active=False') 'Free roaming restores the normal character preset and animation layers'
        if (-not $Hold -and -not (Test-Path -LiteralPath (Join-Path $evidence stop))) { New-Item -ItemType File -Path (Join-Path $evidence stop) -Force | Out-Null }
    }
    if ($ScoutSleep) {
        Probe Host 'party-clear-intro' | Out-Null
        Probe Client 'party-clear-intro' | Out-Null
        Probe Host 'teleport-wgo|scene:IntroScoutBuilding' | Out-Null
        Start-Sleep -Seconds 6
        Probe Host 'scout-sleep-setup' | Out-Null
        $originalGuest = Meeting Client
        $initialHost = Meeting Host
        Check ($originalGuest.Scene -ne $initialHost.Scene) 'The gathering test starts with the guest in a different scene'
        Probe Host 'script-graph|Event_02_Intro-Scout' | Set-Content -LiteralPath (Join-Path $evidence scout-graph.txt)
        Probe Host 'fire-script-event|Event_02_Intro-Scout|131_history_start_before_1' | Out-Null
        if (-not $BaselineDll) {
            $meetingDeadline = (Get-Date).AddSeconds(30)
            do { Start-Sleep -Seconds 2; $initialHost = Meeting Host; $initialGuest = Meeting Client } while (-not (Together $initialHost $initialGuest) -and (Get-Date) -lt $meetingDeadline)
            Check (Together $initialHost $initialGuest) 'The guest is teleported to the triggering host before the history scene'
        }
        $deadline = (Get-Date).AddSeconds(180)
        do {
            Start-Sleep -Seconds 1
            Probe Host 'story-advance' | Out-Null
            Probe Client 'story-advance' | Out-Null
            $hostState = Probe Host 'sleep-state'
            $guestState = Probe Client 'sleep-state'
            $hostLog = Get-Content "$($paths[0])\BepInEx\LogOutput.log" -Raw
            if ($BaselineDll -and (Probe Host 'party-state') -match 'asleep=True') {
                Start-Sleep -Seconds 6
                $hostState = Probe Host 'sleep-state'
                Check ($hostState -match 'local asleep=True' -or (Probe Host 'party-state') -match 'asleep=True') 'Baseline reproduces the tutorial sleep remaining held with an awake viewer'
                break
            }
            if ($hostLog -match 'scripted sleep finished' -and $hostState -match 'control=True' -and $guestState -match 'control=True' -and
                $hostState -match 'sleepFade=False sceneFade=False' -and $guestState -match 'sleepFade=False sceneFade=False') { break }
        } while ((Get-Date) -lt $deadline)
        if ($BaselineDll) {
            Check ((Probe Host 'party-state') -match 'asleep=True') 'The baseline is still held after the normal scripted sleep duration'
        } else {
            Check ($hostLog -match 'scripted sleep started in Event_02_Intro-Scout') 'The actual history scene uses scripted sleep'
            Check ($hostLog -match 'scripted sleep finished') 'The native scripted sleep wakes while the guest is watching'
            Check ($hostState -match 'local asleep=False' -and $guestState -match 'local asleep=False') 'Neither player is held in sleep after the history scene'
            Check ($hostState -match 'QUEST 2_intro_scout_wake_up (InProgress|Completed)' -and $guestState -match 'QUEST 2_intro_scout_wake_up (InProgress|Completed)') 'The normal AfterSleep trigger advances the shared wake-up quest'
            Check ($hostState -match 'control=True' -and $guestState -match 'control=True') 'Both players regain control after the tutorial wake-up scene'
            Check ($hostState -match 'sleepFade=False sceneFade=False' -and $guestState -match 'sleepFade=False sceneFade=False') 'The host and viewer both have a clear screen after waking'
            $finalHost = Meeting Host; $finalGuest = Meeting Client
            Check (Together $finalHost $finalGuest) 'Both players finish at the cutscene owner final location'
            Check ($finalGuest.Scene -ne $originalGuest.Scene) 'The guest stays with the group instead of returning to the original scene'
            Probe Host 'interaction-audit|intro_scout_toilet' | Set-Content -LiteralPath (Join-Path $evidence outhouse-audit.txt)
            Probe Host 'party-clear-intro|Event_02_Intro-Scout' | Out-Null
            Probe Client 'party-clear-intro|Event_02_Intro-Scout' | Out-Null
            Probe Host 'party-night-rule|Everyone' | Out-Null
            Probe Host 'time|0.26' | Out-Null
            $saveFile = Join-Path $evidence 'saves0\GK2Coop_Test_PrisonPickaxe.dat'
            $savedBefore = (Get-FileHash -LiteralPath $saveFile).Hash
            Probe Host 'party-sleep-save' | Out-Null
            Start-Sleep -Seconds 3
            Check ((Probe Host 'speed') -match 'SPEED 1 asleep=True') 'An ordinary bed still waits for the awake guest'
            Probe Client 'sleep' | Out-Null
            Start-Sleep -Seconds 3
            Check ((Probe Host 'speed') -match 'SPEED 50 asleep=True') 'Ordinary sleep passes the night only after both players sleep'
            Start-Sleep -Seconds 14
            Check ((Probe Host 'party-state') -match 'asleep=False' -and (Probe Client 'party-state') -match 'asleep=False') 'The shared morning wakes both ordinary sleepers'
            Check ((Get-FileHash -LiteralPath $saveFile).Hash -ne $savedBefore) 'Ordinary host sleep still updates the isolated save'
            Probe Host 'party-night-rule|Host' | Out-Null
            Probe Host 'time|0.26' | Out-Null
            Probe Host 'party-sleep-save' | Out-Null
            Start-Sleep -Seconds 3
            Check ((Probe Client 'party-state') -match 'asleep=True') 'The host sleep rule still puts an awake guest to bed'
            Start-Sleep -Seconds 14
            Check ((Probe Host 'party-state') -match 'asleep=False' -and (Probe Client 'party-state') -match 'asleep=False') 'The host-controlled shared night still finishes normally'
        }
        New-Item -ItemType File -Path (Join-Path $evidence stop) -Force | Out-Null
    }
    if ($Verify) {
        Probe Client 'prison-event|intro_prison_pickaxe|take_pickaxe' | Out-Null
        $deadline = (Get-Date).AddSeconds(60)
        do {
            Start-Sleep -Seconds 3
            $hostState = Probe Host 'prison-status'
            $guestState = Probe Client 'prison-status'
            if ($hostState -match 'control=True' -and $guestState -match 'control=True' -and $hostState -match 'OBJECT intro_prison_sarcophagus_work.*view=True') { break }
        } while ((Get-Date) -lt $deadline)
        Check ($hostState -match 'OBJECT intro_prison_sarcophagus_work.*view=True' -and $guestState -match 'OBJECT intro_prison_sarcophagus_work.*view=True') 'The workable coffin exists and renders for both players'
        Check ($hostState -match 'preset=indoor control=True' -and $guestState -match 'preset=indoor control=True') 'Pickup viewing preserves indoor lighting and returns both controls'
        Check ($hostState -match 'BAG pickaxe_0x1' -and $guestState -match 'BAG pickaxe_0x1') 'The scripted quest grants one pickaxe to each player'
        Check (Together (Meeting Host) (Meeting Client)) 'A guest-triggered scene also gathers the host at the guest final location'
        Probe Host ('shot|' + (Join-Path $evidence 'host-after-pickup.png')) | Out-Null
        # Test setup equips a tool; the production mod does not alter the player's equipment.
        Probe Host 'belt-give|Pickaxe' | Out-Null
        Probe Client 'belt-give|Pickaxe' | Out-Null
        Check ((Probe Host 'prison-work') -match 'selected=intro_prison_sarcophagus_work started=True') 'The host can start the native coffin work action with an equipped pickaxe'
        $deadline = (Get-Date).AddSeconds(60)
        do {
            Start-Sleep -Seconds 3
            $hostState = Probe Host 'prison-status'
            $guestState = Probe Client 'prison-status'
        } while (($hostState -notmatch 'QUEST 1_intro_prison_eat_mushrooms InProgress' -or $guestState -notmatch 'QUEST 1_intro_prison_eat_mushrooms InProgress') -and (Get-Date) -lt $deadline)
        Check ($hostState -match 'QUEST 1_intro_prison_eat_mushrooms InProgress' -and $guestState -match 'QUEST 1_intro_prison_eat_mushrooms InProgress') 'The normal no-energy tutorial advances to eating mushrooms on both peers'
        # The native energy tutorial legitimately holds ByUI. A human closes it
        # before working again; leaving it open is not a co-op control failure.
        Probe Host 'close-windows' | Out-Null
        Probe Client 'close-windows' | Out-Null
        Check ((Probe Client 'scene-share') -match 'announced=1,') 'Mirrored quest dialogue does not get offered back to its owner'
        Check ((Probe Client 'prison-work') -match 'selected=intro_prison_sarcophagus_work started=True') 'The guest can also select and start native coffin work'
        Probe Client 'go-to-menu' | Out-Null
        # Let production scene cleanup handle the departing controller. Resetting
        # the fixture during a native arrival would cancel its fade callback.
        $deadline = (Get-Date).AddSeconds(25)
        do {
            Start-Sleep -Seconds 1
            $hostState = Probe Host 'sleep-state'
        } while (($hostState -notmatch 'control=True' -or (Probe Host 'scene-share') -match ', watching=') -and (Get-Date) -lt $deadline)
        Check ((Probe Host 'party-state') -match 'host=True.*peers=1') 'The host remains listening after the final guest leaves'
        Check ($hostState -match 'control=True') 'The host regains control after the scene controller leaves'
        Probe Host 'party-clear-intro' | Out-Null
        Probe Host 'interaction-audit|intro_prison_sarcophagus_work' | Set-Content -LiteralPath (Join-Path $evidence host-alone-work-audit.txt)
        # Direct method calls do not enter WorkPlayerState, which advances the
        # native targeting delay. Hold actual Action input and check real HP loss.
        $beforeWork = Probe Host 'prison-solo-work-prepare'
        $hpBefore = [double]([regex]::Match($beforeWork,'hp=([0-9.]+)').Groups[1].Value)
        Check ($hpBefore -gt 0) 'The solo work test starts with an undamaged work target'
        Probe Host 'hold-action|4' | Out-Null
        $deadline = (Get-Date).AddSeconds(6)
        do {
            $workAttempt = Probe Host 'prison-solo-work-state'
            $hpAfter = [double]([regex]::Match($workAttempt,'hp=([0-9.]+)').Groups[1].Value)
            if ($hpAfter -lt $hpBefore) { break }
            Start-Sleep -Milliseconds 500
        } while ((Get-Date) -lt $deadline)
        Check ($hpAfter -lt $hpBefore) 'The host actual Action input damages the work target with no guests connected'
        New-Item -ItemType File -Path (Join-Path $evidence stop) -Force | Out-Null
    }
    $deadline = (Get-Date).AddMinutes(15)
    while (-not (Test-Path -LiteralPath (Join-Path $evidence stop)) -and (Get-Date) -lt $deadline) { Start-Sleep -Seconds 1 }
} catch {
    Write-Output ('Run failed: ' + $_.Exception.Message)
    if ($Hold) {
        Write-Output ('Debug test copies held; create the stop file to clean up: ' + (Join-Path $evidence stop))
        $deadline = (Get-Date).AddMinutes(15)
        while (-not (Test-Path -LiteralPath (Join-Path $evidence stop)) -and (Get-Date) -lt $deadline) { Start-Sleep -Seconds 1 }
    }
    throw
} finally {
    foreach ($process in $started) { if (-not $process.HasExited) { Stop-Process -Id $process.Id -Force } }
    for ($i=0; $i -lt 2; $i++) {
        Copy-Item -LiteralPath "$($paths[$i])\BepInEx\LogOutput.log" -Destination (Join-Path $evidence ('peer' + $i + '.log')) -ErrorAction SilentlyContinue
        if (Test-Path -LiteralPath "$($paths[$i])\GK2Coop-Artifacts\Player-test.log") {
            Copy-Item -LiteralPath "$($paths[$i])\GK2Coop-Artifacts\Player-test.log" -Destination (Join-Path $evidence ('peer' + $i + '-unity.log'))
        }
    }
    Restore-GamePrefs $prefs | Out-Null
    Remove-Item Env:GK2COOP_TEST_HOST_PATH,Env:GK2COOP_TEST_CLIENT_PATH,Env:GK2COOP_TEST_MENU_CONNECT,Env:GK2COOP_TEST_SAVE_FOLDER,Env:GK2COOP_TEST_CONTINUE_SLOT -ErrorAction SilentlyContinue
    if (($before -join "`n") -ne (@(Fingerprint) -join "`n")) { throw 'Personal save hashes changed.' }
    Add-Content -LiteralPath (Join-Path $evidence checks.txt) -Value 'Personal save hashes verified unchanged.'
    Write-Output 'Personal save hashes verified unchanged.'
}
