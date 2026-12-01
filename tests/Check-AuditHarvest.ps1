param([Parameter(Mandatory)][string]$EvidencePath, [ValidateRange(0,1000)][int]$Limit = 0,
    [ValidateRange(1,8)][int]$BatchSize = 6, [string[]]$DefinitionId, [switch]$PlacedOnly, [switch]$Resume,
    [switch]$DelayHostView, [string]$Checklist, [switch]$VerifyYield, [switch]$RepeatRefill)

$ErrorActionPreference = 'Stop'
if ($RepeatRefill -and (!$VerifyYield -or $Resume)) {
    throw 'RepeatRefill requires VerifyYield and a fresh result file.'
}
if (!$Checklist) { $Checklist = Join-Path $EvidencePath 'gameplay-checklist.tsv' }
$catalog = @(Import-Csv $Checklist -Delimiter "`t" |
    Where-Object { $_.Category -eq 'Harvest object' -and (!$PlacedOnly -or $_.Context) -and (!$DefinitionId -or $_.Id -in $DefinitionId) } |
    Sort-Object @{ Expression = { [bool]$_.Context }; Descending = $true }, Id)
$resultPath = Join-Path $EvidencePath $(if ($VerifyYield) {'harvest-yield-results.tsv'} else {'harvest-progress-results.tsv'})
if ($Resume -and (Test-Path -LiteralPath $resultPath)) {
    $complete = @{}
    foreach ($record in (Import-Csv -LiteralPath $resultPath -Delimiter "`t")) {
        if ($record.Status -eq 'Pass') { $complete[$record.Id] = $true }
    }
    $catalog = @($catalog | Where-Object { !$complete.ContainsKey($_.Id) })
}
if ($Limit) { $catalog = @($catalog | Select-Object -First $Limit) }

function Harvest-Rows([int]$peer, [string]$command, [string]$key) {
    $role = if ($peer -eq 0) { 'Host' } else { 'Client' }
    $reply = & (Join-Path $PSScriptRoot 'GameplayProbe/Invoke-Probe.ps1') -Peer $role -Command $command -TimeoutSeconds 18
    $payload = $reply.Substring($command.Length + 1).TrimEnd()
    if ($payload -match '(?m)^ERROR(?:\s|$)') { throw $payload }
    $rows = @{}
    foreach ($row in ($payload | ConvertFrom-Csv -Delimiter "`t")) {
        if ($row.$key) { $rows[$row.$key] = $row }
    }
    return $rows
}

function Harvest-State([string]$ids) {
    $first = Harvest-Rows 0 "audit-harvest|state|$ids" object
    $second = Harvest-Rows 1 "audit-harvest|state|$ids" object
    return @($first, $second)
}

function Same-HarvestState($state, [string[]]$ids) {
    foreach ($id in $ids) {
        $hostGone = !$state[0][$id].definition -or ($state[0][$id].hp -eq '0' -and $state[0][$id].view -eq 'False')
        $guestGone = !$state[1][$id].definition -or ($state[1][$id].hp -eq '0' -and $state[1][$id].view -eq 'False')
        if ($hostGone -and $guestGone) { continue }
        if ($state[0][$id].hp -ne $state[1][$id].hp -or $state[0][$id].definition -ne $state[1][$id].definition) {
            return $false
        }
    }
    return $true
}

function Started-Harvest($before, $after) {
    $before.definition -and ($after.definition -ne $before.definition -or [int]$after.hp -lt [int]$before.hp -or
        [int]$after.deaths -gt 0)
}

function Same-HarvestResult($hostReceipt, $guestReceipt) {
    $hostReceipt -and $guestReceipt -and $hostReceipt.resultId -ceq $guestReceipt.resultId -and
        $hostReceipt.resultType -ceq $guestReceipt.resultType -and $hostReceipt.resultHp -eq $guestReceipt.resultHp -and
        $hostReceipt.resultView -eq $guestReceipt.resultView
}

