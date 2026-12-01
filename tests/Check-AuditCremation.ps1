param([Parameter(Mandatory)][string]$EvidencePath)

$ErrorActionPreference = 'Stop'
$trace = Join-Path $EvidencePath 'cremation-trace.txt'
$report = Join-Path $EvidencePath 'special-recipe-results.tsv'

function Cremation-Probe([string]$peer, [string]$command) {
    $reply = & (Join-Path $PSScriptRoot 'GameplayProbe/Invoke-Probe.ps1') -Peer $peer -Command $command -TimeoutSeconds 25
    $reply | Add-Content $trace
    $reply.Substring($command.Length + 1).TrimEnd()
}

function Wait-Cremation([scriptblock]$check, [int]$seconds = 10) {
    $deadline = (Get-Date).AddSeconds($seconds)
    do {
        if (& $check) { return $true }
        Start-Sleep -Milliseconds 200
    } while ((Get-Date) -lt $deadline)
    return $false
}

function Total-Ash {
    $floor = [int]((Cremation-Probe Host 'drop-count|ash') -replace '^DROP-COUNT ash=','')
    $bags = @('Host','Client' | ForEach-Object {
        [int][regex]::Match((Cremation-Probe $_ 'count|ash'), 'player=(\d+)').Groups[1].Value
    })
    return $floor + $bags[0] + $bags[1]
}

$null = Cremation-Probe Host 'audit-craft|anchor|none'
foreach ($tier in 1,2) {
    $station = "crematorium_$tier"
    $recipe = "burn_crematorium_$tier"
    $actor = if ($tier -eq 1) { 'Client' } else { 'Host' }
    $other = if ($tier -eq 1) { 'Host' } else { 'Client' }
    $fixture = Cremation-Probe Host "audit-craft|fixture|$station=$recipe"
    $id = @($fixture | ConvertFrom-Csv -Delimiter "`t")[0].object
    if (!$id) { throw "$station fixture creation failed. $fixture" }
    $ready = Wait-Cremation { (Cremation-Probe Client "audit-town|near|$id") -eq "Near $id" }
    if (!$ready) { throw "$station did not replicate" }
    foreach ($peer in 'Host','Client') {
        $null = Cremation-Probe $peer "audit-craft|learn|$id=$recipe"
        $null = Cremation-Probe $peer "audit-town|near|$id"
    }
    $corpse = Cremation-Probe $actor "audit-special|corpse|$id|body_certificate:1"
    $body = $corpse -replace '^Body ',''
    $registered = $body -match '^[\da-f]{8}-[\da-f-]{27}$'
    $before = Total-Ash
    $expected = if ($tier -eq 1) { 5 } else { 7 }
    $null = Cremation-Probe $actor "audit-special|interact|$id"
    $started = $registered -and (Wait-Cremation {
        @('Host','Client' | Where-Object {
            (Cremation-Probe $_ "audit-special|state|$id") -notmatch "job=$recipe.*body_corpse:$body"
        }).Count -eq 0
    })
    $finished = $false
    $claimed = $false
    if ($started) {
        $null = Cremation-Probe Host "audit-craft|advance-timed|$id=$recipe|600"
        $finished = Wait-Cremation {
            @('Host','Client' | Where-Object {
                (Cremation-Probe $_ "audit-special|state|$id") -notmatch 'status=ReadyToFinishAutoCraft'
            }).Count -eq 0
        }
        if ($finished) {
            $null = Cremation-Probe $other "audit-special|collect|$id"
            $claimed = Wait-Cremation {
                $hostState = Cremation-Probe Host "audit-special|state|$id"
                $guestState = Cremation-Probe Client "audit-special|state|$id"
                $hostState -match 'bodies=$' -and $guestState -match 'bodies=$' -and
                    $hostState -eq $guestState -and (Total-Ash) - $before -eq $expected
            }
            $null = Cremation-Probe $actor "audit-special|collect|$id"
            $claimed = $claimed -and (Total-Ash) - $before -eq $expected
        }
    }
    $status = if ($started -and $finished -and $claimed) { 'Pass' } else { 'Investigate' }
    $note = if ($status -eq 'Pass') { "$actor inserted the original body. Both copies shared the native burn and its ash after $other collected it." }
        else { "$actor started=$started. Shared finish=$finished. Opposite player collected shared ash=$claimed." }
    [pscustomobject]@{ Station=$station; Id=$recipe; Status=$status; Notes=$note; Trace='cremation-trace.txt' } |
        Export-Csv $report -Append -NoTypeInformation -Delimiter "`t" -Encoding utf8
    Write-Output "$station $status $note"
    $null = Cremation-Probe Host "audit-craft|remove-fixture|$id=$recipe"
}
