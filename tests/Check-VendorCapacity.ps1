. "$PSScriptRoot/GameplayProbe/AnimationEvidence.ps1"

foreach ($peer in 0,1) { Probe $peer close-windows | Out-Null }

function Check-StockExpansion([int]$seller, [string]$vendor, [string]$item, [int]$count) {
    $capacity = Probe 0 "vendor-capacity|$vendor"
    Check ($capacity -match 'expansion=True slots=(\d+) filled=\1 cash=([1-9]\d*)') "$vendor restores expansion on a full shop from the saved world" | Out-Host
    $slots = [int]$Matches[1]
    $cash = [int]$Matches[2]
    Probe $seller "give|$item|$count" | Out-Null
    $before = Probe $seller "vendor-stock|$vendor|$item"
    Check ($before -match 'count=(\d+) owned=(\d+) vendorMoney=\d+ money=(\d+)') "Read the starting trade quantities for $vendor" | Out-Host
    $stock = [int]$Matches[1]
    $owned = [int]$Matches[2]
    $money = [int]$Matches[3]
    Check ($stock -eq 0 -and $owned -ge $count) "$item needs a new shop slot" | Out-Host

    Probe $seller "vendor-window|open|$vendor" | Out-Null
    Check (Wait-AnimationEvidence 12 { (Probe $seller 'vendor-window|state') -match "shown=True vendor=$vendor" }) "Player $seller opens $vendor's trade window" | Out-Host
    $deal = Probe $seller "vendor-sell|${item}|apply|$count"
    Check ($deal -match 'canAccept=True stillPending=False amount=([1-9]\d*)') "$vendor accepts the sale through the native trade window" | Out-Host
    $paid = [int]$Matches[1]
    Probe $seller 'vendor-window|close' | Out-Null
    Check (Wait-AnimationEvidence 12 {
        (Probe 0 "vendor-stock|$vendor|$item") -match "count=$count .*vendorMoney=$($cash - $paid)\b" -and
        (Probe 1 "vendor-stock|$vendor|$item") -match "count=$count .*vendorMoney=$($cash - $paid)\b"
    }) "Both players see the same stock and purse after one sale to $vendor" | Out-Host
    Check ((Probe $seller "vendor-stock|$vendor|$item") -match "owned=$($owned - $count) vendorMoney=\d+ money=$($money + $paid)\b") "Player $seller is paid exactly once for the items sold" | Out-Host
    Check ((Probe 0 "vendor-capacity|$vendor") -match 'expansion=True slots=(\d+)' -and [int]$Matches[1] -gt $slots) "$vendor keeps its expanded stock and the new items" | Out-Host
}

Check-StockExpansion 0 'npc_head_of_the_village' 'body_certificate:1' 1
Check-StockExpansion 1 'npc_herm' 'wheat' 50
