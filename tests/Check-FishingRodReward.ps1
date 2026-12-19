function Wait-Rod([int]$seconds, [scriptblock]$condition) {
    $deadline = (Get-Date).AddSeconds($seconds)
    do {
        if (& $condition) { return $true }
        Start-Sleep -Milliseconds 250
    } while ((Get-Date) -lt $deadline)
    return $false
}

function Join-RodWorld([bool]$newPlayer) {
    Probe 1 go-to-menu | Out-Null
    Check (Wait-Rod 30 { (Probe 1 menu-status) -match 'gameState=MainMenu' }) 'The guest returns to the main menu'
    if ($newPlayer) { Probe 1 'profile-test-new-key' | Out-Null }
    Probe 1 "menu-bootstrap|127.0.0.1|$joinPort|Reliability1" | Out-Null
    Check (Wait-Rod 140 {
        (Probe 1 menu-status) -match 'gameState=InGame' -and (Probe 1 tx-state) -match 'settled=True'
    }) 'The guest joins the quest world and loads their player profile'
}

foreach ($peer in 0,1) { Probe $peer close-windows | Out-Null }
Probe 0 'quest-start|163_village_fish_rod' | Out-Null
Probe 0 'quest-start|9_village_brothers_pottery' | Out-Null
Check (Wait-Rod 10 {
    (Probe 1 'story-quests|^9_village_brothers_pottery$') -match '=InProgress'
}) 'The guest receives the active pottery quest'
foreach ($peer in 0,1) {
    Check ((Probe $peer 'fishing-rod-reward') -match 'count=0 claim=0') "Player $peer receives no rod before the turn-in"
}
Check ((Probe 0 'fishing-rod-reward|full') -match 'count=0 claim=0 space=0') 'The host backpack has no free slot'

Probe 1 'give|ceramic_1|6' | Out-Null
Probe 1 'quest-turn-in|open|9_village_brothers_pottery' | Out-Null
Check (Wait-Rod 8 {
    (Probe 1 'answer-details') -match 'accepts=True.*cost=ceramic_1=6'
}) 'The guest can hand in six ceramics'
Check ((Probe 1 'answer-click|0') -match 'ANSWER-CLICK 9_village_brothers_pottery_1') 'The guest selects the native pottery answer'
Check (Wait-Rod 12 {
    (Probe 0 'story-quests|^163_village_fish_rod$') -match '=Completed' -and
    (Probe 1 'story-quests|^163_village_fish_rod$') -match '=Completed'
}) 'The fishing rod quest is completed on both players'
Check ((Probe 1 'count|ceramic_1') -match 'player=0\b') 'The guest pays six ceramics'
Check (Wait-Rod 10 {
    (Probe 1 'fishing-rod-reward') -match 'count=1 claim=1'
}) 'The guest receives exactly one personal rod'
Check ((Probe 0 'fishing-rod-reward') -match 'count=0 claim=0 space=0') 'The full backpack leaves the host reward ready to claim'
Check ((Probe 0 'drop-count|basic_rod') -match 'basic_rod=0\b' -and
    (Probe 1 'drop-count|basic_rod') -match 'basic_rod=0\b') 'The turn-in produces no extra ground rod'
Probe 0 'fishing-rod-reward|room' | Out-Null
Check (Wait-Rod 12 {
    (Probe 0 'fishing-rod-reward') -match 'count=1 claim=1'
}) 'The host receives one rod when a backpack slot opens'

Probe 1 'inventory-rules|bag-remove|basic_rod|1' | Out-Null
Probe 1 'profile-upload-now' | Out-Null
Start-Sleep -Seconds 2
Join-RodWorld $false
Check ((Probe 1 'fishing-rod-reward') -match 'count=0 claim=1') 'Rejoining with the same profile preserves the claim and cannot issue a replacement'
Join-RodWorld $true
Check (Wait-Rod 12 {
    (Probe 1 'fishing-rod-reward') -match 'count=1 claim=1'
}) 'A new player who joins after the turn-in receives their own rod'
Check ((Probe 0 'fishing-rod-reward') -match 'count=1 claim=1') 'The host still has exactly one rod'
