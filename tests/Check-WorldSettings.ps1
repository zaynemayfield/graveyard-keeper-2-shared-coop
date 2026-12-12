function Until([int]$seconds, [scriptblock]$condition) {
    $end = (Get-Date).AddSeconds($seconds)
    do {
        if (& $condition) { return $true }
        Start-Sleep -Milliseconds 300
    } while ((Get-Date) -lt $end)
    return $false
}
function Set-WorldOption([string]$option,[int]$value) {
    Check ((Probe 0 "world-option|$option|$value") -match 'set=True') "Host saves $option"
    Check (Until 5 { (Probe 1 "world-option|$option") -match "$option=$value\b" }) "Guest receives $option"
}
function Resource([int]$peer,[string]$type) {
    (Probe $peer "reliability-objects|$type") -split [char]10 | Where-Object { $_ -match "^OBJ [0-9a-f-]+ $type " }
}
function Id-Of([string]$line) { [regex]::Match($line,'OBJ ([0-9a-f-]+)').Groups[1].Value }
function Near([string]$id) {
    foreach($peer in 0,1){ Probe $peer "reliability-near|$id" | Out-Null }
    Start-Sleep -Seconds 2
}
function Native-Node([string]$type) {
    $node = [regex]::Match((Probe 0 "repair-fixture|$type"), 'REPAIR ([0-9a-f-]+)').Groups[1].Value
    Check ($node -and (Until 8 { (Resource 1 $type) -match $node })) "Guest sees $type at the same identity" | Out-Host
    $node
}
function Total([string]$item) {
    $world = [int][regex]::Match((Probe 0 "drop-count|$item"), '=(\d+)').Groups[1].Value
    $hostBag = [int][regex]::Match((Probe 0 "count|$item"), 'player=(\d+)').Groups[1].Value
    $guestBag = [int][regex]::Match((Probe 1 "count|$item"), 'player=(\d+)').Groups[1].Value
    return $world + $hostBag + $guestBag
}
$rules = Join-Path $evidence 'saves0\GK2Coop\world-rules'
Check ((Probe 0 'world-option|FishStock') -match 'FishStock=0\b' -and
       @(Get-ChildItem $rules -Filter 'Steam_1.*.previous-*').Count -eq 2) 'New worlds use defaults when the native save slot is reused'
foreach($peer in 0,1){ Probe $peer close-windows | Out-Null }
foreach ($peer in 0,1) { Probe $peer 'world-ui|click' | Out-Null }
Start-Sleep -Seconds 1
Probe 0 'world-ui|choose|World' | Out-Null
Start-Sleep -Milliseconds 400
Check ((Probe 0 'world-ui|choose|World settings') -match 'chose World settings') 'Host opens World settings through Pause Co-op'
Check ((Probe 1 'world-ui|choose|World settings') -match 'no World settings') 'Guest has no host settings button'
Check ((Probe 1 'world-ui|choose|World rules') -match 'chose World rules') 'Guest opens the read-only world rules'
Check ((Probe 0 'world-ui|inspect') -match '<Resources>.*<Pacing>.*<Party>.*<Player>.*<Back>.*Fish per species per spot.*<->.*<Default \([1-9]\d*\)>.*<\+>') 'World Settings shows the numeric fish-stock default on the same row'
Check ((Probe 0 'world-ui|inspect') -match 'Beehive refill interval \(minutes\).*<Default \(8\)>') 'The host Resources tab shows the eight-minute beehive default'
Check ((Probe 1 'world-ui|inspect') -match 'Gathering yield \| Default \(100%\)(?: \|| pad=)') 'The guest sees the numeric gathering default in World Rules'
Check ((Probe 0 'world-ui|choose|Player') -match 'chose Player') 'The host can open the Player tab'
Check (Until 5 { (Probe 0 'world-ui|inspect') -match 'Inventory slots \(20\).*<Default \(20\)>' }) 'The backpack reset button names its native capacity'
Check ((Probe 0 'world-ui|choose|Pacing') -match 'chose Pacing') 'The host can open the Pacing tab'
Check (Until 5 { (Probe 0 'world-ui|inspect') -match 'Crop growth speed.*<Default \(100%\)>' }) 'The pacing row shows the native percentage'
Check ((Probe 0 'world-ui|choose|Resources') -match 'chose Resources') 'The host returns to Resources'
Check (Until 5 { (Probe 0 'world-ui|inspect') -match 'Fish per species per spot' }) 'The resource rows return'
Check ((Probe 0 'world-ui|choose|+') -match 'chose \+') 'The host can increment fish stock from Default'
Check (Until 5 { (Probe 1 'world-option|FishStock') -match 'FishStock=[1-9]\d*\b' }) 'The guest receives the new fish stock override'
Check ((Probe 0 'world-ui|choose|-') -match 'chose -') 'The host can decrement fish stock toward Default'
Check (Until 5 { (Probe 1 'world-option|FishStock') -match 'FishStock=0\b' }) 'Stepping back restores and syncs Default'
Check ((Probe 0 'world-ui|choose|Party') -match 'chose Party') 'The host can open the Party tab'
$partyMenu = Probe 0 'world-ui|inspect'
Check ($partyMenu -match 'Guest teleport to party members.*<On>.*<Off>' -and $partyMenu -notmatch 'Shared rest starts when|Only the leader can advance the story|Skip opening tutorial') 'Party offers explicit travel controls and leaves rest, story and tutorial on the Host screen'
Check ($partyMenu -match 'Shared money and tech points.*\| On \|.*Separate balances are coming soon') 'The economy shows its current state without a toggle'
Check ((Probe 0 'world-ui|choose|Off') -match 'chose Off') 'The host can turn guest travel off'
Check (Until 5 { (Probe 1 'world-option|Teleport') -match 'Teleport=2\b' }) 'The guest receives explicit travel permission'
foreach ($peer in 0,1) { Probe $peer 'world-ui|close' | Out-Null }
Set-WorldOption BerryDays 1
Set-WorldOption MushroomDays 1
Set-WorldOption HerbDays 1
Set-WorldOption TreeDays 1
Set-WorldOption StoneDays 1
Set-WorldOption ClayDays 1
Set-WorldOption BeehiveMinutes 2
Set-WorldOption IronDays 1
Set-WorldOption IronYield 6
Set-WorldOption Yield 200
Set-WorldOption CropSpeed 200
Set-WorldOption CraftSpeed 200
Set-WorldOption ManualSpeed 200

