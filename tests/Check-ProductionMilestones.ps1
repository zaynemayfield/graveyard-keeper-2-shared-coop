param([switch]$LimitsOnly)

function Wait-Production([scriptblock]$Condition, [int]$Seconds = 14) {
    $until = [datetime]::UtcNow.AddSeconds($Seconds)
    do {
        if (& $Condition) { return $true }
        Start-Sleep -Milliseconds 300
    } while ([datetime]::UtcNow -lt $until)
    return $false
}

function Set-ProductionRule([string]$Rule, [int]$Value) {
    Check ((Probe 0 "world-option|$Rule|$Value") -match 'set=True') "Host sets $Rule to $Value"
    Check (Wait-Production { (Probe 1 "world-option|$Rule") -match "(?m)=$Value$" }) "Guest receives $Rule=$Value"
}

function Shared-Production([string]$Pattern) {
    (Probe 0 'production|state') -match $Pattern -and (Probe 1 'production|state') -match $Pattern
}

function Make-ProductionFixture([string]$Name) {
    $key = [regex]::Match((Probe 0 "repair-fixture|$Name"), 'REPAIR ([a-f0-9-]{36}) ').Groups[1].Value
    Check ($key -and (Wait-Production { (Probe 1 "work-progress|state|$key") -match "type=$Name\b" })) "Both copies see the $Name fixture" | Out-Host
    return $key
}

function Prepare-ProductionCraft([string]$Name, [string]$Recipe) {
    $fixture = Make-ProductionFixture $Name
    foreach ($peer in 0,1) {
        Probe $peer "reliability-near|$fixture" | Out-Null
        Probe $peer "work-progress|recipe|$fixture|$Recipe|learn" | Out-Null
        Probe $peer "work-progress|qualify|$fixture|$Recipe" | Out-Null
    }
    Check ((Probe 0 "work-progress|start|$fixture|$Recipe") -match 'start=True') "Native $Recipe craft starts" | Out-Host
    return $fixture
}

function Open-ProductionPacing([int]$Peer) {
    Probe $Peer 'world-ui|close' | Out-Null
    Probe $Peer 'world-ui|click' | Out-Null
    if ($Peer -eq 0) {
        Check (Wait-Production {
            if ((Probe 0 'world-ui|inspect') -match '\[World\]') { return $true }
            Probe 0 'world-ui|choose|World' | Out-Null
            return $false
        }) 'Host can open the World menu'
    }
    $entry = if ($Peer -eq 0) { 'World settings' } else { 'World rules' }
    Check (Wait-Production {
        if ((Probe $Peer 'world-ui|inspect') -match "\[$entry\]") { return $true }
        Probe $Peer "world-ui|choose|$entry" | Out-Null
        return $false
    }) "Player $Peer can open $entry"
    Check (Wait-Production {
        if ((Probe $Peer 'world-ui|inspect') -match 'Track production milestones.*Bonus at 500 units.*Bonus at 1000 units') { return $true }
        Probe $Peer 'world-ui|choose|Pacing' | Out-Null
        return $false
    }) "Player $Peer sees all five production tiers in Pacing"
}

