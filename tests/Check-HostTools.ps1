function Wait-HostTools([int]$Seconds, [scriptblock]$Predicate) {
    $deadline = [datetime]::UtcNow.AddSeconds($Seconds)
    do {
        if (& $Predicate) { return $true }
        Start-Sleep -Milliseconds 500
    } while ([datetime]::UtcNow -lt $deadline)
    return $false
}

function Host-Menu([string]$Button, [string]$Destination) {
    Check (Wait-HostTools 12 {
        $menu = Probe Host 'world-ui|inspect'
        if ($menu -match $Destination) { return $true }
        if ($menu.Contains("<$Button>")) { Probe Host "server-operator|click|$Button" | Out-Null }
        return $false
    }) "The host can open the $Button action"
}

function Stick-Count([string]$Peer) {
    $match = [regex]::Match((Probe $Peer 'count|stick'), 'player=(\d+)')
    if (!$match.Success) { throw "Could not count sticks for $Peer." }
    return [int]$match.Groups[1].Value
}

function Set-ItemField([string]$Value) {
    Check (Wait-HostTools 12 {
        if ((Probe Host 'world-ui|inspect').Contains("{$Value}")) { return $true }
        Probe Host "server-operator|item-field|$Value" | Out-Null
        return $false
    }) "The item picker accepts '$Value'"
}

foreach ($peer in 'Host','Client') {
    Probe $peer 'server-operator|keep-resolution' | Out-Null
    Probe $peer close-windows | Out-Null
}
$hostBefore = Stick-Count Host
$guestBefore = Stick-Count Client
Check ((Probe Client 'server-operator|f4') -match 'story hotkey=False' -and
    (Probe Client 'server-operator|give-items|@self|stick|7') -match 'sent=False') 'A normal guest cannot use either host tool'

Probe Host 'pause-coop|open' | Out-Null
Probe Host 'pause-coop|click|entry' | Out-Null
Host-Menu 'World' '\[World\].*<Give items>'
Host-Menu 'Give items' '\[Give items\].*Choose a player.*<PrisonGuest>'
Host-Menu 'PrisonGuest' 'Find an item'
Set-ItemField 'stick'
Host-Menu 'Stick' 'PrisonGuest.*Stick.*Quantity'
Set-ItemField '17'
Check (Wait-HostTools 18 {
    $feedback = Probe Host 'server-operator|item-feedback'
    if ($feedback -match 'feedback=\s*$') { Probe Host 'server-operator|click|Give items' | Out-Null }
    $feedback -match 'Items delivered' -and (Stick-Count Client) -eq ($guestBefore + 17)
}) 'The guest receives exactly 17 sticks from the host picker'
Check ((Stick-Count Host) -eq $hostBefore) 'The item grant only changes the selected backpack'
Check ((Probe Host 'server-operator|give-items|PrisonGuest|intro_prison_kings_signet|1') -match 'sent=False') 'The host cannot create the protected signet'
Probe Host 'server-operator|give-items|PrisonGuest|stick|9999' | Out-Null
Check (Wait-HostTools 12 {
    (Probe Host 'server-operator|item-feedback') -match 'not have enough room' -and (Stick-Count Client) -eq ($guestBefore + 17)
}) 'A grant that will not fit does not change the guest inventory'
Check ((Probe Host 'server-operator|give-items|@self|stick|3') -match 'sent=True' -and
    (Stick-Count Host) -eq ($hostBefore + 3) -and (Stick-Count Client) -eq ($guestBefore + 17)) 'The host can choose their own backpack'