Check ((Probe 1 'world-option|MushroomDays|12') -match 'set=False') 'Guest cannot edit the host world rules'
Check ((Probe 0 'world-option|MushroomDays') -match 'MushroomDays=1\b') 'Host settings remain authoritative'
$mushroom=Native-Node 'mushroom_brown_01'
Near $mushroom
foreach($peer in 0,1){ Probe $peer "work-progress|equip|$mushroom" | Out-Null }
$energyBefore = [double][regex]::Match((Probe 1 "world-energy|$mushroom"),'ENERGY (\d+(?:\.\d+)?)').Groups[1].Value
Set-WorldOption WorkEnergy 50
$energyAfter = [double][regex]::Match((Probe 1 "world-energy|$mushroom"),'ENERGY (\d+(?:\.\d+)?)').Groups[1].Value
Check ($energyBefore -gt 0 -and [Math]::Abs($energyAfter - $energyBefore/2) -lt 0.01) 'Shared energy rule halves the guest native work cost'
$old = @(Resource 0 'mushroom_brown_01')
Probe 0 "wgo-kill|$mushroom" | Out-Null
Check (Until 8 { !(Resource 0 'mushroom_brown_01' | Select-String -SimpleMatch $mushroom) -and !(Resource 1 'mushroom_brown_01' | Select-String -SimpleMatch $mushroom) }) 'The harvested mushroom is absent on both copies before the timer'
Probe 0 'world-regrowth-reload' | Out-Null
Probe 0 'world-day|2' | Out-Null
Check (Until 10 {
    $new = @(Resource 0 'mushroom_brown_01' | Where-Object { $_ -notin $old })
    $new.Count -eq 1 -and (Resource 1 'mushroom_brown_01') -contains $new[0]
}) 'One mushroom regrows on both copies after reloading the pending schedule'

