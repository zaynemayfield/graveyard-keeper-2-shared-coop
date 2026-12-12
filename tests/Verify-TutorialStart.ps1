[CmdletBinding()]
param([switch]$Hold, [switch]$SharedInteractions, [switch]$MedallionOnly)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
. "$PSScriptRoot\GameplayProbe\TestSafety.ps1"
$paths = @((Join-Path $root 'testbed\GK2Coop-FullHost'),(Join-Path $root 'testbed\GK2Coop-FullClient'))
foreach ($path in $paths) { Assert-TestInstall $path }
if (@(Get-TestGameProcesses $paths).Count) { throw 'Test copies already running.' }
$evidence = Join-Path $root ('artifacts\tutorial-start-' + (Get-Date -Format yyyyMMdd-HHmmss))
New-Item -ItemType Directory -Path $evidence | Out-Null
$prefs = Save-GamePrefs
$personal = Join-Path $env:USERPROFILE 'AppData\LocalLow\Lazy Bear Games\Graveyard Keeper 2'
function Fingerprint { Get-ChildItem -LiteralPath $personal -File | Where-Object Extension -in '.dat','.info' | Get-FileHash | Sort-Object Path | ForEach-Object { $_.Path + ':' + $_.Hash } }
$before = @(Fingerprint)
$started = @()
function Probe([string]$peer,[string]$command) {
    $r = & "$PSScriptRoot\GameplayProbe\Invoke-Probe.ps1" -Peer $peer -Command $command -TimeoutSeconds 30
    Add-Content -LiteralPath (Join-Path $evidence results.txt) -Value ($peer + ' ' + $r)
    if ($r -match '(?m)^ERROR') { throw $r }
    return $r
}
function Check([bool]$ok,[string]$message) {
    $line = $(if($ok){'PASS: '}else{'FAIL: '})+$message
    Add-Content -LiteralPath (Join-Path $evidence checks.txt) -Value $line
    Write-Output $line
    if(-not $ok){throw $line}
}
function Check-LaterStoryLocks([string]$peer) {
    foreach ($object in 'debris_fragment_sluise', 'debris_fragment_inquisitors_base', 'cheese_cellar_door', 'royal_mailbox') {
        Check ((Probe $peer "story-prop|$object") -match 'interactable=False') "$peer keeps the original quest lock on $object after skipping the tutorial"
    }
}
function Choose-HostControl([string]$button, [string]$destination) {
    $deadline = (Get-Date).AddSeconds(12)
    do {
        if ((Probe Host 'world-ui|inspect') -match $destination) { return }
        Probe Host "server-operator|click|$button" | Out-Null
        Start-Sleep -Milliseconds 350
    } while ((Get-Date) -lt $deadline)
    throw "Could not open $button in the host menu."
}
try {
    & dotnet build "$root\tests\GameplayProbe\GameplayProbe.csproj" -c Release --nologo -v:q
    if($LASTEXITCODE){throw 'Probe build failed'}
    & dotnet build "$root\src\GK2Coop\GK2Coop.csproj" -c Release --nologo -v:q
    if($LASTEXITCODE){throw 'Mod build failed'}
    $env:GK2COOP_TEST_HOST_PATH=$paths[0]
    $env:GK2COOP_TEST_CLIENT_PATH=$paths[1]
    $env:GK2COOP_TEST_MENU_CONNECT='1'
    Remove-Item Env:GK2COOP_TEST_CONTINUE_SLOT -ErrorAction SilentlyContinue
    for($i=0;$i -lt 2;$i++) {
        $path=$paths[$i]
        Copy-Item -LiteralPath "$root\src\GK2Coop\bin\Release\net472\GK2Coop.dll","$root\tests\GameplayProbe\bin\Release\net472\GameplayProbe.dll" -Destination "$path\BepInEx\plugins\GK2Coop" -Force
        $mode=if($i -eq 0){'Host'}else{'None'}
        $auto=if($i -eq 0){'true'}else{'false'}
        Set-Content "$path\BepInEx\config\com.fabio.gk2coop.cfg" "[Network]`nStartupMode = $mode`nTransport = IP`nAddress = 0.0.0.0`nPort = 8897`n[Coop]`nSkipTutorialForNewGames = true`nLeaderOnlyProgression = true`n[Testing]`nAutoStartNewGame = $auto`nAutoStartSkipIntro = true`nRelaxStartupGate = false`n"
        Remove-Item -LiteralPath "$path\BepInEx\LogOutput.log" -ErrorAction SilentlyContinue
        $env:GK2COOP_TEST_SAVE_FOLDER=Join-Path $evidence ('saves'+$i)
        New-Item -ItemType Directory -Path $env:GK2COOP_TEST_SAVE_FOLDER | Out-Null
        $started+=Start-TestGame $path
    }
    $deadline=(Get-Date).AddSeconds(160)
    do {
        Start-Sleep -Seconds 3
        $hostLog=[string](Get-Content "$($paths[0])\BepInEx\LogOutput.log" -Raw -ErrorAction SilentlyContinue)
    } while($hostLog -notmatch 'Automatic host startup on normal game completed' -and (Get-Date) -lt $deadline)
    Check ($hostLog -match 'New-game tutorial skip: ready at the crossroads') 'The native New Game starts at the requested checkpoint'
    Check ($hostLog -match 'Automatic host startup on normal game completed') 'Hosting opens only after the checkpoint is ready'
    $state=Probe Host intro-skip-state
    Check ($state -match 'marker=1 kit=1 scene=RuinedTemple position=\(70.56, 3.60, 15.60\) control=True fade=False') 'The host has the requested position, control and a clear screen'
    Check ($state -match 'gear=axe_0=1,pickaxe_0=1,sword_0=1,armor_0=1') 'The host has each requested starter item equipped once'
    Check ((Probe Host 'medallion-state') -match 'count=1 claim=1 earned=1') 'The host starts with one medallion in the backpack'
    Check ($state -match '3_intro_base_town_gate=Completed' -and $state -match '4_intro_base_crossroad=Completed' -and $state -match '4_intro_base_church=InProgress') 'The gate is completed and the next native church quest remains active'
    $retiredPrompts = '(?m)^HINT .* tag=(?:intro_prison_\S+|tp_RT_prison_exit|mushroom_brown_quest|intro_scout_\S+|tp_RT_scout_\S+|tp_RT_workshop_enter|npc_workshop_foreman|conveyor_chest_workshop_output|flag_stand_ev_3) '
    $homePrompt = '(?m)^HINT RuinedTemple tp_RT_home_enter tag=tp_RT_home_enter tracked=True events=work:fake\s*$'
    $hostHints = Probe Host intro-work-hints
    Check ($hostHints -notmatch $retiredPrompts -and $hostHints -match $homePrompt) 'The checkpoint removes skipped interactions and keeps exactly one native home prompt'
    Check-LaterStoryLocks Host
    Check (@(Get-ChildItem (Join-Path $evidence saves0) -Filter '*.dat').Count -eq 1) 'The checkpoint receives its normal initial host save'
    Probe Client 'menu-bootstrap|127.0.0.1|8897|TutorialGuest' | Out-Null
    $deadline=(Get-Date).AddSeconds(130)
    do {
        Start-Sleep -Seconds 3
        $guestLog=[string](Get-Content "$($paths[1])\BepInEx\LogOutput.log" -Raw -ErrorAction SilentlyContinue)
    } while($guestLog -notmatch 'Player profile: new player' -and (Get-Date) -lt $deadline)
    Check ($guestLog -match 'accepted the connection') 'A new guest joins the checkpoint world'
    Start-Sleep -Seconds 5
    $guestState=Probe Client intro-skip-state
    Check ($guestState -match 'marker=1 kit=1 scene=RuinedTemple' -and $guestState -match 'gear=axe_0=1,pickaxe_0=1,sword_0=1,armor_0=1') 'A fresh guest receives their own equipped checkpoint kit'
    Check ((Probe Client 'medallion-state') -match 'count=1 claim=1 earned=1') 'The guest starts with their own medallion exactly once'
    Check ($guestState -match '3_intro_base_town_gate=Completed' -and $guestState -match '4_intro_base_church=InProgress') 'The guest inherits the checkpoint progression'
    $guestHints = Probe Client intro-work-hints
    Check ($guestHints -notmatch $retiredPrompts -and $guestHints -match $homePrompt) 'The guest inherits the cleaned prompts and the native home objective'
    Check-LaterStoryLocks Client
    foreach ($peer in 'Host','Client') {
        Probe $peer 'medallion-remove' | Out-Null
        Check ((Probe $peer 'medallion-state') -match 'count=0 claim=1') "$peer reproduces a claimed but missing medallion"
    }
    Probe Client 'profile-upload-now' | Out-Null
    Check ((Probe Client 'server-operator|give-items|@self|intro_prison_medallion|1') -match 'sent=False') 'An ordinary guest cannot grant a medallion'
    Check ((Probe Host 'server-operator|give-items|TutorialGuest|intro_prison_medallion|2') -match 'sent=False') 'The host cannot grant two medallions at once'
    Check ((Probe Host 'server-operator|give-items|TutorialGuest|intro_prison_kings_signet|1') -match 'sent=False') 'The signet remains protected from item grants'
    Check ((Probe Host 'server-operator|give-items|@self|intro_prison_medallion|1') -match 'sent=True' -and
        (Probe Host 'medallion-state') -match 'count=1 claim=1') 'The host can recover their own missing medallion'
    Probe Host 'server-operator|keep-resolution' | Out-Null
    Probe Host 'resolution|1280|720' | Out-Null
    Probe Host 'world-ui|click' | Out-Null
    Choose-HostControl 'World' '\[World\].*<Give items>'
    Choose-HostControl 'Give items' '\[Give items\].*<TutorialGuest>'
    Choose-HostControl 'TutorialGuest' 'Find an item'
    $deadline = (Get-Date).AddSeconds(10)
    do {
        Probe Host 'server-operator|item-field|medallion' | Out-Null
        Start-Sleep -Milliseconds 350
        $searchResult = Probe Host 'world-ui|inspect'
    } while ($searchResult -notmatch '\{medallion\}.*<[^>]*medallion>' -and (Get-Date) -lt $deadline)
    Check ($searchResult -match '\{medallion\}.*<[^>]*medallion>') 'Give items finds the protected medallion by name'
    Choose-HostControl 'medallion' 'medallion.*Quantity.*\| 1 \| <Give items>'
    Choose-HostControl 'Give items' 'Items delivered'
    Check ((Probe Client 'medallion-state') -match 'count=1 claim=1') 'The medallion picker restores exactly one copy to the selected guest'
    Check ((Probe Host 'medallion-state') -match 'count=1 claim=1') 'The grant changes only the selected guest inventory'
    Choose-HostControl 'Give items' 'already has the Inquisitor'
    Check ((Probe Client 'medallion-state') -match 'count=1 claim=1') 'A repeat grant reports that the guest already owns a medallion'
    Probe Host 'world-ui|close' | Out-Null
    if ($MedallionOnly) { Write-Output "Evidence: $evidence"; return }
    if ($SharedInteractions) {
        . "$PSScriptRoot\Check-SharedInteractions.ps1"
    }
    Probe Host ('shot|' + (Join-Path $evidence host-checkpoint.png)) | Out-Null
    Probe Host 'stick|-1|0|6' | Out-Null
    $deadline=(Get-Date).AddSeconds(30)
    do {
        Start-Sleep -Seconds 1
        Probe Host story-advance | Out-Null
        Probe Client story-advance | Out-Null
        $state=Probe Host intro-skip-state
    } while($state -notmatch '4_intro_base_church=Completed' -and (Get-Date) -lt $deadline)
    Check ($state -match '4_intro_base_church=Completed') 'Walking onward starts and completes the next church scene normally'
    Probe Host 'party-clear-intro|Event_04_Intro-Base' | Out-Null
    Probe Client 'party-clear-intro|Event_04_Intro-Base' | Out-Null
    Probe Host 'teleport-wgo|autopsy_table_1' | Out-Null
    Probe Client 'teleport-wgo|autopsy_table_1' | Out-Null
    Start-Sleep -Seconds 5
    Probe Host autopsy-recovery-ready | Out-Null
    Start-Sleep -Seconds 3
    Check ((Probe Host autopsy-recovery-state) -match 'quest=InProgress bodies=0') 'An empty autopsy table does not advance the tutorial'
    Probe Host autopsy-recovery-reset | Out-Null
    $body = [regex]::Match((Probe Host 'gather-drops|body_corpse'), '(?m)^DROP ([0-9a-f-]+)').Groups[1].Value
    if (!$body) {
        Probe Host 'corpse-fixture|spawn-donkey' | Out-Null
        Probe Host 'corpse-fixture|deliver' | Out-Null
        $body = [regex]::Match((Probe Host 'gather-drops|body_corpse'), '(?m)^DROP ([0-9a-f-]+)').Groups[1].Value
    }
    Check ([bool]$body) 'A corpse is available for the early placement fixture'
    Start-Sleep -Seconds 3
    Probe Client "gather-near|$body" | Out-Null
    Probe Client "gather-big|$body" | Out-Null
    $deadline = (Get-Date).AddSeconds(12)
    do {
        Start-Sleep -Milliseconds 300
        $carried = (Probe Client corpse-state) -match "local=True.*carried=$body"
    } while (!$carried -and (Get-Date) -lt $deadline)
    Check $carried 'The guest picks up the corpse through the shared ground interaction'
    $table = [regex]::Match((Probe Host 'reliability-objects|autopsy_table_1'), 'OBJ ([0-9a-f-]+) autopsy_table_1\b').Groups[1].Value
    Probe Client "reliability-near|$table" | Out-Null
    Start-Sleep -Seconds 3
    Probe Client "work-lock|interact|$table" | Out-Null
    $deadline = (Get-Date).AddSeconds(12)
    do {
        Start-Sleep -Milliseconds 300
        $placed = (Probe Host "corpse-fixture|table-state|$table") -match "ids=$body "
    } while (!$placed -and (Get-Date) -lt $deadline)
    Check $placed 'The guest places the same carried corpse through the shared table interaction'
    Check ((Probe Host autopsy-recovery-state) -match 'quest=Available bodies=1') 'An early guest placement reaches the host without advancing an inactive quest'
    Probe Host autopsy-recovery-ready | Out-Null
    Start-Sleep -Seconds 4
    Check ((Probe Host autopsy-recovery-state) -match 'quest=Completed bodies=1') 'An already placed guest corpse advances the active host tutorial'
    Check ((Probe Client autopsy-recovery-state) -match 'quest=Completed bodies=1') 'The corpse-placement completion reaches the guest'
    Probe Client go-to-menu | Out-Null
    Probe Host 'party-clear-intro|Event_05_Intro-Graveyard' | Out-Null
    Start-Sleep -Seconds 3
    Probe Host 'nudge|2|0' | Out-Null
    $savedLocation=Probe Host where
    Probe Host 'give|wood|7' | Out-Null
    $savedInventory=Probe Host 'count|wood'
    Probe Host intro-legacy-prompts | Out-Null
    Check ((Probe Host intro-work-hints) -match 'intro_scout_toilet tracked=True events=work:fake,work:fake') 'The older-save fixture restores the stale scout prompt before saving'
    Probe Host save-now | Out-Null
    $save=Get-ChildItem (Join-Path $evidence saves0) -Filter '*.dat' | Sort-Object LastWriteTime -Descending | Select-Object -First 1
    Copy-Item -LiteralPath $save.FullName -Destination (Join-Path $evidence 'saves0\GK2Coop_Test_IntroContinue.dat')
    Copy-Item -LiteralPath ([IO.Path]::ChangeExtension($save.FullName,'.info')) -Destination (Join-Path $evidence 'saves0\GK2Coop_Test_IntroContinue.info')
    Probe Host go-to-menu | Out-Null
    Start-Sleep -Seconds 4
    Probe Host 'menu-continue|GK2Coop_Test_IntroContinue' | Out-Null
    $deadline=(Get-Date).AddSeconds(120)
    do { Start-Sleep -Seconds 3; $status=Probe Host menu-status } while($status -notmatch 'gameState=InGame' -and (Get-Date) -lt $deadline)
    Start-Sleep -Seconds 5
    $loadedLocation=Probe Host where
    $savedPoint=[regex]::Match($savedLocation,'WHERE ([^ ]+) ([^ ]+) scene=(\S+)')
    $loadedPoint=[regex]::Match($loadedLocation,'WHERE ([^ ]+) ([^ ]+) scene=(\S+)')
    $positionRetained=$savedPoint.Success -and $loadedPoint.Success -and $savedPoint.Groups[3].Value -eq $loadedPoint.Groups[3].Value -and
        [math]::Abs([double]$savedPoint.Groups[1].Value-[double]$loadedPoint.Groups[1].Value) -lt 1.25 -and
        [math]::Abs([double]$savedPoint.Groups[2].Value-[double]$loadedPoint.Groups[2].Value) -lt 1.25
    Check $positionRetained 'Continue preserves the existing world position with the option still enabled'
    Check ((Probe Host 'count|wood') -eq $savedInventory) 'Continue preserves the existing inventory'
    Check ((Probe Host intro-work-hints) -notmatch $retiredPrompts) 'Loading an older tutorial-skip world removes its stale prompts'
    Check ((Probe Host intro-skip-state) -match '4_intro_base_church=Completed') 'Cleaning an older save retains the church progression reached since the skip'
    Probe Host go-to-menu | Out-Null
    Start-Sleep -Seconds 4
    Probe Host 'intro-skip-setting|false' | Out-Null
    Probe Host test-new-game | Out-Null
    $deadline=(Get-Date).AddSeconds(100)
    do { Start-Sleep -Seconds 3; $status=Probe Host menu-status } while($status -notmatch 'gameState=InGame' -and (Get-Date) -lt $deadline)
    Start-Sleep -Seconds 5
    Check ((Probe Host intro-skip-state) -match 'marker=0 kit=0') 'Disabling the option preserves the normal tutorial start for a new game'
    Write-Output ('Evidence: '+$evidence)
} catch {
    Write-Output ('Run failed: '+$_.Exception.Message)
    if($Hold -and $started.Count -gt 0) {
        Write-Output ('Held debug copies; create stop file: '+(Join-Path $evidence stop))
        $deadline=(Get-Date).AddMinutes(15)
        while(-not(Test-Path (Join-Path $evidence stop)) -and (Get-Date) -lt $deadline){Start-Sleep -Seconds 1}
    }
    throw
} finally {
    foreach($p in $started){if(-not $p.HasExited){Stop-Process -Id $p.Id -Force}}
    for($i=0;$i -lt 2;$i++) {
        Copy-Item -LiteralPath "$($paths[$i])\BepInEx\LogOutput.log" -Destination (Join-Path $evidence ('peer'+$i+'.log')) -ErrorAction SilentlyContinue
        Copy-Item -LiteralPath "$($paths[$i])\GK2Coop-Artifacts\Player-test.log" -Destination (Join-Path $evidence ('peer'+$i+'-unity.log')) -ErrorAction SilentlyContinue
    }
    Restore-GamePrefs $prefs | Out-Null
    Remove-Item Env:GK2COOP_TEST_HOST_PATH,Env:GK2COOP_TEST_CLIENT_PATH,Env:GK2COOP_TEST_MENU_CONNECT,Env:GK2COOP_TEST_SAVE_FOLDER -ErrorAction SilentlyContinue
    if(($before -join "`n") -ne (@(Fingerprint) -join "`n")){throw 'Personal save hashes changed; inspect the live game normal-save log before attributing this to tests.'}
    Add-Content (Join-Path $evidence checks.txt) 'Personal save hashes verified unchanged.'
    Write-Output 'Personal save hashes verified unchanged.'
}
