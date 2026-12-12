foreach ($guest in 'Client', 'Third') {
    Assert ((Probe $guest 'scout-bridge-position') -match 'teleport=True') "$guest could not travel to the upper town."
    Wait-For 30 "$guest loaded and grounded" { (Probe $guest 'scout-bridge-ground') -match 'ground=True.*control=True' }
    Probe $guest 'body-to|76.16|92.85|4.79' | Out-Null
    Probe $guest 'nudge|0|0' | Out-Null
}
$at = Probe Client 'nearby-harvest|broken_barrel_01'
Record $at
$barrel = [regex]::Match($at, '(?m)^HARVEST ([0-9a-f-]+)').Groups[1].Value
Assert ([bool]$barrel) 'The checkpoint needs the barrels by the upper town bridge.'
Probe Client "work-progress|equip|$barrel" | Out-Null
Probe Client "work-progress|qualify-harvest|$barrel" | Out-Null
Assert ((Probe Client "work-progress|stand|$barrel") -match "selected=$barrel control=True") 'The barrel has no native work approach.'
Wait-For 10 'the host receives the equipped axe and its mastery bonus' {
    (Probe Host "server-operator|harvest-check|$barrel|FirstGuest") -match 'tool=axe_0 mastery=2/2'
}
$initialHarvest = Probe Host "server-operator|harvest-check|$barrel|FirstGuest"
Record $initialHarvest
Assert ($initialHarvest -match 'guestScene=NorthRuinedTemple workScene=RuinedTemple.*hp=5/5') 'The fixture must use the native barrel across the outdoor layer boundary.'
Record (Probe Client "work-progress|state|$barrel")
Probe Client "work-progress|harvest|$barrel" | Out-Null
Wait-For 8 'shared barrel damage and both native green bars' {
    (Probe Host "server-operator|harvest-check|$barrel|FirstGuest") -match 'hp=4/5' -and
    (Probe Client "work-progress|state|$barrel") -match 'hp=4/5.*HpBarWidgetData' -and
    (Probe Third "work-progress|state|$barrel") -match 'hp=4/5.*HpBarWidgetData'
}
Record 'PASS one guest hit advances the town barrel and shows the same green progress bars to both guests'
Probe Client "screenshot|$(Join-Path $evidence 'town-barrel-work.png')" | Out-Null
$energy = [int]((Probe Client 'resource|energy') -split '=')[-1]
Probe Client 'hold-action|6.5' | Out-Null
Wait-For 12 'native work destroys the barrel' {
    (Probe Host "work-progress|state|$barrel") -match 'missing' -and
    (Probe Client "work-progress|state|$barrel") -match 'missing' -and
    (Probe Third "work-progress|state|$barrel") -match 'missing'
}
Assert ([int]((Probe Client 'resource|energy') -split '=')[-1] -lt $energy) 'Native work used no energy.'
Record 'PASS normal F input spends energy and completes the same barrel for the server and both guests'
Stop-Server
