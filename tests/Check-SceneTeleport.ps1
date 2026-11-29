function ReadX([string]$report) {
    return [double]::Parse([regex]::Match($report, ' x=(-?\d+\.\d+)').Groups[1].Value,
        [Globalization.CultureInfo]::InvariantCulture)
}
function AtX([double]$x) {
    return [Math]::Abs((ReadX (Probe 1 'scene-teleport-position')) - $x) -lt 0.12
}
function WaitAtX([double]$x, [double]$seconds) {
    $wait = [Diagnostics.Stopwatch]::StartNew()
    do {
        if (AtX $x) { return $true }
        Start-Sleep -Milliseconds 100
    } while ($wait.Elapsed.TotalSeconds -lt $seconds)
    return $false
}

for ($i = 0; $i -lt 2; $i++) { Probe $i close-windows | Out-Null }
$guestStartX = ReadX (Probe 1 'scene-teleport-position')
Probe 0 'scene-teleport-fixture|8101|offer' | Out-Null
$prompt = Probe 1 'scene-share'
Check ($prompt -match 'TeleportHost started a scene.*Teleport.*Do not teleport.*[45]s.*Asking') 'Guest sees both buttons and the five-second countdown'
Check (AtX $guestStartX) 'The countdown leaves the guest in place'
Probe 0 'scene-teleport-fixture|8101|end' | Out-Null
Check ((Probe 1 'scene-answer|decline') -match 'answered decline') 'A guest can decline after the owner finishes'
Start-Sleep -Seconds 5
Check (AtX $guestStartX) 'A declined scene never pulls the guest to its final location'

$destination = ReadX (Probe 0 'scene-teleport-fixture|8102|offer')
Check ((Probe 1 'scene-answer|watch') -match 'answered watch') 'Teleport accepts the active scene immediately'
Check (WaitAtX $destination 2.5) 'Teleport moves the guest before the countdown expires'
Probe 0 'scene-teleport-fixture|8102|end' | Out-Null
Probe 1 'scene-answer|stop' | Out-Null
$return = [Diagnostics.Stopwatch]::StartNew()
do {
    $viewer = Probe 1 'scene-share'
    $control = Probe 1 'sleep-state'
    if ($viewer -match 'watching=hidden' -and $control -match 'flow=True teleport=True') { break }
    Start-Sleep -Milliseconds 150
} while ($return.Elapsed.TotalSeconds -lt 12)
Check ($viewer -match 'watching=hidden' -and $control -match 'flow=True teleport=True') 'The guest leaves the manually accepted scene before the next offer'

$destination = ReadX (Probe 0 'scene-teleport-fixture|8103|offer')
$timer = [Diagnostics.Stopwatch]::StartNew()
Probe 0 'scene-teleport-fixture|8103|end' | Out-Null
Start-Sleep -Seconds 2
Check (-not (AtX $destination)) 'An unanswered short scene waits for the countdown'
Check (WaitAtX $destination 8) 'The default joins the final location once the countdown expires'
Check ($timer.Elapsed.TotalSeconds -ge 4.4) 'The default waits approximately five seconds'

$campX = ReadX (Probe 0 'scene-teleport-fixture|8104|offer')
Check ((Probe 1 'scene-share') -match 'TeleportHost started a scene') 'The guest still has the older teleport offer'
Probe 0 'scene-teleport-fixture|8104|end' | Out-Null
Probe 0 'fight-start|fight_A1_1' | Out-Null
$arrival = [Diagnostics.Stopwatch]::StartNew()
do {
    $hostFight = Probe 0 'fight-state'
    $guestFight = Probe 1 'fight-state'
    if ($hostFight -match 'state=ActiveFight level=fight_A1_1' -and
        $guestFight -match 'state=ActiveFight level=fight_A1_1') { break }
    Start-Sleep -Milliseconds 200
} while ($arrival.Elapsed.TotalSeconds -lt 15)
Check ($hostFight -match 'state=ActiveFight level=fight_A1_1' -and
    $guestFight -match 'state=ActiveFight level=fight_A1_1') 'The two players enter a different native arena with an older offer pending'
Start-Sleep -Seconds 5
Check (-not (AtX $campX)) 'The older scene end cannot pull the guest back after arena arrival'
Check ([Math]::Abs((ReadX (Probe 0 'scene-teleport-position')) -
    (ReadX (Probe 1 'scene-teleport-position'))) -lt 3) 'Both players remain together after the arena travel window'
