param([Parameter(Mandatory)][string]$EvidencePath, [Parameter(Mandatory)][string]$Checklist,
    [switch]$Resume, [string[]]$StationId, [switch]$UseNativeObjects, [switch]$VerifyWindows)

$ErrorActionPreference = 'Stop'
$probe = Join-Path $PSScriptRoot 'GameplayProbe/Invoke-Probe.ps1'
$report = Join-Path $EvidencePath 'station-storage-results.tsv'
$rows = Import-Csv -LiteralPath $Checklist -Delimiter "`t" | Where-Object {
    $_.Category -eq 'Station or interaction' -and $_.NativePath -eq 'Chest' -and $_.Status -ne 'Pass' -and
        (!$StationId -or $_.Id -in $StationId)
}
if ($Resume -and (Test-Path -LiteralPath $report)) {
    $complete = @(Import-Csv -LiteralPath $report -Delimiter "`t" | Where-Object {
        $_.Pass -eq 'True' -and (!$VerifyWindows -or $_.Stage -eq 'Native complete')
    } | Select-Object -ExpandProperty Id)
    $rows = $rows | Where-Object Id -notin $complete
}

function Read-Game([string]$role, [string]$command) {
    $reply = & $probe -Peer $role -Command $command -TimeoutSeconds 20
    $payload = $reply.Substring($command.Length + 1).TrimEnd()
    if ($payload -match '(?m)^ERROR(?:\s|$)') { throw $payload }
    return $payload
}

function Item-Count([string]$role, [string]$item) {
    [int][regex]::Match((Read-Game $role "count|$item"), 'player=(\d+)').Groups[1].Value
}

function Storage-Count([string]$role, [string]$guid, [string]$item) {
    $pattern = '(?m)^\s+' + [regex]::Escape($item) + 'x(\d+)\b'
    $sum = 0
    foreach ($match in [regex]::Matches((Read-Game $role "inv|$guid"), $pattern)) { $sum += [int]$match.Groups[1].Value }
    return $sum
}

function Wait-For([scriptblock]$condition) {
    $deadline = (Get-Date).AddSeconds(7)
    do {
        if (& $condition) { return $true }
        Start-Sleep -Milliseconds 200
    } while ((Get-Date) -lt $deadline)
    return $false
}

foreach ($role in 'Host','Client') {
    $null = Read-Game $role 'close-windows'
    $null = Read-Game $role 'audit-drops|clear-fixture-bag|none'
}
foreach ($row in $rows) {
    $guid = $item = $stage = $notes = ''
    $passed = $false
    try {
        $stage = 'Placement'
        if ($UseNativeObjects) {
            $placed = Read-Game Host "reliability-objects|$($row.Id)"
            $guid = [regex]::Match($placed, ('(?m)^OBJ ([0-9a-f-]+) ' + [regex]::Escape($row.Id) + ' ')).Groups[1].Value
        } else {
            $placed = Read-Game Host "repair-fixture|$($row.Id)"
            $guid = [regex]::Match($placed, 'REPAIR ([0-9a-f-]+)').Groups[1].Value
        }
        if (!$guid) { throw $placed }
        $stage = 'Native storage'
        $accepted = Read-Game Host "container-accepts|$guid|20"
        $item = [regex]::Match($accepted, '\bitems=([^,\s]+)').Groups[1].Value
        if (!$item) { throw $accepted }
        $stage = 'Host and guest view'
        if (!(Wait-For { (Read-Game Host "repair-state|$guid") -match 'view=True' -and
                         (Read-Game Client "repair-state|$guid") -match 'view=True' })) { throw 'Native view missing.' }
        # Keep fixture actors at the same height while the host checks transaction distance.
        $null = Read-Game Host "garden|position|$guid"
        $null = Read-Game Client "garden|position|$guid"
        $initialHost = Item-Count Host $item
        $initialClient = Item-Count Client $item
        $initialStock = Storage-Count Host $guid $item
        $directStock = 2
        if ($VerifyWindows) {
            $stage = 'Native inventory window'
            foreach ($role in 'Host','Client') {
                if ((Read-Game $role "container-open-native|$guid") -ne 'STORAGE opened=True' -or
                    (Read-Game $role 'close-windows') -notmatch 'UI\w*ChestWindow') { throw "$role did not open the native storage window." }
            }
            $stage = 'Guest deposit'
            $null = Read-Game Client "give|$item|1"
            if ((Item-Count Client $item) -ne ($initialClient + 1)) { throw 'The guest could not carry the accepted stock item.' }
            $null = Read-Game Client "tx-move|$guid|put|$item|1"
            if (!(Wait-For { (Item-Count Client $item) -eq $initialClient -and
                             (Storage-Count Host $guid $item) -eq ($initialStock + 1) -and
                             (Storage-Count Client $guid $item) -eq ($initialStock + 1) })) { throw 'The guest deposit did not settle on both copies.' }
            $directStock = 1
        }
        $stage = 'Stock synchronization'
        $added = Read-Game Host "container-add|$guid|$item|$directStock"
        if ($added -notmatch 'ADD True') { throw $added }
        if (!(Wait-For { (Storage-Count Host $guid $item) -eq ($initialStock + 2) -and
                         (Storage-Count Client $guid $item) -eq ($initialStock + 2) })) { throw 'The two copies did not agree on the added stack.' }
        $stage = 'Guest withdrawal'
        $null = Read-Game Client "tx-move|$guid|take|$item|1"
        if (!(Wait-For { (Storage-Count Client $guid $item) -eq ($initialStock + 1) -and
                         (Item-Count Client $item) -eq ($initialClient + 1) })) { throw 'The guest did not receive exactly one item.' }
        $stage = 'Host withdrawal'
        $null = Read-Game Host "tx-move|$guid|take|$item|1"
        $passed = Wait-For { (Item-Count Host $item) -eq ($initialHost + 1) -and
                             (Item-Count Client $item) -eq ($initialClient + 1) -and
                             (Storage-Count Host $guid $item) -eq $initialStock -and
                             (Storage-Count Client $guid $item) -eq $initialStock }
        if (!$passed) { throw 'Stock and both inventories did not settle at the expected counts.' }
        $stage = if ($VerifyWindows) { 'Native complete' } else { 'Complete' }
    } catch { $notes = $_.Exception.Message -replace '\s+', ' ' }
    [pscustomobject]@{ Id = $row.Id; Guid = $guid; Item = $item; Stage = $stage; Pass = $passed; Notes = $notes } |
        Export-Csv -LiteralPath $report -Delimiter "`t" -NoTypeInformation -Append -Encoding UTF8
    "Storage $($row.Id) $stage pass=$passed $notes"
}
