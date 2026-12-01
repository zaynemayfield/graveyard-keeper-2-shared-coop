param([Parameter(Mandatory)][string]$EvidencePath, [string[]]$Reservoir, [string[]]$RecipeId,
    [switch]$RefillOnly, [switch]$EverySpecies)

$ErrorActionPreference = 'Stop'
$probe = Join-Path $PSScriptRoot 'GameplayProbe/Invoke-Probe.ps1'
$catalog = Import-Csv (Join-Path $EvidencePath 'gameplay-fishing-peer0.tsv') -Delimiter "`t"
$report = Join-Path $EvidencePath 'fishing-cycle-results.tsv'

function Run-Probe([string]$role, [string]$command) {
    $reply = & $probe -Peer $role -Command $command -TimeoutSeconds 20
    $payload = $reply.Substring($command.Length + 1).TrimEnd()
    if ($payload -match '(?m)^ERROR(?:\s|$)') { throw $payload }
    return $payload
}

function Wait-For([scriptblock]$condition, [int]$seconds = 7) {
    $deadline = (Get-Date).AddSeconds($seconds)
    do {
        if (& $condition) { return $true }
        Start-Sleep -Milliseconds 250
    } while ((Get-Date) -lt $deadline)
    return $false
}

function Fish-Count([string]$role, [string]$spot, [string]$fish) {
    $readback = Run-Probe $role "world-fish|state|$spot"
    $match = [regex]::Match($readback, [regex]::Escape($fish) + ':(\d+)\b')
    if (!$match.Success) { throw $readback }
    return [int]$match.Groups[1].Value
}

function Fish-Payout([string]$fish) {
    $total = [int][regex]::Match((Run-Probe Host "drop-count|$fish"), '=(\d+)').Groups[1].Value
    foreach ($role in 'Host','Client') {
        $total += [int][regex]::Match((Run-Probe $role "count|$fish"), 'player=(\d+)').Groups[1].Value
    }
    return $total
}

function Submit-Cast([string]$role, [string]$spot, [string]$targetRecipe) {
    $command = "audit-fish|cast|$spot"
    if ($targetRecipe) { $command += "|$targetRecipe" }
    $result = Run-Probe $role $command
    if ($result -ne 'FISH target outside bite time') { return $result }
    $clock = [double][regex]::Match((Run-Probe Host 'time'), '^TIME ([\d.]+)').Groups[1].Value
    $newClock = if ($clock -ge 0.25 -and $clock -lt 0.75) {'0.85'} else {'0.45'}
    $null = Run-Probe Host "time|$newClock"
    $null = Wait-For { ($script:retimedCast = Run-Probe $role $command) -ne 'FISH target outside bite time' } 8
    return $script:retimedCast
}