function Drop-Signature($drop) {
    if (!$drop) { return 'Absent' }
    return "$($drop.id) x$($drop.count) $($drop.size)"
}

function Add-Amounts([hashtable]$counts, [string]$amounts) {
    foreach ($amount in $amounts -split ',' | Where-Object { $_ }) {
        $split = $amount.LastIndexOf(':')
        $key = $amount.Substring(0, $split)
        $counts[$key] = [int]$counts[$key] + [int]$amount.Substring($split+1)
    }
}

function Drop-Amounts($before, $after) {
    $counts = @{}
    foreach ($drop in $before.Values) { $counts[$drop.id] = [int]$counts[$drop.id] - [int]$drop.count }
    foreach ($drop in $after.Values) { $counts[$drop.id] = [int]$counts[$drop.id] + [int]$drop.count }
    return $counts
}

function Amount-String([hashtable]$counts) {
    ($counts.Keys | Sort-Object | Where-Object { $counts[$_] -ne 0 } | ForEach-Object { "${_}:$($counts[$_])" }) -join ','
}

function Invoke-HarvestCycle($batch, $fixtures, [string[]]$ids, [int]$starter, [int]$cycle, [int]$offset) {
    $finisher = 1 - $starter
    $firstFixture = $fixtures[$batch[0].Id]
    $dropQuery = if ($VerifyYield) {
        "audit-harvest|nearby-drops|$($firstFixture.world);$($firstFixture.x);$($firstFixture.y);$($firstFixture.z)"
    } else { 'audit-harvest|nearby-drops|none' }
    $beforeDrops = @((Harvest-Rows 0 $dropQuery drop), (Harvest-Rows 1 $dropQuery drop))
    $keyList = $ids -join ';'
    $before = Harvest-State $keyList
    if (!(Same-HarvestState $before $ids)) {
        Start-Sleep -Milliseconds 700
        $before = Harvest-State $keyList
    }
    $prep = @((Harvest-Rows 0 "audit-harvest|prepare|$keyList" object),
              (Harvest-Rows 1 "audit-harvest|prepare|$keyList" object))
    if ($VerifyYield) {
        $null = Harvest-Rows 0 "audit-harvest|arm-receipts|$keyList" object
        $null = Harvest-Rows 1 "audit-harvest|arm-receipts|$keyList" object
    }
    if ($DelayHostView) { $null = Harvest-Rows 0 "audit-harvest|delay-death-view|$keyList" object }
    Start-Sleep -Milliseconds 650
    $firstHits = Harvest-Rows $starter "audit-harvest|hit|$keyList" object
    $state = Harvest-State $keyList
    $settleBy = (Get-Date).AddSeconds(8)
    while ((!(Same-HarvestState $state $ids) -or ($VerifyYield -and @($ids | Where-Object {
        !(Started-Harvest $before[0][$_] $state[0][$_])
    }).Count -gt 0)) -and (Get-Date) -lt $settleBy) {
        Start-Sleep -Milliseconds 350
        $state = Harvest-State $keyList
    }
    $first = $state
    $done = @{}
    foreach ($id in $ids) {
        if ($before[0][$id].definition -and ($state[0][$id].definition -ne $before[0][$id].definition -or
            ($VerifyYield -and [int]$state[0][$id].deaths -gt 0))) { $done[$id] = $true }
    }
    $unworkedTicks = 0
    for ($tick = 0; $tick -lt 12 -and $done.Count -lt $ids.Count; $tick++) {
        $prior = $state
        $unfinished = @($ids | Where-Object { !$done.ContainsKey($_) -and $prep[$finisher][$_].result -like 'Prepared *' })
        $pending = @($unfinished | Where-Object {
            !$VerifyYield -or ($state[0][$_].definition -eq $before[0][$_].definition -and [int]$state[0][$_].hp -gt 0)
        })
        if ($VerifyYield -and !$pending.Count -and $unfinished.Count) {
            Start-Sleep -Milliseconds 300
            $state = Harvest-State $keyList
            foreach ($id in $unfinished) {
                if ([int]$state[0][$id].deaths -gt 0 -or $state[0][$id].definition -ne $before[0][$id].definition) {
                    $done[$id] = $true
                }
            }
            continue
        }
        if (!$pending.Count) { break }
        $null = Harvest-Rows $finisher "audit-harvest|hit|$($pending -join ';')" object
        $state = Harvest-State $keyList
        if (!(Same-HarvestState $state $ids)) {
            Start-Sleep -Milliseconds 550
            $state = Harvest-State $keyList
        }
        $changed = $false
        foreach ($id in $pending) {
            $current = $state[0][$id]
            if ($current.definition -ne $prior[0][$id].definition -or $current.hp -ne $prior[0][$id].hp) { $changed = $true }
            if ($before[0][$id].definition -and ($current.definition -ne $before[0][$id].definition -or
                $current.hp -gt $prior[0][$id].hp -or ($VerifyYield -and [int]$current.deaths -gt 0))) { $done[$id] = $true }
        }
        $unworkedTicks = if ($changed) { 0 } else { $unworkedTicks + 1 }
        if ($unworkedTicks -ge 2) { break }
    }
    $settleBy = (Get-Date).AddSeconds(8)
    while (!(Same-HarvestState $state $ids) -and (Get-Date) -lt $settleBy) {
        Start-Sleep -Milliseconds 350
        $state = Harvest-State $keyList
    }
    foreach ($id in $ids) {
        if ($before[0][$id].definition -and $state[0][$id].definition -ne $before[0][$id].definition) { $done[$id] = $true }
    }
    $settleBy = (Get-Date).AddSeconds($(if ($VerifyYield) { 8 } else { 5 }))
    do {
        $afterDrops = @((Harvest-Rows 0 $dropQuery drop), (Harvest-Rows 1 $dropQuery drop))
        $observedKeys = foreach ($peer in 0,1) {
            @($afterDrops[$peer].Keys) + @($beforeDrops[$peer].Keys) | Where-Object {
                (Drop-Signature $afterDrops[$peer][$_]) -cne (Drop-Signature $beforeDrops[$peer][$_])
            }
        }
        $newDropKeys = @($observedKeys | Sort-Object -Unique)
        $matchedDrops = @($newDropKeys | Where-Object {
            (Drop-Signature $afterDrops[0][$_]) -ceq (Drop-Signature $afterDrops[1][$_])
        })
        $dropsAgree = $newDropKeys.Count -eq $matchedDrops.Count
        if ($VerifyYield) {
            $receipts = @((Harvest-Rows 0 'audit-harvest|receipts|none' object),
                          (Harvest-Rows 1 'audit-harvest|receipts|none' object))
            $snapshotResults = @($receipts[0].Values | Where-Object {
                $_.resultId -and $_.resultType -ne $_.definition -and !$receipts[1][$_.object].resultId
            })
            if ($snapshotResults.Count) {
                # Some native replacements reach the guest through a complete object snapshot.
                $successors = Harvest-Rows 1 "audit-harvest|state|$($snapshotResults.resultId -join ';')" object
                foreach ($receipt in $snapshotResults) {
                    $seen = $successors[$receipt.resultId]
                    if (!$seen.definition) { continue }
                    $observed = $receipts[1][$receipt.object]
                    $observed.resultId = $seen.object
                    $observed.resultType = $seen.definition
                    $observed.resultView = $seen.view
                    $observed.resultHp = $seen.hp
                }
            }
            $nativeAmounts = @{}
            foreach ($receipt in $receipts[0].Values) { Add-Amounts $nativeAmounts $receipt.yield }
            $nativeText = Amount-String $nativeAmounts
            $hostAmounts = Drop-Amounts $beforeDrops[0] $afterDrops[0]
            $guestAmounts = Drop-Amounts $beforeDrops[1] $afterDrops[1]
            $pickupAmounts = @{}
            $trackedStacks = @($receipts[0].Values | ForEach-Object { $_.stacks -split ',' }) + @($beforeDrops[0].Keys)
            $pickups = Harvest-Rows 0 'audit-harvest|pickups|none' drop
            foreach ($pickup in $pickups.Values) {
                if ($pickup.drop -notin $trackedStacks) { continue }
                $item = $pickup.id
                $pickupAmounts[$item] = [int]$pickupAmounts[$item] + [int]$pickup.count
                $hostAmounts[$item] = [int]$hostAmounts[$item] + [int]$pickup.count
                $guestAmounts[$item] = [int]$guestAmounts[$item] + [int]$pickup.count
            }
            $hostText = Amount-String $hostAmounts
            $guestText = Amount-String $guestAmounts
            $pickupText = Amount-String $pickupAmounts
            $dropsAgree = $dropsAgree -and $nativeText -ceq $hostText -and $nativeText -ceq $guestText -and
                @($receipts[0].Values | Where-Object deaths -eq '1').Count -eq $ids.Count
        }
        if ($dropsAgree -and (!$VerifyYield -or @($ids | Where-Object {
            !(Same-HarvestResult $receipts[0][$_] $receipts[1][$_])
        }).Count -eq 0)) { break }
        Start-Sleep -Milliseconds 350
    } while ((Get-Date) -lt $settleBy)
    $rows = foreach ($entry in $batch) {
        $id = $fixtures[$entry.Id].object
        $started = $id -and $firstHits[$id].result -eq 'Hit' -and $before[0][$id].definition -ceq $entry.Id -and
            $before[1][$id].definition -ceq $entry.Id -and $before[0][$id].view -eq 'True' -and $before[1][$id].view -eq 'True'
        $agree = $id -and (Same-HarvestState $first @($id)) -and (Same-HarvestState $state @($id))
        $complete = $id -and $done.ContainsKey($id)
        $firstBar = if ($id) { "$($first[0][$id].bar)/$($first[1][$id].bar)" } else { '' }
        $passed = $started -and $agree -and $complete -and $dropsAgree
        $hostReceipt = $null
        $guestReceipt = $null
        $oneNativeYield = $false
        $sameEnd = $false
        $barMatched = $false
        $firstHitApplied = $false
        if ($VerifyYield -and $id) {
            $hostReceipt = $receipts[0][$id]
            $guestReceipt = $receipts[1][$id]
            $oneNativeYield = $hostReceipt -and $guestReceipt -and $hostReceipt.deaths -eq '1' -and
                $hostReceipt.yield -ceq $hostReceipt.published -and !$guestReceipt.published
            $sameEnd = Same-HarvestResult $hostReceipt $guestReceipt
            $barNeeded = $first[0][$id].definition -ceq $entry.Id -and [int]$first[0][$id].hp -gt 0 -and
                [int]$first[0][$id].hp -lt [int]$before[0][$id].hp
            $barMatched = !$barNeeded -or $firstBar -eq 'True/True'
            $firstHitApplied = Started-Harvest $before[0][$id] $first[0][$id]
            $passed = $started -and $firstHitApplied -and $agree -and
                $dropsAgree -and $oneNativeYield -and $sameEnd -and $barMatched
            if ($RepeatRefill) {
                $passed = $passed -and $hostReceipt.refills -eq 'True' -and $hostReceipt.resultId -eq $id -and
                    $hostReceipt.resultHp -eq $before[0][$id].maxHp
            }
        }
        [pscustomobject][ordered]@{
            Id = $entry.Id
            Starter = $starter
            Status = if ($passed) { 'Pass' } else { 'Investigate' }
            InitialHp = if ($id) { "$($before[0][$id].hp)/$($before[1][$id].hp)" } else { '' }
            FirstHp = if ($id) { "$($first[0][$id].hp)/$($first[1][$id].hp)" } else { '' }
            FinalHp = if ($id) { "$($state[0][$id].hp)/$($state[1][$id].hp)" } else { '' }
            FirstBar = $firstBar
            Prepared = if ($id) { "$($prep[0][$id].result)/$($prep[1][$id].result)" } else { '' }
            Completion = [bool]$complete
            BatchDrops = "$($matchedDrops.Count)/$($newDropKeys.Count)"
            Began = [bool]$started
            ProgressMatched = [bool]$agree
            Deaths = if ($VerifyYield) { "$($hostReceipt.deaths)/$($guestReceipt.deaths)" } else { '' }
            PerObjectYield = $hostReceipt.yield
            Published = $hostReceipt.published
            PublishStacks = $hostReceipt.stacks
            ExactNativeYield = $oneNativeYield
            ResultType = $hostReceipt.resultType
            ResultId = $hostReceipt.resultId
            ResultViews = if ($VerifyYield) { "$($hostReceipt.resultView)/$($guestReceipt.resultView)" } else { '' }
            SameResult = $sameEnd
            MatchedBar = $barMatched
            BatchNative = if ($VerifyYield) { $nativeText } else { '' }
            BatchHost = if ($VerifyYield) { $hostText } else { '' }
            BatchGuest = if ($VerifyYield) { $guestText } else { '' }
            BatchPickedUp = if ($VerifyYield) { $pickupText } else { '' }
            Cycle = $cycle
            FirstHitApplied = $firstHitApplied
            ResultHp = if ($VerifyYield) { "$($hostReceipt.resultHp)/$($guestReceipt.resultHp)" } else { '' }
        }
    }
    $rows | Export-Csv -LiteralPath $resultPath -Delimiter "`t" -NoTypeInformation -Append -Encoding UTF8
    $newDropKeys | ForEach-Object {
        [pscustomobject]@{ Batch = $offset; DropId = $_; Host = Drop-Signature $afterDrops[0][$_]; Guest = Drop-Signature $afterDrops[1][$_]; Cycle = $cycle }
    } | Export-Csv -LiteralPath (Join-Path $EvidencePath 'harvest-drop-stacks.tsv') -Delimiter "`t" -NoTypeInformation -Append -Encoding UTF8
    return $rows
}

