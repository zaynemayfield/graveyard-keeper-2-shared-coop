param([Parameter(Mandatory)][string]$EvidencePath, [Parameter(Mandatory)][string]$Checklist, [switch]$QuarryOnly)

$ErrorActionPreference = 'Stop'
$trace = Join-Path $EvidencePath 'zombie-station-trace.txt'
$report = Join-Path $EvidencePath 'special-recipe-results.tsv'
$cases = @(Import-Csv $Checklist -Delimiter "`t" | Where-Object {
    $_.Category -eq 'Recipe' -and $_.Status -eq 'Pending' -and $_.Id -match '_zombie_craft$' -and
        (!$QuarryOnly -or $_.Id -like 'carrier_*')
})

function Zombie-Probe([string]$peer, [string]$command) {
    $reply = & (Join-Path $PSScriptRoot 'GameplayProbe/Invoke-Probe.ps1') -Peer $peer -Command $command -TimeoutSeconds 18
    "$peer $reply" | Add-Content $trace
    $reply.Substring($command.Length + 1).TrimEnd()
}

function Wait-Zombie([scriptblock]$check, [int]$seconds = 5) {
    $deadline = (Get-Date).AddSeconds($seconds)
    do {
        if (& $check) { return $true }
        Start-Sleep -Milliseconds 200
    } while ((Get-Date) -lt $deadline)
    return $false
}

$null = Zombie-Probe Host 'audit-craft|anchor|none'
$index = 0
foreach ($case in $cases) {
    $station = $case.Context
    $recipe = $case.Id
    $actor = if ($index++ % 2) { 'Host' } else { 'Client' }
    $other = if ($actor -eq 'Host') { 'Client' } else { 'Host' }
    $fixture = Zombie-Probe Host "audit-craft|fixture|$station=$recipe"
    $id = @($fixture | ConvertFrom-Csv -Delimiter "`t")[0].object
    $status = 'Investigate'
    $note = "Station fixture failed. $fixture"
    if ($id -and (Wait-Zombie { (Zombie-Probe Client "audit-town|near|$id") -eq "Near $id" })) {
        $storage = ''
        try {
            foreach ($peer in 'Host','Client') {
                $null = Zombie-Probe $peer "audit-town|near|$id"
                $null = Zombie-Probe $peer "audit-craft|learn|$id=$recipe"
            }
            $storage = [regex]::Match((Zombie-Probe Host "audit-special|zombie-storage|$id|$recipe"), '^Storage ([\da-f-]+)').Groups[1].Value
            $before = Zombie-Probe Host "audit-special|zombie-output|$id|$recipe"
            $seed = Zombie-Probe $actor "audit-special|zombie-seed|$id"
            $worker = [regex]::Match($seed, '^Zombie ([\da-f-]+)').Groups[1].Value
            $interacted = Zombie-Probe $actor "audit-special|interact|$id"
            $installed = $worker -and (Wait-Zombie {
                (Zombie-Probe Host "audit-special|zombie-state|$id") -match "^worker=$worker " -and
                    (Zombie-Probe Client "audit-special|zombie-state|$id") -match "^worker=$worker "
            })
            $active = $installed -and (Wait-Zombie {
                (Zombie-Probe Host "audit-special|zombie-state|$id") -match "job=$recipe " -and
                    (Zombie-Probe Client "audit-special|zombie-state|$id") -match "job=$recipe "
            })
            $output = $false
            if ($active) {
                $null = Zombie-Probe Host "audit-special|zombie-finish|$id|$storage"
                $output = Wait-Zombie {
                    $hostStock = Zombie-Probe Host "audit-special|zombie-output|$id|$recipe"
                    $guestStock = Zombie-Probe Client "audit-special|zombie-output|$id|$recipe"
                    $hostStock -ne $before -and $hostStock -ceq $guestStock
                }
            }
            $removed = $false
            if ($installed) {
                $null = Zombie-Probe $other "audit-special|interact|$id"
                $removed = Wait-Zombie {
                    (Zombie-Probe Host "audit-special|zombie-state|$id") -match '^worker= type=' -and
                        (Zombie-Probe Client "audit-special|zombie-state|$id") -match '^worker= type='
                }
            }
            $note = "$actor used the original station action. $interacted. Both saw worker=$installed, both saw native job=$active, native completion produced shared storage output=$output, and the other player removed it=$removed."
            if ($installed -and $active -and $removed) { $status = if ($output) { 'Pass' } else { 'Partial' } }
        }
        catch { $note = $_.Exception.Message }
        finally {
            foreach ($peer in 'Host','Client') { $null = Zombie-Probe $peer 'corpse-fixture|drop' }
            if ($storage) { $null = Zombie-Probe Host "audit-craft|remove-fixture|$storage=$recipe" }
            $null = Zombie-Probe Host "audit-craft|remove-fixture|$id=$recipe"
        }
    }
    [pscustomobject]@{ Station=$station; Id=$recipe; Status=$status; Notes=$note; Trace='zombie-station-trace.txt' } |
        Export-Csv $report -Append -NoTypeInformation -Delimiter "`t" -Encoding utf8
    "$station $status $note"
}
