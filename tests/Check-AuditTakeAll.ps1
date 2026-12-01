param(
    [Parameter(Mandatory)][string]$EvidencePath,
    [string[]]$Station = @('chest_take_all','intro_prison_secret_wall','intro_scout_chees','table_with_note','world_chest'),
    [ValidateSet('TakeAll','ConveyorCell')][string]$NativePath = 'TakeAll',
    [string]$ItemId = 'clay'
)

$ErrorActionPreference = 'Stop'
New-Item -ItemType Directory -Path $EvidencePath -Force | Out-Null
$probe = Join-Path $PSScriptRoot 'GameplayProbe/Invoke-Probe.ps1'
$report = Join-Path $EvidencePath 'station-interaction-results.tsv'

function Read-Game($role, $command) {
    $reply = & $probe -Peer $role -Command $command -TimeoutSeconds 15
    Add-Content -LiteralPath $trace "$role $reply"
    if ($reply -match '(?m)^ERROR ') { throw $reply }
    return $reply.Substring($command.Length + 1).TrimEnd()
}

function Read-ItemBalance($role, $item) {
    $bag = Read-Game $role "count|$item"
    $held = Read-Game $role 'gather-held'
    $drops = Read-Game $role "gather-drops|$item"
    return [pscustomobject]@{
        Bag = [int][regex]::Match($bag, 'player=(\d+)').Groups[1].Value +
            [int]($held -match ('^HELD True item=' + [regex]::Escape($item) + ' '))
        Drops = $drops
        Quantity = [int]([regex]::Matches($drops, 'count=(\d+)') | ForEach-Object { [int]$_.Groups[1].Value } | Measure-Object -Sum).Sum
    }
}

foreach ($stationId in $Station) {
    $traceName = "pickup-$stationId.txt"
    $trace = Join-Path $EvidencePath $traceName
    $results = foreach ($starter in 'Client','Host') {
        $other = if ($starter -eq 'Host') {'Client'} else {'Host'}
        $guid = ''
        $item = $ItemId
        $itemPattern = [regex]::Escape($item)
        try {
            $placed = Read-Game Host "audit-station|fixture|$stationId" | ConvertFrom-Csv -Delimiter "`t"
            $guid = $placed.guid
            if (!$guid) { throw "Could not place the fixture. $($placed.placement)" }
            foreach ($role in 'Host','Client') {
                $null = Read-Game $role 'close-windows'
                $null = Read-Game $role "garden|position|$guid"
            }
            $beforeHost = Read-ItemBalance Host $item
            $beforeClient = Read-ItemBalance Client $item
            $stocked = Read-Game Host "container-add|$guid|$item|1"
            if ($stocked -notmatch 'ADD True') { throw $stocked }
            $deadline = (Get-Date).AddSeconds(6)
            do {
                $guest = Read-Game Client "audit-station|state|$guid"
            } until ($guest -match "stock=.*\b${itemPattern}:1\b" -or (Get-Date) -gt $deadline)
            if ($guest -notmatch "stock=.*\b${itemPattern}:1\b") { throw 'Guest did not receive the one-item stock.' }
            if ((Read-Game $starter "audit-station|interact|$guid") -notmatch 'available=True handled=True error=\s*\r?\n') {
                throw "$starter could not activate the stocked native pickup."
            }
            Start-Sleep -Milliseconds 1600
            $second = Read-Game $other "audit-station|interact|$guid"
            $states = @('Host','Client' | ForEach-Object { Read-Game $_ "audit-station|state|$guid" })
            $afterHost = Read-ItemBalance Host $item
            $afterClient = Read-ItemBalance Client $item
            $totalChange = $afterHost.Bag - $beforeHost.Bag + $afterClient.Bag - $beforeClient.Bag +
                $afterHost.Quantity - $beforeHost.Quantity
            if ($totalChange -ne 1 -or $afterHost.Quantity -ne $afterClient.Quantity -or
                @($states | Where-Object { $_ -match "stock=.*\b${itemPattern}:" -or
                    ($NativePath -eq 'TakeAll' -and $_ -notmatch 'usable=False') }).Count -or
                $second -match 'handled=True') {
                throw "$starter pickup and $other repeat left quantity delta $totalChange and world stock $($afterHost.Quantity)/$($afterClient.Quantity). See the remaining interaction state in the trace."
            }
            "$starter passed"
        } catch {
            ($_.Exception.Message -replace '\s+', ' ').Trim()
        } finally {
            if ($guid) {
                try { $null = Read-Game Host "audit-station|remove|$guid" }
                catch { Add-Content -LiteralPath $trace $_.Exception.Message }
            }
        }
    }
    $status = if (($results -join ', ') -eq 'Client passed, Host passed') {'Pass'} else {'Investigate'}
    $notes = if ($status -eq 'Pass') {
        'Both roles took the only stocked item in separate private fixtures. Stock cleared on both copies, the other player could not take it again, and total item quantity increased by one each time.'
    } else { $results -join ' ' }
    [pscustomobject]@{ Id=$stationId; NativePath=$NativePath; Status=$status; Notes=$notes; Trace=$traceName } |
        Export-Csv -LiteralPath $report -Delimiter "`t" -Append -NoTypeInformation -Encoding UTF8
    Write-Output "$status $stationId"
}
