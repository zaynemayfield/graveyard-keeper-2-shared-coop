param([Parameter(Mandatory)][string]$EvidencePath)

$ErrorActionPreference = 'Stop'
$report = Join-Path $EvidencePath 'drop-merge-results.tsv'

function Merge-Probe([int]$peer, [string]$command) {
    $role = if ($peer -eq 0) { 'Host' } else { 'Client' }
    $reply = & (Join-Path $PSScriptRoot 'GameplayProbe/Invoke-Probe.ps1') -Peer $role -Command $command -TimeoutSeconds 20
    $payload = $reply.Substring($command.Length + 1).TrimEnd()
    if ($payload -match '(?m)^ERROR(?:\s|$)') { throw $payload }
    return $payload
}

function New-MergeDrop([int]$peer, [string]$item, [int]$count, [int]$offset) {
    $reply = Merge-Probe $peer "spawn|$item|$count|$offset"
    $id = [regex]::Match($reply, 'SPAWN ([0-9a-f-]+)').Groups[1].Value
    if (!$id) { throw "Could not place $item for the merge test: $reply" }
    return $id
}

function Merge-State([string]$ids) {
    @(
        for ($peer = 0; $peer -lt 2; $peer++) {
            $row = @(Merge-Probe $peer "audit-drops|ground|$ids" | ConvertFrom-Csv -Delimiter "`t")
            [pscustomobject]@{
                Drops = ($row | Sort-Object drop | ForEach-Object { "$($_.drop)=$($_.count)" }) -join ';'
                Total = [int](($row | Measure-Object -Property count -Sum).Sum)
            }
        }
    )
}

$stoneLimit = [int]((Import-Csv (Join-Path $EvidencePath 'gameplay-items-peer0.tsv') -Delimiter "`t" |
    Where-Object id -eq '1h_stone').stack)
$cases = @(
    @{ Name = 'Host full absorption'; Peer = 0; Item = 'stick'; First = 2; Second = 3; Offset = 9; ExpectedRemainder = 0 }
    @{ Name = 'Host partial absorption'; Peer = 0; Item = '1h_stone'; First = $stoneLimit - 1; Second = 3; Offset = 9; ExpectedRemainder = 2 }
    @{ Name = 'Guest placement'; Peer = 1; Item = '1h_marble'; First = 2; Second = 3; Offset = -9; ExpectedRemainder = -1 }
)
foreach ($case in $cases) {
    $first = New-MergeDrop $case.Peer $case.Item $case.First $case.Offset
    $initial = Merge-State $first
    if ($initial[0].Total -ne $case.First -or $initial[1].Total -ne $case.First) {
        Start-Sleep -Milliseconds 700
        $initial = Merge-State $first
    }
    $second = New-MergeDrop $case.Peer $case.Item $case.Second $case.Offset
    $after = Merge-State "$first;$second"
    $deadline = (Get-Date).AddSeconds(5)
    do {
        $agree = $after[0].Drops -ceq $after[1].Drops
        if ($agree) { break }
        Start-Sleep -Milliseconds 300
        $after = Merge-State "$first;$second"
    } while ((Get-Date) -lt $deadline)
    $expected = $case.First + $case.Second
    $shape = $case.ExpectedRemainder -lt 0 -or ($case.ExpectedRemainder -eq 0 -and
        $after[0].Drops -ceq "$first=$expected") -or ($case.ExpectedRemainder -gt 0 -and
        $after[0].Drops -match "$second=$($case.ExpectedRemainder)(?:;|$)")
    $pass = $initial[0].Total -eq $case.First -and $initial[1].Total -eq $case.First -and
        $agree -and $after[0].Total -eq $expected -and $after[1].Total -eq $expected -and $shape
    [pscustomobject][ordered]@{
        Case = $case.Name; Item = $case.Item; Expected = $expected; HostTotal = $after[0].Total
        GuestTotal = $after[1].Total; HostStacks = $after[0].Drops; GuestStacks = $after[1].Drops; Pass = $pass
    } | Export-Csv -LiteralPath $report -Delimiter "`t" -NoTypeInformation -Append -Encoding UTF8
    "$($case.Name): host=$($after[0].Total) guest=$($after[1].Total) expected=$expected pass=$pass"
}
