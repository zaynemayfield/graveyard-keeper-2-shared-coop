function Until([int]$seconds, [scriptblock]$condition) {
    $deadline = (Get-Date).AddSeconds($seconds)
    do {
        if (& $condition) { return $true }
        Start-Sleep -Milliseconds 200
    } while ((Get-Date) -lt $deadline)
    return $false
}
function SiteId([string]$stage) {
    return [regex]::Match((Probe 0 grave-state), "SITE id=([0-9a-f-]+) type=$stage\b").Groups[1].Value
}
function ReadProgress([int]$peer, [string]$id) {
    return Probe $peer "work-progress|state|$id"
}

for ($peer = 0; $peer -lt $PlayerCount; $peer++) { Probe $peer close-windows | Out-Null }
$place = [regex]::Match((Probe 0 'grave-fixture|place'), 'placed=([0-9a-f-]+)').Groups[1].Value
Probe 0 "grave-fixture|dig|$place" | Out-Null
Check (Until 10 { SiteId grave_empty }) 'The host has a dug grave'
Probe 0 "grave-fixture|insert|$(SiteId grave_empty)" | Out-Null
Probe 0 "grave-fixture|cover|$(SiteId grave_body)" | Out-Null
Check (Until 10 { (Probe 1 grave-state) -match 'type=grave_ground body=1' }) 'The same covered grave is ready on the guest'
$grave = SiteId grave_ground
for ($peer = 0; $peer -lt $PlayerCount; $peer++) {
    Probe $peer "reliability-near|$grave" | Out-Null
    Probe $peer "work-progress|equip|$grave" | Out-Null
}
Start-Sleep -Seconds 4
$recipe = 'set_grave_top_wd_0'
Check ((Probe 0 "work-progress|start|$grave|$recipe") -match 'start=True') 'The host starts the native gravestone job'
Check (Until 12 { (ReadProgress 1 $grave) -match "recipe=$recipe ticks=0/[1-9].*UICraftHintWidgetData" }) 'The guest gets the native recipe icon and empty bars before any hit'
Probe 0 "work-progress|swing|$grave" | Out-Null
Check (Until 12 { (ReadProgress 1 $grave) -match "recipe=$recipe ticks=[1-9]\d*/[1-9].*UICraftHintWidgetData" }) 'Host work fills the native progress bars for the guest'
if (!$Headless) { Probe 1 "screenshot|$(Join-Path $evidence 'guest-gravestone-progress.png')" | Out-Null }
for ($hit = 0; $hit -lt 10; $hit++) {
    Probe 1 "work-progress|swing|$grave" | Out-Null
    if ((ReadProgress 0 $grave) -match 'recipe=none') { break }
    Start-Sleep -Milliseconds 300
}
Check (Until 12 { (ReadProgress 0 $grave) -match 'type=grave_ground recipe=none' -and (ReadProgress 1 $grave) -match 'type=grave_ground recipe=none' }) 'The guest finishes the existing job and both progress widgets clear'
Check ((Probe 0 grave-state) -eq (Probe 1 grave-state)) 'The finished decoration and score match on both PCs'

$tree = [regex]::Match((Probe 0 'repair-fixture|tree_linden_clr1_xs_v4_onetime'), 'REPAIR ([0-9a-f-]+)').Groups[1].Value
Check (Until 10 { (ReadProgress 1 $tree) -match 'hp=[1-9]\d*/[1-9]' }) 'The harvesting fixture is present on the guest'
for ($peer = 0; $peer -lt $PlayerCount; $peer++) { Probe $peer "reliability-near|$tree" | Out-Null }
Start-Sleep -Seconds 3
Probe 0 "work-progress|harvest|$tree" | Out-Null
Check (Until 12 { (ReadProgress 1 $tree) -match 'hp=([1-9]\d*)/(?!\1\b)[1-9]\d*.*HpBarWidgetData' }) 'A host gathering hit shows the depleted work bar on the guest'
for ($hit = 0; $hit -lt 12; $hit++) {
    Probe 1 "work-progress|harvest|$tree" | Out-Null
    if ((ReadProgress 0 $tree) -notmatch 'tree_linden_clr1_xs_v4_onetime') { break }
    Start-Sleep -Milliseconds 300
}
Check (Until 12 { (ReadProgress 0 $tree) -notmatch 'tree_linden_clr1_xs_v4_onetime' -and (ReadProgress 1 $tree) -notmatch 'tree_linden_clr1_xs_v4_onetime' }) 'The guest can finish harvesting the same target for everyone'

