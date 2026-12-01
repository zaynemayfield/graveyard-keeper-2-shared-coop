param([Parameter(Mandatory)][string]$EvidencePath)

$ErrorActionPreference = 'Stop'
$report = Join-Path $EvidencePath 'unloaded-drop-results.txt'

function Unloaded-Probe([int]$peer, [string]$command) {
    $role = if ($peer -eq 0) { 'Host' } else { 'Client' }
    $reply = & (Join-Path $PSScriptRoot 'GameplayProbe/Invoke-Probe.ps1') -Peer $role -Command $command -TimeoutSeconds 30
    $payload = $reply.Substring($command.Length + 1).TrimEnd()
    if ($payload -match '(?m)^ERROR(?:\s|$)') { throw $payload }
    return $payload
}

function Wait-Unloaded([int]$seconds, [scriptblock]$assertion) {
    $deadline = (Get-Date).AddSeconds($seconds)
    do {
        if (& $assertion) { return $true }
        Start-Sleep -Milliseconds 400
    } while ((Get-Date) -lt $deadline)
    return $false
}

$ids = @(
    Unloaded-Probe 0 'audit-drops|unloaded-spawn|stick|Prison'
    Unloaded-Probe 0 'audit-drops|unloaded-spawn|stick|Prison'
    Unloaded-Probe 1 'audit-drops|unloaded-spawn|stick|Prison'
)
$keys = $ids -join ';'
function Same-QueuedDrops {
    foreach ($peer in 0,1) {
        $rows = @(Unloaded-Probe $peer "audit-drops|ground|$keys" | ConvertFrom-Csv -Delimiter "`t")
        if ($rows.Count -ne 3 -or @($rows | Where-Object {
            $_.drop -in $ids -and $_.id -eq 'stick' -and $_.count -eq 1 -and $_.view -eq 'False'
        }).Count -ne 3) { return $false }
    }
    return $true
}
$live = Wait-Unloaded 12 { Same-QueuedDrops }
"Shared unloaded placements passed $live" | Tee-Object -FilePath $report
if (!$live) { throw 'The three native placements did not converge.' }
Unloaded-Probe 0 "audit-drops|ground|$keys" | Add-Content -LiteralPath $report
Unloaded-Probe 1 "audit-drops|ground|$keys" | Add-Content -LiteralPath $report

Unloaded-Probe 1 'go-to-menu' | Out-Null
if (!(Wait-Unloaded 45 { (Unloaded-Probe 1 'menu-status') -match 'listening=False.*gameState=MainMenu' })) {
    throw 'The private guest did not return to the menu.'
}
Unloaded-Probe 1 'menu-bootstrap|127.0.0.1|8897|Reliability1' | Out-Null
if (!(Wait-Unloaded 100 { (Unloaded-Probe 1 'party-state') -match 'welcomed=True' })) {
    throw 'The guest did not complete the fresh world copy.'
}
$rejoined = Wait-Unloaded 18 { Same-QueuedDrops }
"All three original offscreen IDs survived a fresh world copy $rejoined" | Tee-Object -FilePath $report -Append
Unloaded-Probe 1 "audit-drops|ground|$keys" | Add-Content -LiteralPath $report
if (!$rejoined) { throw 'The rejoined guest did not receive the three original queued drops.' }
