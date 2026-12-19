function Wait-Shop([int]$seconds, [scriptblock]$condition) {
    $deadline = (Get-Date).AddSeconds($seconds)
    do {
        if (& $condition) { return $true }
        Start-Sleep -Milliseconds 250
    } while ((Get-Date) -lt $deadline)
    return $false
}
function Shop-Cash([int]$peer) {
    $report = Probe $peer 'vendor-income|npc_herm'
    [int][regex]::Match($report, '\bcash=(\d+)').Groups[1].Value
}
function Set-StockRate([int]$rate) {
    Check ((Probe 0 "world-option|ShopStockIncrease|$rate") -match 'set=True') "The host sets shop scaling to $rate percent"
    Check (Wait-Shop 8 {
        (Probe 1 'world-option|ShopStockIncrease') -match "(?m)=$rate$"
    }) "The guest receives the $rate percent setting"
}

foreach ($peer in 0,1) { Probe $peer close-windows | Out-Null }
Check ((Probe 0 'world-option|ShopStockIncrease') -match '(?m)=0$') 'A fresh world leaves the existing setting Off'
$empty = Probe 0 'vendor-income|npc_herm|empty'
Check ($empty -match 'tier=2 income=([1-9]\d*) cash=0 stock=0') 'Tier II Herm starts the test with an empty purse and shelves'
$income = [int]$Matches[1]
$native = Probe 0 'vendor-income|npc_herm|restock'
$nativeCash = [int][regex]::Match($native, '\bcash=(\d+)').Groups[1].Value
Check ($native -match '\bstock=[1-9]' -and $nativeCash -lt $income) 'With scaling Off, native stock purchases spend part of the daily income'

Set-StockRate 100
Probe 0 'vendor-income|npc_herm|empty' | Out-Null
Check (Wait-Shop 8 { (Shop-Cash 1) -eq 0 }) 'The guest sees Herm run out of cash'
Probe 1 'vendor-window|open|npc_herm' | Out-Null
Check (Wait-Shop 8 { (Probe 1 'vendor-window|state') -match 'shown=True vendor=npc_herm' }) "The guest opens Herm's native shop"
Check ((Probe 0 'vendor-income|npc_herm|restock') -match 'cash=0 stock=0') 'Daily restock waits for the reserved shop to close'
Probe 1 'vendor-window|close' | Out-Null
Check (Wait-Shop 10 {
    $cash = Shop-Cash 0
    $cash -ge $income -and $cash -le ($income + $nativeCash) -and (Shop-Cash 1) -eq $cash
}) 'One deferred restock adds one daily allowance after stock purchases and shares it'

$cashBeforeSale = Shop-Cash 0
Probe 1 'vendor-income|npc_herm|restock' | Out-Null
Check ((Shop-Cash 1) -eq $cashBeforeSale -and (Shop-Cash 0) -eq $cashBeforeSale) 'The guest cannot add another daily allowance locally'
Probe 1 'setres|happiness|50' | Out-Null
Probe 1 'give|stick|1' | Out-Null
Probe 1 'vendor-window|open|npc_herm' | Out-Null
Check (Wait-Shop 8 { (Probe 1 'vendor-window|state') -match 'shown=True vendor=npc_herm' }) 'The guest opens the funded shop'
$deal = Probe 1 'vendor-sell|stick|apply'
Check ($deal -match 'canAccept=True stillPending=False amount=([1-9]\d*)') 'Herm can buy a stick through the native trade window'
$paid = [int]$Matches[1]
Probe 1 'vendor-window|close' | Out-Null
Check (Wait-Shop 8 { (Shop-Cash 0) -eq ($cashBeforeSale - $paid) -and (Shop-Cash 1) -eq ($cashBeforeSale - $paid) }) 'Both copies show the same cash after one sale'

Set-StockRate 25
Probe 0 'vendor-income|npc_herm|empty' | Out-Null
Probe 0 'vendor-income|npc_herm|restock' | Out-Null
$quarter = [int][math]::Ceiling($income / 4)
Check (Wait-Shop 8 {
    $cash = Shop-Cash 0
    $cash -ge $quarter -and $cash -le ($quarter + $nativeCash) -and (Shop-Cash 1) -eq $cash
}) 'Twenty-five percent adds the rounded daily bonus after restocking'
