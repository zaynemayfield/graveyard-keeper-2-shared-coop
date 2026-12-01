for ($peer = 0; $peer -lt $PlayerCount; $peer++) { Probe $peer close-windows | Out-Null }
function WorldObject([int]$peer, [string]$id) {
    $match = [regex]::Match((Probe $peer "objects|$id"), "(?m)^OBJ ([0-9a-f-]+) $id\s*$")
    if (!$match.Success) { throw "Missing world object $id" }
    $match.Groups[1].Value
}

$builder = WorldObject 1 'builder_home'
Probe 1 "reliability-near|$builder" | Out-Null
Start-Sleep -Seconds 5
$millstone = 'millstone_s'
Probe 0 "station-upgrade-setup|$millstone|locked" | Out-Null
Check ((Probe 0 "station-upgrade-state|$millstone|millstone") -match 'locked=True objects=\s*$') 'The host has a locked purchase with no millstone in the save'
Probe 0 station-recover | Out-Null
Check ((Probe 0 "station-upgrade-state|$millstone|millstone") -match 'locked=False objects=\s*$') 'Recovering a lost upgrade makes it purchasable again'
Probe 1 "station-upgrade-click|$millstone|$builder" | Out-Null
Start-Sleep -Seconds 4
Check ((Probe 0 "station-upgrade-state|$millstone|millstone") -match 'locked=False objects=\s*$') 'A guest without the materials cannot buy the upgrade'
Probe 1 close-windows | Out-Null
Probe 1 "station-upgrade-setup|$millstone" | Out-Null
Check ((Probe 1 'count|flitch') -match 'player=[1-9]') 'The guest has the native millstone ingredients'
Probe 1 "station-upgrade-click|$millstone|$builder" | Out-Null
Start-Sleep -Seconds 5
$result = Probe 0 "station-upgrade-state|$millstone|millstone"
$millId = [regex]::Match($result, 'locked=True objects=([0-9a-f-]+)@RuinedTemple').Groups[1].Value
Check ($millId -and (Probe 1 "station-upgrade-state|$millstone|millstone") -match "locked=True objects=$millId@RuinedTemple") 'A guest purchase creates one millstone with a shared identity in the proper scene'
Check ((Probe 1 'count|flitch') -match 'player=0') 'The purchase consumes the guest materials'
Probe 0 station-recover | Out-Null
Check ((Probe 0 "station-upgrade-state|$millstone|millstone") -match "locked=True objects=$millId") 'Recovery leaves a completed upgrade locked'
Probe 1 close-windows | Out-Null
Probe 1 "station-upgrade-setup|$millstone" | Out-Null
Probe 1 "station-upgrade-click|$millstone|$builder" | Out-Null
Start-Sleep -Seconds 4
Check ((Probe 0 "station-upgrade-state|$millstone|millstone") -match "objects=$millId@RuinedTemple\s*$" -and
    (Probe 1 'count|flitch') -match 'player=[1-9]') 'Trying to buy a completed station upgrade again leaves the original result and does not charge'
Probe 1 close-windows | Out-Null

$oven = [regex]::Match((Probe 0 'repair-fixture|kitchen_oven'), 'REPAIR ([0-9a-f-]+)').Groups[1].Value
Probe 0 'station-upgrade-setup|kitchen_oven_up_s|locked' | Out-Null
Probe 0 station-recover | Out-Null
Probe 1 'station-upgrade-setup|kitchen_oven_up_s' | Out-Null
Start-Sleep -Seconds 2
Probe 1 "station-upgrade-click|kitchen_oven_up_s|$builder" | Out-Null
Start-Sleep -Seconds 4
foreach ($peer in 0,1) {
    Check ((Probe $peer 'station-upgrade-state|kitchen_oven_up_s|kitchen_oven_t2') -match "locked=True objects=$oven@RuinedTemple") "Peer $peer sees the purchased oven upgrade at the original object ID"
}

