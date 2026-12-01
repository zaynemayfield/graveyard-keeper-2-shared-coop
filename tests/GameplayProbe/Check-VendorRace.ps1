$shop = 'npc_herm'
$item = 'firewood'
$otherShop = 't_b_baker'
$vendorEvidence = Join-Path $OutputPath 'vendors.txt'

function ShopProbe([string]$Peer, [string]$Command) {
    $detail = Probe $Peer $Command
    Add-Content -LiteralPath $vendorEvidence -Value "$Peer $detail"
    return $detail
}

function WaitForShop([string]$Peer, [string]$Command, [string]$Pattern) {
    $deadline = (Get-Date).AddSeconds(12)
    do {
        if ((ShopProbe $Peer $Command) -match $Pattern) { return $true }
        Start-Sleep -Milliseconds 350
    } while ((Get-Date) -lt $deadline)
    return $false
}

ShopProbe Host 'setres|money|10000' | Out-Null
ShopProbe Client 'setres|money|10000' | Out-Null
foreach ($buyer in 'Client','Host') {
    $other = if ($buyer -eq 'Host') { 'Client' } else { 'Host' }
    $before = [int][regex]::Match((ShopProbe $buyer "vendor-stock|$shop|$item"), 'owned=(\d+)').Groups[1].Value
    $otherOwned = [int][regex]::Match((ShopProbe $other "vendor-stock|$shop|$item"), 'owned=(\d+)').Groups[1].Value
    ShopProbe Host "vendor-stock|$shop|$item|1" | Out-Null
    Check (WaitForShop Client "vendor-stock|$shop|$item" 'STOCK count=1\b') 'Both players see the last item in the shop'
    ShopProbe $buyer "vendor-window|open|$shop" | Out-Null
    Check (WaitForShop $buyer 'vendor-window|state' "shown=True vendor=$shop") "$buyer opens the native shop"
    ShopProbe $other "vendor-window|open|$shop" | Out-Null
    Check (WaitForShop $other 'vendor-window|state' 'shown=False.*waiting=False') "$other cannot open the same shop during that trade"
    Check ((ShopProbe $other "vendor-deal|$item|apply") -match 'DEAL shop closed') "$other cannot buy from a stale window"
    ShopProbe $other "vendor-window|open|$otherShop" | Out-Null
    Check (WaitForShop $other 'vendor-window|state' "shown=True vendor=$otherShop") "$other can open a different shop"
    ShopProbe $other 'vendor-window|close' | Out-Null
    Check ((ShopProbe $buyer "vendor-deal|$item") -match 'canAccept=True stillPending=True') "$buyer puts the last item in the native basket"
    ShopProbe $buyer 'vendor-window|close' | Out-Null
    Check (WaitForShop Host 'vendor-window|state' 'reserved=0\b') 'The host releases the canceled reservation'
    ShopProbe $other "vendor-window|open|$shop" | Out-Null
    Check (WaitForShop $other 'vendor-window|state' "shown=True vendor=$shop") "$other opens the shop after the basket was canceled"
    Check ((ShopProbe $other "vendor-stock|$shop|$item") -match 'STOCK count=1\b') 'The canceled basket restores the last item'
    ShopProbe $other 'vendor-window|close' | Out-Null
    Check (WaitForShop Host 'vendor-window|state' 'reserved=0\b') 'The shop is available after its second visitor closes it'
    ShopProbe $buyer "vendor-window|open|$shop" | Out-Null
    Check (WaitForShop $buyer 'vendor-window|state' "shown=True vendor=$shop") "$buyer can reopen the shop"
    Check ((ShopProbe $buyer "vendor-deal|$item|apply") -match 'canAccept=True stillPending=False') "$buyer completes the native purchase"
    ShopProbe $buyer 'vendor-window|close' | Out-Null
    Check (WaitForShop $buyer "vendor-stock|$shop|$item" "STOCK count=0 owned=$($before + 1)\b") "$buyer receives exactly one copy of the last item"
    Check (WaitForShop $other "vendor-stock|$shop|$item" "STOCK count=0 owned=$otherOwned\b") "$other agrees the shop is empty and receives no item"
}
