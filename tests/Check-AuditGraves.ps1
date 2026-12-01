param([Parameter(Mandatory)][string]$EvidencePath, [string]$PreparedDugGrave, [string]$PreparedCoveredGrave)

$ErrorActionPreference = 'Stop'
$report = Join-Path $EvidencePath 'grave-recipe-results.tsv'
$catalog = @(Import-Csv (Join-Path $EvidencePath 'gameplay-recipes-peer0.tsv') -Delimiter "`t" |
    Where-Object { $_.station -eq 'grave_ground' -and $_.id -like 'set_grave_*' })

function Grave-Probe([int]$peer, [string]$command) {
    $role = if ($peer -eq 0) { 'Host' } else { 'Client' }
    $reply = & (Join-Path $PSScriptRoot 'GameplayProbe/Invoke-Probe.ps1') -Peer $role -Command $command -TimeoutSeconds 18
    return $reply.Substring($command.Length + 1).TrimEnd()
}

function Wait-Grave([scriptblock]$check) {
    $deadline = (Get-Date).AddSeconds(8)
    do {
        if (& $check) { return $true }
        Start-Sleep -Milliseconds 200
    } while ((Get-Date) -lt $deadline)
    return $false
}

function Grave-Site([int]$peer, [string]$id) {
    [regex]::Match((Grave-Probe $peer 'grave-state'), "(?m)^SITE id=$id [^\r\n]+$").Value
}

function Grave-Count([int]$peer, [string]$id) {
    [int][regex]::Match((Grave-Probe $peer "count|$id"), 'player=(\d+)').Groups[1].Value
}

$empty = $PreparedDugGrave
if (!$empty -and !$PreparedCoveredGrave) {
    $beforeDug = Grave-Probe 0 'grave-state'
    $place = [regex]::Match((Grave-Probe 0 'grave-fixture|place'), 'placed=([0-9a-f-]+)').Groups[1].Value
    if (!$place) { throw 'The disposable grave blueprint was unavailable.' }
    Grave-Probe 0 "grave-fixture|dig|$place" | Out-Null
    if (!(Wait-Grave {
        $candidate = [regex]::Matches((Grave-Probe 0 'grave-state'), '(?m)^SITE id=([0-9a-f-]+) type=grave_empty ') |
            Where-Object { !$beforeDug.Contains($_.Groups[1].Value) } | Select-Object -First 1
        $candidate -and (Grave-Site 1 $candidate.Groups[1].Value) -match 'type=grave_empty '
    })) { throw 'Both copies did not see the new dug grave.' }
    $empty = ([regex]::Matches((Grave-Probe 0 'grave-state'), '(?m)^SITE id=([0-9a-f-]+) type=grave_empty ') |
        Where-Object { !$beforeDug.Contains($_.Groups[1].Value) } | Select-Object -First 1).Groups[1].Value
}
$grave = $PreparedCoveredGrave
if (!$grave) {
    Grave-Probe 0 "grave-fixture|insert|$empty" | Out-Null
    if (!(Wait-Grave { (Grave-Site 0 $empty) -match 'type=grave_body ' })) { throw 'The disposable grave did not receive the body.' }
    Grave-Probe 0 "grave-fixture|cover|$empty" | Out-Null
    $grave = $empty
}
if (!$grave -or !(Wait-Grave { (Grave-Site 1 $grave) -match 'type=grave_ground body=1' })) { throw 'Both copies did not load the occupied grave.' }
foreach ($peer in 0,1) {
    Grave-Probe $peer 'close-windows' | Out-Null
    Grave-Probe $peer 'audit-drops|clear-fixture-bag|none' | Out-Null
    Grave-Probe $peer "reliability-near|$grave" | Out-Null
    Grave-Probe $peer "work-progress|equip|$grave" | Out-Null
}
Grave-Probe 0 'world-option|InventorySlots|80' | Out-Null
foreach ($branch in 'talent_orange','talent_red','talent_green','talent_yellow','talent_blue') {
    Grave-Probe 0 "party-talent-value|$branch|10" | Out-Null
}
Start-Sleep -Milliseconds 700
$clean = Grave-Site 0 $grave
$index = 0
foreach ($entry in $catalog) {
    $item = $entry.id.Substring('set_'.Length)
    $actor = $index++ % 2
    foreach ($recipe in $entry.id, "rem_$item") {
        $other = 1 - $actor
        $install = $recipe.StartsWith('set_')
        $startBag = Grave-Count $actor $item
        $drops = [int][regex]::Match((Grave-Probe 0 "drop-count|$item"), '=(\d+)').Groups[1].Value
        $beforeTotal = $drops + $startBag + (Grave-Count $other $item)
        $start = Grave-Probe $actor "work-progress|start|$grave|$recipe"
        $shared = $start -match 'start=True' -and (Wait-Grave {
            (Grave-Probe $other "work-progress|state|$grave") -match "recipe=$recipe "
        })
        $finished = $false
        $exact = $false
        if ($shared) {
            $job = "$grave=$recipe"
            for ($hit = 0; $hit -lt 7; $hit++) {
                Grave-Probe $other "audit-craft|work|$job|4" | Out-Null
                Grave-Probe 0 "audit-craft|advance-timed|$job" | Out-Null
                if ((Grave-Probe 0 "work-progress|state|$grave") -match 'recipe=none ') { break }
            }
            $finished = Wait-Grave {
                $site = Grave-Site 0 $grave
                $site -ceq (Grave-Site 1 $grave) -and $(if ($install) { $site -ne $clean } else { $site -ceq $clean }) -and
                    (Grave-Probe 0 "work-progress|state|$grave") -match 'recipe=none ' -and
                    (Grave-Probe 1 "work-progress|state|$grave") -match 'recipe=none '
            }
            $exact = if ($install) { (Grave-Count $actor $item) -eq $startBag } else {
                $afterDrops = [int][regex]::Match((Grave-Probe 0 "drop-count|$item"), '=(\d+)').Groups[1].Value
                $afterDrops + (Grave-Count $actor $item) + (Grave-Count $other $item) -eq ($beforeTotal + 1)
            }
        }
        [pscustomobject][ordered]@{
            Station='grave_ground'; Id=$recipe; Starter=$actor; SharedStart=$shared; SharedResult=$finished;
            ExactItem=$exact; Pass=($shared -and $finished -and $exact); NativeStart=$start
        } | Export-Csv -LiteralPath $report -Delimiter "`t" -NoTypeInformation -Append -Encoding UTF8
        "$recipe shared=$shared finished=$finished exact=$exact"
        $actor = $other
    }
}
