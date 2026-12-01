param([Parameter(Mandatory)][string]$EvidencePath, [ValidateRange(0,1000)][int]$Limit = 0,
    [switch]$Resume, [switch]$QuestItems)

$ErrorActionPreference = 'Stop'
$catalog = @(Import-Csv (Join-Path $EvidencePath 'gameplay-items-peer0.tsv') -Delimiter "`t" |
    Where-Object { $_.id -ne 'empty' -and $_.size -eq 'Small' -and $_.quest -eq [string][bool]$QuestItems -and $_.pickupEffects -eq '0' })
$resultName = if ($QuestItems) { 'quest-drop-results.tsv' } else { 'ordinary-drop-results.tsv' }
$resultPath = Join-Path $EvidencePath $resultName
if ($Resume -and (Test-Path -LiteralPath $resultPath)) {
    $complete = @{}
    foreach ($record in (Import-Csv -LiteralPath $resultPath -Delimiter "`t")) {
        if ($record.Status -eq 'Pass') { $complete[$record.Id] = $true }
    }
    $catalog = @($catalog | Where-Object { !$complete.ContainsKey($_.id) })
}
if ($Limit) { $catalog = @($catalog | Select-Object -First $Limit) }

function Drop-Probe([int]$peer, [string]$command) {
    $role = if ($peer -eq 0) { 'Host' } else { 'Client' }
    $reply = & (Join-Path $PSScriptRoot 'GameplayProbe/Invoke-Probe.ps1') -Peer $role -Command $command -TimeoutSeconds 18
    $payload = $reply.Substring($command.Length + 1).TrimEnd()
    if ($payload -match '(?m)^ERROR(?:\s|$)') { throw $payload }
    return $payload
}

function Drop-Rows([int]$peer, [string]$command, [string]$key) {
    $rows = @{}
    if ($command.EndsWith('|')) { return $rows }
    foreach ($row in (Drop-Probe $peer $command | ConvertFrom-Csv -Delimiter "`t")) {
        if ($row.$key) { $rows[$row.$key] = $row }
    }
    return $rows
}

$batchSize = 12
for ($offset = 0; $offset -lt $catalog.Count; $offset += $batchSize) {
    $origin = [int](($offset / $batchSize) % 2)
    $collector = 1 - $origin
    $batch = $catalog[$offset..([Math]::Min($offset + $batchSize, $catalog.Count) - 1)]
    $items = ($batch.id -join ';')
    $before = @((Drop-Rows 0 "audit-drops|bag|$items" id), (Drop-Rows 1 "audit-drops|bag|$items" id))
    $spawned = Drop-Rows $origin "audit-drops|spawn|$items" id
    $ids = @($spawned.Values | Where-Object status -eq 'Submitted' | ForEach-Object drop)
    $dropKeys = $ids -join ';'
    $views = @((Drop-Rows 0 "audit-drops|ground|$dropKeys" drop), (Drop-Rows 1 "audit-drops|ground|$dropKeys" drop))
    $incomplete = @($ids | Where-Object { !$views[0].ContainsKey($_) -or !$views[1].ContainsKey($_) })
    if ($incomplete.Count) {
        Start-Sleep -Milliseconds 600
        $views = @((Drop-Rows 0 "audit-drops|ground|$dropKeys" drop), (Drop-Rows 1 "audit-drops|ground|$dropKeys" drop))
    }
    $collectible = @($ids | Where-Object { $views[$collector].ContainsKey($_) -and $views[$collector][$_].view -eq 'True' })
    $submitted = Drop-Rows $collector "audit-drops|collect|$($collectible -join ';')" drop
    $left = @((Drop-Rows 0 "audit-drops|ground|$dropKeys" drop), (Drop-Rows 1 "audit-drops|ground|$dropKeys" drop))
    if (@($collectible | Where-Object { $left[0].ContainsKey($_) -or $left[1].ContainsKey($_) }).Count) {
        Start-Sleep -Milliseconds 600
        $left = @((Drop-Rows 0 "audit-drops|ground|$dropKeys" drop), (Drop-Rows 1 "audit-drops|ground|$dropKeys" drop))
    }
    $after = @((Drop-Rows 0 "audit-drops|bag|$items" id), (Drop-Rows 1 "audit-drops|bag|$items" id))
    $discard = @(@{}, @{})
    $results = foreach ($item in $batch) {
        $attempt = $spawned[$item.id]
        $id = $attempt.drop
        $gainOrigin = [int]$after[$origin][$item.id].count - [int]$before[$origin][$item.id].count
        $gainCollector = [int]$after[$collector][$item.id].count - [int]$before[$collector][$item.id].count
        if ($gainOrigin -gt 0) { $discard[$origin][$item.id] = $gainOrigin }
        if ($gainCollector -gt 0) { $discard[$collector][$item.id] = $gainCollector }
        $onGround = $id -and $views[0][$id].id -ceq $item.id -and $views[1][$id].id -ceq $item.id -and
            $views[0][$id].count -eq $attempt.count -and $views[1][$id].count -eq $attempt.count -and
            $views[0][$id].view -eq 'True' -and $views[1][$id].view -eq 'True'
        $cleared = $id -and !$left[0].ContainsKey($id) -and !$left[1].ContainsKey($id)
        $claimedByCollector = $gainOrigin -eq 0 -and $gainCollector -eq [int]$attempt.count
        $claimedByOrigin = $gainCollector -eq 0 -and $gainOrigin -eq [int]$attempt.count
        $passed = $onGround -and $cleared -and ($claimedByCollector -or $claimedByOrigin)
        [pscustomobject][ordered]@{
            Id = $item.id
            SpawnPeer = $origin
            Expected = $attempt.count
            OriginGain = $gainOrigin
            CollectorGain = $gainCollector
            BothViews = [bool]$onGround
            BothCleared = [bool]$cleared
            SpawnStatus = $attempt.status
            CollectStatus = if ($claimedByOrigin) { 'Origin auto-collected' } elseif ($id) { $submitted[$id].status } else { '' }
            Status = if ($passed) { 'Pass' } else { 'Investigate' }
        }
    }
    $results | Export-Csv -LiteralPath $resultPath -Delimiter "`t" -NoTypeInformation -Append -Encoding UTF8
    foreach ($peer in 0,1) {
        $remove = @($discard[$peer].GetEnumerator() | ForEach-Object { "$($_.Key)=$($_.Value)" })
        if ($remove.Count) { Drop-Probe $peer "audit-drops|discard|$($remove -join ';')" | Out-Null }
    }
    Write-Output ("Drop batch {0}/{1}. {2} passed, {3} need review." -f ($offset + $batch.Count), $catalog.Count,
        @($results | Where-Object Status -eq Pass).Count, @($results | Where-Object Status -ne Pass).Count)
}
