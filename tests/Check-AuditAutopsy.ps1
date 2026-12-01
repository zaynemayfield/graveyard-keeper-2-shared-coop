param([Parameter(Mandatory)][string]$EvidencePath, [ValidateRange(1,12)][int]$BatchSize = 6, [int]$Limit = 0,
    [string[]]$Recipe, [switch]$Resume, [switch]$ZombieChanges, [switch]$VerifyExtraction)

$ErrorActionPreference = 'Stop'
$report = Join-Path $EvidencePath $(if ($VerifyExtraction) {'autopsy-extraction-results.tsv'} else {'autopsy-recipe-results.tsv'})
$operations = if ($VerifyExtraction) { '^extract_' } elseif ($ZombieChanges) { '^change_' } else { '^(extract|insert)_' }
$recipes = @(Import-Csv (Join-Path $EvidencePath 'gameplay-recipes-peer0.tsv') -Delimiter "`t" |
    Where-Object { $_.autopsy -eq 'True' -and $_.id -match $operations -and (!$Recipe -or $_.id -in $Recipe) } |
    Sort-Object id,station)
if ($Resume -and (Test-Path -LiteralPath $report)) {
    $passed = @(Import-Csv -LiteralPath $report -Delimiter "`t" | Where-Object Pass -eq True | ForEach-Object { "$($_.Station)=$($_.Id)" })
    $recipes = @($recipes | Where-Object { "$($_.station)=$($_.id)" -notin $passed })
}
if ($Limit) { $recipes = @($recipes | Select-Object -First $Limit) }

function Autopsy-Probe([int]$peer, [string]$command) {
    $role = if ($peer -eq 0) { 'Host' } else { 'Client' }
    $reply = & (Join-Path $PSScriptRoot 'GameplayProbe/Invoke-Probe.ps1') -Peer $role -Command $command -TimeoutSeconds 18
    return $reply.Substring($command.Length + 1).TrimEnd()
}

function Wait-Autopsy([scriptblock]$check, [int]$seconds = 7) {
    $deadline = (Get-Date).AddSeconds($seconds)
    do {
        if (& $check) { return $true }
        Start-Sleep -Milliseconds 200
    } while ((Get-Date) -lt $deadline)
    return $false
}

function Organ-Count([int]$peer, [string]$organ, [switch]$IncludeGround) {
    $bag = [int][regex]::Match((Autopsy-Probe $peer "count|$organ"), 'player=(\d+)').Groups[1].Value
    if ($IncludeGround) {
        $bag += [int][regex]::Match((Autopsy-Probe $peer "drop-count|$organ"), '=(\d+)').Groups[1].Value
    }
    return $bag
}

