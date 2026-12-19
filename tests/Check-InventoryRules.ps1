function Wait-ForRule([int]$seconds, [scriptblock]$condition) {
    $deadline = (Get-Date).AddSeconds($seconds)
    do {
        if (& $condition) { return $true }
        Start-Sleep -Milliseconds 300
    } while ((Get-Date) -lt $deadline)
    return $false
}

function Select-InventoryControl([int]$Peer, [string]$Button, [string]$Result) {
    Wait-ForRule 8 {
        if ((Probe $Peer 'world-ui|inspect') -match $Result) { return $true }
        Probe $Peer "world-ui|choose|$Button" | Out-Null
        return $false
    }
}

foreach ($peer in 0,1) {
    Probe $peer 'server-operator|keep-resolution' | Out-Null
    Probe $peer 'resolution|1280|720' | Out-Null
    Probe $peer close-windows | Out-Null
    Check ((Probe $peer 'inventory-rules|backpack') -match 'slots=20\b') "Peer $peer starts with the native 20 slots"
    Probe $peer 'world-ui|click' | Out-Null
}
Start-Sleep -Seconds 1
Probe 0 'world-ui|choose|World' | Out-Null
Start-Sleep -Milliseconds 400
Check ((Probe 0 'world-ui|choose|World settings') -match 'chose') 'The host opens World settings'
Check ((Probe 1 'world-ui|choose|World rules') -match 'chose') 'The guest opens read-only World rules'
Start-Sleep -Seconds 1
foreach ($peer in 0,1) { Check (Select-InventoryControl $peer 'Player' 'Inventory slots \(20\)') "Peer $peer opens the Player tab" }
Check (Wait-ForRule 5 { (Probe 0 'world-ui|inspect') -match 'Inventory slots \(20\).*Shift-to-run speed.*Item stack limits' }) 'The Player tab shows capacity, sprint speed and the stack editor'
Check ((Probe 1 'world-ui|choose|Apply') -match 'no Apply') 'A guest cannot edit inventory settings'
foreach ($peer in 0,1) { Check (Select-InventoryControl $peer 'Item stack limits' 'Find an item') "Peer $peer opens the stack catalog" }
Check (Wait-ForRule 4 { (Probe 0 'world-ui|inspect') -match 'Find an item.*<<>.*1 / (?:[2-9]|\d{2,})\b.*<>>' }) 'The item list has a search field and visible page arrows'
Probe 0 'world-ui|choose|>' | Out-Null
Check (Wait-ForRule 4 { (Probe 0 'world-ui|inspect') -match '2 / \d+' }) 'Next advances the item list'
Probe 0 'world-ui|choose|<' | Out-Null
Check (Wait-ForRule 4 { (Probe 0 'world-ui|inspect') -match '1 / \d+' }) 'Previous returns to the first page'
Probe 0 'inventory-rules|filter|1h_stone' | Out-Null
$native = [regex]::Match((Probe 0 'inventory-rules|stack|1h_stone'), '(?m)^STACK (.*?) native=(\d+)').Groups
$button = $native[1].Value + ' ×' + $native[2].Value
Check ((Probe 0 "world-ui|choose|$button") -match 'chose') 'The host opens the native stone stack entry'
Check (Wait-ForRule 5 { (Probe 0 'world-ui|inspect') -match ([regex]::Escape("<$button> | {$($native[2].Value)} | <Apply> | <Default ($($native[2].Value))>")) }) 'The stone editor opens directly below the item with Apply and Default'
Probe 0 "shot|$evidence\stack-editor.png" | Out-Null
Check ((Probe 0 "world-ui|choose|$button") -match 'chose') 'The same item button closes its inline editor'
Check (Wait-ForRule 5 { (Probe 0 'world-ui|inspect') -notmatch '<Apply>' }) 'The item editor collapses without leaving the list'
Check ((Probe 1 'world-ui|inspect') -notmatch 'Stack multiplier|Apply to all|Fixed stack limit|Apply amount to all') 'Guests see the stack catalog without bulk edit controls'
Check ((Probe 0 'inventory-rules|multiplier-cap') -match 'STACK-CAP 9999') 'A stack that would exceed the bulk cap stops at 9999'
Check (Select-InventoryControl 0 '2×  v' '<10×>') 'The multiplier dropdown opens'
Check (Wait-ForRule 5 {
    $menu = Probe 0 'world-ui|inspect'
    -not @(2..10 | Where-Object { $menu -notmatch "<$_×>" }).Count
}) 'The dropdown offers every multiplier from 2x through 10x'
Check ((Probe 0 'inventory-rules|audit-multiplier|1') -match 'incorrect=0') 'Opening the dropdown leaves existing stack limits alone'
Probe 0 "screenshot|$evidence\stack-multiplier.png" | Out-Null
Check (Select-InventoryControl 0 '10×' '<10×  v>') 'Selecting 10x closes the dropdown and displays the selected value'
Check (Wait-ForRule 12 {
    if ((Probe 0 'inventory-rules|audit-multiplier|10') -match 'incorrect=0') { return $true }
    Probe 0 'world-ui|choose|Apply to all' | Out-Null
    return $false
}) 'Apply to all updates the host catalog'
foreach ($peer in 0,1) {
    Check (Wait-ForRule 12 { (Probe $peer 'inventory-rules|audit-multiplier|10') -match 'editable=[1-9]\d{2,} .*incorrect=0' }) "Peer $peer has all eligible items at 10x and the protected items retain their original limits"
}
Probe 0 'world-ui|choose|Apply to all' | Out-Null
Check ((Probe 0 'inventory-rules|audit-multiplier|10') -match 'incorrect=0') 'Applying 10x again keeps the same limits'
Check (Select-InventoryControl 0 '10×  v' '<3×>') 'The dropdown reopens for a different multiplier'
Check (Select-InventoryControl 0 '3×' '<3×  v>') 'The host picks 3x'
Check (Wait-ForRule 12 {
    if ((Probe 0 'inventory-rules|audit-multiplier|3') -match 'incorrect=0') { return $true }
    Probe 0 'world-ui|choose|Apply to all' | Out-Null
    return $false
}) 'Apply to all updates the host from 10x to 3x'
foreach ($peer in 0,1) {
    Check (Wait-ForRule 12 { (Probe $peer 'inventory-rules|audit-multiplier|3') -match 'incorrect=0' }) "Peer $peer receives 3x native limits across the catalog, including items outside the search"
}
Probe 0 'world-option-reload' | Out-Null
Check ((Probe 0 'inventory-rules|audit-multiplier|3') -match 'incorrect=0') 'The complete 3x edit is saved for the world'

