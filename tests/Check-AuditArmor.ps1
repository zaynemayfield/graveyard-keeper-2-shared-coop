param([Parameter(Mandatory)][string]$EvidencePath, [string[]]$ItemId)

$ErrorActionPreference = 'Stop'
$evidence = [IO.Path]::GetFullPath($EvidencePath)
. "$PSScriptRoot/GameplayProbe/AnimationEvidence.ps1"

function Probe([int]$peer, [string]$command) {
    $role = if ($peer -eq 0) { 'Host' } else { 'Client' }
    & "$PSScriptRoot/GameplayProbe/Invoke-Probe.ps1" -Peer $role -Command $command -TimeoutSeconds 20
}

function Check([bool]$passed, [string]$message) {
    if (!$passed) { throw $message }
}

foreach ($peer in 0,1) { Probe $peer close-windows | Out-Null }
Probe 0 'world-option|InventorySlots|80' | Out-Null
Start-Sleep -Milliseconds 900
$armors = Import-Csv (Join-Path $evidence 'gameplay-items-peer0.tsv') -Delimiter "`t" |
    Where-Object { if ($ItemId) { $_.id -in $ItemId -and $_.type -eq 'BodyArmor' } else { $_.id -match '^armor_[0-4]$' } }
$report = Join-Path $evidence 'armor-rendered-results.tsv'
$captureRun = Get-Date -Format HHmmss
foreach ($entry in $armors) {
    foreach ($actor in 0,1) {
        try {
            Probe $actor "give|$($entry.id)|1" | Out-Null
            $native = Probe $actor "equip-native-item|$($entry.id)"
            Check ($native -match "equipped=$($entry.id)\b") 'Native equipment slot did not contain the fixture armor.'
            Probe $actor 'animation-fixture|armor|true|true' | Out-Null
            Start-Sleep -Milliseconds 750
            $trace = Read-AnimationEvidence (
                Start-AnimationEvidence $actor (1 - $actor) "armor-$($entry.id)-$actor-$captureRun" '.*' 4)
            $actorLayers = @($trace.ActorRows | Where-Object armor -eq True | Select-Object -ExpandProperty armorLayer -Unique)
            $viewerLayers = @($trace.ViewerRows | Where-Object armor -eq True | Select-Object -ExpandProperty armorLayer -Unique)
            $passed = @($actorLayers | Where-Object { [int]$_ -gt 0 -and $_ -in $viewerLayers }).Count -gt 0
            $note = "Actor layers $($actorLayers -join ',') viewer layers $($viewerLayers -join ',')"
        } catch {
            $passed = $false
            $note = $_.Exception.Message
        } finally {
            Probe $actor 'animation-fixture|armor|false' | Out-Null
        }
        [pscustomobject][ordered]@{ Id = $entry.id; Actor = $actor; Pass = $passed; Note = $note } |
            Export-Csv -LiteralPath $report -Delimiter "`t" -NoTypeInformation -Append -Encoding UTF8
        "$($entry.id), player $actor, pass $passed"
    }
}
