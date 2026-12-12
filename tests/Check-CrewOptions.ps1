function Wait-Crew([int]$Seconds, [scriptblock]$CheckState) {
    $until = [datetime]::UtcNow.AddSeconds($Seconds)
    do {
        if (& $CheckState) { return $true }
        Start-Sleep -Milliseconds 250
    } while ([datetime]::UtcNow -lt $until)
    return $false
}
function Set-CrewRule([string]$Option, [int]$Value) {
    Check ((Probe 0 "world-option|$Option|$Value") -match 'set=True') "Host sets $Option to $Value"
    Check (Wait-Crew 8 { (Probe 1 "world-option|$Option") -match "(?m)=$Value$" }) "Guest receives $Option at $Value"
}
function Parse-Value([string]$Report, [string]$Key) {
    $m = [regex]::Match($Report, "$Key=(\d+)")
    if (!$m.Success) { throw "Could not read $Key from $Report" }
    return [int]$m.Groups[1].Value
}
function Count-Player([int]$Peer, [string]$Item) { Parse-Value (Probe $Peer "count|$Item") 'player' }
function Count-World([string]$Item) {
    $count = Probe 0 "count|$Item"
    $ground = [int][regex]::Match((Probe 0 "drop-count|$Item"), '=(\d+)').Groups[1].Value
    return (Parse-Value $count 'player') + (Parse-Value $count 'containers') + $ground + (Count-Player 1 $Item)
}
function Schedule([string]$HostCommand,[string]$GuestCommand) {
    $at = [datetime]::UtcNow.AddSeconds(3).Ticks
    Probe 0 "at|$at|$HostCommand" | Out-Null
    Probe 1 "at|$at|$GuestCommand" | Out-Null
    Start-Sleep -Seconds 4
}
function Both([string]$Command, [string]$Pattern) {
    (Probe 0 $Command) -match $Pattern -and (Probe 1 $Command) -match $Pattern
}

