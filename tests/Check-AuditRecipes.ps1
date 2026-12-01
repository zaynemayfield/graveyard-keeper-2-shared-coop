param(
    [Parameter(Mandatory)][string]$EvidencePath,
    [ValidateRange(0,2000)][int]$Limit = 0,
    [string[]]$Station,
    [string[]]$Recipe,
    [string]$Checklist,
    [ValidateRange(1,300)][float]$TimeStep = 1,
    [ValidateRange(1,12)][int]$BatchSize = 4,
    [switch]$GuestFirst,
    [switch]$WorldRepairs,
    [switch]$WorldRefills,
    [switch]$Resume,
    [switch]$UntestedOnly,
    [switch]$VerifyAccounting,
    [hashtable]$FixtureTags = @{}
)

$ErrorActionPreference = 'Stop'
$objectTypes = @{}
foreach ($definition in (Import-Csv (Join-Path $EvidencePath 'gameplay-objects-peer0.tsv') -Delimiter "`t")) {
    $objectTypes[$definition.id] = $definition.interaction
}
$catalog = @(Import-Csv (Join-Path $EvidencePath 'gameplay-recipes-peer0.tsv') -Delimiter "`t" |
    Where-Object {
        $regularStation = $objectTypes[$_.station] -in 'Craft','Work'
        $repairStation = $objectTypes[$_.station] -in 'Craft','Work','None','CustomInteraction','WellUpgrade'
        $eligible = if ($WorldRefills) {
            $repairStation -and $_.replace -and $_.auto -eq 'True' -and !$_.script
        } elseif ($WorldRepairs) {
            $repairStation -and $_.replace -and $_.auto -eq 'False' -and !$_.script
        } else { $regularStation -and !$_.replace -and !$_.script }
        $eligible -and $_.autopsy -eq 'False' -and $_.instant -eq 'False' -and
            (!$Station -or $_.station -in $Station) -and (!$Recipe -or $_.id -in $Recipe)
    })
if ($Checklist) {
    $open = @{}
    foreach ($row in (Import-Csv -LiteralPath $Checklist -Delimiter "`t" | Where-Object {
        $_.Category -eq 'Recipe' -and ($_.Status -in 'Investigate','Pending' -or ($VerifyAccounting -and $_.Status -eq 'Partial'))
    })) { $open["$($row.Context)=$($row.Id)"] = $true }
    $catalog = @($catalog | Where-Object { $open.ContainsKey("$($_.station)=$($_.id)") })
}
$report = Join-Path $EvidencePath $(if ($VerifyAccounting) {'recipe-accounting-results.tsv'} else {'recipe-lifecycle-results.tsv'})
if (($Resume -or $UntestedOnly) -and (Test-Path -LiteralPath $report)) {
    $complete = @{}
    foreach ($row in (Import-Csv -LiteralPath $report -Delimiter "`t")) {
        if ($UntestedOnly -or $row.Status -in 'Lifecycle matched','Pass') { $complete["$($row.Station)=$($row.Id)"] = $true }
    }
    $catalog = @($catalog | Where-Object { !$complete.ContainsKey("$($_.station)=$($_.id)") })
}
if ($Limit) { $catalog = @($catalog | Select-Object -First $Limit) }

function Recipe-Rows([int]$peer, [string]$command, [string]$key) {
    $role = if ($peer -eq 0) { 'Host' } else { 'Client' }
    $reply = & (Join-Path $PSScriptRoot 'GameplayProbe/Invoke-Probe.ps1') -Peer $role -Command $command -TimeoutSeconds 18
    $payload = $reply.Substring($command.Length + 1).TrimEnd()
    if ($payload -match '(?m)^ERROR(?:\s|$)') { throw $payload }
    $rows = @{}
    foreach ($row in ($payload | ConvertFrom-Csv -Delimiter "`t")) {
        $id = if ($key -eq 'recipe') { "$($row.station)=$($row.recipe)" } else { $row.$key }
        if ($id) { $rows[$id] = $row }
    }
    return $rows
}

