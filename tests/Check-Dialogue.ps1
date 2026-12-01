for($i=0;$i -lt $PlayerCount;$i++){
    Probe $i close-windows | Out-Null
    $reflection=Probe $i dialogue-reflection
    Check ($reflection -match 'legacyAmbiguous=True.*add_body=True drop_body=True interact=False') "Peer $i resolves real native hidden value properties and filters only body delivery events"
    $reuse=Probe $i dialogue-reuse
    Check ($reuse -match 'baseline=5 guarded=1') "Peer $i reproduces bounded native bubble recursion and prevents repeated completion"
}
Probe 1 'fire-script-event|Event_05_Intro-Graveyard|5_intro_graveyard_autopsy_12' | Out-Null
Start-Sleep -Seconds 3
Check ((Probe 0 scene-share) -match 'watching=Reliability1:Event_05_Intro-Graveyard') 'The host watches the guest-owned autopsy continuation'
for($step=0;$step -lt 24;$step++){
    for($i=0;$i -lt $PlayerCount;$i++){Probe $i story-advance | Out-Null}
    Start-Sleep -Milliseconds 300
}
for($i=0;$i -lt $PlayerCount;$i++){
    $logText=Get-Content (Join-Path $paths[$i] 'BepInEx/LogOutput.log') -Raw
    Check ($logText -notmatch 'AmbiguousMatchException|StackOverflowException') "Peer $i autopsy continuation has no ambiguous reflection or stack overflow exception"
    Check ((Probe $i intro-skip-state) -match 'INTRO-SKIP') "Peer $i remains responsive after the autopsy dialogue"
}
for($i=0;$i -lt $PlayerCount;$i++){Probe $i 'party-clear-intro|Event_05_Intro-Graveyard' | Out-Null}
