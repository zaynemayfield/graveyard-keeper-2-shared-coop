function Wait-Farm([int]$seconds,[scriptblock]$condition) {
    $deadline = (Get-Date).AddSeconds($seconds)
    do {
        if (& $condition) { return $true }
        Start-Sleep -Milliseconds 250
    } while ((Get-Date) -lt $deadline)
    return $false
}
function Garden([int]$peer,[string]$id) { (Probe $peer "garden|state|$id").Split([char]10)[1] }
function Plot([string]$definition) {
    $bedId = [regex]::Match((Probe 0 "repair-fixture|$definition"),'REPAIR ([0-9a-f-]+)').Groups[1].Value
    Check ($bedId -and (Wait-Farm 10 { (Garden 1 $bedId) -match "type=$definition " })) "Both players receive $definition" | Out-Host
    $bedId
}
function Near-Plot([string]$bedId) {
    foreach ($peer in 0,1) { Probe $peer "reliability-near|$bedId" | Out-Null }
    Start-Sleep -Seconds 2
}
function Bag-Count([int]$peer,[string]$itemId) {
    [int][regex]::Match((Probe $peer "count|$itemId"),'player=(\d+)').Groups[1].Value
}
function Total-Harvest([string]$itemId) {
    $ground = [int][regex]::Match((Probe 0 "drop-count|$itemId"),'=(\d+)').Groups[1].Value
    $containers = [int][regex]::Match((Probe 0 "count|$itemId"),'containers=(\d+)').Groups[1].Value
    (Bag-Count 0 $itemId) + (Bag-Count 1 $itemId) + $ground + $containers
}
function Switch-To-Growth([int]$peer,[string]$bedId,[string]$crop) {
    for ($hit = 0; $hit -lt 14; $hit++) {
        if ((Garden 0 $bedId) -match 'phase=GardenGrowing') { break }
        Probe $peer "garden|swing|$bedId" | Out-Null
        Start-Sleep -Milliseconds 300
    }
    Check (Wait-Farm 12 { (Garden 0 $bedId) -match "type=$crop .*phase=GardenGrowing" -and (Garden 1 $bedId) -match "type=$crop .*phase=GardenGrowing" }) "Both players see $crop start growing after player $peer finishes planting"
}
foreach ($peer in 0,1) {
    Probe $peer close-windows | Out-Null
}
Probe 0 'party-talent-value|talent_green|10' | Out-Null
$bed=Plot garden_empty
foreach ($peer in 0,1) {
    Probe $peer "garden|slots|$bed|3" | Out-Null
    Probe $peer "work-progress|equip|$bed" | Out-Null
}
Near-Plot $bed
Check ((Probe 1 "garden|use|$bed|fertilizer:peat|supply") -match 'used=True.*supplied=1') 'Guest applies peat through the native bed interaction'
Check (Wait-Farm 8 { (Garden 0 $bed) -match 'perk_fertilize_peat@1' -and (Garden 0 $bed) -eq (Garden 1 $bed) }) 'Both players see peat in slot one'
Check ((Bag-Count 0 'fertilizer:peat') -eq 0 -and (Bag-Count 1 'fertilizer:peat') -eq 0) 'Guest fertilizer consumed once'
Check ((Probe 0 "garden|use|$bed|fertilizer:start_bonus_1|supply") -match 'used=True.*spent=1') 'Host adds a second fertilizer through the native bed interaction'
Check (Wait-Farm 8 { (Garden 1 $bed) -match 'perk_fertilize_start_bonus_1@2' }) 'The second fertilizer retains its own slot'
Check ((Probe 1 "garden|slot|$bed|fertilizer:add_cells_1|1") -match 'used=True.*supplied=1') 'Guest requests replacement of slot one'
Check (Wait-Farm 8 {
    $state = Garden 0 $bed
    $state -match 'perk_fertilize_add_cells_1@1.*perk_fertilize_start_bonus_1@2' -and $state -notmatch 'perk_fertilize_peat' -and $state -eq (Garden 1 $bed)
}) 'Replacing a slot removes the old fertilizer on both copies'
Check ((Probe 0 "garden|slot|$bed|fertilizer:farming_1|3") -match 'used=True.*spent=1') 'Host fills the third fertilizer slot'
Check (Wait-Farm 8 { (Garden 1 $bed) -match 'perk_fertilize_farming_1@3' }) 'The guest sees all three fertilizer slots'
Probe 1 "garden|use|$bed|fertilizer:farming_2|supply" | Out-Null
Probe 1 close-windows | Out-Null
Check ((Bag-Count 1 'fertilizer:farming_2') -eq 1 -and (Garden 0 $bed) -eq (Garden 1 $bed)) 'A full bed keeps all three fertilizers and does not spend the extra one'

