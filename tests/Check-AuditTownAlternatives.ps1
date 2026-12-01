param(
    [Parameter(Mandatory)][string]$EvidencePath,
    [Parameter(Mandatory)][string]$Checklist,
    [string[]]$PriorEvidence,
    [string[]]$Station,
    [int]$Limit = 0
)

$ErrorActionPreference = 'Stop'
$report = Join-Path $EvidencePath 'town-alternative-results.tsv'
$completed = @{}
foreach ($file in (@($PriorEvidence) + @($report))) {
    if ($file -and (Test-Path -LiteralPath $file)) {
        foreach ($row in (Import-Csv -LiteralPath $file -Delimiter "`t" | Where-Object Pass -eq True)) {
            $completed["$($row.Station)=$($row.Id)"] = $true
        }
    }
}
$cases = @(Import-Csv -LiteralPath $Checklist -Delimiter "`t" | Where-Object {
    $_.Category -eq 'Recipe' -and $_.Status -eq 'Pending' -and $_.Id -like 'town_building_craft:*' -and
        (!$Station -or $_.Context -in $Station) -and !$completed.ContainsKey("$($_.Context)=$($_.Id)")
})
if ($Limit) { $cases = @($cases | Select-Object -First $Limit) }

function Invoke-Town([int]$peer, [string]$command) {
    $role = if ($peer -eq 0) { 'Host' } else { 'Client' }
    $reply = & (Join-Path $PSScriptRoot 'GameplayProbe/Invoke-Probe.ps1') -Peer $role -Command $command -TimeoutSeconds 25
    $reply.Substring($command.Length + 1).TrimEnd()
}

function Wait-Town([scriptblock]$condition, [int]$seconds = 5) {
    $deadline = (Get-Date).AddSeconds($seconds)
    do {
        if (& $condition) { return $true }
        Start-Sleep -Milliseconds 150
    } while ((Get-Date) -lt $deadline)
    return $false
}

$null = Invoke-Town 0 'audit-town|anchor'
Invoke-Town 0 'audit-town|map' | Set-Content (Join-Path $EvidencePath 'town-authored-lots.tsv')
function Item-Count([string]$inventory, [string]$id) {
    $matches = [regex]::Matches($inventory, "(?m)^PINV inventory ${id}x(?<count>\d+)\s*$")
    return [int](($matches | ForEach-Object { [int]$_.Groups['count'].Value } | Measure-Object -Sum).Sum)
}
$index = 0
foreach ($case in $cases) {
    $stage = $case.Context
    $building = $case.Id.Substring('town_building_craft:'.Length)
    $actor = 1 - $index++ % 2
    $observer = 1 - $actor
    $token = [guid]::NewGuid().ToString('N').Substring(0, 12)
    $fixture = if ($stage -eq 'repair_sign_1109') { 'district' } elseif ($building.StartsWith('repair_')) { 'authored' } elseif ($stage.StartsWith('test_') -or $stage.StartsWith('t_b_')) { 'prototype' } else { 'clone' }
    $placement = Invoke-Town 0 "audit-town|place|$stage|$token|$fixture"
    $lot = [regex]::Match($placement, '^Lot ([0-9a-f-]+)').Groups[1].Value
    $opened = ''
    $submitted = ''
    $matched = $false
    $paid = $false
    $state = ''
    if ($lot) {
        foreach ($peer in 0,1) {
            $null = Invoke-Town $peer 'close-windows'
            $null = Invoke-Town $peer "audit-town|allow|$building"
            if ($fixture -eq 'authored') {
                $null = Invoke-Town $peer "town-repair-fixture|$stage|$building"
                $null = Invoke-Town $peer "reliability-near|$lot"
            }
        }
        $isNear = Wait-Town { (Invoke-Town $actor "audit-town|near|$lot") -eq "Near $lot" }
        if ($isNear) {
            if ($fixture -eq 'district') { $null = Invoke-Town $observer "audit-town|near|$lot" }
            $districtBefore = if ($fixture -eq 'district') { Invoke-Town 0 'audit-town|district-result' }
            $opened = Invoke-Town $actor "audit-town|open|$lot"
            $quoted = Invoke-Town $actor "audit-town|payment|$building"
            $needs = @($quoted -split ';' | Where-Object { $_ -match '^[^:]+:\d+$' })
            $before = @(0,1 | ForEach-Object { Invoke-Town $_ 'pinv' })
            $submitted = if ($needs.Count -or $quoted -eq '') { Invoke-Town $actor "town-repair-press|$building|use-stock" } else { $quoted }
            if ($submitted -eq "TOWN-REPAIR pressed $building") {
                if ($fixture -eq 'authored') {
                    $matched = Wait-Town {
                        $hostLot = Invoke-Town 0 "town-repair-offers|$stage"
                        $hostLot -match 'lot missing|hidden=True' -and $hostLot -ceq (Invoke-Town 1 "town-repair-offers|$stage")
                    }
                    $state = Invoke-Town 0 "town-repair-offers|$stage"
                } elseif ($fixture -eq 'district') {
                    $matched = Wait-Town {
                        $district = Invoke-Town 0 'audit-town|district-result'
                        $district -and $district -ne $districtBefore -and $district -ceq (Invoke-Town 1 'audit-town|district-result') -and
                            !(Invoke-Town 0 "audit-town|result|$token") -and !(Invoke-Town 1 "audit-town|result|$token")
                    }
                    $state = Invoke-Town 0 'audit-town|district-result'
                } else {
                    $matched = Wait-Town {
                        $hostState = Invoke-Town 0 "audit-town|result|$token"
                        $hostState.Contains("|$building|") -and !$hostState.Contains("|$lot|") -and
                            $hostState -ceq (Invoke-Town 1 "audit-town|result|$token")
                    }
                    $state = (Invoke-Town 0 "audit-town|result|$token") -replace '\r?\n','; '
                }
                $paid = Wait-Town {
                    $after = @(0,1 | ForEach-Object { Invoke-Town $_ 'pinv' })
                    $wrong = @($needs | Where-Object {
                        $item, $quantity = $_ -split ':'
                        $pattern = [regex]::Escape($item)
                        ((Item-Count $before[$actor] $pattern) - (Item-Count $after[$actor] $pattern)) -ne [int]$quantity -or
                            (Item-Count $before[$observer] $pattern) -ne (Item-Count $after[$observer] $pattern)
                    })
                    !$wrong.Count
                }
            }
        }
        if ($fixture -ne 'authored') { $null = Invoke-Town 0 "audit-town|clean|$token" }
    }
    [pscustomobject][ordered]@{
        Station=$stage; Id=$case.Id; Starter=$actor; Fixture=$fixture; Preparation=$placement;
        Opened=$opened; Submitted=$submitted; SharedResult=$matched; ExactPayment=$paid; Pass=($matched -and $paid);
        Result=$state
    } | Export-Csv -LiteralPath $report -Delimiter "`t" -NoTypeInformation -Append -Encoding UTF8
    "$stage $building $fixture shared=$matched paid=$paid"
}
