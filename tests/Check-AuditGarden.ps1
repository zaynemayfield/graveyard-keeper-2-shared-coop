param([Parameter(Mandatory)][string]$EvidencePath, [switch]$Resume, [string[]]$ItemId,
    [switch]$BothFertilizerPlots, [Alias('PlotType')][string[]]$PlotTiers, [switch]$FertilizedHarvest)

$ErrorActionPreference = 'Stop'
$items = Import-Csv (Join-Path $EvidencePath 'gameplay-items-peer0.tsv') -Delimiter "`t" |
    Where-Object { ($_.seed -eq 'True' -or $_.fertilizer -eq 'True') -and (!$ItemId -or $_.id -in $ItemId) }
$report = Join-Path $EvidencePath $(if ($FertilizedHarvest) {'garden-combination-results.tsv'} elseif ($PlotTiers) {'garden-tier-results.tsv'} else {'garden-results.tsv'})
$cases = foreach ($item in $items) {
    $plotType = if ($item.id -match '^(grape_seed|hop_seed)') { 'vineyard_empty' } else { 'garden_empty' }
    [pscustomobject]@{ Item = $item; Plot = $plotType }
    foreach ($tier in $PlotTiers) {
        $family = $tier -replace '_\d+$',''
        if (($family -eq $plotType -or $item.fertilizer -eq 'True') -and $tier -ne $plotType) {
            [pscustomobject]@{ Item = $item; Plot = $tier }
        }
    }
    if ($BothFertilizerPlots -and $item.fertilizer -eq 'True' -and 'vineyard_empty' -notin $PlotTiers) {
        [pscustomobject]@{ Item = $item; Plot = 'vineyard_empty' }
    }
}
if ($PlotTiers) { $cases = $cases | Where-Object { $_.Plot -in $PlotTiers } }
if ($FertilizedHarvest) {
    $fertilizers = @($items | Where-Object fertilizer -eq 'True')
    $seedGroups = @($cases | Where-Object {$_.Item.seed -eq 'True'} | Group-Object Plot)
    if (!$fertilizers.Count -or !$seedGroups.Count) { throw 'The combination check needs seeds and fertilizers.' }
    $cases = foreach ($group in $seedGroups) {
        for ($i = 0; $i -lt [Math]::Max($group.Count, $fertilizers.Count); $i++) {
            [pscustomobject]@{ Plot=$group.Name; Item=$group.Group[$i % $group.Count].Item; Fertilizer=$fertilizers[$i % $fertilizers.Count].id }
        }
    }
}
if ($Resume -and (Test-Path -LiteralPath $report)) {
    $complete = @{}
    foreach ($row in (Import-Csv -LiteralPath $report -Delimiter "`t")) {
        if ($row.Pass -eq 'True') { $complete["$($row.Plot)=$($row.Id)=$($row.Fertilizer)"] = $true }
    }
    $cases = $cases | Where-Object { !$complete.ContainsKey("$($_.Plot)=$($_.Item.id)=$($_.Fertilizer)") }
}

function Garden-Probe([int]$peer, [string]$command) {
    $role = if ($peer -eq 0) { 'Host' } else { 'Client' }
    $reply = & (Join-Path $PSScriptRoot 'GameplayProbe/Invoke-Probe.ps1') -Peer $role -Command $command -TimeoutSeconds 20
    $payload = $reply.Substring($command.Length + 1).TrimEnd()
    if ($payload -match '(?m)^ERROR(?:\s|$)') { throw $payload }
    return $payload
}

function Wait-Garden([int]$seconds, [scriptblock]$check) {
    $deadline = (Get-Date).AddSeconds($seconds)
    do {
        if (& $check) { return $true }
        Start-Sleep -Milliseconds 250
    } while ((Get-Date) -lt $deadline)
    return $false
}

function Garden-Stock([string]$id) {
    $ownAndContainers = [regex]::Match((Garden-Probe 0 "count|$id"), 'player=(\d+) containers=(\d+)')
    $guestBag = [regex]::Match((Garden-Probe 1 "count|$id"), 'player=(\d+)')
    $ground = [regex]::Match((Garden-Probe 0 "drop-count|$id"), '=(\d+)')
    return [int]$ownAndContainers.Groups[1].Value + [int]$ownAndContainers.Groups[2].Value +
        [int]$guestBag.Groups[1].Value + [int]$ground.Groups[1].Value
}

