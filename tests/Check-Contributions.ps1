function Make-ContributionFixture([string]$Name) {
    $key = [regex]::Match((Probe Host "repair-fixture|$Name"), 'REPAIR ([a-f0-9-]{36}) ').Groups[1].Value
    Check ($key -and (Wait-Test 12 { (Probe Client "work-progress|state|$key") -match "type=$Name\b" })) "Both players see the $Name fixture" | Out-Host
    $key
}

Check (Wait-Test 110 {
    (Test-Path -LiteralPath $hostLog) -and (Select-String -LiteralPath $hostLog -SimpleMatch 'Automatic host startup on normal game completed.' -Quiet) -and
    (Test-Path -LiteralPath $guestLog) -and (Select-String -LiteralPath $guestLog -SimpleMatch 'Co-op button added to the main menu' -Quiet)
}) 'The private copies are ready'
Probe Client 'menu-bootstrap|127.0.0.1|8949|ContributionGuest' | Out-Null
Check (Wait-Test 120 { Select-String -LiteralPath $guestLog -SimpleMatch 'accepted the connection' -Quiet }) 'Guest joined through the normal copy-world entry point'
Check ((Probe Host 'party-state') -match 'peers=2' -and (Probe Client 'party-state') -match 'welcomed=True') 'Host and guest are connected'
foreach ($peer in 'Host','Client') { Probe $peer 'close-windows' | Out-Null }

$spot = [regex]::Match((Probe Host 'objects|fishing_ place_home'), '(?m)^OBJ ([0-9a-f-]+) fishing_ place_home\s*$').Groups[1].Value
Check ($spot.Length -gt 0) 'The private save has a home fishing spot'
foreach ($peer in 'Host','Client') {
    Probe $peer "reliability-near|$spot" | Out-Null
    Probe $peer "world-fish|position|$spot" | Out-Null
}
foreach ($peer in 'Client','Host') {
    Probe Host "world-fish|set|$spot|fish_roach|1" | Out-Null
    Check (Wait-Test 8 { (Probe Client "world-fish|state|$spot") -match '\bfish_roach:1\b' }) "One roach is available for $peer"
    Probe $peer "world-fish|catch|$spot|fish_roach" | Out-Null
    Check (Wait-Test 8 { (Probe Host "world-fish|state|$spot") -match '\bfish_roach:0\b' }) "$peer lands the roach"
}

$horse = Make-ContributionFixture 'sawhorse'
foreach ($peer in 'Host','Client') {
    Probe $peer "work-progress|recipe|$horse|flitch|learn" | Out-Null
    Probe $peer "reliability-near|$horse" | Out-Null
    Probe $peer "work-progress|equip|$horse" | Out-Null
    Probe $peer "work-progress|qualify|$horse|flitch" | Out-Null
}
Check ((Probe Host "work-progress|stock|$horse|wood|1") -match 'stocked=True') 'The sawhorse has one log'
Check ((Probe Host "work-progress|start|$horse|flitch|use-stock") -match 'start=True') 'Host starts the first shared recipe'
Probe Host "work-progress|swing|$horse" | Out-Null
Check (Wait-Test 10 { (Probe Client "work-progress|state|$horse") -match 'recipe=flitch ticks=[1-9]' }) 'The guest sees the host work before taking over'
for ($hit = 0; $hit -lt 24; $hit++) {
    if ((Probe Host "work-progress|state|$horse") -match 'recipe=none') { break }
    Probe Client "work-progress|swing|$horse" | Out-Null
    Start-Sleep -Milliseconds 300
}
Check (Wait-Test 8 { (Probe Host "work-progress|state|$horse") -match 'recipe=none' -and
    (Probe Client "work-progress|state|$horse") -match 'recipe=none' }) 'The guest finishes the shared batch'

$kiln = Make-ContributionFixture 'brick_kiln_1'
$job = "$kiln=brick_1"
foreach ($peer in 'Host','Client') {
    Probe $peer "audit-craft|learn|$job" | Out-Null
    Probe $peer "audit-craft|qualify|$job" | Out-Null
}
Probe Host "audit-craft|stock|$job" | Out-Null
Probe Host "audit-craft|start|$job" | Out-Null
Probe Host "audit-craft|advance-timed|$job|60" | Out-Null
Check (Wait-Test 8 { (Probe Client "audit-craft|state|$job") -match 'ReadyToFinishAutoCraft' }) 'The guest sees the kiln ready to collect'
Check ((Probe Client "audit-craft|work|$job") -match 'Collected') 'The guest collects through the timed-station interaction'

function Board([string]$Peer, [string]$Range = 'session') {
    @((Probe $Peer "contributions|$Range") -split '\r?\n' | Where-Object { $_ -like 'CONTRIBUTION *' } | Sort-Object) -join "`n"
}

function Shared-Board([string]$Pattern) {
    $hostBoard = Board Host
    $hostBoard -match $Pattern -and $hostBoard -ceq (Board Client)
}

