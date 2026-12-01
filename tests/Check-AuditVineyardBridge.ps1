param([Parameter(Mandatory)][string]$EvidencePath)

$ErrorActionPreference = 'Stop'
$trace = Join-Path $EvidencePath 'vineyard-bridge-trace.txt'
function Bridge-Probe([string]$peer, [string]$command) {
    $reply = & (Join-Path $PSScriptRoot 'GameplayProbe/Invoke-Probe.ps1') -Peer $peer -Command $command -TimeoutSeconds 25
    "$peer $reply" | Add-Content $trace
    $reply.Substring($command.Length + 1).TrimEnd()
}
function Wait-Bridge([scriptblock]$check) {
    $deadline = (Get-Date).AddSeconds(12)
    do {
        if (& $check) { return $true }
        Start-Sleep -Milliseconds 200
    } while ((Get-Date) -lt $deadline)
    return $false
}

$recipe = 'bridge_vineyard_repair'
$id = [regex]::Match((Bridge-Probe Host 'reliability-objects|bridge_vineyard'), '^OBJ ([\da-f-]+)').Groups[1].Value
if (!$id) { throw 'This checkpoint has no Vineyard bridge' }
foreach ($peer in 'Host','Client') {
    $null = Bridge-Probe $peer "reliability-near|$id"
    if ((Bridge-Probe $peer 'story-prop|bridge_vineyard') -notmatch 'variation=broken') { throw "$peer bridge is already repaired" }
    $null = Bridge-Probe $peer "audit-craft|learn|$id=$recipe"
    $null = Bridge-Probe $peer "audit-craft|qualify|$id=$recipe"
}
$null = Bridge-Probe Client "audit-craft|start|$id=$recipe"
$started = Wait-Bridge {
    $hostJob = Bridge-Probe Host "audit-craft|state|$id=$recipe"
    $guestJob = Bridge-Probe Client "audit-craft|state|$id=$recipe"
    $hostJob -match "`t$recipe`tStarted`t" -and $guestJob -match "`t$recipe`tStarted`t"
}
$completed = $false
if ($started) {
    $null = Bridge-Probe Host "audit-craft|work|$id=$recipe|20"
    $completed = Wait-Bridge {
        $hostBridge = Bridge-Probe Host 'story-prop|bridge_vineyard'
        $guestBridge = Bridge-Probe Client 'story-prop|bridge_vineyard'
        $hostBridge -match 'variation=repaired interactable=False' -and $guestBridge -match 'variation=repaired interactable=False'
    }
}
$status = if ($started -and $completed) { 'Pass' } else { 'Investigate' }
$note = if ($status -eq 'Pass') { 'Guest started the original bridge repair. Host completed its manual work and the native bridge switched to repaired on both copies.' }
    else { "Shared start=$started. Shared repaired bridge=$completed." }
[pscustomobject]@{ Station='bridge_vineyard'; Id=$recipe; Status=$status; Notes=$note; Trace='vineyard-bridge-trace.txt' } |
    Export-Csv (Join-Path $EvidencePath 'special-recipe-results.tsv') -Append -NoTypeInformation -Delimiter "`t" -Encoding utf8
"Vineyard bridge $status. $note"
