param([Parameter(Mandatory)][string]$EvidencePath, [switch]$ExpectSuppressed, [switch]$NativeOnly)

$ErrorActionPreference = 'Stop'
$report = Join-Path $EvidencePath 'pickup-effects.txt'

function Effect-Probe([int]$peer, [string]$command) {
    $role = if ($peer -eq 0) { 'Host' } else { 'Client' }
    $reply = & (Join-Path $PSScriptRoot 'GameplayProbe/Invoke-Probe.ps1') -Peer $role -Command $command -TimeoutSeconds 20
    $reply | Add-Content -LiteralPath $report
    $payload = $reply.Substring($command.Length + 1).TrimEnd()
    if ($payload -match '(?m)^ERROR(?:\s|$)') { throw $payload }
    $payload
}

function Effect-Wait([scriptblock]$check) {
    $deadline = (Get-Date).AddSeconds(10)
    do {
        if (& $check) { return $true }
        Start-Sleep -Milliseconds 300
    } while ((Get-Date) -lt $deadline)
    return $false
}

function Invoke-Pickup([string]$item, [int]$collector) {
    $spawn = Effect-Probe $collector "audit-drops|spawn|$item"
    $entry = [regex]::Match($spawn, '(?m)^([0-9a-f-]+)\t' + [regex]::Escape($item) + '\t(\d+)')
    if (!$entry.Success) { throw "Could not create the private $item fixture." }
    $id = $entry.Groups[1].Value
    $amount = [int]$entry.Groups[2].Value
    $stack = "$id\t" + [regex]::Escape($item) + "\t$amount\t"
    if (!(Effect-Wait {
        (Effect-Probe 0 "audit-drops|ground|$id") -match $stack -and
        (Effect-Probe 1 "audit-drops|ground|$id") -match $stack
    })) { throw "Both peers did not see the original $item stack." }
    Effect-Probe $collector "audit-drops|collect|$id" | Out-Null
    if (!(Effect-Wait {
        (Effect-Probe 0 "audit-drops|ground|$id") -notmatch $id -and
        (Effect-Probe 1 "audit-drops|ground|$id") -notmatch $id
    })) { throw 'The shared fixture did not clear after pickup.' }
    Effect-Probe (1 - $collector) "audit-drops|collect|$id" | Out-Null
    return $amount
}

function Inspiration-Value([int]$peer, [string]$id) {
    $match = [regex]::Match((Effect-Probe $peer "inspiration-state|$id"), '\bprogress=(\d+)\b')
    if (!$match.Success) { throw "Could not read $id inspiration." }
    return [int]$match.Groups[1].Value
}

$definitions = 'keys_looters;story:1;story:2;story:3'
Effect-Probe 0 "audit-drops|effects|$definitions" | Write-Output
$count = [int](!$ExpectSuppressed)
if (!$NativeOnly) {
    foreach ($peer in 0,1) { Effect-Probe $peer 'audit-drops|effect-counter|stick|arm' | Out-Null }
    for ($collector = 0; $collector -lt 2; $collector++) {
        $null = Invoke-Pickup 'stick' $collector
        $expectedHost = $count
        $expectedGuest = if ($collector -eq 0) { 0 } else { $count }
        $pass = Effect-Wait {
            (Effect-Probe 0 'audit-drops|effect-counter|stick') -eq "DROP-EFFECT $expectedHost" -and
            (Effect-Probe 1 'audit-drops|effect-counter|stick') -eq "DROP-EFFECT $expectedGuest"
        }
        "Collector $collector, callbacks host $expectedHost and guest $expectedGuest, pass $pass" |
            Tee-Object -FilePath $report -Append
        if (!$pass) { throw 'The pickup callback count diverged.' }
    }
}

$index = 0
$results = foreach ($item in $definitions.Split(';')) {
    $collector = $index % 2
    $index++
    $inspiration = if ($item -eq 'keys_looters') { 'insp_keys_collect' } else { 'insp_stories_collect' }
    $before = Inspiration-Value 0 $inspiration
    if ((Inspiration-Value 1 $inspiration) -ne $before) { throw 'The two inspirations start at different progress.' }
    $amount = Invoke-Pickup $item $collector
    $after = $before + $amount * $count
    $match = Effect-Wait { (Inspiration-Value 0 $inspiration) -eq $after -and (Inspiration-Value 1 $inspiration) -eq $after }
    [pscustomobject][ordered]@{
        Id = $item; Collector = $collector; Inspiration = $inspiration; Items = $amount
        Before = $before; Expected = $after; Match = $match; Pass = $match -and !$ExpectSuppressed
    }
}
$results | Export-Csv -LiteralPath (Join-Path $EvidencePath 'pickup-effect-results.tsv') -Delimiter "`t" -NoTypeInformation -Encoding UTF8
$results | Format-Table
if ($results.Match -contains $false) { throw 'At least one native pickup inspiration did not match.' }