if ($LimitsOnly) {
    Check (Shared-Production 'installed=True') 'The native production hooks load on both copies'
    Check (((Probe 0 'world-option|ProductionTier4') -match '(?m)=20$') -and
        ((Probe 1 'world-option|ProductionTier5') -match '(?m)=25$')) 'The new tiers default to +20% and +25%'
    Set-ProductionRule ProductionMilestones 1
    Set-ProductionRule ProductionSpeedBonuses 1
    Set-ProductionRule ProductionTier4 200
    Set-ProductionRule ProductionTier5 499
    Check ((Probe 0 'world-option|ProductionTier5|501') -match 'set=False') 'The host rejects +501%'
    foreach ($peer in 0,1) { Open-ProductionPacing $peer }
    Check ((Probe 0 'crew-settings-ui|click|Bonus at 1000 units|+') -match 'clicked') 'The Pacing menu accepts +500%'
    Check (Wait-Production { (Probe 1 'crew-settings-ui|inspect|Bonus at 1000 units') -match 'values=\[\+500%\] buttons=\[\]' }) 'The guest sees the capped value as read-only'
    Check ((Probe 0 'crew-settings-ui|click|Bonus at 1000 units|+') -match 'disabled') 'The Pacing menu stops at +500%'
    foreach ($peer in 0,1) { Probe $peer 'world-ui|close' | Out-Null }
    foreach ($stage in @(@(499,15), @(500,200), @(999,200), @(1000,500))) {
        $count, $rate = $stage
        Probe 0 "production|seed|Workshop|$count" | Out-Null
        Check (Wait-Production { Shared-Production "Workshop=${count}:${rate}\b" }) "$count units activates +$rate% on both copies"
    }

    $pit = [regex]::Match((Probe 0 'reliability-objects|sand_pit'), '(?m)^OBJ ([a-f0-9-]{36}) sand_pit RuinedTemple\b').Groups[1].Value
    Check ($pit -and (Probe 1 "work-progress|state|$pit") -match 'type=sand_pit') 'Both copies see the authored sand deposit'
    Probe 1 "reliability-near|$pit" | Out-Null
    foreach ($peer in 0,1) { Probe $peer "audit-harvest|prepare|$pit" | Out-Null }
    Probe 1 'profile-upload-now' | Out-Null
    Probe 0 'production|seed|Sand|1000' | Out-Null
    Check (Wait-Production { Shared-Production 'Sand=1000:500' }) 'The sand track reaches the top tier'
    Probe 1 "audit-harvest|hit|$pit" | Out-Null
    Check (Wait-Production { Shared-Production 'Sand=1004:500' }) 'One boosted guest hit finishes the deposit and awards four sand once'

    Probe 0 'teleport-wgo|tp_RT_home_enter' | Out-Null
    Start-Sleep -Seconds 2
    $oven = Prepare-ProductionCraft 'kitchen_oven' 'bread'
    Check ((Probe 0 "production|timed|$oven|1000") -match 'timed=24 auto=True') '+500% advances six times as much timed work'
    Set-ProductionRule CraftSpeed 400
    Check ((Probe 0 "production|timed|$oven|1000") -match 'timed=96 auto=True') 'The +500% bonus combines with the maximum timed crafting setting'

    $bench = Prepare-ProductionCraft 'sawhorse' 'flitch'
    Check ((Probe 0 "production|manual|$bench|1") -match 'work=6\b') '+500% advances six times as much manual work'
    Set-ProductionRule ManualSpeed 400
    Check ((Probe 0 "production|manual|$bench|1|15") -match 'work=9\b') 'The maximum combined manual speed stops at the end of the current batch'
    Check (Wait-Production { Shared-Production 'Workshop=1004:500' }) 'The finished batch credits exactly four flitches'
    Check (Wait-Production {
        (Probe 0 "work-progress|state|$bench") -match 'recipe=none' -and
        (Probe 1 "work-progress|state|$bench") -match 'recipe=none'
    }) 'Both copies clear the finished batch once'

    $zombieBench = Prepare-ProductionCraft 'sawhorse' 'flitch'
    Check ((Probe 0 "zombie-work|$zombieBench|flitch") -match 'ZOMBIE-WORK [a-f0-9-]{36} .*type=Crafter') 'A native zombie is assigned to a sawhorse'
    Set-ProductionRule ManualSpeed 100
    Check ((Probe 0 "production|manual|$zombieBench|1") -match 'work=1 zombie=True') 'The zombie switch still controls the bonus at the new max'
    Set-ProductionRule ZombieProductionBonuses 1
    Check ((Probe 0 "production|manual|$zombieBench|1") -match 'work=6 zombie=True') 'The same zombie advances six ticks with +500%'

    Probe 0 'party-talent-value|talent_green|10' | Out-Null
    $bed = Make-ProductionFixture 'garden_empty'
    Probe 0 "garden|prepare|$bed|beet_seed" | Out-Null
    Probe 0 "garden|position|$bed" | Out-Null
    Check ((Probe 0 "garden|use|$bed|beet_seed|supply") -match 'used=True') 'A native beet crop starts planting'
    for ($hit = 0; $hit -lt 14; $hit++) {
        if ((Probe 0 "garden|state|$bed") -match 'phase=GardenGrowing') { break }
        Probe 0 "garden|swing|$bed" | Out-Null
    }
    Check (Wait-Production { (Probe 1 "garden|state|$bed") -match 'phase=GardenGrowing' }) 'The guest sees the crop growing'
    Probe 0 'production|seed|Farming|1000' | Out-Null
    Set-ProductionRule CropSpeed 400
    Check ((Probe 0 "production|timed|$bed|1000") -match 'timed=96 auto=True') 'The top tier combines with maximum crop pacing'
    Probe 0 "garden|advance|$bed|9999" | Out-Null
    Check (Wait-Production { Shared-Production 'Farming=1001:500' }) 'Boosted crop growth ripens the bed and counts it once on both copies'
    return
}