$anchors = @(foreach ($peer in 0,1) {
    $coordinates = [regex]::Match((Garden-Probe $peer 'where'), '^WHERE ([\-\d.]+) ([\-\d.]+) ')
    if (!$coordinates.Success) { throw 'Could not read the private garden test position.' }
    "$($coordinates.Groups[1].Value)|$($coordinates.Groups[2].Value)"
})
Garden-Probe 0 'party-talent-value|talent_green|10' | Out-Null
Garden-Probe 0 'world-option|InventorySlots|80' | Out-Null
Start-Sleep -Milliseconds 1250
$index = 0
foreach ($case in $cases) {
    $item = $case.Item
    $plotType = $case.Plot
    $starter = $index % 2
    $index++
    $finisher = 1 - $starter
    foreach ($peer in 0,1) { Garden-Probe $peer "body-to|$($anchors[$peer])" | Out-Null }
    $placement = Garden-Probe 0 "repair-fixture|$plotType"
    $plot = [regex]::Match($placement, 'REPAIR ([0-9a-f-]+)').Groups[1].Value
    if (!$plot) { throw "Could not place $plotType." }
    $readyForInput = Wait-Garden 7 { (Garden-Probe 1 "garden|state|$plot") -match "type=$plotType " }
    if (!$readyForInput) { throw "The guest did not load $plotType." }
    foreach ($peer in 0,1) {
        Garden-Probe $peer "garden|slots|$plot|3" | Out-Null
        Garden-Probe $peer "garden|prepare|$plot|$($item.id)" | Out-Null
        Garden-Probe $peer "garden|position|$plot" | Out-Null
    }
    Start-Sleep -Milliseconds 600
    $fertilizerApplied = $false
    if ($case.Fertilizer) {
        $fertilizer = $case.Fertilizer
        $beforeFertilizer = [regex]::Match((Garden-Probe $finisher "count|$fertilizer"), 'player=(\d+)').Groups[1].Value
        $application = Garden-Probe $finisher "garden|use|$plot|$fertilizer|supply"
        $fertilizerPerk = [regex]::Escape(($fertilizer -replace '^fertilizer:', 'perk_fertilize_')) + '@1'
        $fertilizerApplied = $application -match 'used=True.*supplied=1\b' -and (Wait-Garden 8 {
            $state = Garden-Probe 0 "garden|state|$plot"
            $state -match $fertilizerPerk -and $state -ceq (Garden-Probe 1 "garden|state|$plot") -and
                (Garden-Probe $finisher "count|$fertilizer") -match "player=$beforeFertilizer\b"
        })
    }
    $beforeItem = [regex]::Match((Garden-Probe $starter "count|$($item.id)"), 'player=(\d+)').Groups[1].Value
    $native = Garden-Probe $starter "garden|use|$plot|$($item.id)|supply"
    $expected = if ($item.seed -eq 'True') { 'phase=GardenPlanting' } else { 'perk_fertilize_\S+@1' }
    $applied = $native -match 'used=True' -and (Wait-Garden 8 {
        $scene = Garden-Probe 0 "garden|state|$plot"
        $scene -match $expected -and $scene -ceq (Garden-Probe 1 "garden|state|$plot")
    })
    if ($applied) {
        $applied = Wait-Garden 5 {
            (Garden-Probe $starter "count|$($item.id)") -match "player=$beforeItem\b"
        }
    }
    $final = $false
    $yieldInfo = ''
    $growthRecipe = ''
    $growthObject = ''
    $sharedGrowth = $false
    if ($applied -and $item.seed -eq 'True') {
        for ($tick = 0; $tick -lt 18; $tick++) {
            if ((Garden-Probe 0 "garden|state|$plot") -match 'phase=GardenGrowing') { break }
            Garden-Probe $finisher "garden|swing|$plot" | Out-Null
        }
        $grown = Garden-Probe 0 "garden|state|$plot"
        $growthMatch = [regex]::Match($grown, 'type=(\S+) craft=(\S+) phase=GardenGrowing')
        if ($growthMatch.Success) {
            $growthObject = $growthMatch.Groups[1].Value
            $growthRecipe = $growthMatch.Groups[2].Value
            $sharedGrowth = Wait-Garden 5 {
                (Garden-Probe 1 "garden|state|$plot") -match "type=$([regex]::Escape($growthObject)) craft=$([regex]::Escape($growthRecipe)) phase=GardenGrowing"
            }
        }
        for ($step = 0; $step -lt 12 -and $grown -match 'phase=GardenGrowing'; $step++) {
            $grown = Garden-Probe 0 "garden|advance|$plot|9999"
        }
        if ($grown -match 'type=\S+_ready' -and (Wait-Garden 8 { (Garden-Probe 1 "garden|state|$plot") -ceq $grown })) {
            $yieldInfo = [regex]::Match($grown, 'bag=(.*?) hp=').Groups[1].Value
            $contents = @([regex]::Matches($yieldInfo, '([\w:]+)x(\d+)') |
                ForEach-Object { $_.Groups[1].Value } | Sort-Object -Unique)
            $payout = @{}
            foreach ($id in $contents) { $payout[$id] = Garden-Stock $id }
            $stand = Garden-Probe $finisher "work-progress|stand|$plot"
            if ($stand -match "selected=$plot control=True") {
                for ($attempt = 0; $attempt -lt 3; $attempt++) {
                    Garden-Probe $finisher 'hold-action|4' | Out-Null
                    if (Wait-Garden 4 { (Garden-Probe 0 "garden|state|$plot") -match "type=$plotType " }) { break }
                }
                $final = $contents.Count -gt 0 -and (Wait-Garden 10 {
                    (Garden-Probe 0 "garden|state|$plot") -match "type=$plotType " -and
                    (Garden-Probe 1 "garden|state|$plot") -match "type=$plotType "
                })
                if ($final) {
                    $final = Wait-Garden 8 {
                        $different = @($contents | Where-Object { (Garden-Stock $_) -ne $payout[$_] })
                        $different.Count -eq 0
                    }
                }
            }
        }
    } elseif ($applied) {
        $final = $true
    }
    $row = [ordered]@{
        Id = $item.id; Plot = $plotType; Starter = $starter; Applied = $applied; Yield = $yieldInfo; Pass = $final
        NativeResult = $native
        GrowthObject = $growthObject; GrowthRecipe = $growthRecipe; SharedGrowth = $sharedGrowth
    }
    if ($case.Fertilizer) {
        $row.Fertilizer = $case.Fertilizer
        $row.FertilizerApplied = $fertilizerApplied
        $row.FertilizerResult = $application
        $row.Pass = $final -and $fertilizerApplied
    }
    [pscustomobject]$row | Export-Csv -LiteralPath $report -Delimiter "`t" -NoTypeInformation -Append -Encoding UTF8
    "$($item.id) $($case.Fertilizer) applied=$applied pass=$($row.Pass)"
    Garden-Probe 0 "audit-harvest|remove-fixture|$plot" | Out-Null
}
