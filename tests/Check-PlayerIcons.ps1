# Run after a guest has joined a private rendered copy.
foreach ($end in 'stop', 'finish') {
    Check ((Probe Client "animation-fixture|sermon-replay-cleanup|$end") -match 'before=True after=False restored=True') "The sermon replay clears its visible faith icon on $end"
    Probe Client 'close-windows' | Out-Null
}

function Icon-Station([string]$Definition) {
    $id = [regex]::Match((Probe Host "repair-fixture|$Definition"), 'REPAIR ([0-9a-f-]+)').Groups[1].Value
    Check ($id -and (Wait-Test 10 { (Probe Client "work-progress|state|$id") -match "type=$Definition\b" })) "Both copies see $Definition" | Out-Host
    $id
}

$station = Icon-Station 'woodworking_workbench_1'
foreach ($peer in 'Host', 'Client') {
    Probe $peer "reliability-near|$station" | Out-Null
    Check ((Probe $peer 'animation-fixture|select-garden-item|wheat_seed') -match 'SELECTED wheat_seed') "$peer selects wheat seeds"
    Check ((Probe $peer 'animation-fixture|player-icons') -match 'selected=wheat_seed bubble=True') "$peer sees the selected seed icon"
    Check ((Probe $peer "animation-fixture|icon-station|open|$station") -match 'accepted=True') "$peer opens the woodworking bench"
    Check (Wait-Test 6 { (Probe $peer 'animation-fixture|player-icons') -match 'selected=none bubble=False' }) "$peer clears the seed icon when opening the bench"
    Probe $peer 'close-windows' | Out-Null
}

$horse = Icon-Station 'sawhorse'
foreach ($peer in 'Host', 'Client') {
    Probe $peer "reliability-near|$horse" | Out-Null
    Probe $peer "work-progress|recipe|$horse|flitch|learn" | Out-Null
    Probe $peer "work-progress|qualify|$horse|flitch" | Out-Null
    Probe $peer "work-progress|equip|$horse" | Out-Null
}
Check ((Probe Host "work-progress|start|$horse|flitch") -match 'start=True') 'The host starts a woodworking job'
Check (Wait-Test 10 { (Probe Client "work-progress|state|$horse") -match 'recipe=flitch ticks=0/' }) 'The guest sees the job before working'
Probe Host 'nudge|-4|0' | Out-Null
Probe Client 'animation-fixture|select-garden-item|wheat_seed' | Out-Null
Check ((Probe Client "work-progress|stand|$horse") -match "selected=$horse control=True") 'The guest targets the sawbench from its native work spot'
Check ((Probe Client "animation-fixture|icon-station|work|$horse") -match 'accepted=True') 'The guest starts working with the seed selected'
Check (Wait-Test 6 { (Probe Client 'animation-fixture|player-icons') -match 'selected=none bubble=False' }) 'Work clears the seed icon without opening the workshop'

Probe Host 'party-talent-value|talent_green|10' | Out-Null
$bed = Icon-Station 'garden_empty'
foreach ($peer in 'Host', 'Client') {
    Probe $peer "reliability-near|$bed" | Out-Null
    Probe $peer "garden|prepare|$bed|beet_seed" | Out-Null
    Probe $peer "garden|position|$bed" | Out-Null
}
Probe Client 'inventory-rules|bag-remove|beet_seed|9999' | Out-Null
Probe Client 'animation-fixture|select-garden-item|beet_seed' | Out-Null
Check ((Probe Client 'count|beet_seed') -match 'player=4\b') 'The guest has enough seeds for one plot'
Check ((Probe Client "animation-fixture|icon-station|open|$bed") -match 'accepted=True') 'The guest starts planting through the native plot interaction'
Check (Wait-Test 10 { (Probe Host "garden|state|$bed") -match 'phase=GardenPlanting' -and (Probe Client 'count|beet_seed') -match 'player=0\b' }) 'The host starts the plot and the guest spends the last seeds'
Check (Wait-Test 6 { (Probe Client 'animation-fixture|player-icons') -match 'selected=none bubble=False' }) 'The guest seed icon clears when the last seeds are spent'
