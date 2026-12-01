function Wait-Burial([scriptblock]$condition) {
    $deadline = (Get-Date).AddSeconds(25)
    do {
        if (& $condition) { return $true }
        Start-Sleep -Milliseconds 300
    } while ((Get-Date) -lt $deadline)
    return $false
}
function Find-Grave([int]$peer, [string]$stage) {
    [regex]::Match((Probe $peer grave-state), "SITE id=([0-9a-f-]+) type=$stage\b").Groups[1].Value
}
function Open-Autopsy([int]$peer, [string]$table) {
    Probe $peer "work-lock|interact|$table" | Out-Null
    Wait-Burial { (Probe $peer "corpse-fixture|table-state|$table") -match 'window=True' }
}
. "$PSScriptRoot\Check-Corpse.ps1"
$corpse = $identity
if ((Probe 1 corpse-state) -notmatch 'local=True') {
    Probe 0 'corpse-fixture|drop' | Out-Null
    Check (Wait-Burial { (Probe 1 corpse-state) -match "ground=1.*ids=$corpse" }) 'The contest winner can hand off the same body'
    Probe 1 'corpse-fixture|pickup' | Out-Null
}
Check (Wait-Burial { (Probe 1 corpse-state) -match "ground=0 local=True.*carried=$corpse" }) 'The guest carries the delivered body toward the morgue'
$table = [regex]::Match((Probe 0 'reliability-objects|autopsy_table_1'), 'OBJ ([0-9a-f-]+) autopsy_table_1\b').Groups[1].Value
Check ([bool]$table) 'The tutorial autopsy table exists'
foreach ($peer in 0,1) { Probe $peer "reliability-near|$table" | Out-Null }
Start-Sleep -Seconds 4
Probe 0 autopsy-recovery-ready | Out-Null
Probe 1 "work-lock|interact|$table" | Out-Null
Check (Wait-Burial {
    (Probe 0 "corpse-fixture|table-state|$table") -match "ids=$corpse " -and
    (Probe 1 "corpse-fixture|table-state|$table") -match "ids=$corpse "
}) 'The guest places the original body on the table and both screens agree'
Check (Wait-Burial { (Probe 0 autopsy-recovery-state) -match 'quest=Completed bodies=1' -and (Probe 1 autopsy-recovery-state) -match 'quest=Completed bodies=1' }) 'Guest placement shares the native tutorial objective'
foreach ($peer in 0,1) { Probe $peer 'party-clear-intro|Event_05_Intro-Graveyard' | Out-Null; Probe $peer close-windows | Out-Null }
Check (Open-Autopsy 0 $table) 'The host can open the autopsy table'
Check (Open-Autopsy 1 $table) 'The guest can open the same autopsy table while the host has it open'
Check ((Probe 0 "corpse-fixture|table-state|$table") -match 'window=True') 'Opening the guest window leaves the host window open'
foreach ($peer in 0,1) { Probe $peer close-windows | Out-Null }
foreach ($peer in 0,1) { Probe $peer 'party-clear-intro|Event_05_Intro-Graveyard' | Out-Null; Probe $peer close-windows | Out-Null }
foreach ($entry in @(@(0,1,'fat'), @(1,0,'blood'))) {
    $actor, $worker, $organ = $entry
    Check (Open-Autopsy $actor $table) "Peer $actor opens the shared autopsy table"
    Probe $actor "corpse-fixture|extract-pocket|$table|$organ" | Out-Null
    Check (Wait-Burial {
        (Probe 0 "work-progress|state|$table") -match 'recipe=pocket_extract_item' -and
        (Probe 1 "work-progress|state|$table") -match 'recipe=pocket_extract_item'
    }) "Peer $actor starts native $organ extraction on both screens"
    Probe $worker "work-progress|stand|$table" | Out-Null
    for ($hit = 0; $hit -lt 10; $hit++) {
        Probe $worker "work-progress|swing|$table" | Out-Null
        if ((Probe 0 "work-progress|state|$table") -match 'recipe=none') { break }
    }
    Check (Wait-Burial {
        (Probe 0 "corpse-fixture|table-state|$table") -notmatch "pockets=.*\b$organ\b" -and
        (Probe 1 "corpse-fixture|table-state|$table") -notmatch "pockets=.*\b$organ\b"
    }) "Both tables agree that $organ was removed"
    Check (Wait-Burial { (Probe $worker "count|$organ") -match 'player=1\b' }) "Peer $worker finishes and collects the extracted $organ into their bag"
}
Check (Open-Autopsy 0 $table) 'The host opens the table used by the guest'
Probe 0 "corpse-fixture|take-from-table|$table" | Out-Null
Check (Wait-Burial {
    (Probe 0 corpse-state) -match "ground=0 local=True.*carried=$corpse" -and
    (Probe 1 corpse-state) -match 'ground=0 local=False remote=1' -and
    (Probe 1 "corpse-fixture|table-state|$table") -match 'ids= window=False'
}) 'The host takes the same body from the table and the guest sees it carried'
foreach ($peer in 0,1) { Probe $peer 'party-clear-intro|Event_05_Intro-Graveyard' | Out-Null; Probe $peer close-windows | Out-Null }
$entrance = [regex]::Match((Probe 0 'reliability-objects|builder_graveyard'), 'OBJ ([0-9a-f-]+) builder_graveyard\b').Groups[1].Value
if (!$entrance) { throw 'No graveyard blueprint station' }
foreach ($peer in 0,1) { Probe $peer "reliability-near|$entrance" | Out-Null }
Start-Sleep -Seconds 4
Probe 0 'corpse-fixture|drop' | Out-Null
Check (Wait-Burial { (Probe 1 corpse-state) -match "ground=1.*ids=$corpse" }) 'The host can hand the corpse back outside the graveyard'
Probe 1 'corpse-fixture|pickup' | Out-Null
Check (Wait-Burial { (Probe 1 corpse-state) -match "ground=0 local=True.*carried=$corpse" }) 'The guest has the same body for burial'
$place = [regex]::Match((Probe 0 'grave-fixture|place'), 'placed=([0-9a-f-]+)').Groups[1].Value
Check ($place -and (Wait-Burial { (Find-Grave 1 grave_empty_place) -eq $place })) 'Both players see the tutorial grave blueprint'
Probe 0 "grave-fixture|dig|$place" | Out-Null
Check (Wait-Burial { (Find-Grave 0 grave_empty) -and (Find-Grave 1 grave_empty) -eq (Find-Grave 0 grave_empty) }) 'Both players see the same dug hole'
$empty = Find-Grave 0 grave_empty
foreach ($peer in 0,1) { Probe $peer "reliability-near|$empty" | Out-Null }
Start-Sleep -Seconds 3
Probe 0 'quest-start|5_intro_graveyard_bury_body' | Out-Null
Probe 1 "work-lock|interact|$empty" | Out-Null
Check (Wait-Burial { (Probe 0 grave-state) -match "id=$empty type=grave_body body=1.*corpse=$corpse" }) 'Native guest insertion advances the host grave and keeps the original body'
Check (Wait-Burial { (Probe 1 grave-state) -match "id=$empty type=grave_body body=1.*corpse=$corpse" }) 'The guest sees the same occupied grave'
Probe 1 "reliability-near|$empty" | Out-Null
Probe 1 "work-progress|equip|$empty" | Out-Null
Probe 1 'rest-energy|1' | Out-Null
for ($hit = 0; $hit -lt 10; $hit++) {
    if (Find-Grave 0 grave_ground) { break }
    Probe 1 "work-progress|harvest|$empty" | Out-Null
    Start-Sleep -Milliseconds 450
}
Check (Wait-Burial {
    (Probe 0 grave-state) -match "type=grave_ground body=1.*corpse=$corpse" -and
    (Probe 1 grave-state) -match "type=grave_ground body=1.*corpse=$corpse"
}) 'A guest can cover the grave with the original body on both screens'
$covered = Find-Grave 0 grave_ground
Start-Sleep -Seconds 2
Check ((Find-Grave 1 grave_ground) -eq $covered -and (Probe 1 grave-state) -match "corpse=$corpse") 'The covered grave survives delayed death callbacks on the guest'
foreach ($peer in 0,1) {
    Probe $peer 'party-clear-intro|Event_05_Intro-Graveyard' | Out-Null
    Probe $peer close-windows | Out-Null
    Probe $peer "reliability-near|$covered" | Out-Null
    Probe $peer "work-progress|equip|$covered" | Out-Null
}
Start-Sleep -Seconds 3
$recipe = 'set_grave_top_wd_0'
Check ((Probe 1 "work-progress|start|$covered|$recipe") -match 'start=True') 'The guest starts a native wooden grave marker'
Check (Wait-Burial { (Probe 0 "work-progress|state|$covered") -match "recipe=$recipe ticks=0/[1-9]" }) 'The host sees the guest marker work in progress'
for ($hit = 0; $hit -lt 10; $hit++) {
    Probe 0 "work-progress|swing|$covered" | Out-Null
    if ((Probe 0 grave-state) -match 'parts=.*grave_top_wd_0') { break }
    Start-Sleep -Milliseconds 500
}
Check (Wait-Burial {
    $hostGrave = ((Probe 0 grave-state).Split([char]10) | Select-Object -Skip 1) -join [char]10
    $guestGrave = ((Probe 1 grave-state).Split([char]10) | Select-Object -Skip 1) -join [char]10
    $hostGrave -match "corpse=$corpse parts=.*grave_top_wd_0" -and $hostGrave -eq $guestGrave
}) 'Both screens have the same body, covered grave, marker and graveyard rating'