foreach ($option in 'FishStock|5','FishHours|48','FishRefill|2') { $null = Run-Probe Host "world-option|$option" }
if (!$RefillOnly) {
    $null = Run-Probe Host 'party-talent-value|talent_green|10'
    if ($EverySpecies) { $null = Run-Probe Host 'world-option|InventorySlots|80' }
}
Start-Sleep -Milliseconds 1500
$index = 0
foreach ($group in ($catalog | Group-Object reservoir | Where-Object { !$Reservoir -or $_.Name -in $Reservoir })) {
    $name = $group.Name
    $placed = Run-Probe Host "objects|$name"
    $match = [regex]::Match($placed, ('(?m)^OBJ ([0-9a-f-]+) ' + [regex]::Escape($name) + '\r?$'))
    $spot = $match.Groups[1].Value
    if (!$spot) {
        [pscustomobject]@{ Reservoir=$name; Guid=''; Role=''; Fish=''; Recipe=''; Cast=$false; Land=$false; Refill=$false; Notes='No instance in this save.' } |
            Export-Csv -LiteralPath $report -Delimiter "`t" -NoTypeInformation -Append -Encoding UTF8
        continue
    }
    $species = @($group.Group | Select-Object -ExpandProperty fish -Unique)
    $cases = if ($EverySpecies) {
        foreach ($target in $group.Group | Where-Object { !$RecipeId -or $_.id -in $RecipeId }) {
            $role = if ($index % 2 -eq 0) { 'Host' } else { 'Client' }
            [pscustomobject]@{ Role=$role; Fish=$target.fish; Recipe=$target.id }
            $index++
        }
    } else {
        foreach ($role in 'Host','Client') {
            if ($RefillOnly -and $role -eq 'Client') { break }
            [pscustomobject]@{ Role=$role; Fish=$species[0]; Recipe='' }
        }
    }
    foreach ($case in $cases) {
        $role = $case.Role
        $cast = $land = $refill = $false
        $recipe = $case.Recipe
        $notes = ''
        $fish = $case.Fish
        try {
            if (!$RefillOnly) {
                if ($case.Recipe) {
                    if ((Run-Probe Host "audit-fish|stock|$spot|$fish|1") -ne "FISH isolated $fish" -or
                        !(Wait-For { (Fish-Count Client $spot $fish) -eq 1 })) { throw 'Isolated stock did not reach the guest.' }
                }
                $null = Run-Probe $role 'close-windows'
                $null = Run-Probe $role "reliability-near|$spot"
                $null = Run-Probe $role "world-fish|position|$spot"
                if (!(Wait-For { ($script:opened = Run-Probe $role "audit-fish|open|$spot") -eq 'FISH interacted=True' } 10)) { throw $script:opened }
                if (!(Wait-For { (Run-Probe $role "audit-fish|picker|$spot") -eq 'FISH picker=True' } 12)) { throw 'Native bait picker did not open.' }
                $submitted = Submit-Cast $role $spot $case.Recipe
                $cast = $submitted -eq 'FISH cast=True' -and (Wait-For {
                    $script:castState = Run-Probe $role "audit-fish|state|$spot"
                    $selection = [regex]::Match($script:castState, 'active=True fish=(\S+) recipe=(\S+)')
                    $selection.Success -and $selection.Groups[2].Value -in $group.Group.id -and
                        (!$case.Recipe -or $selection.Groups[2].Value -ceq $case.Recipe)
                } 12)
                if (!$cast) { throw "$submitted $script:castState" }
                $picked = [regex]::Match($script:castState, 'active=True fish=(\S+) recipe=(\S+)')
                $fish = $picked.Groups[1].Value
                $recipe = $picked.Groups[2].Value
                $stock = Fish-Count Host $spot $fish
                if ($stock -lt 1) { throw 'Native picker selected an empty species.' }
                $before = Fish-Payout $fish
                $null = Run-Probe $role "audit-fish|land|$spot"
                $land = Wait-For { (Fish-Count Host $spot $fish) -eq ($stock - 1) -and
                                    (Fish-Count Client $spot $fish) -eq ($stock - 1) -and
                                    (Fish-Payout $fish) -eq ($before + 1) }
                if (!$land) { throw 'The one-fish debit or payout did not match.' }
            }
        } catch { $notes = $_.Exception.Message -replace '\s+', ' ' }
        finally {
            if (!$RefillOnly) { $null = Run-Probe $role "audit-fish|close|$spot" }
        }

        try {
            $null = Run-Probe Host "world-fish|set|$spot|$fish|0"
            if (!(Wait-For { (Fish-Count Client $spot $fish) -eq 0 })) { throw 'Empty stock did not reach the guest.' }
            # Expire this reservoir's timer without advancing the entire campaign clock.
            $day = [int][regex]::Match((Run-Probe Host 'party-state'), 'day=(\d+)').Groups[1].Value
            if ($day -gt 0) { $null = Run-Probe Host "world-fish|set|$spot|gk2coop_fish_next|$day" }
            else { $null = Run-Probe Host "world-fish|refill|$spot" }
            $refill = Wait-For { (Fish-Count Host $spot $fish) -eq 2 -and (Fish-Count Client $spot $fish) -eq 2 } 20
            if (!$refill) { throw 'Timed refill did not reach two fish on both copies.' }
        } catch { $notes = "$notes $($_.Exception.Message -replace '\s+', ' ')".Trim() }
        [pscustomobject]@{ Reservoir=$name; Guid=$spot; Role=$role; Fish=$fish; Recipe=$recipe; Cast=$cast; Land=$land; Refill=$refill; Notes=$notes } |
            Export-Csv -LiteralPath $report -Delimiter "`t" -NoTypeInformation -Append -Encoding UTF8
        "$name $role $fish cast=$cast land=$land refill=$refill $notes"
    }
}