Check (Wait-Test 12 { Shared-Board '(?m)^CONTRIBUTION ContributionGuest \| Batches=2 Assists=0.* Wood=4 .* Stonework=[1-9].* Fish=1 .*fish_roach=1$' }) 'The guest receives credit for the flitches, the kiln output and one roach on both boards'
Check (Shared-Board '(?m)^CONTRIBUTION (?!ContributionGuest)[^|]+\| Batches=0 Assists=1.* Fish=1 .*fish_roach=1$') 'The host receives an assist and one roach on both boards'

# A second handoff in reverse, with repeated swings by the helper.
Check ((Probe Host "work-progress|stock|$horse|wood|1") -match 'stocked=True') 'The second batch has its log'
Probe Client "reliability-near|$horse" | Out-Null
Probe Host "reliability-near|$horse" | Out-Null
Check ((Probe Host "work-progress|start|$horse|flitch|use-stock") -match 'start=True') 'The second manual batch starts'
Check (Wait-Test 10 { (Probe Client "work-progress|state|$horse") -match 'recipe=flitch ticks=0/' }) 'The guest receives the second batch before working'
Probe Client "work-progress|swing|$horse" | Out-Null
Check (Wait-Test 8 { (Probe Host "work-progress|state|$horse") -match 'recipe=flitch ticks=[1-9]' }) 'The guest contributes work to the second batch'
for ($hit = 0; $hit -lt 16; $hit++) {
    if ((Probe Host "work-progress|state|$horse") -match 'recipe=none') { break }
    Probe Host "work-progress|swing|$horse" | Out-Null
    Start-Sleep -Milliseconds 300
}
Check (Wait-Test 8 { Shared-Board '(?m)^CONTRIBUTION (?!ContributionGuest)[^|]+\| Batches=1 Assists=1.* Wood=4\b' }) 'The host receives the output when finishing work after the guest'
Check (Shared-Board '(?m)^CONTRIBUTION ContributionGuest \| Batches=2 Assists=1') 'The guest receives one assist on the reverse handoff'

Probe Host 'teleport-wgo|tp_RT_home_enter' | Out-Null
Start-Sleep -Seconds 2
$zombieHorse = Make-ContributionFixture 'sawhorse'
Probe Host "work-progress|recipe|$zombieHorse|flitch|learn" | Out-Null
Probe Host "work-progress|qualify|$zombieHorse|flitch" | Out-Null
Probe Host "work-progress|stock|$zombieHorse|wood|1" | Out-Null
Check ((Probe Host "work-progress|start|$zombieHorse|flitch|use-stock") -match 'start=True') 'The sawhorse batch for the zombie starts'
Check ((Probe Host "zombie-work|$zombieHorse|flitch") -match 'ZOMBIE-WORK .*type=Crafter') 'A native crafter zombie takes over the batch'
Probe Host "production|manual|$zombieHorse|20|8" | Out-Null
Check (Wait-Test 10 { Shared-Board '(?m)^CONTRIBUTION Zombies \| Batches=1 Assists=0.* Wood=4\b' }) 'Zombie production appears on its own row on both boards'
Check (Shared-Board '(?m)^CONTRIBUTION (?!ContributionGuest|Zombies)[^|]+\| Batches=1 Assists=1.* Wood=4\b') 'Zombie output leaves the host tally at four flitches'

Probe Host 'teleport-wgo|tp_RT_home_exit' | Out-Null
Start-Sleep -Seconds 2
$tree = Make-ContributionFixture 'tree_linden_clr1_l'
foreach ($peer in 'Host', 'Client') {
    Probe $peer "work-progress|equip|$tree" | Out-Null
    Probe $peer "audit-harvest|prepare|$tree" | Out-Null
}
Probe Host "reliability-near|$tree" | Out-Null
Probe Host "audit-harvest|hit|$tree" | Out-Null
Check (Wait-Test 10 {
    $hp = [regex]::Match((Probe Client "work-progress|state|$tree"), '\bhp=(\d+)/(\d+)')
    $hp.Success -and [int]$hp.Groups[1].Value -gt 0 -and [int]$hp.Groups[1].Value -lt [int]$hp.Groups[2].Value
}) 'Both players see the host partly chop the tree'
Probe Host 'nudge|-4|0' | Out-Null
Probe Client "reliability-near|$tree" | Out-Null
for ($hit = 0; $hit -lt 25; $hit++) {
    if ((Probe Host "work-progress|state|$tree") -match 'missing|stump_|hp=0/') { break }
    Probe Client "audit-harvest|hit|$tree" | Out-Null
    Start-Sleep -Milliseconds 300
}
Check (Wait-Test 12 { Shared-Board '(?m)^CONTRIBUTION ContributionGuest \| Batches=2 Assists=1 Trees=1 Logs=[1-9]' }) 'The guest gets one tree and its logs when finishing the harvest'
Check (Shared-Board '(?m)^CONTRIBUTION (?!ContributionGuest|Zombies)[^|]+\| Batches=1 Assists=2 Trees=0') 'The earlier chop earns the host only one assist'