function Recipe-State([string]$jobs) {
    $first = Recipe-Rows 0 "audit-craft|state|$jobs" object
    $second = Recipe-Rows 1 "audit-craft|state|$jobs" object
    return @($first, $second)
}

function Add-Amounts([hashtable]$target, [string]$amounts, [int]$sign = 1) {
    foreach ($amount in $amounts -split ',' | Where-Object { $_ }) {
        $split = $amount.LastIndexOf(':')
        if ($split -le 0) { throw "Malformed recipe receipt $amount" }
        $id = $amount.Substring(0, $split)
        $target[$id] = [int]$target[$id] + $sign * [int]$amount.Substring($split + 1)
    }
}

function Receipt-Movement($before, $after, [hashtable]$expected, [int]$owner) {
    $other = 1 - $owner
    foreach ($id in $expected.Keys | Sort-Object) {
        $ownerBag = [int]$after[$owner][$id].bag - [int]$before[$owner][$id].bag
        $otherBag = [int]$after[$other][$id].bag - [int]$before[$other][$id].bag
        $hostWorld = [int]$after[0][$id].shared - [int]$before[0][$id].shared
        $guestWorld = [int]$after[1][$id].shared - [int]$before[1][$id].shared
        if ($hostWorld -ne $guestWorld -or $hostWorld + $ownerBag + $otherBag -ne $expected[$id]) {
            "${id}:expected=$($expected[$id])/world=$hostWorld,$guestWorld/bags=$ownerBag,$otherBag"
        }
    }
}

