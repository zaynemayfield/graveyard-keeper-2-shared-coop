param([Parameter(Mandatory)][string]$EvidencePath, [ValidateRange(0,26)][int]$Limit = 0, [string[]]$Recipe, [switch]$Resume)

$ErrorActionPreference = 'Stop'
$report = Join-Path $EvidencePath 'embalm-recipe-results.tsv'
$recipes = @(Import-Csv (Join-Path $EvidencePath 'gameplay-recipes-peer0.tsv') -Delimiter "`t" |
    Where-Object { $_.station -in 'embalm_table_1','embalm_table_2' -and $_.id -like 'embalm_*' -and (!$Recipe -or $_.id -in $Recipe) })
if ($Resume -and (Test-Path -LiteralPath $report)) {
    $passed = @(Import-Csv -LiteralPath $report -Delimiter "`t" | Where-Object Pass -eq True | ForEach-Object { "$($_.Station)=$($_.Id)" })
    $recipes = @($recipes | Where-Object { "$($_.station)=$($_.id)" -notin $passed })
}
if ($Limit) { $recipes = @($recipes | Select-Object -First $Limit) }

function Embalm-Probe([int]$peer, [string]$command) {
    $role = if ($peer -eq 0) { 'Host' } else { 'Client' }
    $reply = & (Join-Path $PSScriptRoot 'GameplayProbe/Invoke-Probe.ps1') -Peer $role -Command $command -TimeoutSeconds 18
    $payload = $reply.Substring($command.Length + 1).TrimEnd()
    if ($payload -match '(?m)^ERROR(?:\s|$)') { throw $payload }
    return $payload
}

function Wait-Embalm([scriptblock]$check) {
    $deadline = (Get-Date).AddSeconds(8)
    do {
        if (& $check) { return $true }
        Start-Sleep -Milliseconds 250
    } while ((Get-Date) -lt $deadline)
    return $false
}

for ($index = 0; $index -lt $recipes.Count; $index++) {
    $entry = $recipes[$index]
    $actor = 1 - $index % 2
    $other = 1 - $actor
    $reaction = $entry.id.Substring('embalm_'.Length)
    $table = [regex]::Match((Embalm-Probe 0 "repair-fixture|$($entry.station)"), 'REPAIR ([0-9a-f-]+)').Groups[1].Value
    if (!$table -or !(Wait-Embalm { (Embalm-Probe 1 "corpse-fixture|embalm-state|$table") -match 'body=none' })) {
        throw "Both games did not load $($entry.station)."
    }
    foreach ($peer in 0,1) {
        Embalm-Probe $peer 'close-windows' | Out-Null
        Embalm-Probe $peer 'corpse-fixture|drop' | Out-Null
    }
    $carry = [regex]::Match((Embalm-Probe $actor 'corpse-fixture|embalm-body'), 'body=([0-9a-f-]+)').Groups[1].Value
    foreach ($peer in 0,1) { Embalm-Probe $peer "reliability-near|$table" | Out-Null }
    Start-Sleep -Milliseconds 650
    $interaction = Embalm-Probe $actor "work-lock|interact|$table"
    $placed = $carry -and (Wait-Embalm {
        (Embalm-Probe 0 "corpse-fixture|embalm-state|$table") -match "body=$carry " -and
        (Embalm-Probe 1 "corpse-fixture|embalm-state|$table") -match "body=$carry "
    })
    $started = $false
    $paid = $false
    $finished = $false
    $taken = $false
    if ($placed) {
        $before = [regex]::Match((Embalm-Probe $actor "count|$reaction"), 'player=(\d+)').Groups[1].Value
        Embalm-Probe $actor "give|$reaction|1" | Out-Null
        Embalm-Probe $actor "work-lock|interact|$table" | Out-Null
        Embalm-Probe $actor "corpse-fixture|embalm-use|$table|$reaction" | Out-Null
        $started = Wait-Embalm {
            (Embalm-Probe 0 "corpse-fixture|embalm-state|$table") -match "recipe=$($entry.id) " -and
            (Embalm-Probe 1 "corpse-fixture|embalm-state|$table") -match "recipe=$($entry.id) "
        }
        if ($started) {
            $paid = Wait-Embalm { (Embalm-Probe $actor "count|$reaction") -match "player=$before\b" }
            $job = "$table=$($entry.id)"
            for ($step = 0; $step -lt 6; $step++) {
                Embalm-Probe 0 "audit-craft|advance-timed|$job|60" | Out-Null
                if ((Embalm-Probe 0 "corpse-fixture|embalm-state|$table") -match 'recipe=none ') { break }
            }
            $finished = Wait-Embalm {
                $hostState = Embalm-Probe 0 "corpse-fixture|embalm-state|$table"
                $hostState -match "body=$carry recipe=none .*pockets=.*$([regex]::Escape($reaction))" -and
                $hostState -ceq (Embalm-Probe 1 "corpse-fixture|embalm-state|$table")
            }
            if ($finished) {
                Embalm-Probe $other "corpse-fixture|embalm-take|$table" | Out-Null
                $taken = Wait-Embalm {
                    (Embalm-Probe $other 'corpse-state') -match "carried=$carry " -and
                    (Embalm-Probe $actor "corpse-fixture|embalm-state|$table") -match 'body=none '
                }
            }
        }
    }
    [pscustomobject][ordered]@{
        Station=$entry.station; Id=$entry.id; Starter=$actor; Body=$carry; SharedPlacement=[bool]$placed;
        SharedStart=$started; ExactPayment=$paid; SharedTreatment=$finished; OtherPlayerTookBody=$taken;
        Pass=($placed -and $started -and $paid -and $finished -and $taken)
    } | Export-Csv -LiteralPath $report -Delimiter "`t" -NoTypeInformation -Append -Encoding UTF8
    "$($entry.station) $($entry.id) placed=$placed started=$started paid=$paid treated=$finished taken=$taken. $interaction"
    if ($taken) { Embalm-Probe $other 'corpse-fixture|drop' | Out-Null }
    Embalm-Probe 0 "audit-craft|remove-fixture|$table=$($entry.id)" | Out-Null
}