Probe Host 'party-talent-value|talent_green|10' | Out-Null
$bed = Make-ContributionFixture 'garden_empty'
foreach ($peer in 'Host', 'Client') {
    Probe $peer "reliability-near|$bed" | Out-Null
    Probe $peer "garden|slots|$bed|3" | Out-Null
    Probe $peer "garden|prepare|$bed|beet_seed" | Out-Null
    Probe $peer "garden|position|$bed" | Out-Null
}
Check ((Probe Client "garden|use|$bed|fertilizer:peat|supply") -match 'used=True') 'The guest submits peat from the garden interaction'
Check (Wait-Test 10 { Shared-Board '(?m)^CONTRIBUTION ContributionGuest .* Fertilized=1\b' }) 'Fertilizing credits the guest once on each board'
Check ((Probe Host "garden|use|$bed|fertilizer:start_bonus_1|supply") -match 'used=True.*spent=1') 'The host applies the second fertilizer directly'
Check (Wait-Test 10 { Shared-Board '(?m)^CONTRIBUTION (?!ContributionGuest|Zombies)[^|]+\| .* Fertilized=1\b' }) 'The direct fertilizer interaction gives the host one credit'
Check ((Probe Client "garden|use|$bed|beet_seed|supply") -match 'used=True') 'The guest sends the beet planting job'
Check (Wait-Test 10 { (Probe Host "garden|state|$bed") -match 'phase=GardenPlanting' }) 'The host receives the planting job'
for ($hit = 0; $hit -lt 14; $hit++) {
    if ((Probe Host "garden|state|$bed") -match 'phase=GardenGrowing') { break }
    Probe Client "garden|swing|$bed" | Out-Null
    Start-Sleep -Milliseconds 300
}
Check (Wait-Test 10 { Shared-Board '(?m)^CONTRIBUTION ContributionGuest .* Planted=1 Fertilized=1 Crops=0\b' }) 'Finishing the planting step credits one planting only'
Probe Host "garden|advance|$bed|9999" | Out-Null
Check (Wait-Test 10 { (Probe Client "garden|state|$bed") -match 'garden_beet_ready' }) 'The guest sees ripe beets'
Probe Client "audit-harvest|prepare|$bed" | Out-Null
for ($hit = 0; $hit -lt 12; $hit++) {
    if ((Probe Host "garden|state|$bed") -match 'type=garden_empty') { break }
    Probe Client "audit-harvest|hit|$bed" | Out-Null
    Start-Sleep -Milliseconds 300
}
Check (Wait-Test 10 { (Probe Host "garden|state|$bed") -match 'type=garden_empty' -and
    (Probe Client "garden|state|$bed") -match 'type=garden_empty' }) 'The guest harvests the ripe crop through the native tool action'
Check (Wait-Test 10 { Shared-Board '(?m)^CONTRIBUTION ContributionGuest .* Planted=1 Fertilized=1 Crops=1\b' }) 'Finishing the harvest adds a single crop to the guest row'

foreach ($peer in 'Host', 'Client') {
    Probe $peer 'world-ui|click' | Out-Null
    Check (Wait-Test 8 {
        if ((Probe $peer 'world-ui|inspect') -match '<Contributions>') { return $true }
        Probe $peer 'world-ui|choose|Crew' | Out-Null
        return $false
    }) "$peer can find Contributions in Crew"
    Probe $peer 'world-ui|choose|Contributions' | Out-Null
    Check (Wait-Test 8 { (Probe $peer 'world-ui|inspect') -match '<Session>.*<All time>.*Zombies.*Crew total' }) "$peer sees both time ranges, the Zombies row and crew totals"
    Probe $peer 'world-ui|choose|All time' | Out-Null
    Probe $peer "screenshot|$output\$peer-all-time.png" | Out-Null
    Check (Wait-Test 12 {
        $view = Probe $peer 'world-ui|inspect'
        if ($view -match '\| ContributionGuest \|.*Crops harvested.*Fish caught') { return $true }
        $guestRow = [regex]::Match($view, '<(ContributionGuest[^<>]+)>').Groups[1].Value
        if ($guestRow) { Probe $peer "world-ui|choose|$guestRow" | Out-Null }
        return $false
    }) "$peer sees the guest breakdown"
    Probe $peer "screenshot|$output\$peer-detail.png" | Out-Null
    Probe $peer 'world-ui|close' | Out-Null
}

$contributionBeforeRestart = Board Host all
Check ($contributionBeforeRestart -ceq (Board Client all)) 'The two all-time scoreboards agree before saving'
Check ((Probe Host 'save-host-menu-action') -match 'saved=True') 'The host saves the contribution counters in the private world'