$sawmill = WorldObject 1 'sawmill_broken'
$sawmillBuilder = WorldObject 1 'builder_sawmill'
Probe 1 "reliability-near|$sawmillBuilder" | Out-Null
Probe 0 'station-upgrade-setup|upgrade_sawmill_s|locked' | Out-Null
Probe 0 station-recover | Out-Null
Probe 1 'station-upgrade-setup|upgrade_sawmill_s' | Out-Null
Start-Sleep -Seconds 5
Probe 1 "station-upgrade-click|upgrade_sawmill_s|$sawmillBuilder" | Out-Null
Start-Sleep -Seconds 4
Check ((Probe 0 'station-upgrade-state|upgrade_sawmill_s|sawmill_repaired') -match "locked=True objects=$sawmill@RuinedTemple") 'The host applies the guest sawmill upgrade at its original location'

$conveyorBuilder = WorldObject 1 'builder_conveyor_storage'
Probe 1 "reliability-near|$conveyorBuilder" | Out-Null
Start-Sleep -Seconds 5
$storage = [regex]::Match((Probe 1 'repair-fixture|conveyor_storage_t1'), 'REPAIR ([0-9a-f-]+)').Groups[1].Value
Check ($storage -ne '') 'The game provides a conveyor storage upgrade target'
Probe 0 'station-upgrade-setup|conveyor_storage_upgrade_u|unlock' | Out-Null
Probe 1 'station-upgrade-setup|conveyor_storage_upgrade_u' | Out-Null
Start-Sleep -Seconds 3
Check ((Probe 1 "station-targeted-upgrade|$conveyorBuilder|$storage") -match 'pointer accepted=True') 'The guests native targeted upgrade pointer submits the purchase'
Start-Sleep -Seconds 4
Check ((Probe 0 'station-upgrade-state|conveyor_storage_upgrade_u|conveyor_storage_t2') -match "objects=$storage@RuinedTemple") 'The host applies the targeted conveyor storage upgrade in place'

$mineRecipe = 'porter_station_mine_s'
$mineBuilder = WorldObject 1 'builder_mine'
Probe 1 "reliability-near|$mineBuilder" | Out-Null
Start-Sleep -Seconds 3
Check ((Probe 0 "station-blueprint|$mineRecipe") -match 'unlocked=False') 'The host starts without the mine porter blueprint'
Probe 1 "station-blueprint|$mineRecipe|20" | Out-Null
try {
    Probe 1 "station-upgrade-setup|$mineRecipe" | Out-Null
    Check ((Probe 0 "station-blueprint|$mineRecipe") -match 'unlocked=False') 'The guest has the unlock while periodic sharing is held'
    Check ((Probe 1 'prison-interact|builder_mine') -match 'handled=True') 'The guest opens the original mine build menu'
    Check ((Probe 1 "story-build-menu|$mineRecipe") -match 'submitted') 'The guest submits one mine porter purchase before periodic sharing'
    Start-Sleep -Seconds 4
    $mine = [regex]::Match((Probe 0 "station-upgrade-state|$mineRecipe|porter_station_mine"),
        'locked=True objects=([0-9a-f-]+)@RuinedTemple\s*$').Groups[1].Value
    Check ($mine -and (Probe 1 "station-upgrade-state|$mineRecipe|porter_station_mine") -match "locked=True objects=$mine@RuinedTemple\s*$") 'The first guest purchase succeeds and both copies have the same single mine porter'
} finally { Probe 1 "station-blueprint|$mineRecipe|0" | Out-Null }

$barracksBuilder = WorldObject 1 'builder_military_base'
$barracksModule = 'town_guard_barracks_module_2_s'
$barracksPoint = 'gd_building_zone_barraks_2'
$nextBarracksModule = 'town_guard_barracks_module_3_s'
foreach ($peer in 0,1) {
    Check ((Probe $peer "story-point|$barracksPoint") -match 'enabled=False') "Peer $peer starts with the original barracks area"
}
Probe 1 "reliability-near|$barracksBuilder" | Out-Null
Probe 0 "station-upgrade-setup|$barracksModule" | Out-Null
Probe 1 "station-upgrade-setup|$barracksModule" | Out-Null
Start-Sleep -Seconds 5
Check ((Probe 1 'count|flag_reward') -match 'player=1 ') 'The guest has one flag for the expansion'
Probe 1 "station-upgrade-click|$barracksModule|$barracksBuilder" | Out-Null
Start-Sleep -Seconds 4
foreach ($peer in 0,1) {
    Check ((Probe $peer "story-point|$barracksPoint") -match 'enabled=True' -and
           (Probe $peer "station-upgrade-state|$barracksModule|town_guard_barracks_module_2") -match 'locked=True' -and
           (Probe $peer "station-blueprint|$nextBarracksModule") -match 'unlocked=True') "Peer $peer sees the same expanded barracks and next blueprint"
}
Check ((Probe 1 'count|flag_reward') -match 'player=0 ') 'The guest pays for the expansion once'
Probe 1 "station-upgrade-setup|$barracksModule" | Out-Null
Probe 1 "station-upgrade-click|$barracksModule|$barracksBuilder" | Out-Null
Start-Sleep -Seconds 4
Check ((Probe 1 'count|flag_reward') -match 'player=1 ') 'A stale purchase leaves the second flag in the guest bag'
Probe 1 close-windows | Out-Null

