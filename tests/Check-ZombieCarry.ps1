. "$PSScriptRoot/GameplayProbe/AnimationEvidence.ps1"

foreach ($peer in 0,1) { Probe $peer close-windows | Out-Null }
$zombie = [regex]::Match((Probe 0 'zombie-make'), 'ZOMBIE-MAKE ([0-9a-f-]+)').Groups[1].Value
Check ($zombie -and (Wait-AnimationEvidence 18 { (Probe 1 zombies) -match "ZOMBIE $zombie " })) 'Both players see the same worker before pickup'

foreach ($actor in 1,0) {
    $viewer = 1 - $actor
    Probe $actor "reliability-near|$zombie" | Out-Null
    Probe $viewer "reliability-near|$zombie" | Out-Null
    Probe $viewer 'nudge|-1.5|0' | Out-Null

    $trace = Start-AnimationEvidence $actor $viewer "zombie-carry-$actor" 'True drops_item_zombie_pose1_t\d+$' 12
    Probe $actor "zombie-pickup|$zombie" | Out-Null
    Check (Wait-AnimationEvidence 8 {
        (Probe $actor gather-held) -match 'HELD True item=body_zombie' -and
        (Probe $viewer gather-held) -match 'HELD False.*remote=1' -and
        (Probe $viewer zombies) -notmatch "ZOMBIE $zombie "
    }) "Player $actor carries the worker and it disappears from the ground for player $viewer"
    Start-Sleep -Milliseconds 1200
    Check ((Probe $actor story-zombie-place) -match "ZOMBIE-PLACE $zombie") "Player $actor sets down the same worker"

    $trace = Read-AnimationEvidence $trace
    $local = $trace.ActorRows | Where-Object { $_.overhead -eq 'True' -and $_.carried -match '^drops_item_zombie_pose1_t\d+$' } | Select-Object -First 1
    Check ($local -and $local.carryPalette) "Player $actor renders a zombie mesh with a palette"
    Check (@($trace.ViewerRows | Where-Object {
        $_.overhead -eq 'True' -and $_.carried -eq $local.carried -and $_.carryPalette -eq $local.carryPalette
    }).Count -gt 0) "Player $viewer renders the same zombie mesh and palette"
    Check ($trace.ActorRows[-1].overhead -eq 'False' -and $trace.ViewerRows[-1].overhead -eq 'False') 'The carry pose clears on both screens after placement'
    Check (Wait-AnimationEvidence 15 { (Probe $viewer zombies) -match "ZOMBIE $zombie " }) 'The observer sees the placed worker again'
}

foreach ($peer in 0,1) {
    $log = Join-Path $paths[$peer] 'BepInEx/LogOutput.log'
    Check (!(Select-String -LiteralPath $log -Pattern 'i_body_zombie, (using placeholder|placeholder is missing)' -Quiet)) "Player $peer never requests the missing generic zombie icon"
}
