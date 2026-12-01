if($PlayerCount -ne 3){throw 'Player view checks use a host and two guests'}
function Until([int]$seconds,[scriptblock]$condition){
    $until=(Get-Date).AddSeconds($seconds)
    do{if(& $condition){return $true};Start-Sleep -Milliseconds 350}while((Get-Date) -lt $until)
    return $false
}
function Location([int]$peer,[int]$actor){
    return [regex]::Match((Probe $peer body-players),"(?m)^BODY id=$actor pos=([^\r\n]+)").Groups[1].Value
}
function SamePoint([int]$viewer,[int]$actor,[string]$expected){
    $first=Location $viewer $actor
    if(!$first -or !$expected){return $false}
    $a=@($first.Trim('(',')').Split(',') | ForEach-Object {[double]$_})
    $b=@($expected.Trim('(',')').Split(',') | ForEach-Object {[double]$_})
    return [math]::Abs($a[0]-$b[0]) -lt 0.04 -and [math]::Abs($a[2]-$b[2]) -lt 0.04
}
for($i=0;$i -lt 3;$i++){Probe $i close-windows | Out-Null}
for($viewer=0;$viewer -lt 3;$viewer++){
    Check (Until 12 { @([regex]::Matches((Probe $viewer remote-drawn),'body=[1-9]\d*/\d+\[client=\d+\]')).Count -eq 2 }) "Viewer $viewer draws both stationary remote bodies"
}
$clients=Probe 0 players
$guestIds=@([regex]::Matches($clients,'PLAYER id=(\d+) client') | ForEach-Object {[int]$_.Groups[1].Value})
$id1=[int][regex]::Match((Probe 1 party-state),'host=False id=(\d+)').Groups[1].Value
Check ($guestIds.Count -eq 2 -and $id1 -in $guestIds) 'The host has distinct records for both guests'
$hostStart=Location 0 0
Check ($hostStart -ne '') 'The host position is available'
foreach($viewer in 1,2){
    Check (Until 8 { SamePoint $viewer 0 $hostStart }) "Guest $viewer sees the stationary host at its current position"
}

Probe 0 'look-set|2|3|4|5|6|7' | Out-Null
Probe 1 'look-set|1|2|3|4|5|6' | Out-Null
Probe 2 'look-set|3|4|5|6|7|8' | Out-Null
$hash=[regex]::Match((Probe 1 looks),'LOCAL (\w+)').Groups[1].Value
foreach($viewer in 0,2){
    Check (Until 12 { (Probe $viewer looks) -match "REMOTE $hash\b" }) "Viewer $viewer receives the editing guest's look"
}
foreach($viewer in 1,2){
    Check (Until 8 { @((Probe $viewer look-draw) -split ([char]10) | Where-Object {$_ -match '^LOOK remote .*preset=yes missing=0 shared-with-local=0'}).Count -eq 2 }) "Guest $viewer uses two complete remote palettes"
}

# Recreate the game's usual preset replacement during a view rebuild and delay the
# first two attempts, while both remote players remain stationary.
$repaired = { @((Probe 2 look-draw) -split ([char]10) | Where-Object {$_ -match '^LOOK remote .*preset=yes missing=0 shared-with-local=0'}).Count -eq 2 }
Probe 2 view-rebuild | Out-Null
Check (Until 8 { (Probe 2 view-rebuild-state) -match 'remaining=0' -and (& $repaired) }) 'The guest restores its peer look after two renderer failures on the same body'

$previousHost=Location 0 0
Probe 0 'move-body|0.5|0' | Out-Null
Check (Until 6 { $script:movedHost=Location 0 0; $script:movedHost -ne $previousHost }) 'The host moves in the same room'
foreach($viewer in 1,2){
    Check (Until 8 { SamePoint $viewer 0 $movedHost }) "Guest $viewer keeps up with the host's normal movement"
}

$previousGuest=Location 1 $id1
Probe 1 'move-body|-1.5|0' | Out-Null
Check (Until 6 { $script:movedGuest=Location 1 $id1; $script:movedGuest -and $script:movedGuest -ne $previousGuest }) 'A guest moves independently in the same room'
foreach($viewer in 0,2){
    Check (Until 8 { SamePoint $viewer $id1 $movedGuest }) "Viewer $viewer sees the moving guest in the right place"
}
if(!$Headless){
    foreach($viewer in 1,2){Probe $viewer "screenshot|$evidence\guest-$viewer.png" | Out-Null}
}

$scene=[regex]::Match((Probe 0 where),'scene=([^\r\n]+)').Groups[1].Value
Probe 0 'teleport-wgo|scene:Prison' | Out-Null
Check (Until 12 { (Probe 0 where) -match 'scene=Prison' }) 'The host makes a native room transition'
foreach($viewer in 1,2){
    Check (Until 10 { (Probe $viewer remote-drawn) -match 'body=0/\d+\[client=0\]' }) "Guest $viewer hides a host in another room"
}
Probe 0 "teleport-wgo|scene:$scene" | Out-Null
Check (Until 12 { (Probe 0 where) -match "scene=$scene" }) 'The host returns to the guests'
$hostLanding=Location 0 0
foreach($viewer in 1,2){
    Check (Until 10 { (SamePoint $viewer 0 $hostLanding) -and (Probe $viewer remote-drawn) -match 'body=[1-9]\d*/\d+\[client=0\]' }) "Guest $viewer draws the host at the new landing"
}

Probe 2 go-to-menu | Out-Null
Check (Until 45 { (Probe 2 menu-status) -match 'gameState=MainMenu' }) 'A guest leaves for the main menu'
Probe 2 'menu-bootstrap|127.0.0.1|8897|Reliability2' | Out-Null
Check (Until 120 { (Probe 2 menu-status) -match 'gameState=InGame' -and (Probe 2 tx-state) -match 'settled=True' }) 'The guest reconnects and restores its profile'
$hostLanding=Location 0 0
Check (Until 12 { (SamePoint 2 0 $hostLanding) -and (Probe 2 looks) -match "REMOTE $hash\b" }) 'The reconnected guest sees stationary peers and restores their appearance'


foreach($viewer in 0,1,2){Probe $viewer 'party-clear-intro|Event_04_Intro-Base' | Out-Null}
Probe 0 'fight-start|fight_C1_1' | Out-Null
foreach($viewer in 0,1,2){
    Check (Until 35 { (Probe $viewer party-state) -match 'active=True' }) "Viewer $viewer enters a native shared fight"
}
foreach($viewer in 1,2){
    Check (Until 10 { @([regex]::Matches((Probe $viewer remote-drawn),'body=[1-9]\d*/\d+\[client=\d+\]')).Count -eq 2 }) "Guest $viewer draws both teammates in the arena"
}
Probe 0 'fight-stop|hard' | Out-Null
foreach($viewer in 0,1,2){
    Check (Until 35 { (Probe $viewer party-state) -match 'active=False' }) "Viewer $viewer leaves the shared fight"
}
foreach($viewer in 1,2){
    Check (Until 14 { @((Probe $viewer look-draw) -split ([char]10) | Where-Object {$_ -match '^LOOK remote .*preset=yes missing=0 shared-with-local=0'}).Count -eq 2 }) "Guest $viewer retains both independent palettes after combat"
}
