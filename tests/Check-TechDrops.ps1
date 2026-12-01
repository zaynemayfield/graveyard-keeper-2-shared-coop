# Exercise the native reward entry point and a mirrored harvest, then collect via PlayerData.
for ($peer = 0; $peer -lt $PlayerCount; $peer++) { Probe $peer close-windows | Out-Null }

function Get-TechDrops([int]$peer) {
    $state = Probe $peer tech-drop-state
    $state -split "`n" | Where-Object { $_ -like 'TECH-DROP *' }
}

function Get-TechBalance([int]$peer) {
    $state = Probe $peer gems
    $match = [regex]::Match($state, '\(red (\d+), green (\d+), blue (\d+)\)')
    if (!$match.Success) { throw "Could not read tech balance: $state" }
    1..3 | ForEach-Object { [int]$match.Groups[$_].Value }
}

$initial = @(Get-TechBalance 0)
Probe 1 'tech-drop-spawn|2|3|4' | Out-Null
Start-Sleep -Seconds 3
$spawned = @(Get-TechDrops 0)
Check ($spawned.Count -eq 3) 'One native guest reward creates three shared stacks, one for each color'
Check (($spawned -join "`n") -match 'tech_red 2' -and ($spawned -join "`n") -match 'tech_green 3' -and
    ($spawned -join "`n") -match 'tech_blue 4') 'The host keeps the exact native tech point amounts'
$guestDrops = @(Get-TechDrops 1)
$identities = { $_ -replace ' visible=.*$', '' }
Check (((@($spawned | ForEach-Object $identities) | Sort-Object) -join "`n") -eq
    ((@($guestDrops | ForEach-Object $identities) | Sort-Object) -join "`n")) 'The host and guest see the same drop identities'
Check (@($guestDrops | Where-Object { $_ -match 'visible=True' }).Count -eq 3) 'All three colors have a rendered drop view'

$red = ($spawned | Where-Object { $_ -match 'tech_red ' }).Split()[3]
$green = ($spawned | Where-Object { $_ -match 'tech_green ' }).Split()[3]
$blue = ($spawned | Where-Object { $_ -match 'tech_blue ' }).Split()[3]
Probe 1 "tech-drop-collect|$red" | Out-Null
Probe 0 "tech-drop-collect|$green" | Out-Null
$raceAt = [DateTime]::UtcNow.AddSeconds(3).Ticks
Probe 0 "at|$raceAt|tech-drop-collect|$blue" | Out-Null
Probe 1 "at|$raceAt|tech-drop-collect|$blue" | Out-Null
Start-Sleep -Seconds 5
$expected = @($initial[0] + 2; $initial[1] + 3; $initial[2] + 4) -join ','
Check (((Get-TechBalance 0) -join ',') -eq $expected -and ((Get-TechBalance 1) -join ',') -eq $expected) 'Host, guest and contested pickups credit the shared balance exactly once'
Check (@(Get-TechDrops 0).Count -eq 0 -and @(Get-TechDrops 1).Count -eq 0) 'Collected orbs disappear for both players'

$fixture = Probe 0 'repair-fixture|mushroom_brown_01'
$mushroom = [regex]::Match($fixture, 'REPAIR ([0-9a-f-]+)').Groups[1].Value
Start-Sleep -Seconds 3
for ($peer = 0; $peer -lt 2; $peer++) { Probe $peer 'nudge|18|0' | Out-Null }
Probe 1 "wgo-kill|$mushroom" | Out-Null
Start-Sleep -Seconds 5
$harvest = @(Get-TechDrops 0)
Check ($harvest.Count -eq 1 -and $harvest[0] -match 'tech_green 1 ') 'One mushroom harvested by the guest creates just one green point in the world'
Check (@(Get-TechDrops 1).Count -eq 1 -and (Probe 0 tech-drop-state) -match 'NATIVE-ORBS 0' -and
    (Probe 1 tech-drop-state) -match 'NATIVE-ORBS 0') 'The mirrored harvest creates no private native orbs'

# The bootstrapped save already contains this drop. Rejoin with that copy and
# check that the host's live snapshot leaves exactly one uncollected reward.
$harvestIdentity = $harvest[0].Split()[3]
Probe 1 go-to-menu | Out-Null
Start-Sleep -Seconds 3
Probe 1 'menu-bootstrap|127.0.0.1|8897|Reliability1' | Out-Null
$limit = (Get-Date).AddSeconds(150)
do {
    Start-Sleep -Seconds 3
    $loading = Probe 1 menu-status
} while ($loading -notmatch 'gameState=InGame' -and (Get-Date) -lt $limit)
Check ($loading -match 'gameState=InGame') 'The guest reloads a fresh copy of the host world'
$limit = (Get-Date).AddSeconds(60)
do {
    Start-Sleep -Seconds 2
    $rejoined = Probe 1 party-state
} while ($rejoined -notmatch 'welcomed=True' -and (Get-Date) -lt $limit)
Check ($rejoined -match 'welcomed=True') 'The guest reconnects while the orb is on the ground'
$restored = @(Get-TechDrops 1)
Check ($restored.Count -eq 1 -and $restored[0] -match "tech_green 1 $harvestIdentity ") 'A reconnect restores only the one uncollected orb under its original ID'
Probe 1 "tech-drop-collect|$harvestIdentity" | Out-Null
Start-Sleep -Seconds 3
$expectedHarvest = @($initial[0] + 2; $initial[1] + 4; $initial[2] + 4) -join ','
Check (((Get-TechBalance 0) -join ',') -eq $expectedHarvest -and ((Get-TechBalance 1) -join ',') -eq $expectedHarvest) 'Collecting the restored orb adds exactly one green point'
