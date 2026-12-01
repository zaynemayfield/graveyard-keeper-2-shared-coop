[CmdletBinding()]
param([Parameter(Mandatory)][string]$EvidencePath)

$ErrorActionPreference = 'Stop'
$trace = Join-Path $EvidencePath 'river-disposal-trace.txt'
$report = Join-Path $EvidencePath 'river-disposal-results.tsv'

function Invoke-RiverProbe([string]$peer, [string]$command) {
    $reply = & "$PSScriptRoot/GameplayProbe/Invoke-Probe.ps1" -Peer $peer -Command $command -TimeoutSeconds 20
    "$peer $reply" | Add-Content -LiteralPath $trace
    $reply.Substring($command.Length + 1).TrimEnd()
}

function Wait-River([scriptblock]$condition, [int]$seconds) {
    $deadline = (Get-Date).AddSeconds($seconds)
    do {
        if (& $condition) { return $true }
        Start-Sleep -Milliseconds 180
    } while ((Get-Date) -lt $deadline)
    return $false
}

$receivers = [ordered]@{
    river_body_receiver = 'de58be3b-fcb6-4cf0-ac33-d0a3b21b143b'
    river_body_receiver_2 = '108cdd97-b5bb-4277-93f9-3404da0f8a75'
}
if (!(Wait-River { (Invoke-RiverProbe Client 'party-state') -match 'connected=True.*welcomed=True' } 75)) {
    throw 'The guest did not finish copying the private world'
}

$count = 4
$failed = 0
$null = Invoke-RiverProbe Host "setres|cur_bodies_count|$count"
if (!(Wait-River { (Invoke-RiverProbe Client 'river-disposal|state') -match "^RIVER count=$count " } 6)) {
    throw 'Both games must start with the same body count'
}

foreach ($receiver in $receivers.GetEnumerator()) {
    $id = $receiver.Value
    foreach ($actor in 'Client','Host') {
        $observer = if ($actor -eq 'Host') { 'Client' } else { 'Host' }
        $null = Invoke-RiverProbe $observer "reliability-near|$id"
        $null = Invoke-RiverProbe $actor "reliability-near|$id"
        $loaded = Wait-River { (Invoke-RiverProbe $actor "river-disposal|check|$id") -match 'ready=True' } 8
        $seed = if ($loaded) { Invoke-RiverProbe $actor 'corpse-fixture|autopsy-body' } else { '' }
        $body = [regex]::Match($seed, 'body=([a-f0-9-]+)').Groups[1].Value
        $submitted = $false
        $observed = $false
        $countMatched = $false
        if ($body) {
            $submitted = (Invoke-RiverProbe $actor "river-disposal|use|$id") -match 'handled=True'
            if ($submitted) {
                $observed = Wait-River {
                    (Invoke-RiverProbe $observer 'river-disposal|state').Contains("${id}:$body") -and
                        (Invoke-RiverProbe $actor 'river-disposal|state') -match "carried= floating=.*${id}:$body"
                } 5
                $expected = $count - 1
                $countMatched = Wait-River {
                    (Invoke-RiverProbe $actor 'river-disposal|state') -match "^RIVER count=$expected carried= floating=" -and
                        (Invoke-RiverProbe $observer 'river-disposal|state') -match "^RIVER count=$expected "
                } 7
                if ($countMatched) { $count = $expected }
            }
        }
        [pscustomobject][ordered]@{
            Station = $receiver.Key
            Actor = $actor
            Body = $body
            Submitted = $submitted
            SharedFloatingBody = $observed
            SharedCount = $countMatched
            Pass = ($submitted -and $observed -and $countMatched)
        } | Export-Csv -LiteralPath $report -Append -NoTypeInformation -Delimiter "`t" -Encoding UTF8
        "$($receiver.Key) $actor handled=$submitted visible=$observed count=$countMatched"
        if (!($submitted -and $observed -and $countMatched)) { $failed++ }
        if (!$submitted -and $body) { $null = Invoke-RiverProbe $actor 'corpse-fixture|drop' }
    }
}
if ($failed) { throw "$failed river disposal checks failed. See $report." }
