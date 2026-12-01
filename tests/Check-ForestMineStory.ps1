function Wait-MineStory([int]$seconds, [scriptblock]$condition) {
    $until = (Get-Date).AddSeconds($seconds)
    do {
        if (& $condition) { return $true }
        Start-Sleep -Milliseconds 250
    } while ((Get-Date) -lt $until)
    return $false
}

function Both-MineQuest([string]$quest, [string]$status) {
    foreach ($peer in 0,1) {
        if ((Probe $peer "story-quests|^$quest$") -notmatch "=$status\s*$") { return $false }
    }
    return $true
}

function MineControlsReleased {
    foreach ($peer in 0,1) {
        if ((Probe $peer sleep-state) -notmatch 'control=True.*flow=True.*teleport=True') { return $false }
        if ((Probe $peer scene-share) -notmatch 'watching=hidden') { return $false }
    }
    return $true
}

function MineSpeech([int]$peer) {
    $log = Join-Path $paths[$peer] 'GK2Coop-Artifacts\Player-test.log'
    @(Select-String -LiteralPath $log -Pattern '#talk#.*\s(57_forest_mine_larry_robert_\d+)\s*$' |
        ForEach-Object { $_.Matches[0].Groups[1].Value })
}

Check (Wait-MineStory 30 { Both-MineQuest '57_forest_mine_candle' InProgress }) 'Both players load the candle checkpoint'
Check (MineControlsReleased) 'Both players have control before talking to Larry'
Probe 0 'time|0.89' | Out-Null
Probe 0 'give|candle_basic|1' | Out-Null
Probe 0 'body-to|-96.88|-79.08|0.47' | Out-Null
Start-Sleep -Milliseconds 700
Check ((Probe 0 'prison-interact|npc_larry') -match 'has=True handled=True') 'The host opens the native Larry conversation'
Check (Wait-MineStory 14 {
    if ((Probe 1 scene-share) -match 'offer from .*\(npc_larry\)') {
        Probe 1 'scene-answer|watch' | Out-Null
        return $true
    }
    return $false
}) 'The guest accepts the Larry scene'

$candleAnswer = '57_forest_mine_larry_robert_1'
Check (Wait-MineStory 15 {
    $answers = [regex]::Match((Probe 0 answers), '(?m)^ANSWERS (.+)').Groups[1].Value.Trim() -split ' ; '
    $index = [Array]::IndexOf($answers, $candleAnswer)
    if ($index -lt 0) { return $false }
    return (Probe 0 "answer-click|$index") -match "ANSWER-CLICK $candleAnswer"
}) 'The host hands the candle to Larry through the native answer'
Check (Wait-MineStory 190 {
    if ((Both-MineQuest '57_forest_mine_complete' Completed) -and (MineControlsReleased)) { return $true }
    foreach ($peer in 0,1) { Probe $peer story-advance | Out-Null }
    return $false
}) 'Both players finish the mine scene and regain control'
Check (Both-MineQuest '57_forest_mine_candle' Completed) 'Both journals record the candle hand-in'
$hostLines = @(MineSpeech 0)
$guestLines = @(MineSpeech 1)
Check ($hostLines -contains '57_forest_mine_larry_robert_33' -and $guestLines -contains '57_forest_mine_larry_robert_33') 'The host and guest both see the bandits agree to give the explosives'
Check (($hostLines -join ',') -eq ($guestLines -join ',')) 'The guest sees the same mine dialogue in the same order'
Check (Both-MineQuest '75_forest_explosives_take' InProgress) 'Both journals unlock the explosives meeting'

Probe 1 'body-to|25.20|-36.90|1.20' | Out-Null
Start-Sleep -Milliseconds 650
Check (Wait-MineStory 15 {
    if (Both-MineQuest '75_forest_explosives_take' Completed) { return $true }
    Probe 1 'stick|1|0|0.5' | Out-Null
    return $false
}) 'The guest walks into the explosives meeting and both journals advance'
Check (Wait-MineStory 125 {
    if ((Both-MineQuest '75_forest_explosives_drop' Completed) -and (MineControlsReleased)) { return $true }
    foreach ($peer in 0,1) { Probe $peer story-advance | Out-Null }
    return $false
}) 'The explosives scene ends with controls available to both players'
$rewards = @(foreach ($peer in 0,1) {
    Select-String -LiteralPath (Join-Path $paths[$peer] 'GK2Coop-Artifacts\Player-test.log') -Pattern '^DropItem: dynamite 1\s*$'
})
Check ($rewards.Count -eq 1) 'The explosives quest issues dynamite exactly once'
Check (Wait-MineStory 10 { (Probe 1 'count|dynamite') -match 'player=1 containers=' }) 'The guest picks up the single dynamite'

$cave = 'quarry_cave_blocked_work'
$caveId = [regex]::Match((Probe 1 "story-prop|$cave"), 'id=([a-f0-9-]+)').Groups[1].Value
Check ([bool]$caveId) 'The quarry is still blocked before using dynamite'
Probe 0 'body-to|-96.88|-79.08|0.47' | Out-Null
Probe 1 'body-to|0.94|-7.60|1.20' | Out-Null
Start-Sleep -Milliseconds 650
Probe 1 "work-progress|qualify|$caveId|$cave" | Out-Null
Check ((Probe 1 "work-progress|start|$caveId|$cave|use-stock") -match 'start=True') 'The guest starts the quarry work using the earned dynamite'
Check (Wait-MineStory 20 {
    if (Both-MineQuest '75_forest_explosives_mine' Completed) { return $true }
    Probe 1 "work-progress|swing|$caveId" | Out-Null
    return $false
}) 'Both journals credit the guest clearing the quarry'
Check (Wait-MineStory 15 {
    foreach ($peer in 0,1) {
        if ((Probe $peer "story-prop|$cave") -notmatch 'STORY-PROP missing' -or
            (Probe $peer 'story-point|gd_quarry_cave') -notmatch 'enabled=True' -or
            (Probe $peer 'story-point|gd_quarry_cave_broken') -notmatch 'enabled=False') { return $false }
    }
    return (MineControlsReleased)
}) 'Both worlds remove the rocks and switch to the working entrance without leaving anyone in a scene'
Check ((Probe 0 where) -match 'WHERE -96\.\d+ -79\.\d+') 'The off-screen host keeps their location while the guest clears the quarry'
