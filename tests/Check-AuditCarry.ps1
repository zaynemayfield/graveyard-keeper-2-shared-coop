param([Parameter(Mandatory)][string]$EvidencePath)

$ErrorActionPreference = 'Stop'
$report = Join-Path $EvidencePath 'carry-results.tsv'
$items = Import-Csv (Join-Path $EvidencePath 'gameplay-items-peer0.tsv') -Delimiter "`t" |
    Where-Object { $_.size -eq 'Big' -and $_.id -ne 'body_zombie' }

function Carry-Probe([int]$peer, [string]$command) {
    $role = if ($peer -eq 0) { 'Host' } else { 'Client' }
    $reply = & (Join-Path $PSScriptRoot 'GameplayProbe/Invoke-Probe.ps1') -Peer $role -Command $command -TimeoutSeconds 20
    $payload = $reply.Substring($command.Length + 1).TrimEnd()
    if ($payload -match '(?m)^ERROR(?:\s|$)') { throw $payload }
    return $payload
}

function Carry-Ground([int]$peer, [string]$id) {
    $row = Carry-Probe $peer "audit-drops|ground|$id" | ConvertFrom-Csv -Delimiter "`t"
    return ($null -ne $row -and $row.drop -eq $id -and $row.size -eq 'Big' -and $row.count -eq 1)
}

function Wait-Carry([int]$seconds, [scriptblock]$check) {
    $deadline = (Get-Date).AddSeconds($seconds)
    do {
        if (& $check) { return $true }
        Start-Sleep -Milliseconds 250
    } while ((Get-Date) -lt $deadline)
    return $false
}

$landmarks = @(foreach ($peer in 0,1) {
    $xy = [regex]::Match((Carry-Probe $peer 'where'), '^WHERE ([\-\d.]+) ([\-\d.]+) ')
    if (!$xy.Success) { throw 'Could not read a private carry-game position.' }
    "$($xy.Groups[1].Value)|$($xy.Groups[2].Value)"
})
$index = 0
foreach ($item in $items) {
    $owner = $index % 2
    $index++
    $viewer = 1 - $owner
    foreach ($peer in 0,1) { Carry-Probe $peer "body-to|$($landmarks[$peer])" | Out-Null }
    $outcome = Carry-Probe $viewer "spawn|$($item.id)|1|4"
    $id = [regex]::Match($outcome, 'SPAWN ([0-9a-f-]+)').Groups[1].Value
    if (!$id) { throw "Missing ground identity for $($item.id)." }
    $visible = Wait-Carry 6 { (Carry-Ground 0 $id) -and (Carry-Ground 1 $id) }
    $carried = $false
    $restored = $false
    if ($visible) {
        Carry-Probe $owner "gather-near|$id" | Out-Null
        Start-Sleep -Milliseconds 500
        Carry-Probe $owner "gather-big|$id" | Out-Null
        $carried = Wait-Carry 7 {
            (Carry-Probe $owner 'gather-held') -match ("HELD True item=" + [regex]::Escape($item.id) + "\b") -and
            (Carry-Probe $viewer 'gather-held') -match 'remote=1\b' -and
            !(Carry-Ground 0 $id) -and !(Carry-Ground 1 $id)
        }
        if ((Carry-Probe $owner 'gather-held') -match 'HELD True') {
            Carry-Probe $owner 'gather-set-down' | Out-Null
            $restored = Wait-Carry 7 { (Carry-Ground 0 $id) -and (Carry-Ground 1 $id) }
        }
    }
    $pass = $visible -and $carried -and $restored
    [pscustomobject][ordered]@{
        Id = $item.id; Collector = $owner; DropId = $id; BothOnGround = $visible
        SharedCarry = $carried; BothSetDown = $restored; Pass = $pass
    } | Export-Csv -LiteralPath $report -Delimiter "`t" -NoTypeInformation -Append -Encoding UTF8
    "$($item.id) carry and put-down pass=$pass"
}
