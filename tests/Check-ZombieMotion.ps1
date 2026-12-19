. "$PSScriptRoot/GameplayProbe/AnimationEvidence.ps1"

foreach ($peer in 0,1) {
    Probe $peer close-windows | Out-Null
    Probe $peer 'time|0.45' | Out-Null
}
$zombie = [regex]::Match((Probe 0 'zombie-make'), 'ZOMBIE-MAKE ([0-9a-f-]+)').Groups[1].Value
$state = "zombie-motion|$zombie"
Check ($zombie -and (Wait-AnimationEvidence 18 { (Probe 1 $state) -match 'state=Idle' })) 'Both players can see the same idle zombie'
Probe 0 "reliability-near|$zombie" | Out-Null
Probe 1 "reliability-near|$zombie" | Out-Null
$before = [regex]::Match((Probe 1 $state), 'x=(-?[\d.]+)').Groups[1].Value
Check ((Probe 0 "$state|walk") -match 'ZOMBIE-PATH Started') 'The host starts a native zombie path'
$hostView = Probe 0 $state
Check ($hostView -match 'state=Walk clip=walk_\S+ moving=True .*pace=0\.60') 'The host plays the walk clip at the native path speed'
Check (Wait-AnimationEvidence 3 {
    $position = [regex]::Match((Probe 1 $state), 'x=(-?[\d.]+)').Groups[1].Value
    $position -and [Math]::Abs([double]$position - [double]$before) -gt 0.3
}) 'The guest sees the zombie move along the path'
$guest = Probe 1 $state
Check ($guest -match 'state=Walk clip=walk_\S+ moving=False .*pace=0\.60') 'The guest plays the walk clip at the same speed without running the path locally'
Check ([regex]::Match($hostView,'direction=.*? pace=').Value -eq [regex]::Match($guest,'direction=.*? pace=').Value) 'Both zombie views face the same way during the walk'

$actorImage = Join-Path $evidence 'walking-zombie-host.png'
$viewerImage = Join-Path $evidence 'walking-zombie-guest.png'
Probe 0 "screenshot|$actorImage" | Out-Null
Probe 1 "screenshot|$viewerImage" | Out-Null
Check (Wait-AnimationEvidence 8 { (Test-Path $actorImage) -and (Test-Path $viewerImage) }) 'Both rendered screens capture the walk'
Join-AnimationViews $actorImage $viewerImage (Join-Path $evidence 'walking-zombie-pair.png')

Check (Wait-AnimationEvidence 12 { (Probe 0 $state) -match 'state=Idle.*moving=False' -and (Probe 1 $state) -match 'state=Idle.*moving=False' }) 'Both zombies stop walking at the end of the path'
Probe 0 "$state|WorkHands" | Out-Null
Check (Wait-AnimationEvidence 8 { (Probe 1 $state) -match 'state=WorkHands clip=tool_hands_\S+ moving=False' }) 'The guest plays the native working clip when the zombie stops to work'

Probe 1 go-to-menu | Out-Null
Check (Wait-AnimationEvidence 60 { (Probe 1 menu-status) -match 'gameState=MainMenu' }) 'The guest can leave while the zombie is working'
Probe 1 "menu-bootstrap|127.0.0.1|$joinPort|Reliability1" | Out-Null
Check (Wait-AnimationEvidence 150 {
    (Probe 1 menu-status) -match 'gameState=InGame' -and
    (Probe 1 party-state) -match 'welcomed=True' -and (Probe 1 tx-state) -match 'settled=True'
}) 'The guest rejoins through the same network delay'
Probe 1 "reliability-near|$zombie" | Out-Null
Check (Wait-AnimationEvidence 12 { (Probe 1 $state) -match 'state=WorkHands clip=tool_hands_\S+' }) 'The returning guest sees the current zombie pose'
Probe 0 "$state|Idle" | Out-Null
Check (Wait-AnimationEvidence 8 { (Probe 1 $state) -match 'state=Idle' }) 'The working pose clears on the guest when the host zombie returns to idle'