$depleted = @{}
$stonesBefore = Total '1h_stone'
foreach ($resource in 'bush_blueberry_clr1_l','flower_night','tree_linden_clr1_l','common_stones_01','clay_spot') {
    if ($resource -eq 'clay_spot') {
        # Nudge-based fixtures can fall off the terrain by the end of this loop.
        $node = Id-Of (Resource 0 $resource | Where-Object { $_.Trim().EndsWith('(57.64, 3.60, 27.90)') } | Select-Object -First 1)
        Check ($node -and (Until 8 { (Resource 1 $resource) -match $node })) 'Both players see the native clay deposit'
        Near $node
    } else {
        Probe 0 'nudge|4|0' | Out-Null
        $node = Native-Node $resource
    }
    $before = Resource 0 $resource | Where-Object { $_ -match $node } | Select-Object -First 1
    $location = ($before -split ' ',5)[-1].Trim()
    $depleted[$resource] = @{ Id = $node; Location = $location }
    Probe 0 "wgo-kill|$node" | Out-Null
}
Check (Until 10 {
    foreach ($resource in $depleted.Keys) {
        if (Resource 0 $resource | Select-String -SimpleMatch $depleted[$resource].Id) { return $false }
    }
    $true
}) 'Berries, wild herbs, trees, stone and clay deplete before their refresh'
Check (Until 8 { (Total '1h_stone') -eq ($stonesBefore + 8) }) 'Double gathering yield awards eight stones from one pile'
$orePosition='(24.32, 3.60, 6.80)'
$ore = Id-Of (Resource 0 'common_ores_01' | Where-Object { $_.Trim().EndsWith($orePosition) } | Select-Object -First 1)
Check ($ore -ne '') 'One of the four starter deposits exists at its native position'
Near $ore
Probe 0 "wgo-kill|$ore" | Out-Null
Check (Until 8 { Resource 0 'common_ores_02' | Where-Object { $_.Trim().EndsWith($orePosition) } }) 'The starter deposit keeps its second native mining stage'
$oreBefore=Total 'iron_ore'
$ore2 = Id-Of (Resource 0 'common_ores_02' | Where-Object { $_.Trim().EndsWith($orePosition) } | Select-Object -First 1)
Probe 0 "wgo-kill|$ore2" | Out-Null
Check (Until 8 { !(Resource 0 'common_ores_02' | Where-Object { $_.Trim().EndsWith($orePosition) }) })  'The second stage depletes before starter ore respawns'
Check (Until 8 { (Total 'iron_ore') -eq ($oreBefore + 6) }) 'The depleted starter vein gives the configured six iron ore'
Probe 0 'world-day|2' | Out-Null
foreach ($resource in $depleted.Keys) {
    $entry = $depleted[$resource]
    Check (Until 10 {
        $hostNode = Resource 0 $resource | Where-Object { $_.Trim().EndsWith($entry.Location) } | Select-Object -First 1
        $guestNode = Resource 1 $resource | Where-Object { $_.Trim().EndsWith($entry.Location) } | Select-Object -First 1
        $hostNode -and $hostNode -eq $guestNode -and $hostNode -notmatch $entry.Id
    }) "The host refreshes $resource once for both players"
}
Check (Until 10 {
    $hostNode = Resource 0 'common_ores_01' | Where-Object { $_.Trim().EndsWith($orePosition) } | Select-Object -First 1
    $guestNode = Resource 1 'common_ores_01' | Where-Object { $_.Trim().EndsWith($orePosition) } | Select-Object -First 1
    $hostNode -and $hostNode -eq $guestNode
}) 'Starter iron returns as a full two-stage vein on both copies'

$hostRules = Probe 0 'world-party-rules'
$guestRules = Probe 1 'world-party-rules'
Set-WorldOption HostRest 1
Set-WorldOption LeaderOnly 1
Set-WorldOption Teleport 2
Check ((Probe 0 'world-party-rules') -match 'rest=True leaderOnly=True') 'Existing world overrides still set the host rest and story rules'
Check (Until 6 { (Probe 1 'world-party-rules') -match 'rest=True leaderOnly=True' }) 'The guest receives the effective rest and story rules'
Set-WorldOption HostRest 0
Set-WorldOption LeaderOnly 0
Check ((Probe 0 'world-party-rules') -eq $hostRules) 'Clearing the overrides restores the host defaults'
Check (Until 6 { (Probe 1 'world-party-rules') -eq $guestRules }) 'The guest receives the restored defaults'

$horse = Native-Node 'sawhorse'
Probe 0 "work-progress|recipe|$horse|flitch|learn" | Out-Null
Probe 0 "work-progress|equip|$horse" | Out-Null
Probe 0 "work-progress|qualify|$horse|flitch" | Out-Null
Probe 0 "work-progress|stock|$horse|wood|1" | Out-Null
Check ((Probe 0 "work-progress|start|$horse|flitch|use-stock") -match 'start=True') 'A real manual recipe starts for the pacing check'
Check ((Probe 0 "world-pace-step|manual|$horse") -match 'manual=2\b') 'Double manual production turns one native work tick into two'