Check (Shared-Production 'installed=True') 'The native production hooks load on both copies'
foreach ($rule in 'ProductionMilestones','ProductionSpeedBonuses','ZombieProductionBonuses') {
    Check ((Probe 0 "world-option|$rule") -match '(?m)=0$') "$rule starts off"
}
Check ((Probe 1 'world-option|ProductionTier1|100') -match 'set=False') 'Guests cannot set milestone bonuses'
Set-ProductionRule ProductionMilestones 1
Set-ProductionRule ProductionTier1 20
Set-ProductionRule ProductionTier2 50
Set-ProductionRule ProductionTier3 100

$pit = [regex]::Match((Probe 0 'reliability-objects|sand_pit'), '(?m)^OBJ ([a-f0-9-]{36}) sand_pit RuinedTemple\b').Groups[1].Value
Check ($pit -and (Probe 1 "work-progress|state|$pit") -match 'type=sand_pit') 'Both copies see the authored sand deposit'
Probe 1 "reliability-near|$pit" | Out-Null
foreach ($peer in 0,1) { Probe $peer "audit-harvest|prepare|$pit" | Out-Null }
Probe 1 'profile-upload-now' | Out-Null
Probe 0 'production|seed|Sand|24' | Out-Null
Check (Wait-Production { Shared-Production 'Sand=24:0' }) 'Both copies see the same pre-milestone sand total'
Probe 1 'give|sand|10' | Out-Null
Check (Shared-Production 'Sand=24:0') 'Sand received in inventory does not count as digging'
for ($i = 0; $i -lt 12; $i++) {
    Probe 1 "audit-harvest|hit|$pit" | Out-Null
    if (Wait-Production { (Probe 0 'production|state') -match 'Sand=28:20' } 2) { break }
}
Check (Wait-Production { Shared-Production 'Sand=28:20' }) 'One native guest harvest counts four sand and unlocks the configured first tier'

Probe 0 'teleport-wgo|tp_RT_home_enter' | Out-Null
Start-Sleep -Seconds 2
$bench = Prepare-ProductionCraft 'sawhorse' 'flitch'
Probe 0 'production|seed|Workshop|25' | Out-Null
Check ((Probe 0 "production|manual|$bench|5") -match 'work=5\b') 'Tracking alone leaves manual progress at native speed'
Set-ProductionRule ProductionSpeedBonuses 1
Check ((Probe 0 "production|manual|$bench|5") -match 'work=6\b') 'Five native manual ticks accumulate one bonus tick at 20%'
Probe 0 'production|seed|Workshop|100' | Out-Null
Check ((Probe 0 "production|manual|$bench|4") -match 'work=6\b') 'The second milestone adds 50% to native manual work'
Probe 0 'production|seed|Workshop|250' | Out-Null
Check ((Probe 0 "production|manual|$bench|3") -match 'work=6\b') 'The third milestone replaces the lower rates with its 100% bonus'
Check (Wait-Production { Shared-Production 'Workshop=250:100' }) 'The guest sees the active production tier'

$oven = Prepare-ProductionCraft 'kitchen_oven' 'bread'
Check ((Probe 0 "production|timed|$oven") -match 'timed=8 auto=True') 'A native timed oven job advances twice as far with a 100% bonus'

$worker = Probe 0 "zombie-work|$bench|flitch"
Check ($worker -match 'ZOMBIE-WORK [a-f0-9-]{36} .*type=Crafter') 'A native zombie is assigned to the shared sawhorse'
Check ((Probe 0 "production|manual|$bench|4") -match 'work=4 zombie=True') 'Zombie work stays at normal speed when its switch is off'
Set-ProductionRule ZombieProductionBonuses 1
Check ((Probe 0 "production|manual|$bench|4") -match 'work=8 zombie=True') 'The same zombie job uses the 100% workshop bonus when enabled'

foreach ($peer in 0,1) {
    Probe $peer 'world-ui|click' | Out-Null
    Check (Wait-Production {
        if ((Probe $peer 'world-ui|inspect') -match 'Production milestones.*Sand dug.*28/100.*20%.*Workshop output.*250.*100%') { return $true }
        Probe $peer 'world-ui|choose|Crew' | Out-Null
        return $false
    }) "Player $peer sees the shared milestones and percentages in the Crew menu"
}
Probe 0 "screenshot|$(Join-Path $evidence 'production-milestones.png')" | Out-Null

foreach ($peer in 0,1) { Open-ProductionPacing $peer }
Check ((Probe 0 'crew-settings-ui|click|Bonus at 25 units|+') -match 'clicked') 'Host raises the first tier in the real menu'
Check (Wait-Production { (Probe 1 'crew-settings-ui|inspect|Bonus at 25 units') -match 'values=\[\+21%\] buttons=\[\]' }) 'The guest sees the edited percentage and read-only controls'
Probe 0 "screenshot|$(Join-Path $evidence 'production-settings.png')" | Out-Null