$lockedTag = 'debris_fragment_inquisitors_base'
$lockedObject = Probe 0 "story-prop|$lockedTag"
$lockedWork = [regex]::Match($lockedObject, 'id=([0-9a-f-]+)').Groups[1].Value
Check ($lockedWork -and (Probe 1 "story-prop|$lockedTag") -match $lockedWork) 'Both copies have the original story rubble'
for ($peer = 0; $peer -lt 2; $peer++) {
    Check ((Probe $peer "work-progress|fixture-lock|$lockedWork") -match 'locked=True') "Peer $peer uses the native interaction lock on the story rubble"
    Probe $peer "reliability-near|$lockedWork" | Out-Null
}
Start-Sleep -Seconds 3
for ($peer = 0; $peer -lt 2; $peer++) { Probe $peer "work-progress|harvest|$lockedWork" | Out-Null }
Start-Sleep -Seconds 1
Check ((ReadProgress 0 $lockedWork) -match 'hp=3/3' -and (ReadProgress 1 $lockedWork) -match 'hp=3/3') 'Tool hits preserve quest-locked rubble on both copies'

$repair = [regex]::Match((Probe 0 'repair-fixture|power_switch_table_broken'), 'REPAIR ([0-9a-f-]+)').Groups[1].Value
Check (Until 10 { (ReadProgress 1 $repair) -match 'type=power_switch_table_broken' }) 'The guest receives the damaged device'
Probe 0 "reliability-near|$repair" | Out-Null
Probe 1 "reliability-near|$repair" | Out-Null
Start-Sleep -Seconds 3
$repairRecipe = 'repair_power_switch_table_broken'
Probe 0 "work-progress|qualify|$repair|$repairRecipe" | Out-Null
Start-Sleep -Seconds 2
Check ((Probe 1 "work-progress|start|$repair|$repairRecipe") -match 'start=True') 'The guest starts a repair with native requirements'
Check (Until 10 { (ReadProgress 0 $repair) -match "recipe=$repairRecipe ticks=0/[1-9].*UICraftHintWidgetData" }) 'The host gets the native icon and bars for a job started by a guest'
for ($hit = 0; $hit -lt 12; $hit++) {
    Probe 0 "work-progress|swing|$repair" | Out-Null
    if ((ReadProgress 0 $repair) -match 'type=power_switch_table ') { break }
    Start-Sleep -Milliseconds 300
}
Check (Until 12 { (ReadProgress 0 $repair) -match 'type=power_switch_table ' -and (ReadProgress 1 $repair) -match 'type=power_switch_table ' }) 'The host finishes the guest repair and both players see the replacement'

$carouselSite = [regex]::Match((Probe 0 'reliability-objects|zombie_carousel_broken'),
    '(?m)^OBJ ([0-9a-f-]+) zombie_carousel_broken (.+)$')
