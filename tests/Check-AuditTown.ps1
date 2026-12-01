param([Parameter(Mandatory)][string]$EvidencePath, [int]$Limit = 0, [switch]$PrepareHiddenLots, [string[]]$PriorEvidence)

$ErrorActionPreference = 'Stop'
$report = Join-Path $EvidencePath 'town-recipe-results.tsv'
$recipes = @(Import-Csv (Join-Path $EvidencePath 'gameplay-recipes-peer0.tsv') -Delimiter "`t" |
    Where-Object { $_.station -like 'repair_sign_*' -and $_.id -like 'town_building_craft:*' })
$passed = @{}
foreach ($prior in $PriorEvidence) {
    foreach ($row in (Import-Csv -LiteralPath $prior -Delimiter "`t" | Where-Object Pass -eq True)) {
        $passed["$($row.Station)=$($row.Id)"] = $true
    }
}
$recipes = @($recipes | Where-Object { !$passed.ContainsKey("$($_.station)=$($_.id)") })

function Town-Probe([int]$peer, [string]$command) {
    $role = if ($peer -eq 0) { 'Host' } else { 'Client' }
    $reply = & (Join-Path $PSScriptRoot 'GameplayProbe/Invoke-Probe.ps1') -Peer $role -Command $command -TimeoutSeconds 18
    return $reply.Substring($command.Length + 1).TrimEnd()
}

function Town-Count([int]$peer, [string]$id) {
    [int][regex]::Match((Town-Probe $peer "count|$id"), 'player=(\d+)').Groups[1].Value
}

$index = 0
foreach ($lot in ($recipes | Group-Object station)) {
    if ($Limit -and $index -ge $Limit) { break }
    $station = $lot.Name
    $hostOffers = Town-Probe 0 "town-repair-offers|$station"
    $guestOffers = Town-Probe 1 "town-repair-offers|$station"
    if ($PrepareHiddenLots -and $hostOffers -match 'hidden=(True|False) interactable=(True|False) started=False configured=True' -and
        $hostOffers -ceq $guestOffers) {
        $candidate = $lot.Group[0].id.Substring('town_building_craft:'.Length)
        foreach ($peer in 0,1) { Town-Probe $peer "town-repair-fixture|$station|$candidate" | Out-Null }
        $hostOffers = Town-Probe 0 "town-repair-offers|$station"
        $guestOffers = Town-Probe 1 "town-repair-offers|$station"
    }
    if ($hostOffers -notmatch 'hidden=False interactable=True started=False configured=True' -or $hostOffers -cne $guestOffers) { continue }
    $nativeOffers = [regex]::Matches($hostOffers, '(?m)^OFFER (\S+) type=(\S+) eligible=True requirements=\S* items=([^\r\n]*)')
    $offer = $nativeOffers | Where-Object { "town_building_craft:$($_.Groups[1].Value)" -in $lot.Group.id } | Select-Object -First 1
    if (!$offer) { continue }
    $building = $offer.Groups[1].Value
    $isRepair = $building.StartsWith('repair_')
    $fixture = Town-Probe 0 "town-repair-fixture|$station|$building"
    $fixtureId = [regex]::Match($fixture, 'sign=([0-9a-f-]+)').Groups[1].Value
    if (!$fixtureId) { continue }
    $actor = 1 - $index % 2
    $index++
    foreach ($peer in 0,1) { Town-Probe $peer "reliability-near|$fixtureId" | Out-Null }
    $costs = [regex]::Matches($offer.Groups[3].Value, '([^,=]+)=(\d+)')
    $before = @{}
    foreach ($cost in $costs) { $before[$cost.Groups[1].Value] = Town-Count $actor $cost.Groups[1].Value }
    $opened = Town-Probe $actor "town-repair-open|$station"
    $pressed = Town-Probe $actor "town-repair-press|$building"
    $agreed = $false
    if ($pressed -eq "TOWN-REPAIR pressed $building") {
        $deadline = (Get-Date).AddSeconds(12)
        do {
            if ($isRepair) {
                $first = Town-Probe 0 "town-repair-offers|$station"
                $agreed = $first -match 'lot missing|hidden=True' -and $first -ceq (Town-Probe 1 "town-repair-offers|$station")
            } else {
                $first = Town-Probe 0 "town-repair-built|$building"
                $agreed = $first -match '^TOWN-BUILT' -and $first -ceq (Town-Probe 1 "town-repair-built|$building")
            }
            if ($agreed) { break }
            Start-Sleep -Milliseconds 300
        } while ((Get-Date) -lt $deadline)
    }
    $paid = $costs.Count -gt 0
    foreach ($cost in $costs) {
        $id = $cost.Groups[1].Value
        if ((Town-Count $actor $id) -ne $before[$id]) { $paid = $false }
    }
    [pscustomobject][ordered]@{
        Station=$station; Id="town_building_craft:$building"; Starter=$actor; NativeOffer=$offer.Value;
        Opened=$opened; Submitted=$pressed; SharedResult=$agreed; ExactPayment=$paid; Pass=($agreed -and $paid)
    } | Export-Csv -LiteralPath $report -Delimiter "`t" -NoTypeInformation -Append -Encoding UTF8
    "$station $building shared=$agreed paid=$paid"
    foreach ($peer in 0,1) { Town-Probe $peer 'close-windows' | Out-Null }
}
