param(
    [Parameter(Mandatory)][string]$EvidencePath,
    [Parameter(Mandatory)][string]$Checklist,
    [string[]]$NativePath,
    [string[]]$Station,
    [ValidateSet('Pending','Partial','Investigate')][string[]]$Status = @('Pending'),
    [hashtable]$BuilderOffers = @{},
    [string]$FixtureZone,
    [switch]$PrepareSermon,
    [switch]$Resume
)

$ErrorActionPreference = 'Stop'
New-Item -Path $EvidencePath -ItemType Directory -Force | Out-Null
$report = Join-Path $EvidencePath 'station-interaction-results.tsv'
$probe = Join-Path $PSScriptRoot 'GameplayProbe/Invoke-Probe.ps1'
$rows = @(Import-Csv -LiteralPath $Checklist -Delimiter "`t" | Where-Object {
    $_.Category -eq 'Station or interaction' -and $_.Status -in $Status -and
    (!$NativePath -or $_.NativePath -in $NativePath) -and (!$Station -or $_.Id -in $Station)
})
if ($Resume -and (Test-Path -LiteralPath $report)) {
    $completed = @(Import-Csv -LiteralPath $report -Delimiter "`t" | Select-Object -ExpandProperty Id)
    $rows = @($rows | Where-Object Id -notin $completed)
}
if (!$rows.Count) { return }

function Read-Game([string]$role, [string]$command, [string]$trace) {
    $reply = & $probe -Peer $role -Command $command -TimeoutSeconds 20
    if ($trace) { Add-Content -LiteralPath $trace -Value "$role $reply" }
    $payload = $reply.Substring($command.Length + 1).TrimEnd()
    if ($payload -match '(?m)^ERROR(?:\s|$)') { throw $payload }
    return $payload
}

function Await-View([string]$role, [string]$guid, [string]$trace) {
    $deadline = (Get-Date).AddSeconds(6)
    $state = Read-Game $role "audit-station|state|$guid" $trace
    if ($state -notmatch 'view=True' -and $state -ne 'Missing station') {
        $null = Read-Game $role "reliability-near|$guid" $trace
    }
    while ($state -notmatch 'view=True .*controls=True' -and (Get-Date) -lt $deadline) {
        $state = Read-Game $role "audit-station|state|$guid" $trace
    }
    return $state
}

function Read-Value([string]$state, [string]$name) {
    return [regex]::Match($state, "(?:^| )$name=(\S*)").Groups[1].Value
}

$expectedWindow = @{
    Alchemy = 'UIAlchemyWindow'
    Builder = 'UIBuildingWindow'
    CargoLift = 'UIPorterStationWindow'
    Craft = 'UI\w*Craft\w*Window'
    FightBuilder = 'UI\w*(Building|Barricade)\w*Window'
    GardenStation = 'UI\w*(Craft|Garden)\w*Window'
    PanicReductionMachine = 'UIPanicReductionMachineWindow'
    PorterStation = 'UIPorterStationWindow'
    PrayerStand = 'UIPrayWindow'
    TownBuildingPlace = 'UITownBuildingWindow'
}
$prerequisite = @{
    Barricade = 'A battle preparation camp with a squad flag or compatible fortification.'
    Builder = 'An active native building zone and at least one unlocked offer.'
    ChoirPlace = 'A registered singer with an open choir dock and a prepared church.'
    ConveyorCell = 'A stocked belt cell and an available pickup.'
    ConveyorTransporterStation = 'An attached transporter and a linked destination.'
    FighterContainer = 'A registered garrison with troops ready to place.'
    FightBuilder = 'An active battle preparation zone and a defense offer.'
    FlagStand = 'An active camp with a registered flag and valid placement or retrieval.'
    Garden = 'An unlocked plot and a compatible seed, fertilizer or harvest.'
    GardenStation = 'A registered gardener and a native placement marker.'
    PowerSource = 'A registered zombie, a free dock and a powered conveyor consumer.'
    PrayerStand = 'A ready sermon and the configured church and congregation zones.'
    RiverDump = 'A carried corpse eligible for the original river disposal.'
    Station = 'A compatible assigned zombie and its native work or inventory action.'
    TakeAll = 'Stocked one-time pickup followed by a second attempt.'
    TownBuildingPlace = 'A configured town lot with an eligible and affordable offer.'
    TownPalette = 'A linked order accepting the carried crate and shared credit.'
    Zombie = 'A registered zombie with matching interaction and equipment state.'
}
$catalogTrace = Join-Path $EvidencePath 'station-placements.txt'
$authored = @{}
foreach ($group in ($rows | Group-Object NativePath)) {
    $result = Read-Game Host "audit-station|find|$($group.Group.Id -join ';')" $catalogTrace
    foreach ($entry in ($result | ConvertFrom-Csv -Delimiter "`t" | Sort-Object usable)) {
        $authored[$entry.id] = $entry
    }
}