$graveyardBuilder = WorldObject 1 'builder_graveyard'
$graveyardRecipe = 'unlock_graveyard_zone_1_s'
$inspiration = 'inspiration-state|cemetery_expander'
$initialProgress = [int][regex]::Match((Probe 0 $inspiration), ' progress=(\d+)').Groups[1].Value
Probe 1 "reliability-near|$graveyardBuilder" | Out-Null
Probe 0 "station-upgrade-setup|$graveyardRecipe" | Out-Null
Probe 1 "station-upgrade-setup|$graveyardRecipe" | Out-Null
Start-Sleep -Seconds 5
$stoneBefore = [int][regex]::Match((Probe 1 'count|stone_plate_1'), 'player=(\d+)').Groups[1].Value
Check ($stoneBefore -ge 12) 'The guest can pay the original graveyard expansion price'
Probe 1 "station-upgrade-click|$graveyardRecipe|$graveyardBuilder" | Out-Null
Start-Sleep -Seconds 4
$expandedProgress = $initialProgress + 1
foreach ($peer in 0,1) {
    Check ((Probe $peer 'story-point|gd_building_zone_graveyard_2') -match 'enabled=True' -and
           (Probe $peer 'story-point|gd_cemetry_road_1') -match 'enabled=True' -and
           (Probe $peer 'story-point|gd_graveyard_weed_2') -match 'enabled=False') "Peer $peer sees the new graveyard area, road, and cleared weed point"
    Check ((Probe $peer $inspiration) -match " progress=$expandedProgress ") "Peer $peer receives one inspiration advance for the purchase"
}
$stoneAfter = [int][regex]::Match((Probe 1 'count|stone_plate_1'), 'player=(\d+)').Groups[1].Value
Check ($stoneBefore - $stoneAfter -eq 12) 'The guest pays the graveyard expansion price once'

