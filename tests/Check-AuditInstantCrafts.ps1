param([Parameter(Mandatory)][string]$EvidencePath, [Parameter(Mandatory)][string]$Checklist)

$ErrorActionPreference = 'Stop'
$trace = Join-Path $EvidencePath 'instant-craft-trace.txt'
$report = Join-Path $EvidencePath 'special-recipe-results.tsv'
$cases = Import-Csv $Checklist -Delimiter "`t" | Where-Object {
    $_.Category -eq 'Recipe' -and $_.Status -eq 'Pending' -and $_.Id -match '^(fuel_|test_fuel_|alchemy_bottle_\d+_put$)'
}

function Instant-Probe([int]$peer, [string]$command) {
    $role = if ($peer -eq 0) { 'Host' } else { 'Client' }
    $reply = & (Join-Path $PSScriptRoot 'GameplayProbe/Invoke-Probe.ps1') -Peer $role -Command $command -TimeoutSeconds 25
    "$role $reply" | Add-Content $trace
    $reply.Substring($command.Length + 1).TrimEnd()
}

function Wait-Instant([scriptblock]$check) {
    $deadline = (Get-Date).AddSeconds(7)
    do {
        if (& $check) { return $true }
        Start-Sleep -Milliseconds 150
    } while ((Get-Date) -lt $deadline)
    return $false
}

function Bag-Count([int]$peer, [string]$id) {
    return [int][regex]::Match((Instant-Probe $peer "count|$id"), 'player=(\d+)').Groups[1].Value
}

$null = Instant-Probe 0 'audit-craft|anchor|none'
$null = Instant-Probe 0 'party-talent-value|talent_red|20'
$caseIndex = 0
foreach ($case in $cases) {
    $station = $case.Context
    $recipe = $case.Id
    $actor = 1 - $caseIndex++ % 2
    $other = 1 - $actor
    $fixture = Instant-Probe 0 "audit-craft|fixture|$station=$recipe"
    $id = @($fixture | ConvertFrom-Csv -Delimiter "`t")[0].object
    $pass = $false
    $note = "Fixture unavailable. $fixture"
    if ($id -and (Wait-Instant { (Instant-Probe 1 "audit-town|near|$id") -eq "Near $id" })) {
        foreach ($peer in 0,1) {
            $null = Instant-Probe $peer "audit-town|near|$id"
            $null = Instant-Probe $peer "audit-craft|learn|$id=$recipe"
        }
        $details = Instant-Probe $actor "audit-special|describe|$id|$recipe"
        $need = [regex]::Match($details, 'needs=([^\s:]+):(\d+)\s+output=(\S+)')
        if ($need.Success) {
            $ingredient = $need.Groups[1].Value
            $quantity = [int]$need.Groups[2].Value
            $output = $need.Groups[3].Value
            $null = Instant-Probe $actor "give|$ingredient|$quantity"
            $before = Bag-Count $actor $ingredient
            $otherBefore = Bag-Count $other $ingredient
            $started = Instant-Probe $actor "audit-special|instant|$id|$recipe"
            $pass = $started -match 'status=OK.*completed=True' -and (Wait-Instant {
                $hostStock = Instant-Probe 0 "audit-special|state|$id"
                $guestStock = Instant-Probe 1 "audit-special|state|$id"
                $hostStock -ceq $guestStock -and $hostStock -match "stored=$([regex]::Escape($output))x[1-9]\d* " -and
                    (Bag-Count $actor $ingredient) -eq ($before - $quantity) -and (Bag-Count $other $ingredient) -eq $otherBefore
            })
            $note = if ($pass) { "Player $actor used $quantity $ingredient. The other player paid nothing, and both saw the same $output stock. $started" } else { $started }
        } else { $note = $details }
        $null = Instant-Probe 0 "audit-craft|remove-fixture|$id=$recipe"
    }
    [pscustomobject]@{ Station=$station; Id=$recipe; Status=$(if ($pass) { 'Pass' } else { 'Investigate' }); Notes=$note; Trace='instant-craft-trace.txt' } |
        Export-Csv $report -Append -NoTypeInformation -Delimiter "`t" -Encoding utf8
    "$station $recipe pass=$pass $note"
}
