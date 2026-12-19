[CmdletBinding()]
param([ValidateRange(2,8)][int]$PlayerCount=3,[switch]$Hold,[switch]$Headless,[switch]$RepairsOnly,[switch]$AutomationOnly,[switch]$RecoveryOnly,[switch]$DialogueOnly,[switch]$TechDropsOnly,[switch]$LeaderOnly,[switch]$StationsOnly,[switch]$ScoutBridgeOnly,[switch]$StabilityOnly,[switch]$PlayerViewsOnly,[switch]$PrisonHintsOnly,[switch]$TweenGuardOnly,[switch]$CorpseOnly,[switch]$GraveOnly,[switch]$SceneTeleportOnly,[switch]$CutscenePreferencesOnly,[switch]$SceneArrivalRecoveryOnly,[switch]$WorkProgressOnly,[switch]$VillageStoryOnly,[switch]$GatherAndCraftOnly,[switch]$FarmingOnly,[switch]$WorldSettingsOnly,[switch]$SessionQolOnly,[switch]$InventoryRulesOnly,[switch]$WorkAnimationsOnly,[switch]$SharedAnimationsOnly,[switch]$GuestGraveOnly,[switch]$CheckControlHelp,[switch]$LaterStoryOnly,[string]$PostBoatFixture,[switch]$PostBoatPortOnly,[switch]$AstrologerOnly,[switch]$DoctorOnly,[switch]$NunOnly,[switch]$NunCrossroadsOnly,[switch]$CutsceneOverlapOnly,[switch]$ForestOnly,[switch]$ForestMineOnly,[switch]$QuestTransitionsOnly,[switch]$FirstSermonOnly,[switch]$MayorOnly,[switch]$EverydayViewsOnly,[ValidateRange(0,300)][int]$AnimationDelayMs=0,[switch]$GameplayAuditOnly,[switch]$AlternatePair,[switch]$QuestTurnInsOnly,[switch]$QuestTurnInNpcOnly,[switch]$CrewOptionsOnly,[switch]$CrewSettingsUiOnly,[switch]$CrewAchievementsOnly,[switch]$ProductionMilestonesOnly,[switch]$ProductionLimitsOnly,[switch]$WorkHoldOnly,[switch]$FishingRodOnly,[switch]$OvenAndFishingSleepOnly,[switch]$ShopIncomeOnly,[switch]$ZombieCarryOnly,[switch]$ZombieMotionOnly,[switch]$VendorCapacityOnly,[switch]$RemoteArmsOnly,[switch]$HarvestOwnershipOnly,[switch]$SessionRepairOnly,[switch]$RegrowthAndNunOnly)
$ErrorActionPreference='Stop'
if ($SessionRepairOnly -and $PlayerCount -lt 3) { throw 'Queue takeover needs a host and two guests.' }
if ($RegrowthAndNunOnly -and ($PlayerCount -ne 2 -or !$PostBoatFixture)) { throw 'Use two private copies and a pre-sermon checkpoint.' }
$personalTechDrops = $TechDropsOnly -and $env:GK2COOP_TEST_PERSONAL_TECH -eq '1'
if ($EverydayViewsOnly -and ($Headless -or $PlayerCount -gt 3)) { throw 'Everyday view checks use two or three rendered private games' }
if (($ZombieCarryOnly -or $ZombieMotionOnly) -and ($Headless -or $PlayerCount -ne 2)) { throw 'Zombie visual checks use two rendered private games' }
if ($RemoteArmsOnly -and ($Headless -or $PlayerCount -ne 2)) { throw 'Keeper arm checks use two rendered private games' }
if ($VendorCapacityOnly -and (!$PostBoatFixture -or $PlayerCount -ne 2)) { throw 'Vendor capacity checks require a disposable affected save and two private games' }
if ($AnimationDelayMs -and !$EverydayViewsOnly -and !$QuestTurnInsOnly -and !$ZombieCarryOnly -and !$ZombieMotionOnly -and !$HarvestOwnershipOnly) { throw 'Select a regression that supports added delay' }
if (($QuestTurnInsOnly -or $QuestTurnInNpcOnly) -and ($PlayerCount -ne 2 -or $Headless)) { throw 'Quest turn-in checks use two rendered private games' }
if ($QuestTurnInNpcOnly -and !$PostBoatFixture) { throw 'The Nun hand-in needs a private church checkpoint' }
if ($AstrologerOnly -and !$PostBoatFixture) { throw 'The Astrologer scenario requires a disposable port checkpoint' }
if ($DoctorOnly -and !$PostBoatFixture) { throw 'The Doctor scenario requires a disposable post-boat checkpoint' }
if ($NunOnly -and !$PostBoatFixture) { throw 'The Nun scenario requires a disposable post-boat checkpoint' }
if ($NunCrossroadsOnly -and !$PostBoatFixture) { throw "The Nun crossroads scenario requires a disposable writing hand-in checkpoint" }
if ($CutsceneOverlapOnly -and !$PostBoatFixture) { throw "The cutscene overlap scenario requires a disposable checkpoint before the Donkey strike" }
if ($ForestOnly -and !$PostBoatFixture) { throw 'The Forest scenario requires a disposable post-boat checkpoint' }
if ($ForestMineOnly -and !$PostBoatFixture) { throw 'The Forest Mine scenario requires a disposable candle checkpoint' }
if ($QuestTransitionsOnly -and !$PostBoatFixture) { throw "The quest transitions scenario requires a disposable checkpoint before the swamp map reward" }
if ($CutscenePreferencesOnly -and ($Headless -or !$PostBoatFixture)) { throw 'Cutscene preferences need two rendered private copies and a first-sermon checkpoint' }
if ($FirstSermonOnly -and !$PostBoatFixture) { throw "The first sermon scenario requires a disposable sermon checkpoint" }
if ($MayorOnly -and !$PostBoatFixture) { throw 'The Mayor scenario requires a disposable post-boat checkpoint' }
if ($SceneArrivalRecoveryOnly -and !$PostBoatFixture) { throw 'Scene arrival recovery requires a disposable pre-pickaxe prison checkpoint' }
if ($PostBoatFixture -and $PlayerCount -ne 2) { throw 'The post-boat scenario requires two private peers' }
if (($CrewAchievementsOnly -or $ProductionMilestonesOnly -or $ProductionLimitsOnly) -and ($PlayerCount -ne 2 -or !$PostBoatFixture)) { throw 'The Crew milestone scenarios use two private peers and a post-boat checkpoint.' }
$root=Split-Path $PSScriptRoot
. "$PSScriptRoot\GameplayProbe\TestSafety.ps1"
$paths=@((Join-Path $root 'testbed\GK2Coop-FullHost'),(Join-Path $root 'testbed\GK2Coop-FullClient'),(Join-Path $root 'testbed\GK2Coop-Third'))
for($n=4;$n -le $PlayerCount;$n++){$paths+=Join-Path $root "testbed\GK2Coop-Peer$n"}
if ($AlternatePair) {
    if ($PlayerCount -ne 2 -or $AnimationDelayMs) { throw 'The alternate pair uses two copies and a direct loopback connection.' }
    $paths = @(6,7 | ForEach-Object { Join-Path $root "testbed\GK2Coop-Peer$_" })
}
if ($env:GK2COOP_TEST_AUDIT_SPARE -eq '1') {
    if ($PlayerCount -ne 2 -or !$GameplayAuditOnly -or $AlternatePair) { throw 'The spare audit pair requires GameplayAuditOnly with two peers.' }
    $paths = @(4,5 | ForEach-Object { Join-Path $root "testbed\GK2Coop-Peer$_" })
}
$paths=@($paths | Select-Object -First $PlayerCount)
foreach($path in $paths){Assert-TestInstall $path}
if(@(Get-TestGameProcesses $paths).Count){throw 'Private test copies already running'}
$suffix = if ($env:GK2COOP_TEST_AUDIT_SPARE -eq '1') { '-spare' } elseif ($AlternatePair) { '-alternate' } else { '' }
$evidence=Join-Path $root ('artifacts\reliability-'+(Get-Date -Format yyyyMMdd-HHmmss)+$suffix)
New-Item -ItemType Directory $evidence | Out-Null
$prefs=Save-GamePrefs
$personal=Join-Path $env:USERPROFILE 'AppData\LocalLow\Lazy Bear Games\Graveyard Keeper 2'
function Fingerprint {Get-ChildItem $personal -File | Where-Object Extension -in '.dat','.info' | Get-FileHash | Sort-Object Path | ForEach-Object {$_.Path+':'+$_.Hash}}
$before=@(Fingerprint);$started=@()
$relay = $null
$hostPort = if ($env:GK2COOP_TEST_AUDIT_SPARE -eq '1') { 8917 } elseif ($AlternatePair) { 8907 } else { 8897 }
$joinPort = $hostPort
function Probe([int]$peer,[string]$command){
    $file=Join-Path $paths[$peer] 'BepInEx\GK2Coop.Probe.command';$result=$file+'.result'
    Remove-Item -LiteralPath $result -ErrorAction SilentlyContinue
    [IO.File]::WriteAllText($file+'.tmp',$command);Move-Item -LiteralPath ($file+'.tmp') -Destination $file -Force
    $deadline=(Get-Date).AddSeconds(45)
    do{Start-Sleep -Milliseconds 200;try{$answer=[IO.File]::ReadAllText($result)}catch{$answer=''}}while(-not $answer.StartsWith($command+"`n") -and (Get-Date) -lt $deadline)
    if(-not $answer.StartsWith($command+"`n")){throw "Probe $peer timed out: $command"}
    Add-Content (Join-Path $evidence results.txt) ($peer.ToString()+' '+$answer)
    if($answer -match '(?m)^ERROR(?:\s|$)'){throw $answer};return $answer
}
function Check([bool]$ok,[string]$name){$line=$(if($ok){'PASS: '}else{'FAIL: '})+$name;Add-Content (Join-Path $evidence checks.txt) $line;Write-Output $line;if(-not $ok){throw $line}}
try{
    if ($AnimationDelayMs) {
        $readyFile = Join-Path $evidence 'loopback-port.txt'
        $relayScript = Join-Path $PSScriptRoot 'GameplayProbe/DelayLoopback.py'
        $relay = Start-Process (Get-Command python).Source -WindowStyle Hidden -PassThru -ArgumentList @(
            ('"{0}"' -f $relayScript), '8897', $AnimationDelayMs, ('"{0}"' -f $readyFile))
        $readyBy = (Get-Date).AddSeconds(15)
        while (!(Test-Path $readyFile) -and !$relay.HasExited -and (Get-Date) -lt $readyBy) {
            Start-Sleep -Milliseconds 200
        }
        if (!(Test-Path $readyFile)) { throw 'Private delay relay could not start' }
        $joinPort = [int](Get-Content -LiteralPath $readyFile -Raw)
        "Loopback relay adds $AnimationDelayMs ms each way via port $joinPort" |
            Set-Content (Join-Path $evidence 'network-delay.txt')
    }
    dotnet build "$root\src\GK2Coop\GK2Coop.csproj" -c Release --nologo -v:q;if($LASTEXITCODE){throw 'Mod build failed'}
    dotnet build "$root\tests\GameplayProbe\GameplayProbe.csproj" -c Release --nologo -v:q;if($LASTEXITCODE){throw 'Probe build failed'}
    $env:GK2COOP_TEST_HOST_PATH=$paths[0];$env:GK2COOP_TEST_MENU_CONNECT='1'
    if($Headless){$env:GK2COOP_TEST_HEADLESS='1'}else{Remove-Item Env:GK2COOP_TEST_HEADLESS -ErrorAction SilentlyContinue}
    Remove-Item Env:GK2COOP_TEST_CONTINUE_SLOT -ErrorAction SilentlyContinue
    for($i=0;$i -lt $paths.Count;$i++){
        $readingCheckpoint = $i -eq 0 -and $PostBoatFixture
        Remove-Item Env:GK2COOP_TEST_CONTINUE_SLOT -ErrorAction SilentlyContinue
        $path=$paths[$i];$plugin=Join-Path $path 'BepInEx\plugins\GK2Coop'
        New-Item -ItemType Directory $plugin -Force | Out-Null
        Copy-Item "$root\src\GK2Coop\bin\Release\net472\GK2Coop.dll","$root\tests\GameplayProbe\bin\Release\net472\GameplayProbe.dll" $plugin -Force
        $startupPort = if ($i -eq 0) { $hostPort } else { $joinPort }
        $mode = if ($i -eq 0) { 'Host' } elseif ($PostBoatFixture) { 'None' } else { 'Connect' }
        $techSharing = if ($personalTechDrops) { "`nShareActionGems = false" } else { '' }
        Set-Content (Join-Path $path 'BepInEx\config\com.fabio.gk2coop.cfg') "[Network]`nStartupMode = $mode`nAddress = 127.0.0.1`nPort = $startupPort`nTransport = IP`nMaxPlayers = 8`n[Session]`nPlayerName = Reliability$i`n[Coop]$techSharing`nLeaderOnlyProgression = false`nAskBeforeSceneTeleport = $(([bool]($SceneTeleportOnly -or $VillageStoryOnly -or $LaterStoryOnly -or $PostBoatFixture)).ToString().ToLowerInvariant())`nSkipTutorialForNewGames = true`n[Diagnostics]`nDetailedLogs = $(([bool]($FarmingOnly -or $PostBoatPortOnly -or $GameplayAuditOnly)).ToString().ToLowerInvariant())`n[Testing]`nAutoStartNewGame = $((!$PostBoatFixture).ToString().ToLowerInvariant())`nAutoStartSkipIntro = true`nRelaxStartupGate = true`n"
        Remove-Item (Join-Path $path 'BepInEx\LogOutput.log') -ErrorAction SilentlyContinue
        Remove-Item (Join-Path $path 'BepInEx\GK2Coop.Probe.command') -ErrorAction SilentlyContinue
        $env:GK2COOP_TEST_SAVE_FOLDER=Join-Path $evidence "saves$i";New-Item -ItemType Directory $env:GK2COOP_TEST_SAVE_FOLDER | Out-Null
        if ($readingCheckpoint) {
            $slot = 'GK2Coop_Test_PostBoat'
            foreach ($extension in 'dat','info') {
                Copy-Item -LiteralPath (Join-Path $PostBoatFixture "Steam_1.$extension") -Destination (Join-Path $env:GK2COOP_TEST_SAVE_FOLDER "$slot.$extension")
            }
            $env:GK2COOP_TEST_CONTINUE_SLOT = $slot
        }
        if ($WorldSettingsOnly -and $i -eq 0) {
            $rules = Join-Path $env:GK2COOP_TEST_SAVE_FOLDER 'GK2Coop\world-rules'
            New-Item -ItemType Directory $rules | Out-Null
            Set-Content (Join-Path $rules 'Steam_1.txt') ('9,' + ('0,' * 18) + '0')
            Set-Content (Join-Path $rules 'Steam_1.regrowth.tsv') 'previous-world'
        }
        $started+=Start-TestGame $path
        Write-Output "Started private peer $i"
        Start-Sleep -Seconds 2
    }
    $deadline=(Get-Date).AddSeconds(360)
    if ($PostBoatFixture) {
        do {
            Start-Sleep -Seconds 2
            if (@($started | Where-Object HasExited).Count) { throw 'A private test process exited before copying the host save' }
            $hostReady = (Get-Content (Join-Path $paths[0] 'BepInEx\LogOutput.log') -Raw -ErrorAction SilentlyContinue) -match 'Automatic host startup on normal game completed'
            $clientReady = (Get-Content (Join-Path $paths[1] 'BepInEx\LogOutput.log') -Raw -ErrorAction SilentlyContinue) -match 'Co-op button added to the main menu'
        } while ((!$hostReady -or !$clientReady) -and (Get-Date) -lt $deadline)
        if (!$hostReady -or !$clientReady) { throw 'The private host or guest did not reach its join entry point' }
        if ($CutscenePreferencesOnly) {
            Probe 1 'menu-ui|open|Root' | Out-Null
            Start-Sleep -Milliseconds 400
            Check ((Probe 1 'menu-ui|click|Cutscenes') -match 'clicked Cutscenes') 'The guest can open Cutscenes before connecting'
            Start-Sleep -Milliseconds 400
            Check ((Probe 1 'menu-ui') -match 'page=Cutscenes.*Watch at my own pace.*Regroup after cutscenes') 'The main menu shows the personal scene settings'
            Probe 1 'menu-ui|click|Regroup after cutscenes · On' | Out-Null
            Check ((Probe 1 'menu-ui') -match 'Regroup after cutscenes · Off') 'A cutscene preference can change before connecting'
            Probe 1 'menu-ui|click|Regroup after cutscenes · Off' | Out-Null
            Probe 1 'menu-ui|click|Back' | Out-Null
            Probe 1 'menu-ui|open|Closed' | Out-Null
        }
        Probe 1 "menu-bootstrap|127.0.0.1|$joinPort|Reliability1" | Out-Null
    }
    do{Start-Sleep -Seconds 3;if(@($started | Where-Object HasExited).Count){throw 'A private test process exited during boot'};if((Get-CimInstance Win32_OperatingSystem).FreePhysicalMemory -lt 2000000){throw 'Aborting private load test to preserve available memory'};$ready=@($paths | Select-Object -Skip 1 | Where-Object {([string](Get-Content (Join-Path $_ 'BepInEx\LogOutput.log') -Raw -ErrorAction SilentlyContinue)) -match 'accepted the connection'}).Count}while($ready -lt ($PlayerCount-1) -and (Get-Date) -lt $deadline)
    Check ($ready -eq ($PlayerCount-1)) "$PlayerCount private game processes connected"
    for($i=0;$i -lt $PlayerCount;$i++){Probe $i party-clear-intro | Out-Null}
    Start-Sleep -Seconds 5
    if($RegrowthAndNunOnly){& "$PSScriptRoot\Check-RegrowthAndNun.ps1";Write-Output "Evidence: $evidence";return}
    if($SessionRepairOnly){& "$PSScriptRoot\Check-SessionRepairs.ps1";Write-Output "Evidence: $evidence";return}
    if($HarvestOwnershipOnly){& "$PSScriptRoot\Check-HarvestOwnership.ps1";Write-Output "Evidence: $evidence";return}
    if($ZombieMotionOnly){& "$PSScriptRoot\Check-ZombieMotion.ps1";Write-Output "Evidence: $evidence";return}
    if($ZombieCarryOnly){& "$PSScriptRoot\Check-ZombieCarry.ps1";Write-Output "Evidence: $evidence";return}
    if($RemoteArmsOnly -or $VendorCapacityOnly){
        if($VendorCapacityOnly){& "$PSScriptRoot\Check-VendorCapacity.ps1"}
        if($RemoteArmsOnly){& "$PSScriptRoot\Check-RemoteArms.ps1"}
        Write-Output "Evidence: $evidence"
        return
    }
    if($ShopIncomeOnly){& "$PSScriptRoot\Check-ShopIncome.ps1";Write-Output "Evidence: $evidence";return}
    if($OvenAndFishingSleepOnly){& "$PSScriptRoot\Check-OvenAndFishingSleep.ps1";Write-Output "Evidence: $evidence";return}
    if($FishingRodOnly){& "$PSScriptRoot\Check-FishingRodReward.ps1";Write-Output "Evidence: $evidence";return}
    if($WorkHoldOnly){& "$PSScriptRoot\Check-WorkHold.ps1";Write-Output "Evidence: $evidence";return}
    if($CrewSettingsUiOnly){& "$PSScriptRoot\Check-CrewSettingsUi.ps1";Write-Output "Evidence: $evidence";return}
    if($CrewAchievementsOnly){& "$PSScriptRoot\Check-CrewAchievements.ps1";Write-Output "Evidence: $evidence";return}
    if($ProductionMilestonesOnly){& "$PSScriptRoot\Check-ProductionMilestones.ps1";Write-Output "Evidence: $evidence";return}
    if($ProductionLimitsOnly){& "$PSScriptRoot\Check-ProductionMilestones.ps1" -LimitsOnly;Write-Output "Evidence: $evidence";return}
    if($CrewOptionsOnly){& "$PSScriptRoot\Check-CrewOptions.ps1";Write-Output "Evidence: $evidence";return}
    if($QuestTurnInsOnly -or $QuestTurnInNpcOnly){& "$PSScriptRoot\Check-QuestTurnIns.ps1" -DelayMs $AnimationDelayMs -NativeNun:$QuestTurnInNpcOnly;Write-Output "Evidence: $evidence";return}
    if($GameplayAuditOnly){& "$PSScriptRoot\Check-GameplayAudit.ps1";Write-Output "Evidence: $evidence";return}
    if($EverydayViewsOnly){& "$PSScriptRoot\Check-EverydayViews.ps1";Write-Output "Evidence: $evidence";return}
    if($SceneArrivalRecoveryOnly){. "$PSScriptRoot\Check-SceneArrivalRecovery.ps1";Write-Output "Evidence: $evidence";return}
    if($MayorOnly){& "$PSScriptRoot\Check-MayorStory.ps1";Write-Output "Evidence: $evidence";return}
    if($QuestTransitionsOnly){& "$PSScriptRoot\Check-QuestTransitions.ps1";Write-Output "Evidence: $evidence";return}
    if($CutscenePreferencesOnly){& "$PSScriptRoot\Check-CutscenePreferences.ps1";Write-Output "Evidence: $evidence";return}
    if($FirstSermonOnly){& "$PSScriptRoot\Check-FirstSermon.ps1";Write-Output "Evidence: $evidence";return}
    if($ForestMineOnly){& "$PSScriptRoot\Check-ForestMineStory.ps1";Write-Output "Evidence: $evidence";return}
    if($ForestOnly){& "$PSScriptRoot\Check-ForestGate.ps1";Write-Output "Evidence: $evidence";return}
    if($CutsceneOverlapOnly){& "$PSScriptRoot\Check-CutsceneOverlap.ps1";Write-Output "Evidence: $evidence";return}
    if($NunCrossroadsOnly){& "$PSScriptRoot\Check-NunStory.ps1" -Crossroads;Write-Output "Evidence: $evidence";return}
    if($NunOnly){& "$PSScriptRoot\Check-NunStory.ps1";Write-Output "Evidence: $evidence";return}
    if($DoctorOnly){& "$PSScriptRoot\Check-DoctorStory.ps1";Write-Output "Evidence: $evidence";return}
    if($CheckControlHelp){& "$PSScriptRoot\Check-ControlHelp.ps1"}
    if($AstrologerOnly){& "$PSScriptRoot\Check-AstrologerStory.ps1"}elseif($PostBoatFixture){& "$PSScriptRoot\Check-PostBoatStory.ps1" -PortOnly:$PostBoatPortOnly}elseif($LaterStoryOnly){& "$PSScriptRoot\Check-LaterStory.ps1"}elseif($GuestGraveOnly){& "$PSScriptRoot\Check-GuestGrave.ps1"}elseif($SharedAnimationsOnly){& "$PSScriptRoot\Check-SharedAnimations.ps1"}elseif($WorkAnimationsOnly){& "$PSScriptRoot\Check-WorkAnimations.ps1"}elseif($InventoryRulesOnly){& "$PSScriptRoot\Check-InventoryRules.ps1"}elseif($SessionQolOnly){& "$PSScriptRoot\Check-SessionQol.ps1"}elseif($WorldSettingsOnly){& "$PSScriptRoot\Check-WorldSettings.ps1"}elseif($FarmingOnly){& "$PSScriptRoot\Check-Farming.ps1"}elseif($GatherAndCraftOnly){& "$PSScriptRoot\Check-GatherAndCraft.ps1"}elseif($VillageStoryOnly){& "$PSScriptRoot\Check-VillageStory.ps1"}elseif($WorkProgressOnly){& "$PSScriptRoot\Check-WorkProgress.ps1"}elseif($SceneTeleportOnly){. "$PSScriptRoot\Check-SceneTeleport.ps1"}elseif($GraveOnly){. "$PSScriptRoot\Check-Grave.ps1"}elseif($CorpseOnly){. "$PSScriptRoot\Check-Corpse.ps1"}elseif($TweenGuardOnly){. "$PSScriptRoot\Check-TweenGuard.ps1"}elseif($PrisonHintsOnly){. "$PSScriptRoot\Check-PrisonHints.ps1"}elseif($PlayerViewsOnly){. "$PSScriptRoot\Check-PlayerViews.ps1"}elseif($StabilityOnly){. "$PSScriptRoot\Check-Stability.ps1"}elseif($ScoutBridgeOnly){. "$PSScriptRoot\Check-ScoutBridge.ps1"}elseif($StationsOnly){. "$PSScriptRoot\Check-Stations.ps1"}elseif($LeaderOnly){. "$PSScriptRoot\Check-LeaderOnly.ps1"}elseif($TechDropsOnly){. "$PSScriptRoot\Check-TechDrops.ps1"}elseif($DialogueOnly){. "$PSScriptRoot\Check-Dialogue.ps1"}elseif($RecoveryOnly){. "$PSScriptRoot\Check-Recovery.ps1"}elseif($AutomationOnly){. "$PSScriptRoot\Check-Automation.ps1"}elseif($RepairsOnly){. "$PSScriptRoot\Check-RepairsAndUi.ps1"}else{. "$PSScriptRoot\Check-Reliability.ps1"}
    Write-Output "Evidence: $evidence"
}finally{
    if ($Hold -and $started.Count) {
        Write-Output "Holding private copies. Create $evidence\stop to finish."
        $minutes = if ($GameplayAuditOnly) { 120 } else { 30 }
        $until = (Get-Date).AddMinutes($minutes)
        while (!(Test-Path "$evidence\stop") -and (Get-Date) -lt $until) { Start-Sleep -Seconds 1 }
    }
    foreach($process in $started){if(-not $process.HasExited){Stop-Process -Id $process.Id -Force}}
    if ($relay -and !$relay.HasExited) { Stop-Process -Id $relay.Id -Force }
    Start-Sleep -Seconds 1
    Remove-Item Env:GK2COOP_TEST_CONTINUE_SLOT -ErrorAction SilentlyContinue
    for($i=0;$i -lt $paths.Count;$i++){
        Copy-Item (Join-Path $paths[$i] 'BepInEx\LogOutput.log') (Join-Path $evidence "peer$i.log") -ErrorAction SilentlyContinue
    }
    Restore-GamePrefs $prefs | Out-Null
    $after=@(Fingerprint)
    if(($before -join "`n") -ne ($after -join "`n")){
        Compare-Object $before $after | Out-File (Join-Path $evidence 'personal-save-differences.txt')
        throw 'Personal save hashes changed'
    }
    Write-Output 'Personal save hashes verified unchanged'
}
