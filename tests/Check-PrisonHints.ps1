function Until([int]$seconds,[scriptblock]$condition){
    $until=(Get-Date).AddSeconds($seconds)
    do{if(& $condition){return $true};Start-Sleep -Milliseconds 350}while((Get-Date) -lt $until)
    return $false
}
$gate='tp_RT_prison_exit'
$desk='intro_prison_table'
$wall='intro_prison_secret_wall'
Probe 0 "prison-cue|$gate|show" | Out-Null
Check (Until 8 { (Probe 1 "prison-cue|$gate") -match 'work=1' }) 'Garage receives the native gate inspection cue'
Probe 0 "prison-cue|$gate|consume" | Out-Null
Check (Until 8 { (Probe 1 "prison-cue|$gate") -match 'work=0' }) 'Using the gate on the host removes the guest cue'
Probe 0 "prison-cue|$desk|show" | Out-Null
Check (Until 8 { (Probe 1 "prison-cue|$desk") -match 'work=1' }) 'Garage receives the native desk inspection cue'
Probe 1 "prison-cue|$desk|unrelated" | Out-Null
Probe 0 "prison-cue|$desk|consume" | Out-Null
Probe 0 "prison-cue|$wall|show" | Out-Null
Check (Until 8 { (Probe 1 "prison-cue|$desk") -match 'work=0 other=1' }) 'Desk inspection clears only its shared cue'
Check (Until 8 { (Probe 1 "prison-cue|$wall") -match 'work=1' }) 'The secret-wall cue remains available on the guest'
Probe 1 "prison-cue|$desk|show" | Out-Null
Check (Until 8 { (Probe 1 "prison-cue|$desk") -match 'work=0 other=1' }) 'A local story replay cannot leave the consumed desk cue behind'

$stump='intro_scout_axe'
Check ((Probe 0 "prison-cue|$stump|axe-prepare") -match "take_axe=1") "The axe tutorial is active on the host"
Start-Sleep -Seconds 2
Check ((Probe 1 "prison-cue|$stump") -match 'take_axe=0') 'The host cue does not create a second pickup action on the guest'
Probe 1 "prison-cue|$stump|show" | Out-Null
Check ((Probe 1 "prison-cue|$stump|unrelated") -match 'take_axe=1 other=1') 'The active stump retains the normal guest cue and a separate speech cue'
Check ((Probe 0 "prison-cue|$stump|axe-take") -match "object=absent") "Taking the axe removes the host pickup object"
Check (Until 8 { (Probe 1 "prison-cue|$stump") -match 'take_axe=0 other=1' }) 'Taking the axe on the host clears the guest stump bubble'
Probe 1 "prison-cue|$stump|show" | Out-Null
Check (Until 8 { (Probe 1 "prison-cue|$stump") -match 'take_axe=0 other=1' }) 'Replaying the scene cannot leave the stump bubble behind'

Probe 1 go-to-menu | Out-Null
Check (Until 45 { (Probe 1 menu-status) -match 'listening=False connected=False gameState=MainMenu' }) 'Garage leaves for the main menu'
Probe 1 'menu-bootstrap|127.0.0.1|8897|Reliability1' | Out-Null
Check (Until 120 { (Probe 1 menu-status) -match 'gameState=InGame' -and (Probe 1 tx-state) -match 'settled=True' }) 'Garage reconnects'
Probe 1 "prison-cue|$gate|show" | Out-Null
Check (Until 8 { (Probe 1 "prison-cue|$gate") -match 'work=0' -and (Probe 1 "prison-cue|$wall") -match 'work=1' }) 'A returning guest uses the host cues without another host interaction'
Probe 1 "prison-cue|$stump|show" | Out-Null
Check (Until 8 { (Probe 1 "prison-cue|$stump") -match 'take_axe=0|object=absent' }) 'A reconnect preserves the consumed stump prompt'

foreach ($tag in $gate, $desk, $wall) { Probe 0 "prison-cue|$tag|show" | Out-Null }
Check (Until 8 {
    foreach ($peer in 0, 1) {
        $markers = Probe $peer 'tutorial-markers'
        if ($markers -match 'no HUD|(?m)^MARKER .+ tag=(tp_RT_prison_exit|intro_prison_table|intro_prison_secret_wall) ') {
            return $false
        }
    }
    return $true
}) 'The HUD does not project completed prison inspections onto an outdoor door'
