function Wait-QuestTransition([int]$seconds, [scriptblock]$condition) {
    $until = (Get-Date).AddSeconds($seconds)
    do {
        if (& $condition) { return $true }
        Start-Sleep -Milliseconds 350
    } while ((Get-Date) -lt $until)
    return $false
}

function Both-QuestStatus([string]$quest, [string]$status) {
    foreach ($peer in 0,1) {
        if ((Probe $peer "story-quests|^$quest$") -notmatch "=$status\s*$") { return $false }
    }
    return $true
}

# Exercise the game's real timer and reward expression in a disposable world.
# The full Fairy scene has its own checklist entry.
$quest = '28_base_fairy_swamp_map'
Check (Wait-QuestTransition 20 { Both-QuestStatus $quest Available }) 'Both copies load an unused swamp map objective'
$before = Probe 1 quest-sync
Probe 1 "quest-start|$quest|0.025" | Out-Null
Check ((Both-QuestStatus $quest Available) -and (Probe 1 quest-sync) -eq $before) 'Scheduling the quest sends no premature update'
Check (Wait-QuestTransition 35 { Both-QuestStatus $quest InProgress }) 'Both journals advance after the native timer fires'
$before = Probe 1 quest-sync
Probe 1 "quest-start|$quest" | Out-Null
Check ((Probe 1 quest-sync) -eq $before) 'An already active objective sends no duplicate update'

$logs = @(foreach ($peer in 0,1) { Join-Path $paths[$peer] 'GK2Coop-Artifacts/Player-test.log' })
$rewardPattern = '^DropItem: fairy_swamp_map 1\s*$'
$oldRewardCount = @(Select-String -LiteralPath $logs -Pattern $rewardPattern).Count
Check ((Probe 1 "quest-test-completion-fault|$quest|SpeechSaid|28_base_fairy_25") -match 'original exception preserved') 'A native quest completion callback still reports its error'
Check (Wait-QuestTransition 12 { Both-QuestStatus $quest Completed }) 'The guest completion reaches both copies despite the callback error'
Check (Wait-QuestTransition 12 { (Probe 1 'count|fairy_swamp_map') -match 'player=1 containers=' }) 'The guest collects the one shared quest reward'
$before = Probe 1 quest-sync
Probe 1 'story-trigger|SpeechSaid|28_base_fairy_25' | Out-Null
Check ((Probe 1 quest-sync) -eq $before) 'Repeating a completed trigger sends no duplicate update'
Check (@(Select-String -LiteralPath $logs -Pattern $rewardPattern).Count -eq ($oldRewardCount + 1)) 'The original trigger and its mirror issue exactly one reward'

# Intentionally use the checkpoint with a missing actor. This is a recovery
# regression for replays, separate from playing the Fairy quest to completion.
$fairy = '62_swamp_fairy_speak'
Check (Both-QuestStatus $fairy InProgress) 'The Fairy meeting is active on both copies'
foreach ($peer in 0,1) {
    Check ((Probe $peer 'story-prop|wispy_target') -match 'STORY-PROP missing') "Player $peer has the missing-actor fixture"
}
Probe 1 'body-to|28.8|-63.75|1.75' | Out-Null
Start-Sleep -Seconds 1
# Enter through the native quest event to exercise the fault on every run.
# Walking the slope here depends on whether the fixture has finished loading terrain.
Probe 1 'story-trigger|PlayerEnterGDZone|GDZone_Swamp_Fairy' | Out-Null
Check (Wait-QuestTransition 16 {
    if ((Probe 0 scene-share) -notmatch 'offer from .*\(Event_62_Swamp_Fairy\)') { return $false }
    return (Probe 0 'scene-answer|watch') -match 'answered watch'
}) 'The host accepts the guest-owned Fairy replay'
$viewerLog = Join-Path $paths[0] 'BepInEx/LogOutput.log'
Check (Wait-QuestTransition 85 {
    if (Select-String -LiteralPath $viewerLog -SimpleMatch -Quiet -Pattern 'releasing viewer after a dialogue error in Event_62_Swamp_Fairy') {
        return $true
    }
    foreach ($peer in 0,1) { Probe $peer story-advance | Out-Null }
    return $false
}) 'The viewer exits the replay when native dialogue throws'
Check (Wait-QuestTransition 20 {
    (Probe 0 sleep-state) -match 'control=True.*flow=True.*teleport=True' -and
        (Probe 0 scene-share) -match 'watching=hidden'
}) 'The viewer regains control while staying connected'
Check ((Probe 1 sleep-state) -match 'flow=False') 'The viewer recovery does not finish the guest-owned scene'
Probe 1 'control-help|open' | Out-Null
Check (Wait-QuestTransition 8 { (Probe 1 'control-help|state') -match 'action=LeaveScene' }) 'The owner has the existing scene recovery button'
Probe 1 'control-help|click|Leave stuck scene' | Out-Null
Check (Wait-QuestTransition 18 { (Probe 1 sleep-state) -match 'control=True.*flow=True.*teleport=True' }) 'The scene owner can recover through the button'