foreach ($peer in 0,1) { Autopsy-Probe $peer 'audit-craft|anchor|none' | Out-Null }
for ($offset = 0; $offset -lt $recipes.Count; $offset += $BatchSize) {
    $batch = $recipes[$offset..([Math]::Min($offset + $BatchSize, $recipes.Count) - 1)]
    $requests = ($batch | ForEach-Object { "$($_.station)=$($_.id)" }) -join ';'
    $fixtures = @(Autopsy-Probe 0 "audit-craft|fixture|$requests" | ConvertFrom-Csv -Delimiter "`t")
    for ($i = 0; $i -lt $batch.Count; $i++) {
        $entry = $batch[$i]
        $table = ($fixtures | Where-Object { $_.recipe -eq $entry.id -and $_.station -eq $entry.station }).object
        $actor = 1 - ($offset + $i) % 2
        $other = 1 - $actor
        $organ = $entry.id -replace '^(extract|insert|change)_',''
        $insert = !$entry.id.StartsWith('extract_')
        $oldOrgan = ''
        $body = ''
        $started = $false
        $finished = $false
        $paid = $false
        $extracted = 0
        $placed = $false
        $submission = 'No fixture'
        if ($table) {
            $job = "$table=$($entry.id)"
            foreach ($peer in 0,1) {
                Autopsy-Probe $peer 'close-windows' | Out-Null
                Autopsy-Probe $peer 'corpse-fixture|drop' | Out-Null
                Autopsy-Probe $peer "audit-craft|qualify|$job" | Out-Null
            }
            $before = [int][regex]::Match((Autopsy-Probe $actor "count|$organ"), 'player=(\d+)').Groups[1].Value
            if ($ZombieChanges) {
                $preparation = Autopsy-Probe 0 "corpse-fixture|autopsy-zombie|$organ"
                $body = [regex]::Match($preparation, 'zombie=([0-9a-f-]+)').Groups[1].Value
                $oldOrgan = [regex]::Match($preparation, 'old=(\S+)').Groups[1].Value
                if (!$body) { $submission = $preparation }
                if ($body -and (Wait-Autopsy { (Autopsy-Probe $actor 'story-zombie-records') -match "$body registered=True" } 5)) {
                    Autopsy-Probe $actor "gather-near|$body" | Out-Null
                    Autopsy-Probe $actor "gather-big|$body" | Out-Null
                    if (Wait-Autopsy { (Autopsy-Probe $actor 'gather-held') -match 'True item=body_zombie' } 5) {
                        Autopsy-Probe $actor "audit-craft|qualify|$job" | Out-Null
                    }
                }
            } else {
                $bodyCommand = if ($insert) { 'corpse-fixture|autopsy-body' } else { "corpse-fixture|autopsy-body|$organ" }
                $body = [regex]::Match((Autopsy-Probe $actor $bodyCommand), 'body=([0-9a-f-]+)').Groups[1].Value
            }
            if ($body) { Autopsy-Probe $actor "work-lock|interact|$table" | Out-Null }
            $placed = $body -and (Wait-Autopsy {
                (Autopsy-Probe 0 "corpse-fixture|embalm-state|$table") -match "body=$body " -and
                (Autopsy-Probe 1 "corpse-fixture|embalm-state|$table") -match "body=$body "
            } 4)
            if ($placed) {
                if ($insert) { Autopsy-Probe $actor "give|$organ|1" | Out-Null }
                Autopsy-Probe $actor "work-lock|interact|$table" | Out-Null
                if ($VerifyExtraction) { $originalTotal = (Organ-Count 0 $organ -IncludeGround) + (Organ-Count 1 $organ) }
                $submission = Autopsy-Probe $actor "corpse-fixture|autopsy-use|$table|$($entry.id)"
                if ($submission -like 'AUTOPSY submitted *') {
                    $started = Wait-Autopsy {
                        (Autopsy-Probe 0 "corpse-fixture|embalm-state|$table") -match "recipe=$($entry.id) " -and
                        (Autopsy-Probe 1 "corpse-fixture|embalm-state|$table") -match "recipe=$($entry.id) "
                    } 4
                }
                if ($started) {
                    for ($step = 0; $step -lt 6; $step++) {
                        Autopsy-Probe $other "audit-craft|work|$job|4" | Out-Null
                        Autopsy-Probe 0 "audit-craft|advance-timed|$job" | Out-Null
                        if ((Autopsy-Probe 0 "corpse-fixture|embalm-state|$table") -match 'recipe=none ') { break }
                    }
                    $finished = Wait-Autopsy {
                        $state = Autopsy-Probe 0 "corpse-fixture|embalm-state|$table"
                        $hasOrgan = $state -match "pockets=.*\b$([regex]::Escape($organ))(,|$)"
                        $state -match "body=$body recipe=none " -and $hasOrgan -eq $insert -and
                        (!$oldOrgan -or $state -notmatch "pockets=.*\b$([regex]::Escape($oldOrgan))(,|$)") -and
                        $state -ceq (Autopsy-Probe 1 "corpse-fixture|embalm-state|$table")
                    } 4
                    $paid = !$insert -or (Autopsy-Probe $actor "count|$organ") -match "player=$before\b"
                    if ($VerifyExtraction) {
                        $paid = Wait-Autopsy {
                            ((Organ-Count 0 $organ -IncludeGround) + (Organ-Count 1 $organ)) -eq ($originalTotal + 1)
                        } 6
                        $extracted = (Organ-Count 0 $organ -IncludeGround) + (Organ-Count 1 $organ) - $originalTotal
                        $paid = $paid -and $extracted -eq 1
                    }
                }
            }
            Autopsy-Probe 0 "audit-craft|remove-fixture|$job" | Out-Null
        }
        $record = [ordered]@{
            Station=$entry.station; Id=$entry.id; Starter=$actor; Body=$body; SharedPlacement=[bool]$placed;
            Submitted=$submission; SharedStart=$started; SharedResult=$finished; Payment=$paid;
            Pass=($placed -and $started -and $finished -and $paid)
        }
        if ($VerifyExtraction) { $record.Extracted = $extracted }
        [pscustomobject]$record | Export-Csv -LiteralPath $report -Delimiter "`t" -NoTypeInformation -Append -Encoding UTF8
        "$($entry.station) $($entry.id) placed=$placed started=$started result=$finished payment=$paid. $submission"
    }
}