$rules = @{'HelpWithWork'=1; 'CrewOrders'=1; 'ShopStockIncrease'=100; 'PartyBattleDifficulty'=1; 'CrewMorgue'=1; 'CrewMeals'=1}
foreach ($option in $rules.Keys) {
    Check (Both "world-option|$option" '(?m)=0$') "$option defaults to Off on both copies"
    Check ((Probe 1 "world-option|$option|$($rules[$option])") -match 'set=False') "Guest cannot change $option"
}
$failures = [Collections.Generic.List[string]]::new()
$scenarios = [ordered]@{
    'Shop stock' = {
        $line = [regex]::Match((Probe 0 'crew-options|find-vendor'), '(?m)^SHOP (\S+) (\S+) ([1-9]\d*)').Groups
        $vendor, $item, $base = $line[1].Value, $line[2].Value, [int]$line[3].Value
        Check ($base -gt 0) 'The private save has an ordinary vendor seed'
        Check ((Probe 0 "crew-options|restock|$vendor|$item") -match "base=$base target=$base ") 'Off uses the native restock target'
        Set-CrewRule ShopStockIncrease 100
        Check ((Probe 0 "crew-options|restock|$vendor|$item") -match "base=$base target=$($base * 2) ") '100 percent per extra player doubles the two-player restock target'
        Probe 0 "vendor-stock|$vendor|$item|$base" | Out-Null
        $count = Parse-Value (Probe 0 "crew-options|restock|$vendor|$item|run") 'stock'
        Check ($count -gt $base -and (Wait-Crew 12 { (Probe 1 "vendor-stock|$vendor|$item") -match "count=$count " })) 'One native bank restock grows the stock and shares the same count'
    }
    'Town orders' = {
        Set-CrewRule CrewOrders 1
        Check (Wait-Crew 10 { (Probe 1 'crew-options|board') -match 'Day=[1-9]' }) 'The guest receives the current board'
        Probe 0 'setres|happiness|0' | Out-Null
        $happy = [double][regex]::Match((Probe 0 'resource|happiness'), '=([\d.]+)').Groups[1].Value
        Schedule 'crew-options|request|order' 'crew-options|request|order'
        Check (Wait-Crew 12 { Both 'crew-options|board' 'Order=[1-9]\d* Keepers=2 First=0 Second=0 Third=0 Finished=0' }) 'Competing start buttons create one order sized for two players'
        $day = Parse-Value (Probe 0 'crew-options|board') 'Order'
        $goods = if ($day % 2) { 'flour','beet','fillet_fish_sea' } else { 'bread','carrot','fillet_fish_river' }
        foreach ($peer in 0,1) { Probe $peer "give|$($goods[0])|4" | Out-Null }
        $initial = (Count-Player 0 $goods[0]) + (Count-Player 1 $goods[0])
        Schedule "crew-options|contribute|order:$day|$($goods[0])|4" "crew-options|contribute|order:$day|$($goods[0])|4"
        Check (Wait-Crew 12 { (Both 'crew-options|board' 'First=4 Second=0 Third=0') -and
            ((Count-Player 0 $goods[0]) + (Count-Player 1 $goods[0])) -eq ($initial-4) }) 'Concurrent contributions credit just what the order needs and refund excess items'
        Probe 1 "give|$($goods[1])|4" | Out-Null
        Probe 0 "give|$($goods[2])|2" | Out-Null
        Probe 1 "crew-options|contribute|order:$day|$($goods[1])|4" | Out-Null
        Probe 0 "crew-options|contribute|order:$day|$($goods[2])|2" | Out-Null
        Check (Wait-Crew 12 { Both 'crew-options|board' 'First=4 Second=4 Third=2 Finished=[1-9]\d* ' }) 'Both keepers contribute and see the finished order'
        Check ((Probe 0 'resource|happiness') -match "=$($happy+2)\b") 'The shared town reward is issued once'
    }
    'Crew meals' = {
        Set-CrewRule CrewMeals 1
        foreach ($peer in 0,1) {
            Probe $peer 'teleport-wgo|tp_RT_home_exit' | Out-Null
            Check (Wait-Crew 16 { (Probe $peer 'crew-options|home') -match 'eligible=True' }) "Keeper $peer reaches the meal area at home"
            Probe $peer 'rest-energy|0.25' | Out-Null
        }
        $day = Parse-Value (Probe 0 'crew-options|board') 'Day'
        Probe 1 'give|bread|2' | Out-Null
        $bread = Count-Player 1 'bread'
        Probe 1 "crew-options|contribute|meal:$day|bread|2" | Out-Null
        Check (Wait-Crew 12 { (Both 'crew-options|board' 'Supplied=2 Served=0 Seats=2') -and
            (Count-Player 1 'bread') -eq ($bread-2) }) 'A guest serves two real bread from their bag to the shared table'
        Schedule 'crew-options|request|meal' 'crew-options|request|meal'
        Check (Wait-Crew 12 { Both 'crew-options|board' 'Supplied=2 Served=2 Seats=2 MealOwed=True' }) 'Each keeper claims one of the two servings'
        $energy = @(0,1 | ForEach-Object { ((Probe $_ 'crew-options|energy') -split "`n")[-1].Trim() })
        foreach ($i in 0,1) {
            $points = [regex]::Match($energy[$i], 'ENERGY ([\d.]+)/([\d.]+)')
            Check ($points.Success -and [math]::Abs([double]$points.Groups[1].Value / [double]$points.Groups[2].Value - 0.5) -lt 0.01) "Keeper $i restores one quarter of maximum energy"
            Probe $i 'crew-options|request|meal' | Out-Null
        }
        Check ((Probe 0 'crew-options|energy') -match [regex]::Escape($energy[0]) -and
            (Probe 1 'crew-options|energy') -match [regex]::Escape($energy[1])) 'A repeat claim cannot restore energy again'
    }
    'Morgue' = {
        $before = Probe 0 'crew-options|morgue|regular'
        Set-CrewRule CrewMorgue 1
        $new = Probe 0 'crew-options|morgue|regular'
        $cap = Parse-Value $new 'capacity'
        $occupied = Parse-Value $new 'bodies'
        $original = Parse-Value $before 'count'
        Check ((Parse-Value $new 'count') -eq [math]::Max($original, [math]::Min($cap-$occupied, $original+1))) 'The native delivery scales only into available morgue space'
        Check ((Parse-Value (Probe 0 'crew-options|morgue|tutorial') 'count') -eq $original) 'The opening delivery keeps its native amount'
        Check ((Parse-Value (Probe 0 'crew-options|morgue|regular|extra-capacity') 'count') -eq ($original+1)) 'A regular delivery uses the extra slot with two players'
    }
    'Active work' = {
        Probe 0 'teleport-wgo|tp_RT_home_enter' | Out-Null
        Start-Sleep -Seconds 2
        $horse = [regex]::Match((Probe 0 'repair-fixture|sawhorse'), 'REPAIR ([a-f0-9-]+)').Groups[1].Value
        Check ($horse -and (Wait-Crew 10 { Both "work-progress|state|$horse" 'type=sawhorse' })) 'Both copies load the same sawhorse'
        foreach ($peer in 0,1) {
            Probe $peer "reliability-near|$horse" | Out-Null
            Probe $peer "work-progress|equip|$horse" | Out-Null
            Probe $peer "work-progress|recipe|$horse|flitch|learn" | Out-Null
            Probe $peer "work-progress|qualify|$horse|flitch" | Out-Null
            Probe $peer 'rest-energy|1' | Out-Null
        }
        Probe 1 'profile-upload-now' | Out-Null
        $recipe = Probe 0 "work-progress|recipe|$horse|flitch"
        $yield = Parse-Value ($recipe -replace 'output=flitch:', 'yield=') 'yield'
        $finishedBefore = Count-World 'flitch'
        Probe 0 "work-progress|stock|$horse|wood|1" | Out-Null
        Check ((Probe 0 "work-progress|start|$horse|flitch|use-stock") -match 'start=True') 'The host starts one native production job with one log'
        Check (Wait-Crew 10 { Both "work-progress|state|$horse" 'recipe=flitch ticks=0/5' }) 'The shared job starts with five work ticks'
        Probe 0 "crew-options|extend-work|$horse" | Out-Null
        Check (Wait-Crew 10 { Both "work-progress|state|$horse" 'recipe=flitch ticks=0/30' }) 'Both displays receive the longer test job'
        $solo = Probe 0 "crew-options|work|$horse"
        $damage = Parse-Value $solo 'damage'
        Check ($solo -match "ticks=$damage/30 energy=(?!0\.00)\d+\.\d+ damage=$damage eligible=True" -and $damage -gt 0) 'One working keeper spends energy and adds their own tool ticks'
        Set-CrewRule HelpWithWork 1
        Schedule "crew-options|work|$horse" "crew-options|work|$horse"
        $hitValues = foreach ($p in $paths) {
            $resultFile = Join-Path $p 'BepInEx/GK2Coop.Probe.command.result'
            $pattern = "(?m)^crew-options\|work\|$horse\r?\nCREW-WORK ticks=\d+/30 energy=(?!0\.00)\d+\.\d+ damage=([1-9]\d*)"
            Check (Wait-Crew 12 { (Get-Content -LiteralPath $resultFile -Raw) -match $pattern }) 'This keeper spent energy for their own work' | Out-Host
            [int][regex]::Match((Get-Content -LiteralPath $resultFile -Raw), $pattern).Groups[1].Value
        }
        $combined = $damage + $hitValues[0] + $hitValues[1]
        Check (Wait-Crew 12 { Both "work-progress|state|$horse" "recipe=flitch ticks=$combined/30" }) 'Both keepers add their tool ticks to the same job in one work cycle'
        for ($i = 0; $i -lt 12; $i++) {
            if ((Probe 0 "work-progress|state|$horse") -match 'recipe=none') { break }
            Probe 0 "crew-options|work|$horse" | Out-Null
            Probe 1 "crew-options|work|$horse" | Out-Null
        }
        Check (Wait-Crew 15 { Both "work-progress|state|$horse" 'recipe=none' }) 'Both players finish the one production job'
        Check ((Count-World 'flitch') -eq ($finishedBefore+$yield)) 'The workshop creates only the native batch'
    }
    'Battle' = {
        Set-CrewRule PartyBattleDifficulty 1
        $place = [regex]::Match((Probe 1 'where'), 'scene=(\S+)').Groups[1].Value.Trim()
        Probe 0 'fight-start|fight_AR4_1' | Out-Null
        Check (Wait-Crew 12 { (Probe 1 'crew-options|battle') -match 'invite=True' }) 'The later arena offers the guest a choice'
        Probe 1 'crew-options|battle|stay' | Out-Null
        Check (Wait-Crew 25 { (Probe 0 'crew-options|battle') -match 'hp=100 active=True' }) 'The solo fight starts with baseline health after the guest declines'
        Check ((Probe 1 'crew-options|battle') -match "active=False here=$place") 'The guest remains outside the battle'
        $baseEnemies = @{}
        Check (Wait-Crew 20 {
            foreach ($line in ((Probe 0 'crew-options|enemies') -split "`n")) {
                if ($line -match '^ENEMY (\S+) max=(\d+)') { $baseEnemies[$Matches[1]] = [int]$Matches[2] }
            }
            $baseEnemies.Count -gt 0
        }) 'The solo fight spawns a native enemy with measurable health'
        Probe 0 'fight-stop|hard' | Out-Null
        Probe 0 'fight-start|fight_AR4_1' | Out-Null
        Check (Wait-Crew 12 { (Probe 1 'crew-options|battle') -match 'invite=True' }) 'The next attempt offers a new invitation'
        Probe 1 'crew-options|battle|join' | Out-Null
        Check (Wait-Crew 50 { (Probe 0 'crew-options|battle') -match 'hp=125 active=True' -and
            (Probe 1 'crew-options|battle') -match 'active=True' }) 'Two arrived participants lock the battle at 125 percent enemy health'
        Check (Wait-Crew 20 {
            foreach ($line in ((Probe 0 'crew-options|enemies') -split "`n")) {
                if ($line -match '^ENEMY (\S+) max=(\d+)' -and $baseEnemies.ContainsKey($Matches[1]) -and
                    [int]$Matches[2] -eq [Math]::Ceiling(1.25 * $baseEnemies[$Matches[1]])) { return $true }
            }
            return $false
        }) 'A spawned enemy uses the scaled maximum health'
        Probe 0 'fight-stop|hard' | Out-Null
    }
}
foreach ($entry in $scenarios.GetEnumerator()) {
    try { & $entry.Value }
    catch { $failures.Add("$($entry.Key) - $($_.Exception.Message)"); Write-Output $failures[-1] }
}
if ($failures.Count) { throw ($failures -join "`n") }