$furnace = Native-Node 'furnace_1'
Probe 0 "work-progress|recipe|$furnace|glass|learn" | Out-Null
Probe 0 "work-progress|qualify|$furnace|glass" | Out-Null
Check ((Probe 0 "work-progress|start|$furnace|glass") -match 'start=True') 'A real automatic production recipe starts for the pacing check'
Check ((Probe 0 "world-pace-step|timed|$furnace") -match 'timed=0.250\b') 'Double timed production doubles the native elapsed craft time'

$bed = Native-Node 'garden_empty'
Probe 0 'party-talent-value|talent_green|10' | Out-Null
Check ((Probe 0 "garden|use|$bed|beet_seed|supply") -match 'used=True') 'A real beet crop starts for the growth speed check'
for ($hit = 0; $hit -lt 6; $hit++) {
    Probe 0 "garden|swing|$bed" | Out-Null
    Start-Sleep -Milliseconds 250
    if ((Probe 0 "garden|state|$bed") -match 'GardenGrowing') { break }
}
Check (Until 8 { (Probe 0 "garden|state|$bed") -match 'GardenGrowing' }) 'The crop reaches its timed growth stage'
Check ((Probe 0 "world-pace-step|timed|$bed") -match 'timed=0.250\b') 'Double crop speed doubles the native elapsed growth time'

$spot = Id-Of (Resource 0 'fishing_place_forest' | Select-Object -First 1)
Check ($spot -ne '') 'The native forest fishing spot is present'
Near $spot
foreach ($peer in 0,1) { Probe $peer "world-fish|position|$spot" | Out-Null }
Start-Sleep -Seconds 2
Set-WorldOption FishStock 5
Set-WorldOption FishHours 6
Set-WorldOption FishRefill 2
$fishState = Probe 0 "world-fish|state|$spot"
$fishState | Out-Host
Check (Until 5 { (Probe 0 "world-fish|state|$spot") -match 'customHours=6\b' }) 'The fish timer uses six in-game hours'

$fish = [regex]::Match($fishState,'FISH ([^:,\s]+):').Groups[1].Value
Check ($fish -ne '') 'The forest spot has a native fish species'
Probe 0 "world-fish|set|$spot|$fish|8" | Out-Null
Check (Until 8 { (Probe 1 "world-fish|state|$spot") -match "$($fish):5\b" }) 'An overstocked species is capped at five fish per spot'
Probe 0 "world-fish|set|$spot|$fish|1" | Out-Null
Check (Until 8 { (Probe 1 "world-fish|state|$spot") -match "$($fish):1\b" }) 'The last fish is shared before either player casts'
$beforeFish=Total $fish
$at=[DateTime]::UtcNow.AddSeconds(3).Ticks
Probe 0 "at|$at|world-fish|catch|$spot|$fish" | Out-Null
Probe 1 "at|$at|world-fish|catch|$spot|$fish" | Out-Null
Start-Sleep -Seconds 4
Check (Until 10 { (Probe 0 "world-fish|state|$spot") -match "$($fish):0\b" -and (Probe 1 "world-fish|state|$spot") -match "$($fish):0\b" }) 'Two catches consume the last fish exactly once'
Check (Until 8 { (Total $fish) -eq ($beforeFish + 1) }) 'The last fish creates only one pickup'
Check ((Probe 0 "world-fish|refill|$spot") -match "$($fish):2\b") 'The host refill timer adds the selected two fish'
Check (Until 8 { (Probe 1 "world-fish|state|$spot") -match "$($fish):2\b" }) 'Guest sees the refilled stock'

Probe 0 "world-fish|set|$spot|$fish|2" | Out-Null
Check (Until 6 { (Probe 1 "world-fish|state|$spot") -match "$($fish):2\b" }) 'The guest sees two fish before its uncontested catch'
$beforeGuest=Total $fish
Probe 1 "world-fish|catch|$spot|$fish" | Out-Null
Check (Until 8 { (Total $fish) -eq ($beforeGuest + 1) -and (Probe 0 "world-fish|state|$spot") -match "$($fish):1\b" }) 'The host awards a guest catch and subtracts one from the shared stock'
Probe 0 'world-option-reload' | Out-Null
Check ((Probe 0 'world-option|FishHours') -match 'FishHours=6\b' -and
       (Probe 0 'world-option|MushroomDays') -match 'MushroomDays=1\b') 'Reloading settings reads the saved options for the active world'
