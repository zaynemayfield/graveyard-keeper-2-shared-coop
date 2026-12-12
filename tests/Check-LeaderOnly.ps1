# Probe the game's actual interaction, scene, quest and technology entry points.
for ($peer = 0; $peer -lt $PlayerCount; $peer++) { Probe $peer close-windows | Out-Null }
Probe 0 'party-rule|true' | Out-Null
Check ((Probe 1 party-state) -match 'leaderOnly=True') 'The guest receives the enabled host rule'

$quest = Probe 1 party-quest-probe
Check ($quest -match 'before=Available after=Available') 'The guest cannot advance a quest'
$questId = [regex]::Match($quest, 'QUEST (\S+)').Groups[1].Value
Check ((Probe 0 "party-quest-probe|$questId") -match 'after=Awaiting') 'The leader can advance the same quest'
Start-Sleep -Seconds 1
Check ((Probe 1 "party-quest-probe|$questId") -match 'before=Awaiting after=Awaiting') 'The quest change from the leader reaches the guest'

$tech = [regex]::Match((Probe 1 learn), 'LEARN (\S+)').Groups[1].Value
Check ($tech -and (Probe 1 "knows|$tech") -match 'tech=False') 'The guest cannot unlock a technology'
Probe 0 learn | Out-Null
Start-Sleep -Seconds 3
Check ((Probe 1 "knows|$tech") -match 'tech=True') 'The technology unlocked by the leader reaches the guest'

$script = 'Event_05_Intro-Graveyard'
$cutscene = "fire-script-event|$script|5_intro_graveyard_autopsy_12"
Probe 1 $cutscene | Out-Null
Start-Sleep -Seconds 2
Check ((Probe 1 intro-skip-state) -match 'control=True fade=False' -and (Probe 1 scene-share) -match 'announced=0' -and
    (Probe 0 scene-share) -match 'replays=0') 'The autopsy cutscene cannot take guest control or reach the host'

$npc = 'npc_head_of_the_village'
Probe 1 "teleport-wgo|$npc" | Out-Null
Start-Sleep -Seconds 6
Check ((Probe 1 "prison-interact|$npc") -match 'has=True handled=True') 'The guest tries the native village chief interaction'
Probe 1 "party-talk|$npc" | Out-Null
Start-Sleep -Seconds 2
Check ((Probe 1 intro-skip-state) -match 'control=True' -and (Probe 1 scene-share) -match 'announced=0' -and
    (Probe 0 scene-share) -match 'replays=0') 'The native interaction and attached-script entry cannot start the village-chief conversation for a guest'

Probe 1 'rest-energy|0.1|true' | Out-Null
Probe 1 sleep | Out-Null
Start-Sleep -Seconds 2
Check ((Probe 1 speed) -match 'SPEED 1 asleep=True') 'The guest can still go to bed and wait for the host'
Probe 1 sleep-wake-button | Out-Null
Start-Sleep -Seconds 2
Check ((Probe 1 speed) -match 'asleep=False') 'The guest can wake normally'

$fixture = Probe 1 'repair-fixture|chest_rough'
$chestId = [regex]::Match($fixture, 'REPAIR ([0-9a-f-]+)').Groups[1].Value
Start-Sleep -Seconds 2
Probe 0 "container-add|$chestId|nails_copper|1" | Out-Null
Start-Sleep -Seconds 2
Probe 1 "tx-move|$chestId|take|nails_copper|1" | Out-Null
Start-Sleep -Seconds 2
Check ((Probe 1 tx-state) -match 'busy=False.*nails_copperx1') 'The guest can still withdraw from shared storage'

Probe 0 "teleport-wgo|$npc" | Out-Null
Start-Sleep -Seconds 4
Probe 0 $cutscene | Out-Null
Start-Sleep -Seconds 4
Check ((Probe 0 scene-share) -match "owning=$script" -and (Probe 1 scene-share) -match "watching=Reliability0:$script" -and
    (Probe 1 intro-skip-state) -match 'control=False') 'The leader starts the cutscene and the nearby guest plays the authorized replay'
for ($peer = 0; $peer -lt $PlayerCount; $peer++) { Probe $peer "party-clear-intro|$script" | Out-Null }

Probe 0 'party-rule|false' | Out-Null
Check ((Probe 1 party-state) -match 'leaderOnly=False') 'Disabling the rule reaches the guest'
Probe 1 $cutscene | Out-Null
Start-Sleep -Seconds 4
Check ((Probe 0 scene-share) -match "watching=Reliability1:$script") 'With the rule off, the guest can start the same scene for the party'