foreach ($peer in 0,1) { $null = Recipe-Rows $peer 'audit-craft|anchor|none' object }
$null = Recipe-Rows 0 'world-option|InventorySlots|80' object
Start-Sleep -Milliseconds 1250
for ($offset = 0; $offset -lt $catalog.Count; $offset += $batchSize) {
    $batch = $catalog[$offset..([Math]::Min($offset + $batchSize, $catalog.Count) - 1)]
    $starter = if ($WorldRefills) { 0 } else { [int](($offset / $batchSize + [int][bool]$GuestFirst) % 2) }
    $finisher = 1 - $starter
    $definitions = @($batch | ForEach-Object {
        $tag = $FixtureTags[$_.station]
        if ($tag) { "$($_.station)=$($_.id)=$tag" } else { "$($_.station)=$($_.id)" }
    })
    $fixtures = Recipe-Rows 0 "audit-craft|fixture|$($definitions -join ';')" recipe
    $placed = @($fixtures.Values | Where-Object result -eq Placed)
    $placedJobs = @($placed | ForEach-Object { "$($_.object)=$($_.recipe)" })
    $jobs = $placedJobs
    if ($placedJobs.Count -and $VerifyAccounting) {
        $placementDeadline = (Get-Date).AddSeconds(8)
        do {
            $guestPlacement = Recipe-Rows 1 "audit-craft|state|$($placedJobs -join ';')" object
            $unreceived = @($placed | Where-Object { $guestPlacement[$_.object].result -ne 'Present' })
            if (!$unreceived.Count) { break }
            Start-Sleep -Milliseconds 250
        } while ((Get-Date) -lt $placementDeadline)
        foreach ($fixture in $unreceived) { $fixture.result = 'Guest did not receive fixture' }
        $jobs = @($placed | Where-Object result -eq Placed | ForEach-Object { "$($_.object)=$($_.recipe)" })
    }
    if (!$jobs.Count -and !$VerifyAccounting) { throw 'The game did not place any recipe stations.' }
    $allJobs = $jobs -join ';'
    $null = Recipe-Rows $starter 'audit-drops|clear-fixture-bag|none' object
    foreach ($peer in 0,1) { $null = Recipe-Rows $peer "audit-craft|learn|$allJobs" object }
    $null = Recipe-Rows 0 "audit-craft|stock|$allJobs" object
    $null = Recipe-Rows $finisher "audit-craft|qualify|$allJobs" object
    Start-Sleep -Milliseconds 650
    if ($VerifyAccounting) {
        $null = Recipe-Rows 0 "audit-craft|arm-receipts|$allJobs" object
        $null = Recipe-Rows $starter "audit-craft|supply|$allJobs" object
        $initialBalance = @(0,1 | ForEach-Object { Recipe-Rows $_ 'audit-craft|balance|none' id })
    }
    $startCommand = if ($VerifyAccounting) {'start-accounted'} else {'start'}
    $started = Recipe-Rows $starter "audit-craft|$startCommand|$allJobs" object
    $afterStart = Recipe-State $allJobs
    $startLimit = (Get-Date).AddSeconds(6)
    do {
        $waiting = @($started.Values | Where-Object {
            !$WorldRefills -and $_.result -eq 'Started' -and
            ($afterStart[0][$_.object].active -ne $_.recipe -or $afterStart[1][$_.object].active -ne $_.recipe)
        })
        if (!$waiting.Count) { break }
        Start-Sleep -Milliseconds 250
        $afterStart = Recipe-State $allJobs
    } while ((Get-Date) -lt $startLimit)
    $withProgress = @($afterStart[0].Clone(), $afterStart[1].Clone())
    $stalledTicks = 0
    for ($tick = 0; $tick -lt 16; $tick++) {
        $beforeStep = if ($tick -eq 0) { $afterStart } else { $current }
        $activeJobs = @($jobs | Where-Object {
            $parts = $_.Split('=')
            $beforeStep[0][$parts[0]].active -ceq $parts[1]
        })
        if (!$activeJobs.Count) { break }
        $active = $activeJobs -join ';'
        $timeCommand = if ($TimeStep -eq 1) { "audit-craft|advance-timed|$active" } else { "audit-craft|advance-timed|$active|$TimeStep" }
        $null = Recipe-Rows 0 $timeCommand object
        $hits = if ($tick -eq 0) { 1 } else { 4 }
        if (!$WorldRefills) { $null = Recipe-Rows $finisher "audit-craft|work|$active|$hits" object }
        $current = Recipe-State $allJobs
        $progressed = $false
        foreach ($row in $fixtures.Values | Where-Object result -eq Placed) {
            if ($current[0][$row.object].active -ne $beforeStep[0][$row.object].active -or
                $current[0][$row.object].status -ne $beforeStep[0][$row.object].status -or
                $current[0][$row.object].ticks -ne $beforeStep[0][$row.object].ticks) {
                $progressed = $true
            }
            if ($current[0][$row.object].active -eq $row.recipe -and [int]$current[0][$row.object].ticks -gt 0) {
                $withProgress[0][$row.object] = $current[0][$row.object]
                $withProgress[1][$row.object] = $current[1][$row.object]
            }
        }
        $stalledTicks = if ($progressed) { 0 } else { $stalledTicks + 1 }
        if ($stalledTicks -ge 2) { break }
    }
    Start-Sleep -Milliseconds 650
    $finished = Recipe-State $allJobs
    if ($VerifyAccounting) {
        $receipts = Recipe-Rows 0 'audit-craft|receipts|none' object
        $movements = @{}
        foreach ($record in $receipts.Values) {
            Add-Amounts $movements $record.expected -1
            Add-Amounts $movements $record.stationCost -1
            Add-Amounts $movements $record.output
        }
        $deadline = (Get-Date).AddSeconds(4)
        do {
            $finalBalance = @(0,1 | ForEach-Object { Recipe-Rows $_ 'audit-craft|balance|none' id })
            $differences = @(Receipt-Movement $initialBalance $finalBalance $movements $starter)
            if (!$differences.Count) { break }
            Start-Sleep -Milliseconds 150
        } while ((Get-Date) -lt $deadline)
        $checkedBatch = $receipts.Count -eq $jobs.Count -and @($receipts.Values | Where-Object {
            $_.starts -ne '1' -or $_.finishes -ne '1' -or $_.expected -cne $_.paid -or $_.specialTransfer -eq 'True'
        }).Count -eq 0 -and !$differences.Count
    }
    $results = foreach ($entry in $batch) {
        $fixture = $fixtures["$($entry.station)=$($entry.id)"]
        $id = $fixture.object
        $start = if ($id) { $started[$id] }
        $sawJob = $id -and $afterStart[0][$id].active -ceq $entry.id -and $afterStart[1][$id].active -ceq $entry.id
        $extension = $id -and $afterStart[0][$id].extension -eq 'True' -and $afterStart[1][$id].extension -eq 'True'
        $ended = $sawJob -and $extension -and !$finished[0][$id].active -and !$finished[1][$id].active -and
            $finished[0][$id].stock -ceq $finished[1][$id].stock
        if ($WorldRefills) {
            $ended = $start.result -eq 'Started' -and $finished[0][$id].station -ceq $entry.replace -and
                $finished[1][$id].station -ceq $entry.replace -and $finished[0][$id].stock -ceq $finished[1][$id].stock
        } elseif ($ended -and $WorldRepairs) {
            $ended = if ($entry.replace -eq '0') {
                $finished[0][$id].result -eq 'Missing' -and $finished[1][$id].result -eq 'Missing'
            } else {
                $finished[0][$id].station -ceq $entry.replace -and $finished[1][$id].station -ceq $entry.replace
            }
        }
        $record = [ordered]@{
            Station = $entry.station
            Id = $entry.id
            Starter = $starter
            Status = if ($ended) { 'Lifecycle matched' } else { 'Investigate' }
            Start = if ($start) { $start.result } else { $fixture.result }
            BothSawJob = [bool]$sawJob
            FirstIcon = if ($id) { "$($afterStart[0][$id].icon)/$($afterStart[1][$id].icon)" } else { '' }
            WorkTicks = if ($id) { "$($withProgress[0][$id].ticks)/$($withProgress[1][$id].ticks)" } else { '' }
            PayoutPreview = if ($start) { "$($start.preview):$($start.previewCount)" } else { '' }
            StarterImmediateDebits = $start.consumed
            BothSawExtension = [bool]$extension
            FinalState = if ($id) { "$($finished[0][$id].status)/$($finished[1][$id].status)" } else { '' }
            Mode = if ($WorldRefills) { 'World refill' } elseif ($WorldRepairs) { 'World repair' } else { 'Work' }
        }
        if ($VerifyAccounting) {
            $receipt = if ($id) { $receipts[$id] }
            $record.Status = if ($ended -and $checkedBatch) {'Pass'} elseif ($ended) {'Partial'} else {'Investigate'}
            $record.ReceiptStarts = $receipt.starts
            $record.ReceiptFinishes = $receipt.finishes
            $record.Expected = $receipt.expected
            $record.NativePaid = $receipt.paid
            $record.ExpectedStationCost = $receipt.stationCost
            $record.ExpectedOutput = $receipt.output
            $record.Delta = $differences -join '; '
            $record.BatchSize = $batch.Count
        }
        [pscustomobject]$record
    }
    $results | Export-Csv -LiteralPath $report -Delimiter "`t" -NoTypeInformation -Append -Encoding UTF8
    $null = Recipe-Rows 0 "audit-craft|remove-fixture|$($placedJobs -join ';')" object
    Write-Output ("Recipe batch {0}/{1}. {2} matched, {3} need review." -f ($offset + $batch.Count), $catalog.Count,
        @($results | Where-Object Status -in 'Lifecycle matched','Pass').Count,
        @($results | Where-Object Status -in 'Investigate','Partial').Count)
}
