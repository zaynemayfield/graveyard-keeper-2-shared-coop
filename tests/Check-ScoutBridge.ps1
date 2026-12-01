for ($peer = 0; $peer -lt $PlayerCount; $peer++) { Probe $peer close-windows | Out-Null }

$overlap = Probe 0 scout-bridge-overlap
Check ($overlap -match 'priorDialogue=True completed=True') 'The native bridge quest completes while the earlier scout dialogue is running'
$hostLog = Join-Path $paths[0] 'BepInEx\LogOutput.log'
Start-Sleep -Seconds 2
Check ((Get-Content $hostLog -Raw) -match 'deferred the bridge trigger') 'The bridge script waits for the earlier dialogue'
Check ((Probe 1 scene-share) -notmatch 'watching=.*GDZone_Intro_Scout_Road_To_Bridge') 'The guest is not sent into the unfinished bridge branch'
for ($i = 0; $i -lt 12; $i++) {
    Probe 0 story-advance | Out-Null
    Start-Sleep -Milliseconds 300
}
Start-Sleep -Seconds 2
Check ((Get-Content $hostLog -Raw) -match 'resumed the deferred bridge trigger') 'The bridge script resumes after the real dialogue finishes'
Check ((Probe 0 intro-skip-state) -match 'control=True fade=False') 'The host retains input and a clear screen after the overlap'

Probe 0 'party-clear-intro|Event_02_Intro-Scout' | Out-Null
Probe 0 'party-clear-intro|GDZone_Intro_Scout_Road_To_Bridge' | Out-Null
Check ((Probe 0 scout-bridge-direct) -match 'direct control=False') 'A direct bridge-script call reproduces the native lock'
Start-Sleep -Seconds 4
Check ((Get-Content $hostLog -Raw) -match 'restored control after the bridge helper ended') 'A finished bridge helper cannot leave the host locked'
Check ((Probe 0 intro-skip-state) -match 'control=True fade=False') 'The recovery restores the host without reloading'
Probe 1 'party-clear-intro|GDZone_Intro_Scout_Road_To_Bridge' | Out-Null

Check ((Probe 0 scout-bridge-position) -match 'teleport=True') 'The host travels to the recorded North Ruined Temple site'
Start-Sleep -Seconds 5
Check ((Probe 0 scout-bridge-ground) -match 'scene=NorthRuinedTemple .*ground=True') 'The host site is grounded with both opening areas present'
Probe 1 go-to-menu | Out-Null
Start-Sleep -Seconds 4
Probe 1 'menu-bootstrap|127.0.0.1|8897|Reliability1' | Out-Null
$limit = (Get-Date).AddSeconds(150)
do {
    Start-Sleep -Seconds 3
    $guestLog = Get-Content (Join-Path $paths[1] 'BepInEx\LogOutput.log') -Raw
} while ($guestLog -notmatch 'verified a grounded NorthRuinedTemple landing' -and (Get-Date) -lt $limit)
Check ($guestLog -match 'loading the base terrain before NorthRuinedTemple.*(?s:.*?)verified a grounded NorthRuinedTemple landing') 'The reconnect loads the base terrain and verifies ground before releasing control'
Start-Sleep -Seconds 5
$grounded = Probe 1 scout-bridge-ground
Check ($grounded -match 'scene=NorthRuinedTemple .*scenes=[^ ]*RuinedTemple[^ ]* .*ground=True y=[34]\.\d+ control=True') "The guest remains grounded and controllable: $($grounded.Split("`n")[-1].Trim())"
Check ((Probe 1 party-state) -match 'connected=True.*welcomed=True') 'The grounded guest finishes the reconnect'

Probe 1 go-to-menu | Out-Null
Start-Sleep -Seconds 4
Check ((Probe 0 'scout-bridge-position|invalid') -match 'teleport=True') 'The host supplies an invalid landing below the terrain for the rejection test'
Start-Sleep -Seconds 3
$guestPath = Join-Path $paths[1] 'BepInEx\LogOutput.log'
$acceptedBefore = [regex]::Matches((Get-Content $guestPath -Raw), 'accepted the connection').Count
Probe 1 'menu-bootstrap|127.0.0.1|8897|Reliability1' | Out-Null
$limit = (Get-Date).AddSeconds(150)
do {
    Start-Sleep -Seconds 3
    $guestLog = Get-Content $guestPath -Raw
} while ($guestLog -notmatch 'No safe ground at the Northern Ruined Temple join position' -and (Get-Date) -lt $limit)
Check ($guestLog -match 'No safe ground at the Northern Ruined Temple join position') 'An unsafe join fails with a visible load error'
Start-Sleep -Seconds 5
Check ((Probe 1 menu-status) -match 'gameState=MainMenu' -and
    [regex]::Matches((Get-Content $guestPath -Raw), 'accepted the connection').Count -eq $acceptedBefore) 'The unsafe join returns to the menu without enabling guest movement or reconnecting'