foreach ($equipment in @{ Id = 'armor_2'; Count = 4 }, @{ Id = 'pike_2'; Count = 2 }) {
    $id = $equipment.Id
    $quantity = $equipment.Count
    foreach ($recipient in @{ Peer = 'Host'; Name = '@self' }, @{ Peer = 'Client'; Name = 'PrisonGuest' }) {
        $before = [regex]::Match((Probe $recipient.Peer "server-operator|inventory-item-slots|$id"), 'count=(\d+) slots=(\d+) unique=(\d+)')
        $expectedCount = [int]$before.Groups[1].Value + $quantity
        $expectedSlots = [int]$before.Groups[2].Value + $quantity
        $expectedIds = [int]$before.Groups[3].Value + $quantity
        Check ((Probe Host "server-operator|give-items|$($recipient.Name)|$id|$quantity") -match 'sent=True' -and
            (Wait-HostTools 12 {
                (Probe Host 'server-operator|item-feedback') -match 'Items delivered' -and
                (Probe $recipient.Peer "server-operator|inventory-item-slots|$id") -match "count=$expectedCount slots=$expectedSlots unique=$expectedIds\b"
            })) "The $($recipient.Peer) receives $quantity $id in separate slots with unique identities"
    }
}
$armorBefore = Probe Host 'server-operator|inventory-item-slots|armor_2'
Check ((Probe Host 'server-operator|give-items|@self|armor_2|9999') -match 'sent=True' -and
    (Probe Host 'server-operator|item-feedback') -match 'not have enough room' -and
    (Probe Host 'server-operator|inventory-item-slots|armor_2') -eq $armorBefore) 'An equipment batch that cannot fit leaves the backpack as it was'

Host-Menu 'Change item' 'Find an item'
Set-ItemField 'dynamite'
Host-Menu 'Dynamite' 'PrisonGuest.*Dynamite.*Quantity.*<Give items>'
$dynamiteBefore = [int]([regex]::Match((Probe Client 'count|dynamite'), 'player=(\d+)').Groups[1].Value)
Set-ItemField '2'
Check (Wait-HostTools 15 {
    $feedback = Probe Host 'server-operator|item-feedback'
    if ($feedback -match 'feedback=\s*$') { Probe Host 'server-operator|click|Give items' | Out-Null }
    $feedback -match 'Items delivered' -and (Probe Client 'count|dynamite') -match "player=$($dynamiteBefore + 2)\b"
}) 'The host can find Dynamite and give two to the selected guest'
$ownDynamite = [int]([regex]::Match((Probe Host 'count|dynamite'), 'player=(\d+)').Groups[1].Value)
Check ((Probe Host 'server-operator|give-items|@self|dynamite|1') -match 'sent=True' -and
    (Probe Host 'count|dynamite') -match "player=$($ownDynamite + 1)\b") 'The host can give Dynamite to their own backpack'

Host-Menu 'Change item' 'Find an item'
foreach ($tier in 'Bronze','Silver','Gold') {
    Set-ItemField "skull $tier"
    Check (Wait-HostTools 10 { (Probe Host 'world-ui|inspect') -match "<Skull \($tier star, " }) "A skull search can filter by $tier star"
}
Set-ItemField 'skull silver'
$silverSkull = 'Skull (Silver star, 0 red / 2 white)'
$otherSkull = 'Skull (Silver star, 2 red / 2 white)'
Check (Wait-HostTools 10 {
    $menu = Probe Host 'world-ui|inspect'
    $menu.Contains("<$silverSkull>") -and $menu.Contains("<$otherSkull>")
}) 'The picker distinguishes silver skulls by their red and white counts'
Probe Host "screenshot|$(Join-Path $evidence 'give-items-quality.png')" | Out-Null
$silverBefore = [int]([regex]::Match((Probe Client 'count|skull_0_2:2'), 'player=(\d+)').Groups[1].Value)
$otherBefore = [int]([regex]::Match((Probe Client 'count|skull_2_2:2'), 'player=(\d+)').Groups[1].Value)
Host-Menu $silverSkull ([regex]::Escape($silverSkull) + '.*Quantity')
Probe Host 'server-operator|click|Give items' | Out-Null
Check (Wait-HostTools 15 {
    (Probe Client 'count|skull_0_2:2') -match "player=$($silverBefore + 1)\b" -and
        (Probe Client 'count|skull_2_2:2') -match "player=$otherBefore\b"
}) 'The quantity screen keeps the selected variant and the guest receives exactly that skull'
Host-Menu 'Back' 'Find an item.*\{skull silver\}'
Host-Menu 'Back' '\[Give items\].*Choose a player.*<PrisonGuest>'
Host-Menu 'Back' '\[World\].*<Give items>'
Host-Menu 'Give items' '\[Give items\].*Choose a player'
Host-Menu 'PrisonGuest' 'Find an item.*\{skull silver\}'
Probe Host 'world-ui|close' | Out-Null
Probe Host 'pause-coop|open' | Out-Null
Probe Host 'pause-coop|click|entry' | Out-Null
Host-Menu 'World' '\[World\].*<Give items>'
Host-Menu 'Give items' '\[Give items\].*Choose a player'
Host-Menu 'PrisonGuest' 'Find an item.*\{skull silver\}'