$catalog = Probe 1 study-catalog
$study = [regex]::Match($catalog, '(?m)^STUDY (\S+) once=True').Groups[1].Value
Check ($study -ne '') 'The installed game has a one-time study recipe with a native result window'
$table = WorldObject 1 'survey_wgo'
Probe 1 "reliability-near|$table" | Out-Null
Start-Sleep -Seconds 4
Probe 1 'prison-interact|survey_wgo' | Out-Null
Check ((Probe 1 "station-worker|$table") -match 'workerEmpty=False') 'Opening the study window assigns its local worker'
Probe 1 close-windows | Out-Null
Check ((Probe 1 "station-worker|$table") -match 'workerEmpty=True') 'Closing the study window without a study releases the table'
$finishedStudy = Probe 1 "station-study|$table|$study"
Check ($finishedStudy -match 'finish=Finished assignedWorker=False') "The guest completes the native study and leaves the table free ($($finishedStudy.Split("`n")[-1].Trim()))"
Start-Sleep -Seconds 3
Check ((Probe 1 "station-study-state|$study") -match 'completed=True result=True') 'The study result opens for the guest who studied'
Check ((Probe 0 "station-study-state|$study") -match 'completed=True result=False') 'The host records the study without opening the result window'
Probe 1 station-study-close | Out-Null

$bed = [regex]::Match((Probe 0 'repair-fixture|garden_empty'), 'REPAIR ([0-9a-f-]+)').Groups[1].Value
Check ((Probe 0 "station-worker|$bed|stale") -match 'workerEmpty=False') 'The bed fixture has a stale player assignment'
Probe 0 station-recover | Out-Null
Check ((Probe 0 "station-worker|$bed") -match 'workerEmpty=True') 'Recovery releases the stale worker from the bed'

$furnace = [regex]::Match((Probe 0 'repair-fixture|furnace_1'), 'REPAIR ([0-9a-f-]+)').Groups[1].Value
$guestId = [regex]::Match((Probe 1 party-state), 'host=False id=(\d+)').Groups[1].Value
foreach ($station in $bed,$furnace) {
    Check ((Probe 0 "station-remote-worker|$station|$guestId") -match 'assigned=True workerEmpty=True') "A remote action releases its worker assignment at $station"
}
for ($i = 0; $i -lt 12; $i++) { Probe 0 learn | Out-Null }
Start-Sleep -Seconds 4
$craft = Probe 1 "craft|$furnace|glass"
Write-Output $craft
Check ($craft -match 'startStatus=(NotEnoughMastery|NotEnoughTalent|DoesntHaveRequiredTool|DoesntHaveItemWithEnoughDurability)') 'The guest native craft check refuses the recipe for worker qualifications'
Start-Sleep -Seconds 3
Check (((Probe 0 stations) -split "`n" | Where-Object { $_ -match $furnace }) -match 'queue=0 cur=-') 'The refused guest queue action did not start or queue a craft on the host'
Check ((Probe 1 "start-craft|$furnace|glass") -match 'started=False') 'Explicit Start also refuses the unqualified guest'

Probe 0 'party-talent-value|talent_green|10' | Out-Null
Probe 1 "reliability-near|$bed" | Out-Null
Start-Sleep -Seconds 4
$planting = Probe 1 "plant|$bed|auto"
Check ($planting -match 'ok=True') 'The guest can use the garden bed after its stale worker is released'
Start-Sleep -Seconds 3
Check ((Probe 0 "station-worker|$bed") -match 'workerEmpty=True') 'Mirroring the guest planting does not leave the bed assigned to a player'

Probe 1 go-to-menu | Out-Null
Start-Sleep -Seconds 3
Probe 1 'menu-bootstrap|127.0.0.1|8897|Reliability1' | Out-Null
$limit = (Get-Date).AddSeconds(150)
do {
    Start-Sleep -Seconds 3
    $loading = Probe 1 menu-status
} while ($loading -notmatch 'gameState=InGame' -and (Get-Date) -lt $limit)
Check ($loading -match 'gameState=InGame') 'The guest reloads the host world after the purchases'
$limit = (Get-Date).AddSeconds(60)
do {
    Start-Sleep -Seconds 2
    $rejoined = Probe 1 party-state
} while ($rejoined -notmatch 'welcomed=True' -and (Get-Date) -lt $limit)
Check ($rejoined -match 'welcomed=True') 'The guest reconnects after finishing the study'
Check ((Probe 1 "station-upgrade-state|$millstone|millstone") -match "locked=True objects=$millId@RuinedTemple\s*$" -and
    (Probe 1 'station-upgrade-state|kitchen_oven_up_s|kitchen_oven_t2') -match "locked=True objects=$oven@RuinedTemple") 'Reconnect preserves the purchased upgrades and their identities'
Check ((Probe 1 "story-point|$barracksPoint") -match 'enabled=True' -and
       (Probe 1 "station-upgrade-state|$barracksModule|town_guard_barracks_module_2") -match 'locked=True' -and
       (Probe 1 "station-blueprint|$nextBarracksModule") -match 'unlocked=True') 'Reconnect preserves the expanded barracks and next blueprint'
Check ((Probe 1 'story-point|gd_building_zone_graveyard_2') -match 'enabled=True' -and
       (Probe 1 'story-point|gd_cemetry_road_1') -match 'enabled=True' -and
       (Probe 1 $inspiration) -match " progress=$expandedProgress ") 'Reconnect preserves both graveyard points without granting the inspiration again'
Check ((Probe 1 "station-study-state|$study") -match 'completed=True result=False') 'Reconnect preserves the completed study without replaying the result window'
