function Until([int]$seconds,[scriptblock]$condition){
    $until=(Get-Date).AddSeconds($seconds)
    do{if(& $condition){return $true};Start-Sleep -Milliseconds 350}while((Get-Date) -lt $until)
    return $false
}
function SiteId([int]$peer,[string]$stage){
    return [regex]::Match((Probe $peer grave-state),"SITE id=([0-9a-f-]+) type=$stage\b").Groups[1].Value
}
Probe 0 close-windows | Out-Null
Probe 1 close-windows | Out-Null
$place=[regex]::Match((Probe 0 'grave-fixture|place'),'placed=([0-9a-f-]+)').Groups[1].Value
Check ($place -and (Until 8 { (SiteId 1 grave_empty_place) -eq $place })) 'The guest receives the original grave blueprint'
Probe 0 "grave-fixture|dig|$place" | Out-Null
Check (Until 12 { (SiteId 0 grave_empty) -and (SiteId 1 grave_empty) -eq (SiteId 0 grave_empty) }) 'The same grave becomes a dug hole on both screens'
$empty=SiteId 0 grave_empty
Probe 0 "grave-fixture|insert|$empty" | Out-Null
Check (Until 8 { (Probe 1 grave-state) -match 'type=grave_body body=1' }) 'The guest sees the corpse in the open grave'
$occupied=SiteId 0 grave_body
Probe 0 "grave-fixture|cover|$occupied" | Out-Null
Check (Until 12 { (Probe 1 grave-state) -match 'type=grave_ground body=1' }) 'The guest sees the covered grave with the same corpse'
$beforeSign=Probe 0 grave-state
$covered=SiteId 0 grave_ground
Probe 0 "grave-fixture|sign|$covered" | Out-Null
Check (Until 8 { (Probe 0 grave-state) -ne $beforeSign }) 'The native sign craft changes the grave'
Check (Until 8 { (Probe 1 grave-state) -eq (Probe 0 grave-state) }) 'The guest matches the finished grave, body, decoration and graveyard rating'
