. "$PSScriptRoot/GameplayProbe/AnimationEvidence.ps1"

function Bag-Count([int]$peer, [string]$item) {
    [int][regex]::Match((Probe $peer "count|$item"), 'player=(\d+)').Groups[1].Value
}

function Ground-Ids([string]$item) {
    [regex]::Matches((Probe 0 "gather-drops|$item"), '(?m)^DROP ([0-9a-f-]+) ') |
        ForEach-Object { $_.Groups[1].Value }
}

foreach ($peer in 0,1) { Probe $peer close-windows | Out-Null }

function Test-HarvestOwner([string]$definition, [string]$item, [int]$quantity = 0) {
    $target = [regex]::Match((Probe 0 "repair-fixture|$definition"), 'REPAIR ([0-9a-f-]+)').Groups[1].Value
    Check ($target -and (Wait-AnimationEvidence 12 { (Probe 1 "work-progress|state|$target") -match "type=$definition\b" })) "Both players see the same $definition" | Out-Host
    if ($quantity -gt 0) {
        Check ((Probe 0 "container-add|$target|$item|$quantity") -match "ADD True.*items=${item}x$quantity\b") 'The ripe crop has its grown yield' | Out-Host
    }
    foreach ($peer in 0,1) {
        Probe $peer "work-progress|equip|$target" | Out-Null
        Probe $peer "reliability-near|$target" | Out-Null
    }
    Probe 0 "work-progress|qualify-harvest|$target" | Out-Null
    $beforeHost = Bag-Count 0 $item
    $beforeGuest = Bag-Count 1 $item
    $existing = @(Ground-Ids $item)
    for ($hit = 0; $hit -lt 8; $hit++) {
        Probe 1 "work-progress|harvest|$target" | Out-Null
        if ((Probe 0 "work-progress|state|$target") -notmatch "type=$definition\b") { break }
        Start-Sleep -Milliseconds 300
    }
    Check (Wait-AnimationEvidence 12 { (Probe 0 "work-progress|state|$target") -notmatch "type=$definition\b" }) "The guest finishes $definition beside the host" | Out-Host
    foreach ($drop in @(Ground-Ids $item | Where-Object { $_ -notin $existing })) {
        Probe 0 "collect|$drop|if-visible" | Out-Null
    }
    Check (Wait-AnimationEvidence 8 { (Bag-Count 1 $item) -gt $beforeGuest -or (Bag-Count 0 $item) -gt $beforeHost }) "The new $item reaches a player's bag" | Out-Host
    Check ((Bag-Count 1 $item) -gt $beforeGuest -and (Bag-Count 0 $item) -eq $beforeHost) "Only the guest who harvested $definition receives the $item" | Out-Host
    if ($quantity -gt 0) {
        Check ((Bag-Count 1 $item) -eq ($beforeGuest + $quantity)) 'The guest receives the full grown yield once' | Out-Host
    }
}

Test-HarvestOwner 'bush_barberry_clr1_m_v1' 'berry'
Test-HarvestOwner 'garden_wheat_ready' 'wheat' 6

$clayHost = Bag-Count 0 'clay'
$clayGuest = Bag-Count 1 'clay'
$clay = [regex]::Match((Probe 0 'spawn|clay|2'), 'SPAWN ([0-9a-f-]+)').Groups[1].Value
Check ($clay -and (Wait-AnimationEvidence 10 { (Probe 1 'gather-drops|clay') -match "DROP $clay " })) 'The guest sees an ordinary loose item'
Probe 1 "collect|$clay" | Out-Null
Check (Wait-AnimationEvidence 10 {
    (Bag-Count 1 'clay') -eq ($clayGuest + 2) -and (Bag-Count 0 'clay') -eq $clayHost
}) 'Ordinary loose pickups still go only to the player who collects them'