foreach ($row in ($rows | Sort-Object { $authored[$_.Id].scene }, NativePath, Id)) {
    $stationId = $row.Id
    $traceName = "station-$stationId.txt"
    $trace = Join-Path $EvidencePath $traceName
    $guid = ''
    $fixture = !$authored.ContainsKey($stationId)
    $resultStatus = 'Investigate'
    $notes = ''
    try {
        foreach ($role in 'Host','Client') {
            $null = Read-Game $role 'close-windows' $trace
            if ($BuilderOffers.ContainsKey($stationId)) {
                $null = Read-Game $role "audit-station|stage-builder-offer|$stationId|$($BuilderOffers[$stationId])" $trace
            }
            if ($PrepareSermon -and $row.NativePath -eq 'PrayerStand') {
                $null = Read-Game $role "audit-station|stage-sermon|$stationId" $trace
            }
        }
        if ($fixture) {
            if ($FixtureZone) {
                $placed = Read-Game Host "audit-station|zoned-fixture|$stationId|$FixtureZone" $trace
                $guid = [regex]::Match($placed, '^Placed ([0-9a-f-]+)').Groups[1].Value
                if (!$guid) { throw "Could not place a fixture in the native zone. $placed" }
            } else {
                $placed = Read-Game Host "audit-station|fixture|$stationId" $trace | ConvertFrom-Csv -Delimiter "`t"
                $guid = $placed.guid
                if (!$guid) { throw "Could not place a private fixture. $($placed.placement)" }
            }
            Start-Sleep -Milliseconds 300
        } else {
            $guid = $authored[$stationId].guid
        }
        $before = @{}
        foreach ($role in 'Host','Client') {
            $before[$role] = Await-View $role $guid $trace
        }
        if (@($before.Values | Where-Object { $_ -notmatch 'view=True .*controls=True' }).Count) {
            throw "The native view or controls were unavailable. Host $($before.Host). Guest $($before.Client)."
        }
        $after = @{}
        $returned = @{}
        foreach ($role in 'Host','Client') {
            $action = Read-Game $role "audit-station|interact|$guid" $trace
            $after[$role] = ($action -split "`n" | Where-Object { $_ -like 'after *' } | Select-Object -Last 1)
            if ($row.NativePath -in 'PorterStation','ConveyorTransporterStation' -and
                !(Read-Value $after[$role] 'windows')) {
                $null = Read-Game $role "audit-special|collect|$guid" $trace
                $after[$role] = Read-Game $role "audit-station|state|$guid" $trace
            }
            $null = Read-Game $role 'close-windows' $trace
            $returned[$role] = Read-Game $role "audit-station|state|$guid" $trace
            if ($action -notmatch '(?m)^available=.* error=\s*$') { throw "$role interaction raised an error. See the trace." }
        }
        foreach ($role in 'Host','Client') {
            $deadline = (Get-Date).AddSeconds(7)
            while ($returned[$role] -notmatch 'controls=True' -and (Get-Date) -lt $deadline) {
                $null = Read-Game $role 'story-advance' $trace
                $returned[$role] = Read-Game $role "audit-station|state|$guid" $trace
            }
            if ($returned[$role] -notmatch 'controls=True') {
                $stuck = Read-Game $role 'scene-share' $trace
                throw "$role did not regain control after the native interaction. $stuck"
            }
        }
        $resultStatus = 'Partial'
        $origin = if ($fixture) { 'Private placement using the native station definition.' } else { 'Original world object.' }
        $hostWindow = Read-Value $after.Host 'windows'
        $guestWindow = Read-Value $after.Client 'windows'
        $hostOffers = Read-Value $after.Host 'builds'
        $guestOffers = Read-Value $after.Client 'builds'
        $required = $expectedWindow[$row.NativePath]
        if ($required -and $hostWindow -match $required -and $guestWindow -match $required) {
            if ($row.NativePath -eq 'Builder' -and (!$hostOffers -or $hostOffers -cne $guestOffers -or
                ($BuilderOffers.ContainsKey($stationId) -and $BuilderOffers[$stationId] -notin ($hostOffers -split ',')))) {
                $notes = "$origin Both menus opened and released controls. The available build offers were empty or different."
            } else {
                $resultStatus = 'Pass'
                $notes = "$origin Both players independently opened the native window and regained control when it closed."
                if ($row.NativePath -eq 'Builder') { $notes += ' Both menus listed the same build offers.' }
            }
        } else {
            $needed = $prerequisite[$row.NativePath]
            if (!$needed) { $needed = 'An available native action and its required progress or stock.' }
            $notes = "$origin Both players reached the native interaction. Full verification requires $($needed.Substring(0,1).ToLowerInvariant() + $needed.Substring(1))"
        }
    } catch {
        $resultStatus = 'Investigate'
        $notes = ($_.Exception.Message -replace '\s+', ' ').Trim()
    } finally {
        if ($fixture -and $guid) {
            try { $null = Read-Game Host "audit-station|remove|$guid" $trace }
            catch { Add-Content -LiteralPath $trace -Value $_.Exception.Message }
        }
    }
    [pscustomobject]@{ Id=$stationId; NativePath=$row.NativePath; Status=$resultStatus; Notes=$notes; Trace=$traceName } |
        Export-Csv -LiteralPath $report -Delimiter "`t" -Encoding UTF8 -NoTypeInformation -Append
    Write-Output "$resultStatus $stationId"
}
