param([Parameter(Mandatory)][string]$EvidencePath, [switch]$Resume, [string[]]$ReservoirId,
    [switch]$PlaceMissingFixture)

$ErrorActionPreference = 'Stop'
$fishCatalog = Import-Csv (Join-Path $EvidencePath 'gameplay-fishing-peer0.tsv') -Delimiter "`t" |
    Where-Object { !$ReservoirId -or $_.reservoir -in $ReservoirId }
$reportName = if ($PlaceMissingFixture) { 'fishing-fixture-results.tsv' } else { 'fishing-results.tsv' }
$report = Join-Path $EvidencePath $reportName
if ($Resume -and (Test-Path -LiteralPath $report)) {
    $complete = @{}
    foreach ($row in (Import-Csv -LiteralPath $report -Delimiter "`t")) {
        if ($row.Pass -eq 'True') { $complete["$($row.Reservoir)|$($row.Id)"] = $true }
    }
    $fishCatalog = $fishCatalog | Where-Object { !$complete.ContainsKey("$($_.reservoir)|$($_.id)") }
}

function Fish-Probe([int]$peer, [string]$command) {
    $role = if ($peer -eq 0) { 'Host' } else { 'Client' }
    $reply = & (Join-Path $PSScriptRoot 'GameplayProbe/Invoke-Probe.ps1') -Peer $role -Command $command -TimeoutSeconds 20
    $payload = $reply.Substring($command.Length + 1).TrimEnd()
    if ($payload -match '(?m)^ERROR(?:\s|$)') { throw $payload }
    return $payload
}

function Fish-Quantities([string]$id) {
    $onGround = [int][regex]::Match((Fish-Probe 0 "drop-count|$id"), '=(\d+)').Groups[1].Value
    $inHostBag = [int][regex]::Match((Fish-Probe 0 "count|$id"), 'player=(\d+)').Groups[1].Value
    $inGuestBag = [int][regex]::Match((Fish-Probe 1 "count|$id"), 'player=(\d+)').Groups[1].Value
    return $onGround + $inHostBag + $inGuestBag
}

function Check-FishStock([string]$spot, [string]$species, [int]$count) {
    $pattern = [regex]::Escape($species) + ':' + $count + '\b'
    $deadline = (Get-Date).AddSeconds(8)
    do {
        if ((Fish-Probe 0 "world-fish|state|$spot") -match $pattern -and
            (Fish-Probe 1 "world-fish|state|$spot") -match $pattern) { return $true }
        Start-Sleep -Milliseconds 250
    } while ((Get-Date) -lt $deadline)
    return $false
}

Fish-Probe 0 'world-option|FishStock|5' | Out-Null
Fish-Probe 0 'world-option|FishHours|48' | Out-Null
Fish-Probe 0 'world-option|FishRefill|2' | Out-Null
Start-Sleep -Milliseconds 1500
$rowNumber = 0
foreach ($reservoir in ($fishCatalog | Group-Object reservoir)) {
    $placed = Fish-Probe 0 "objects|$($reservoir.Name)"
    $exact = '(?m)^OBJ ([0-9a-f-]+) ' + [regex]::Escape($reservoir.Name) + '$'
    $spot = $null
    foreach ($candidate in [regex]::Matches($placed, $exact)) {
        $id = $candidate.Groups[1].Value
        if ((Fish-Probe 0 "world-fish|state|$id") -match 'customHours=48\b') {
            $spot = $id
            break
        }
    }
    if (!$spot -and $PlaceMissingFixture) {
        $placed = Fish-Probe 0 "repair-fixture|$($reservoir.Name)"
        $spot = [regex]::Match($placed, 'REPAIR ([0-9a-f-]+)').Groups[1].Value
        if ($spot) {
            Fish-Probe 0 'world-fish-reload' | Out-Null
            Start-Sleep -Seconds 1
        }
    }
    if (!$spot) {
        Write-Output "$($reservoir.Name) requires a different checkpoint."
        continue
    }
    Fish-Probe 0 "world-fish|position|$spot" | Out-Null
    Fish-Probe 1 "world-fish|position|$spot" | Out-Null
    Start-Sleep -Milliseconds 500
    foreach ($recipe in $reservoir.Group) {
        $actor = $rowNumber % 2
        $rowNumber++
        $fish = $recipe.fish
        $before = Fish-Quantities $fish
        Fish-Probe 0 "world-fish|set|$spot|$fish|1" | Out-Null
        $initial = Check-FishStock $spot $fish 1
        if ($initial) {
            $catch = "world-fish|catch|$spot|$fish|$($recipe.id)"
            if ($recipe -eq $reservoir.Group[0]) {
                $at = [DateTime]::UtcNow.AddSeconds(2).Ticks
                Fish-Probe 0 "at|$at|$catch" | Out-Null
                Fish-Probe 1 "at|$at|$catch" | Out-Null
                $action = 'Contested'
                Start-Sleep -Seconds 3
            } else {
                Fish-Probe $actor $catch | Out-Null
                $action = [string]$actor
            }
            $empty = Check-FishStock $spot $fish 0
        } else {
            $empty = $false
            $action = 'No initial stock agreement'
        }
        Start-Sleep -Milliseconds 350
        $paid = (Fish-Quantities $fish) - $before
        $pass = $initial -and $empty -and $paid -eq 1
        [pscustomobject][ordered]@{
            Reservoir = $recipe.reservoir; Id = $recipe.id; Fish = $fish; Actor = $action
            SharedStock = $initial; EmptyOnBoth = $empty; ItemsPaid = $paid; Pass = $pass
        } | Export-Csv -LiteralPath $report -Delimiter "`t" -NoTypeInformation -Append -Encoding UTF8
        "$($recipe.reservoir) $($recipe.id) paid=$paid pass=$pass"
    }
}
