function Until([int]$seconds,[scriptblock]$condition){
    $until=(Get-Date).AddSeconds($seconds)
    do{if(& $condition){return $true};Start-Sleep -Milliseconds 350}while((Get-Date) -lt $until)
    return $false
}
function Corpses([int]$peer,[int]$ground,[bool]$local,[int]$remote){
    return (Probe $peer corpse-state) -match "ground=$ground local=$local remote=$remote\b"
}
foreach($peer in 0,1){
    Probe $peer close-windows | Out-Null
    Check ((Probe $peer 'corpse-fixture|spawn-donkey') -match 'donkey=True') "Peer $peer has the native donkey script"
}
$delivery = if ($GuestGraveOnly) { 'corpse-fixture|deliver|pockets' } else { 'corpse-fixture|deliver' }
Probe 0 $delivery | Out-Null
$guestUnity = Join-Path $paths[1] 'GK2Coop-Artifacts\Player-test.log'
Check (Until 8 { (Get-Content $guestUnity -Tail 500) -match 'FireEvent \[move_from_morgue\] at \[npc_donkey\]' }) 'Garage receives the host departure through the native donkey script'
Probe 0 'corpse-fixture|disable-donkey' | Out-Null
Check (Until 8 { (Get-Content $guestUnity -Tail 500) -match 'FireEvent \[Disable\] at \[npc_donkey\]' }) 'Garage receives the final native donkey hide event'
Check (Until 10 { (Corpses 0 1 $false 0) -and (Corpses 1 1 $false 0) }) 'Both screens receive one ground corpse'
$identity=[regex]::Match((Probe 0 corpse-state),'ids=([0-9a-f-]+)').Groups[1].Value
Check ($identity -and (Probe 1 corpse-state) -match "ids=$identity") 'Both screens use the same native corpse identity'

Check ((Probe 0 'corpse-fixture|pickup') -match 'interact=True') 'The host picks the corpse up through the native interaction'
Check (Until 8 { (Corpses 0 0 $true 0) -and (Corpses 1 0 $false 1) }) 'Garage sees one carried corpse on the host and none on the ground'
Probe 0 'corpse-fixture|drop' | Out-Null
Check (Until 8 { (Corpses 0 1 $false 0) -and (Corpses 1 1 $false 0) }) 'Dropping the same corpse moves it back to ground on both screens'
$showHost = Probe 0 corpse-state
$showGuest = Probe 1 corpse-state
Check ($showHost -match "ids=$identity" -and $showGuest -match "ids=$identity") 'The dropped corpse keeps its identity'
Check ([regex]::Match($showHost,'position=([^\r\n]+)').Value -eq [regex]::Match($showGuest,'position=([^\r\n]+)').Value) 'The ground corpse appears in the same place on both screens'

Check ((Probe 1 'corpse-fixture|pickup') -match 'interact=True') 'Garage requests the same corpse through the pickup interaction'
Check (Until 8 { (Corpses 0 0 $false 1) -and (Corpses 1 0 $true 0) }) 'Garage carries the single corpse and the host sees it'
Probe 1 'corpse-fixture|drop' | Out-Null
Check (Until 8 { (Corpses 0 1 $false 0) -and (Corpses 1 1 $false 0) }) 'Garage can drop it for the host without creating a second body'


$simultaneous=[DateTime]::UtcNow.AddSeconds(3).Ticks
Probe 0 "at|$simultaneous|corpse-fixture|pickup" | Out-Null
Probe 1 "at|$simultaneous|corpse-fixture|pickup" | Out-Null
Start-Sleep -Milliseconds 3800
Check (Until 10 {
    ((Corpses 0 0 $true 0) -and (Corpses 1 0 $false 1)) -or
    ((Corpses 0 0 $false 1) -and (Corpses 1 0 $true 0))
}) 'Simultaneous pickup attempts leave the corpse with exactly one carrier'
