. "$PSScriptRoot/GameplayProbe/AnimationEvidence.ps1"

foreach ($peer in 0,1) {
    Probe $peer close-windows | Out-Null
    Probe $peer 'time|0.45' | Out-Null
}

foreach ($actor in 1,0) {
    $viewer = 1 - $actor
    $owner = Animation-Owner $actor
    $arms = "arms-state|$owner"
    $idle = Probe $actor $arms
    Check ($idle -match 'rig=(\d+) visible=True') "Player $actor starts with visible civilian arms"
    $civilian = $Matches[1]
    Check (Wait-AnimationEvidence 10 { (Probe $viewer $arms) -match "rig=$civilian visible=True" }) "Player $viewer sees the civilian arms"

    Probe $actor 'animation-fixture|armor|true|false' | Out-Null
    $armored = Probe $actor $arms
    Check ($armored -match 'rig=(\d+) visible=True' -and $Matches[1] -ne $civilian) "Player $actor has visible armored arms"
    $armor = $Matches[1]
    Check (Wait-AnimationEvidence 10 { (Probe $viewer $arms) -match "rig=$armor visible=True" }) "Player $viewer sees the armored arms"
    Check ((Probe $viewer "$arms|redraw") -match "rig=$armor visible=True.*sprite=${armor}_arm_") 'Redrawing the armored character retains the correct arm sprite'

    $picture = Join-Path $evidence "armored-$actor-observer.png"
    Probe $viewer "screenshot|$picture" | Out-Null
    Check (Wait-AnimationEvidence 8 { Test-Path -LiteralPath $picture }) 'The observer view is captured'

    Probe $actor 'animation-fixture|armor|false' | Out-Null
    Check (Wait-AnimationEvidence 10 { (Probe $viewer $arms) -match "rig=$civilian visible=True" }) "Player $viewer sees the arms return to the civilian outfit"
    Check ((Probe $viewer "$arms|redraw") -match "rig=$civilian visible=True.*sprite=${civilian}_arm_") 'Redrawing the civilian character retains the correct arm sprite'
}