Set-ItemField 'box_fabric'
Host-Menu 'Supply: Fabric' 'Supply: Fabric.*Quantity.*<Place nearby>'
Check ((Probe Host 'server-operator|give-items|PrisonGuest|box_fabric|17') -match 'sent=False') 'Nearby grants are limited to 16 items per request'
Set-ItemField '2'
$guestSpot = Meeting Client
$nearby = "audit-harvest|nearby-drops|$($guestSpot.Scene);$($guestSpot.X);$($guestSpot.Y);$($guestSpot.Z)"
Check (Wait-HostTools 12 {
    $feedback = Probe Host 'server-operator|item-feedback'
    if ($feedback -match 'feedback=\s*$') { Probe Host 'server-operator|click|Place nearby' | Out-Null }
    $feedback -match 'Items placed beside the player'
}) 'The Give Items picker places two Supply: Fabric boxes beside the guest'
function Nearby-Crates([string]$Peer) {
    ((Probe $Peer $nearby) -split "`n", 2)[1] | ConvertFrom-Csv -Delimiter "`t" |
        Where-Object { $_.id -eq 'box_fabric' -and $_.count -eq 1 -and $_.size -eq 'Big' -and
            ([double]$_.x - $guestSpot.X) * ([double]$_.x - $guestSpot.X) +
            ([double]$_.z - $guestSpot.Z) * ([double]$_.z - $guestSpot.Z) -le 6.25 }
}
Check (Wait-HostTools 10 {
    $hostIds = @(Nearby-Crates Host).drop | Sort-Object
    $guestIds = @(Nearby-Crates Client).drop | Sort-Object
    $hostIds.Count -eq 2 -and ($hostIds -join ',') -eq ($guestIds -join ',')
}) 'Both players see the same two separate crates near the recipient'
$crates = @(Nearby-Crates Client)
$crate = $crates[0].drop
Check ((Probe Client "audit-drops|ground|$crate") -match '\bBig\tTrue\b') 'The recipient renders the crate on the ground'
Probe Client "gather-near|$crate" | Out-Null
Start-Sleep -Milliseconds 500
Probe Client "gather-big|$crate" | Out-Null
Check (Wait-HostTools 10 { (Probe Client 'gather-held') -match 'HELD True item=box_fabric\b' }) 'The guest can pick up the delivered crate normally'
Probe Client 'gather-set-down' | Out-Null

Check ((Probe Host 'server-operator|header-close|pause|click') -match 'clickable=True' -and
    (Wait-HostTools 8 { (Probe Host 'world-ui|inspect') -match 'open=False panel=hidden' })) 'The top-right X exits from the item quantity page in one click'
Probe Host 'pause-coop|click|entry' | Out-Null
Host-Menu 'World' '\[World\].*<World settings>'
Host-Menu 'World settings' '<Resources>.*<Pacing>'
Host-Menu 'Player' '<Item stack limits>'
Host-Menu 'Item stack limits' 'Stack multiplier'
Check ((Probe Host 'server-operator|header-close|pause|click') -match 'clickable=True' -and
    (Wait-HostTools 8 { (Probe Host 'world-ui|inspect') -match 'open=False panel=hidden' })) 'The top-right X exits from item stack limits in one click'

# The copied world's pending tutorial can open during the item checks. Dismiss it before testing regroup controls.
Probe Client 'keeper-tutorial-window|dismiss' | Out-Null
$quest = '5_intro_graveyard_search_pockets'
$table = '462fc087-68fe-46ec-a666-cabb94205ad8'
Check ((Probe Host "story-quests|^$quest`$") -match '=InProgress' -and
    (Probe Host "corpse-fixture|table-state|$table") -match 'ids=[0-9a-f-]+ .*body_certificate') 'The checkpoint contains the unfinished morgue objective and its body'
