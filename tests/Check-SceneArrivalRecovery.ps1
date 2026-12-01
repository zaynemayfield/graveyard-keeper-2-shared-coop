# Use a private save inside the prison after the player has broken the chains.
$script = 'Event_01_Intro-Prison'
Probe 1 'scene-test-offer|ask' | Out-Null
Probe 0 'body-to|-111.52|-495.25|1.20' | Out-Null
Probe 0 "fire-script-event|$script|1_intro_prison_brake_5" | Out-Null
$deadline = (Get-Date).AddSeconds(8)
do {
    $offer = Probe 1 scene-share
} until ($offer -match 'offer from ' -or (Get-Date) -ge $deadline)
Check ($offer -match 'offer from ') 'The native prison scene reaches the guest as an offer'
Check ((Probe 1 'scene-test-offer|invalid') -match 'SCENE-TEST invalid') 'The test replaces the pending destination'
Probe 1 'scene-answer|watch' | Out-Null
Start-Sleep -Seconds 2
Check ((Probe 1 scene-share) -match 'replays=0.*watching=hidden') 'An unavailable destination never starts the guest replay'
Check ((Probe 1 sleep-state) -match 'control=True.*flow=True') 'The guest retains control after the rejected arrival'

Check ((Probe 0 sleep-state) -match 'flow=False') 'The running native graph still owns the host input lock'
Probe 0 "host-finish-scene|$script|orphan" | Out-Null
$deadline = (Get-Date).AddSeconds(10)
do {
    $hostState = Probe 0 sleep-state
} until ($hostState -match 'control=True.*flow=True.*teleport=True' -or (Get-Date) -ge $deadline)
Check ($hostState -match 'control=True.*flow=True.*teleport=True') 'The host regains control after its native graph is destroyed'
$hostLog = Join-Path $paths[0] 'BepInEx/LogOutput.log'
$deadline = (Get-Date).AddSeconds(5)
do {
    $recoveredBySceneShare = Select-String -LiteralPath $hostLog -SimpleMatch 'released an input lock left behind by a finished scene' -Quiet
    if (!$recoveredBySceneShare) { Start-Sleep -Milliseconds 200 }
} until ($recoveredBySceneShare -or (Get-Date) -ge $deadline)
Check $recoveredBySceneShare 'The generic recovery released the abandoned input lock'