foreach ($peer in 0,1) { Probe $peer 'world-ui|close' | Out-Null }
Probe 0 'party-talent-value|talent_green|10' | Out-Null
$bed = Make-ProductionFixture 'garden_empty'
foreach ($peer in 0,1) {
    Probe $peer "garden|slots|$bed|3" | Out-Null
    Probe $peer "garden|prepare|$bed|beet_seed" | Out-Null
    Probe $peer "garden|position|$bed" | Out-Null
}
Check ((Probe 0 "garden|use|$bed|beet_seed|supply") -match 'used=True') 'The host plants a native beet crop'
for ($hit = 0; $hit -lt 14; $hit++) {
    if ((Probe 0 "garden|state|$bed") -match 'phase=GardenGrowing') { break }
    Probe 0 "garden|swing|$bed" | Out-Null
}
Check (Wait-Production { (Probe 1 "garden|state|$bed") -match 'phase=GardenGrowing' }) 'The guest sees the native beet growth job'
Probe 0 'production|seed|Farming|250' | Out-Null
Set-ProductionRule ProductionSpeedBonuses 0
$baseGrowth = [int][regex]::Match((Probe 0 "production|timed|$bed"), 'timed=(\d+) auto=True').Groups[1].Value
Set-ProductionRule ProductionSpeedBonuses 1
$boostedGrowth = [int][regex]::Match((Probe 0 "production|timed|$bed"), 'timed=(\d+) auto=True').Groups[1].Value
Check ($baseGrowth -gt 0 -and $boostedGrowth -eq $baseGrowth * 2) 'A growing crop advances twice as far at the 100% farming bonus'
Probe 0 "garden|advance|$bed|9999" | Out-Null
Check (Wait-Production { Shared-Production 'Farming=251:100' }) 'The ripe crop adds one farming credit on both PCs'

Probe 0 'audit-craft|anchor|none' | Out-Null
$lumber = [regex]::Match((Probe 0 'audit-craft|fixture|woodworking_workbench_1=wooden_plank'), '(?m)^([a-f0-9-]{36})\twoodworking_workbench_1\t').Groups[1].Value
Check ($lumber -and (Wait-Production { (Probe 1 "work-progress|state|$lumber") -match 'type=woodworking_workbench_1' })) 'Both copies load the woodworking bench'
Probe 0 "audit-craft|learn|$lumber=wooden_plank" | Out-Null
Check ((Probe 0 "audit-craft|start|$lumber=wooden_plank") -match 'Started') 'A native plank recipe starts'
Probe 0 "production|manual|$lumber|100" | Out-Null
Check (Wait-Production { Shared-Production 'Boards=[1-9]\d*:0' }) 'The completed woodworking batch counts its planks on both PCs'

Probe 0 "reliability-near|$pit" | Out-Null
Start-Sleep -Seconds 2
$digger = [regex]::Match((Probe 0 'audit-craft|fixture|sand_zombie_crafter=sand_zombie_craft'), '(?m)^([a-f0-9-]{36})\tsand_zombie_crafter\t').Groups[1].Value
Check ($digger -and (Wait-Production { (Probe 1 "audit-town|near|$digger") -match "(?m)^Near $digger\b" })) 'Both copies load the dedicated zombie sand station'
foreach ($peer in 0,1) { Probe $peer "audit-craft|learn|$digger=sand_zombie_craft" | Out-Null }
Probe 0 "audit-town|near|$digger" | Out-Null
Probe 0 "audit-special|zombie-storage|$digger|sand_zombie_craft" | Out-Null
Probe 0 "audit-special|zombie-seed|$digger" | Out-Null
Probe 0 "audit-special|interact|$digger" | Out-Null
Check (Wait-Production { (Probe 0 "audit-special|zombie-state|$digger") -match 'job=sand_zombie_craft' }) 'The zombie starts its dedicated native sand job'
Probe 0 "audit-special|zombie-finish|$digger" | Out-Null
Check (Wait-Production { Shared-Production 'Sand=(?:29|[3-9]\d):21' }) 'The dedicated zombie sand output raises the same shared sand total'

if (Get-Command Restart-AchievementGuest -ErrorAction SilentlyContinue) {
    Restart-AchievementGuest
    Check (Wait-Production { Shared-Production 'Sand=(?:29|[3-9]\d):21.*Boards=[1-9]\d*:0' }) 'The guest rejoins with production totals and customized rates intact'
}