Check (Wait-ForRule 5 {
    (Probe 0 'pause-coop|draft|10000') -match 'draft entered'
}) 'The host can type a fixed stack amount'
Probe 0 'world-ui|choose|Apply amount to all' | Out-Null
Check ((Probe 0 'inventory-rules|audit-multiplier|3') -match 'incorrect=0') 'An amount over 9999 does not change stack limits'
Probe 0 'pause-coop|draft|100' | Out-Null
Check (Wait-ForRule 5 { (Probe 0 'world-ui|inspect') -match 'Fixed stack limit.*\{100\}.*<Apply amount to all>' }) 'The editor displays the typed amount beside Apply amount to all'
Probe 0 "screenshot|$evidence\stack-amount.png" | Out-Null
Check (Wait-ForRule 12 {
    if ((Probe 0 'inventory-rules|audit-amount|100') -match 'incorrect=0') { return $true }
    Probe 0 'world-ui|choose|Apply amount to all' | Out-Null
    return $false
}) 'The host can apply a fixed stack amount of 100'
Check (Wait-ForRule 12 { (Probe 1 'inventory-rules|audit-amount|100') -match 'incorrect=0' }) 'All editable items match across both peers, including items outside the search'
Probe 0 'world-option-reload' | Out-Null
Check ((Probe 0 'inventory-rules|audit-amount|100') -match 'incorrect=0') 'The fixed amount is saved for the world'
foreach ($peer in 0,1) { Probe $peer 'world-ui|close' | Out-Null }