Probe Host 'world-ui|close' | Out-Null
Probe Host 'teleport-wgo|npc_head_of_the_village' | Out-Null
Check (Wait-HostTools 18 {
    if ((Probe Host intro-skip-state) -match 'control=True') { return $true }
    Probe Host close-windows | Out-Null
    return $false
}) 'The host can begin recovery away from the morgue'
Check ((Probe Host 'server-operator|f4') -match 'story hotkey=True') 'The normal host can use the F4 handler'
Host-Menu 'Advance quest step' '<Search Pockets>'
Host-Menu 'Search Pockets' 'Advance this step in the shared world'
Check (Wait-HostTools 12 {
    if ((Probe Host 'server-operator|story-feedback') -match 'stand nearby') { return $true }
    if ((Probe Host 'world-ui|inspect') -match 'Advance this step in the shared world') {
        Probe Host 'server-operator|click|Advance quest step' | Out-Null
    }
    return $false
}) 'F4 does not bypass the morgue objective from another location'

Probe Host 'world-ui|close' | Out-Null
Probe Host 'teleport-wgo|autopsy_table_1' | Out-Null
Check (Wait-HostTools 18 {
    if ((Probe Host where) -notmatch 'WHERE -7[0-9]\.[0-9]+ -38[0-9]\.') { return $false }
    if ((Probe Host intro-skip-state) -match 'control=True') { return $true }
    Probe Host close-windows | Out-Null
    return $false
}) 'The host arrives beside the tutorial table'
Probe Host 'server-operator|f4' | Out-Null
Host-Menu 'Advance quest step' '<Search Pockets>'
Host-Menu 'Search Pockets' 'Advance this step in the shared world'
Check (Wait-HostTools 15 {
    if ((Probe Host 'world-ui|inspect') -match 'Advance this step in the shared world') {
        Probe Host 'server-operator|click|Advance quest step' | Out-Null
    }
    (Probe Host 'server-operator|story-feedback') -match 'Quest step advanced' -and
    (Probe Host "story-quests|^$quest`$") -match '=Completed' -and (Probe Client "story-quests|^$quest`$") -match '=Completed'
}) 'F4 runs the native quest outcome and both journals advance'
Check ((Probe Host "corpse-fixture|table-state|$table") -match 'ids=[0-9a-f-]+ .*body_certificate') 'Quest recovery leaves the body and certificate available'
Check ((Probe Host "server-operator|recover-quest|$quest") -match 'sent=True' -and
    (Probe Host 'server-operator|story-feedback') -match 'already changed') 'An already completed step cannot be applied twice'

Probe Host 'world-ui|close' | Out-Null
Check (Wait-HostTools 65 {
    foreach ($peer in 'Host','Client') { Probe $peer story-advance | Out-Null }
    (Probe Host 'server-operator|story-landing') -match 'landing=True scene=RuinedTemple'
}) 'The native follow-up records the scene ending for regrouping'
$end = Meeting Host
Probe Client 'scene-stop-button' | Out-Null
Check (Wait-HostTools 18 {
    (Probe Client 'server-operator|story-viewing') -match 'OP viewing=False'
}) 'The guest regains control before regrouping'
foreach ($peer in 'Host','Client') { Probe $peer 'move-body|0|-4' | Out-Null }
Probe Host 'server-operator|f4' | Out-Null
Check (Wait-HostTools 16 {
    $menu = Probe Host 'world-ui|inspect'
    if ($menu.Contains('<Regroup at scene end>')) { Probe Host 'server-operator|click|Regroup at scene end' | Out-Null }
    (Together $end (Meeting Host)) -and (Together $end (Meeting Client))
}) 'The regular host and guest can regroup at the recorded scene ending'

$leaving = '5_intro_graveyard_after_morgue'
Check (Wait-HostTools 12 {
    @('Host','Client' | Where-Object { (Probe $_ intro-skip-state) -notmatch 'control=True' }).Count -eq 0
}) 'Both players regain control after the regroup'
Check ((Probe Host "server-operator|recover-quest|$leaving") -match 'sent=True' -and
    (Probe Host 'server-operator|story-feedback') -match 'Finish the original objective') 'Generic recovery checks that the native objective has happened'
Probe Host "server-operator|record-missed-objective|$leaving" | Out-Null
Check ((Probe Host "story-quests|^$leaving`$") -match '=InProgress') 'The generic fixture leaves the observed objective in progress'
Probe Host "server-operator|recover-quest|$leaving" | Out-Null
Check (Wait-HostTools 15 {
    (Probe Host 'server-operator|story-feedback') -match 'Quest step advanced' -and
    (Probe Host "story-quests|^$leaving`$") -match '=Completed' -and (Probe Client "story-quests|^$leaving`$") -match '=Completed'
}) 'A normal host can retry a recorded native quest objective for both players'