Check $carouselSite.Success 'The world contains an authored broken conveyor machine'
$carousel = $carouselSite.Groups[1].Value
$site = [regex]::Escape($carouselSite.Groups[2].Value.Trim())
$carouselRecipe = 'zombie_carousel_fix'
for ($peer = 0; $peer -lt 2; $peer++) {
    Probe $peer "reliability-near|$carousel" | Out-Null
    Probe $peer "work-progress|qualify|$carousel|$carouselRecipe" | Out-Null
}
Start-Sleep -Seconds 3
Check ((Probe 1 "work-progress|start|$carousel|$carouselRecipe") -match 'start=True') 'The guest starts the native scripted conveyor repair'
Check (Until 12 { (ReadProgress 0 $carousel) -match "recipe=$carouselRecipe ticks=0/[1-9].*UICraftHintWidgetData" }) 'The host sees the guest conveyor repair and its native work bars'
Check (Until 12 { (ReadProgress 1 $carousel) -match "recipe=$carouselRecipe ticks=0/[1-9]" }) 'The guest receives the host-authorized job before adding work'
Probe 1 "work-progress|swing|$carousel" | Out-Null
Check (Until 12 { (ReadProgress 0 $carousel) -match "recipe=$carouselRecipe ticks=[1-9]\d*/[1-9]" }) 'The guest adds a shared work tick to the conveyor repair'
for ($hit = 0; $hit -lt 16; $hit++) {
    Probe 0 "work-progress|swing|$carousel" | Out-Null
    if ((ReadProgress 0 $carousel) -match 'WORK missing') { break }
    Start-Sleep -Milliseconds 300
}
$replacementPattern = "(?m)^OBJ ([0-9a-f-]+) zombie_carousel $site\s*$"
Check (Until 12 {
    $hostReplacement = [regex]::Match((Probe 0 'reliability-objects|zombie_carousel'), $replacementPattern)
    $guestReplacement = [regex]::Match((Probe 1 'reliability-objects|zombie_carousel'), $replacementPattern)
    $hostReplacement.Success -and $guestReplacement.Success -and
        $hostReplacement.Groups[1].Value -eq $guestReplacement.Groups[1].Value -and
        (ReadProgress 0 $carousel) -match 'WORK missing' -and (ReadProgress 1 $carousel) -match 'WORK missing'
}) 'The host finishes the repair and both copies replace the broken object with the same machine'

$machine = [regex]::Match((Probe 0 'reliability-objects|zombie_carousel'), $replacementPattern).Groups[1].Value
$worker = [regex]::Match((Probe 0 'zombie-make'), 'ZOMBIE-MAKE ([0-9a-f-]+)').Groups[1].Value
Check ($worker -and (Until 12 { (Probe 1 'zombies') -match $worker })) 'Both copies see the worker before it goes to the power source'
Probe 1 "zombie-pickup|$worker" | Out-Null
Check (Until 12 { (Probe 1 'gather-held') -match 'HELD True item=body_zombie' }) 'The guest carries the worker'

function UsePowerSource([int]$peer, [string]$id) {
    Probe $peer "reliability-near|$id" | Out-Null
    Probe $peer 'close-windows' | Out-Null
    Check (Until 12 { (Probe $peer 'sleep-state') -match 'control=True.*interactionPaused=False' }) "Peer $peer can interact after travelling to the power source"
    Probe $peer 'stick|0|1|0.14' | Out-Null
    Check (Until 8 { (Probe $peer "interaction-audit|$id") -match 'handler=PowerSourceInteractionHandler, interactable=True' }) "Peer $peer sees the power source interaction"
    Probe $peer 'control-help|input|Interaction' | Out-Null
}

UsePowerSource 1 $machine
Check (Until 12 {
    $power = Probe 0 'story-conveyor-quality'
    $power -match '\bpower=[1-9]' -and $power -eq (Probe 1 'story-conveyor-quality')
}) 'Both copies count the guest-assigned worker toward factory power'
UsePowerSource 0 $machine
Check (Until 12 {
    (Probe 0 'gather-held') -match 'HELD True item=body_zombie' -and
        (Probe 0 'story-conveyor-quality') -match '\bpower=0\b' -and
        (Probe 1 'story-conveyor-quality') -match '\bpower=0\b'
}) 'The host can take the worker and both copies clear its factory power'