for ($offset = 0; $offset -lt $catalog.Count; $offset += $batchSize) {
    $batch = $catalog[$offset..([Math]::Min($offset + $batchSize, $catalog.Count) - 1)]
    $starter = [int](($offset / $batchSize) % 2)
    $fixtureCommand = if ($VerifyYield) { 'yield-fixture' } else { 'fixture' }
    $fixtures = Harvest-Rows 0 "audit-harvest|$fixtureCommand|$($batch.Id -join ';')" definition
    $ids = @($fixtures.Values | ForEach-Object object)
    if (!$ids.Count) { throw 'The game did not place any harvest test objects.' }
    $cycles = if ($RepeatRefill) { 2 } else { 1 }
    for ($cycle = 1; $cycle -le $cycles; $cycle++) {
        $rows = Invoke-HarvestCycle $batch $fixtures $ids $starter $cycle $offset
        Write-Output ("Harvest batch {0}/{1}, cycle {2}. {3} passed, {4} need review." -f ($offset + $batch.Count), $catalog.Count, $cycle,
            @($rows | Where-Object Status -eq Pass).Count, @($rows | Where-Object Status -ne Pass).Count)
        $starter = 1 - $starter
    }
    $cleanup = @($ids + @($rows | Where-Object ResultId | ForEach-Object ResultId) | Sort-Object -Unique)
    $null = Harvest-Rows 0 "audit-harvest|remove-fixture|$($cleanup -join ';')" object
}