Check ((Probe 1 "garden|use|$bed|beet_seed|supply") -match 'used=True.*supplied=4') 'Guest plants beet through the native bed interaction'
Check (Wait-Farm 10 { (Garden 0 $bed) -match 'garden_beet_planting phase=GardenPlanting' -and (Garden 0 $bed) -eq (Garden 1 $bed) }) 'Both players see the same planting recipe and fertilizer effects'
Probe 0 "garden|swing|$bed" | Out-Null
Check (Wait-Farm 8 { (Garden 1 $bed) -match 'phase=GardenPlanting ticks=[1-9]\d*/[1-9]' }) 'The guest sees the host planting work'
Switch-To-Growth 1 $bed garden_beet
$nativeReady = (Probe 0 "garden|advance|$bed|9999").Split([char]10)[1]
Check ($nativeReady -match 'type=garden_beet_ready .*bag=.*beetx[1-9]') 'The native crop produces beets, seed and leaves'
Check (Wait-Farm 8 { (Garden 0 $bed) -eq $nativeReady -and (Garden 1 $bed) -eq $nativeReady }) 'Both players keep the host yield without a second growth roll'
$beets = Total-Harvest 'beet'
Check ((Probe 1 "work-progress|stand|$bed") -match "selected=$bed control=True") 'The guest targets the ripe crop with the native work controller'
Probe 1 'hold-action|4' | Out-Null
Check (Wait-Farm 10 { (Garden 0 $bed) -match 'type=garden_empty' -and (Garden 1 $bed) -match 'type=garden_empty' }) 'The guest harvests beets with F and both plots are empty'
Check (Wait-Farm 6 { (Total-Harvest 'beet') -eq $beets -and ((Bag-Count 0 'beet') + (Bag-Count 1 'beet')) -gt 0 }) 'The harvest yields one native crop for the party'
Check ((Garden 0 $bed) -match 'perk_fertilize_farming_1@3' -and (Garden 0 $bed) -eq (Garden 1 $bed)) 'Native fertilizer slots persist on the empty bed after harvest'

$race=Plot garden_empty
Near-Plot $race
$at = [DateTime]::UtcNow.AddSeconds(3).Ticks
Probe 0 "at|$at|garden|use|$race|wheat_seed|supply" | Out-Null
Probe 1 "at|$at|garden|use|$race|carrot_seed|supply" | Out-Null
Start-Sleep -Seconds 4
Check (Wait-Farm 8 { (Garden 0 $race) -match 'craft=garden_(wheat|carrot)_planting' -and (Garden 0 $race) -eq (Garden 1 $race) }) 'Two seed attempts settle on one crop on both screens'
$raceState = Garden 0 $race
$wheat = Bag-Count 0 'wheat_seed'
$carrot = Bag-Count 1 'carrot_seed'
Check (($raceState -match 'garden_wheat_planting' -and $wheat -eq 0 -and $carrot -eq 4) -or
       ($raceState -match 'garden_carrot_planting' -and $wheat -eq 4 -and $carrot -eq 0)) 'Only the winning seed stack is spent'


$fertRace=Plot garden_empty
Near-Plot $fertRace
$at = [DateTime]::UtcNow.AddSeconds(3).Ticks
Probe 0 "at|$at|garden|slot|$fertRace|fertilizer:add_cells_2|1|empty" | Out-Null
Probe 1 "at|$at|garden|slot|$fertRace|fertilizer:start_bonus_2|1|empty" | Out-Null
Start-Sleep -Seconds 4
Check (Wait-Farm 8 { (Garden 0 $fertRace) -match 'perk_fertilize_(add_cells_2|start_bonus_2)@1' -and
    (Garden 0 $fertRace) -eq (Garden 1 $fertRace) }) 'Two fertilizer choices for one slot resolve to the same perk'
Check (((Bag-Count 0 'fertilizer:add_cells_2') + (Bag-Count 1 'fertilizer:start_bonus_2')) -eq 1) 'Only the winning fertilizer is consumed'
Check ((Probe 0 "garden|slot|$fertRace|fertilizer:farming_3|1|empty") -match 'used=False.*spent=0') 'A host choice made before the slot changed keeps its fertilizer'

Near-Plot $bed
Check ((Probe 0 "garden|use|$bed|flax_seed|supply") -match 'used=True.*spent=[1-9]') 'The host can replant the harvested bed with flax'
Check (Wait-Farm 8 { (Garden 1 $bed) -match 'garden_linum_planting' }) 'The guest sees the new crop on the exact same bed'

$vine=Plot vineyard_empty
Near-Plot $vine
Check ((Probe 0 "garden|use|$vine|wheat_seed|supply") -match 'invalid') 'The vineyard refuses a regular garden seed'
Check ((Probe 0 "garden|use|$vine|hop_seed|supply") -match 'used=True.*spent=[1-9]') 'The vineyard accepts hop seed'
Check (Wait-Farm 8 { (Garden 1 $vine) -match 'garden_hop_planting' }) 'The guest sees the vineyard planting'
for ($hit = 0; $hit -lt 12; $hit++) {
    if ((Garden 0 $vine) -match 'phase=GardenGrowing') { break }
    Probe 0 "garden|swing|$vine" | Out-Null
    Start-Sleep -Milliseconds 300
}
Check (Wait-Farm 10 { (Garden 0 $vine) -match 'garden_hop_growing' -and (Garden 1 $vine) -match 'garden_hop_growing' }) 'Both players see hops growing in the vineyard'

$beforeReconnect = Garden 0 $race
Probe 1 go-to-menu | Out-Null
Start-Sleep -Seconds 3
Probe 1 'menu-bootstrap|127.0.0.1|8897|Reliability1' | Out-Null
Check (Wait-Farm 150 { (Probe 1 menu-status) -match 'gameState=InGame' -and (Probe 1 party-state) -match 'welcomed=True' }) 'The guest reconnects with active farm plots'
Check (Wait-Farm 12 { (Garden 1 $race) -eq $beforeReconnect -and (Garden 1 $bed) -eq (Garden 0 $bed) }) 'Reconnect preserves the crops, planting progress, and retained fertilizer slots'