Check ((Probe 1 'inventory-rules|stack|1h_stone|99') -match 'set=False') 'The guest cannot set a stack limit'
Check ((Probe 0 'inventory-rules|stack|1h_stone|1') -match 'set=True') 'Host can reduce a material to one per stack'
Check ((Probe 0 'inventory-rules|stack|stick|125') -match 'set=True') 'Host can separately raise the stick limit'
foreach ($peer in 0,1) {
    Check (Wait-ForRule 5 { (Probe $peer 'inventory-rules|stack|1h_stone') -match 'live=1\b' -and
                            (Probe $peer 'inventory-rules|stack|stick') -match 'live=125\b' }) "Peer $peer uses both distinct per-item limits"
    Check ((Probe $peer 'inventory-rules|legacy|1h_stone') -match 'added=True stacks=15,1,1,1 unique=4') "Peer $peer keeps the old stack and splits new items without duplicating identities"
}

Check ((Probe 0 'world-option|InventorySlots|30') -match 'set=True') 'The host raises backpack capacity'
foreach ($peer in 0,1) {
    Check (Wait-ForRule 7 { (Probe $peer 'inventory-rules|backpack') -match 'slots=30\b' }) "Peer $peer expands to 30 slots"
    Check ((Probe $peer 'inventory-rules|bag-add|1h_stone|5') -match 'added=True') "Peer $peer fills five single-stone slots"
}
Check ((Probe 0 'world-option|InventorySlots|2') -match 'set=True') 'The host lowers backpack capacity below what is occupied'
foreach ($peer in 0,1) {
    Check (Wait-ForRule 8 {
        $bag = Probe $peer 'inventory-rules|backpack'
        $bag -match 'slots=(\d+) occupied=\1\b' -and [int]$Matches[1] -ge 5
    }) "Peer $peer keeps every occupied slot after reducing capacity"
    Probe $peer 'inventory-rules|bag-remove|1h_stone|5' | Out-Null
    Check (Wait-ForRule 8 {
        $bag = Probe $peer 'inventory-rules|backpack'
        $bag -match 'slots=2\b|slots=(\d+) occupied=\1\b' -and $bag -notmatch 'slots=(?:[5-9]|[1-9][0-9])\b'
    }) "Peer $peer shrinks as slots empty"
}

Check ((Probe 0 'world-option|SprintSpeed|175') -match 'set=True') 'The host configures sprint to 175 percent'
foreach ($peer in 0,1) {
    Check (Wait-ForRule 5 { (Probe $peer 'world-option|SprintSpeed') -match 'SprintSpeed=175' }) "Peer $peer receives the sprint setting"
    Check ((Probe $peer 'inventory-rules|sprint|True') -match 'before=1.00 during=1.75 after=1.00') "Peer $peer gets the configured sprint factor and restores its modifier after moving"
    Check ((Probe $peer 'inventory-rules|sprint|False') -match 'before=1.00 during=1.00 after=1.00') "Peer $peer walks at its normal speed without Shift"
}

Probe 0 'world-option-reload' | Out-Null
Check (Wait-ForRule 5 { (Probe 0 'inventory-rules|stack|1h_stone') -match 'live=1\b' -and
                        (Probe 0 'world-option|InventorySlots') -match 'InventorySlots=2\b' }) 'The host reloads both saved inventory settings'
Probe 0 "inventory-rules|stack|1h_stone|$($native[2].Value)" | Out-Null
Probe 0 'world-option|InventorySlots|0' | Out-Null
foreach ($peer in 0,1) {
    Check (Wait-ForRule 8 { (Probe $peer 'inventory-rules|backpack') -match 'slots=20\b' -and
                            (Probe $peer 'inventory-rules|stack|1h_stone') -match 'native=(\d+) live=\1\b' }) "Peer $peer restores the native backpack and stone stack limit"
}