Probe 0 'fight-stop|hard' | Out-Null
Start-Sleep -Seconds 4

Check ((Probe 0 'scene-bonfire-fixture') -match 'preserves=Event_07_Village-Head') 'The real bonfire event preserves the active village-head scene candidate'
Check ((Probe 1 'scene-share') -notmatch 'Guards_Bonfire') 'The bonfire event does not become a shared scene'
Check ((Probe 0 dialogue-reuse) -match 'baseline=5 guarded=1 lostContinuation=0 recoveredContinuation=1') 'Native bubble reuse preserves the callback for the next dialogue line'

Probe 0 'tavern-quest-fixture|meet' | Out-Null
$teleport = Probe 0 'teleport-wgo|tp_RT_tavern_exit'
Check ($teleport -match 'started=True') 'The host enters the tavern to test the native conversation'
Start-Sleep -Seconds 5
Probe 1 'scene-answer|decline' | Out-Null
Probe 0 'tavern-quest-fixture|foreman' | Out-Null
for ($step = 0; $step -lt 36; $step++) {
    Probe 0 story-advance | Out-Null
    $status = Probe 0 'tavern-quest-fixture|status'
    if ($status -match '7_village_head_talk=InProgress' -and (Probe 0 sleep-state) -match 'flow=True') { break }
    Start-Sleep -Milliseconds 250
}
Check ($status -match '7_village_head_talk=InProgress') 'Native quest effects reach the second village-head conversation'
Probe 1 'scene-answer|decline' | Out-Null
Probe 0 'party-talk|npc_head_of_the_village' | Out-Null
$nativePrompt = Probe 1 'scene-share'
Check ($nativePrompt -match 'offer from Reliability0 \(npc_head_of_the_village\).*Asking') 'The guest is offered the village-head conversation itself'
Probe 1 'scene-answer|decline' | Out-Null
for ($step = 0; $step -lt 32; $step++) {
    $screen = Probe 0 sleep-state
    if ($screen -match 'flow=True') { break }
    $answers = [regex]::Match((Probe 0 answers), '(?m)^ANSWERS (.+)').Groups[1].Value -split ' ; '
    $leave = [Array]::IndexOf($answers, 'common_leave')
    if ($leave -ge 0) { Probe 0 "answer-pick|$leave" | Out-Null }
    Probe 0 story-advance | Out-Null
    Start-Sleep -Milliseconds 250
}
Check ($screen -match 'flow=True') 'The host gets control back from the native village-head dialogue'
Check ((Probe 1 sleep-state) -match 'flow=True') 'Declining leaves the guest in control during the tavern conversation'

if ($CheckControlHelp) {
    Probe 1 close-windows | Out-Null
    Probe 1 'control-help|enable|true' | Out-Null
    Probe 1 'control-help|input|Interaction' | Out-Null
    Start-Sleep -Milliseconds 430
    Check ((Probe 1 'control-help|state') -match 'Nothing to interact with') 'E explains the absence of an interaction target'
    Probe 1 'control-help|input|Action' | Out-Null
    Start-Sleep -Milliseconds 570
    Check ((Probe 1 'control-help|state') -match 'No work target selected') 'F explains the absence of a work target'

    Probe 0 'party-talk|npc_head_of_the_village' | Out-Null
    Start-Sleep -Milliseconds 700
    Check ((Probe 1 'scene-answer|watch') -match 'answered watch') 'Guest joins the reopened village-head conversation'
    Start-Sleep -Seconds 3
    Probe 1 'control-help|open' | Out-Null
    Start-Sleep -Milliseconds 430
    Check ((Probe 1 'control-help|state') -match 'watching a shared scene.*StopWatching.*styled=True') 'Control help identifies a shared scene and offers to release it'
    Probe 1 'control-help|click|Release my scene view' | Out-Null
    Start-Sleep -Seconds 2
    Check ((Probe 1 'control-help|state') -match 'action=None.*controls=True paused=False') 'Releasing a native scene restores guest controls'
    Check ((Probe 0 sleep-state) -match 'flow=False') 'The host stays in the conversation when the guest releases their view'
    Probe 1 'control-help|enable|false' | Out-Null
}
