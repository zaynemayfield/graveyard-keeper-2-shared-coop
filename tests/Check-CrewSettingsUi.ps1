function Wait-SettingsUi([scriptblock]$Condition) {
    $until = [datetime]::UtcNow.AddSeconds(12)
    do {
        if (& $Condition) { return $true }
        Start-Sleep -Milliseconds 200
    } while ([datetime]::UtcNow -lt $until)
    return $false
}

function Open-PartySettings([int]$Peer) {
    Probe $Peer 'world-ui|close' | Out-Null
    Probe $Peer 'close-windows' | Out-Null
    Probe $Peer 'world-ui|click' | Out-Null
    if ($Peer -eq 0) {
        Check (Wait-SettingsUi {
            if ((Probe 0 'world-ui|inspect') -match '\[World\]') { return $true }
            Probe 0 'world-ui|choose|World' | Out-Null
            return $false
        }) 'The host can open the World menu'
    }
    $entry = if ($Peer -eq 0) { 'World settings' } else { 'World rules' }
    Check (Wait-SettingsUi {
        if ((Probe $Peer 'world-ui|inspect') -match "\[$entry\]") { return $true }
        Probe $Peer "world-ui|choose|$entry" | Out-Null
        return $false
    }) "Player $Peer can open $entry"
    Check (Wait-SettingsUi {
        if ((Probe $Peer 'world-ui|inspect') -match 'Help with active work') { return $true }
        Probe $Peer 'world-ui|choose|Party' | Out-Null
        return $false
    }) "Player $Peer can open the Party tab"
}

function Capture-SettingsUi([int]$Peer, [string]$Name) {
    $file = Join-Path $evidence "$Name.png"
    Start-Sleep -Milliseconds 550
    Probe $Peer "screenshot|$file" | Out-Null
    Check (Wait-SettingsUi { Test-Path -LiteralPath $file }) "Captured $Name"
}

$toggles = [ordered]@{
    HelpWithWork = 'Help with active work'
    CrewOrders = 'Town orders for the crew'
    PartyBattleDifficulty = 'Battle difficulty by participants'
    CrewMorgue = 'Extra morgue deliveries'
    CrewMeals = 'Meals for the crew'
}
$stock = 'Shop stock and cash per guest'

function World-Value([int]$Peer, [string]$Option, [int]$Value) {
    (Probe $Peer "world-option|$Option") -match "(?m)^OPTION $Option=$Value\r?$"
}

function Set-PartyOption([string]$Option, [string]$Label, [string]$Button, [int]$Value) {
    Check (Wait-SettingsUi {
        if (World-Value 0 $Option $Value) { return $true }
        Probe 0 "crew-settings-ui|click|$Label|$Button" | Out-Null
        return $false
    }) "Host selects $Button for $Label"
    $display = if ($Value -eq 0) { 'Off' } elseif ($Option -eq 'ShopStockIncrease') { "$Value%" } else { 'On' }
    Check (Wait-SettingsUi {
        (World-Value 1 $Option $Value) -and
        (Probe 1 "crew-settings-ui|inspect|$Label") -match "fits=True values=\[$display\] buttons=\[\]"
    }) "Guest sees $Label as $display and has no edit controls"
}

function Open-NumberEditor([string]$Label, [string]$DisplayPattern) {
    $row = Probe 0 "crew-settings-ui|inspect|$Label"
    $match = [regex]::Match($row, "(?:\[|,)($DisplayPattern):True:")
    Check $match.Success "Host sees an editable value for $Label"
    $value = $match.Groups[1].Value
    $editor = [regex]::Escape($Label) + '(?: \| <[^>]+>){3} \| \{[^}]*\} \| <Apply>'
    Check (Wait-SettingsUi {
        if ((Probe 0 'world-ui|inspect') -match $editor) { return $true }
        Probe 0 "crew-settings-ui|click|$Label|$value" | Out-Null
        return $false
    }) "Host opens the number editor for $Label"
}

function Type-SettingNumber([string]$Value) {
    Probe 0 "crew-settings-ui|editor-type|$Value" | Out-Null
    Check (Wait-SettingsUi { (Probe 0 'world-ui|inspect') -match ('\{' + [regex]::Escape($Value) + '\} \| <Apply>') }) "Field displays $Value"
}

function Save-SettingNumber([string]$Button, [string]$Option, [int]$Value) {
    Check (Wait-SettingsUi {
        if (World-Value 0 $Option $Value) { return $true }
        Probe 0 "crew-settings-ui|editor-click|$Button" | Out-Null
        return $false
    }) "Host saves $Option=$Value using $Button"
    Check (Wait-SettingsUi { World-Value 1 $Option $Value }) "Guest receives $Option=$Value"
}

foreach ($peer in 0,1) {
    Probe $peer 'server-operator|keep-resolution' | Out-Null
    Probe $peer 'resolution|1280|720' | Out-Null
    Open-PartySettings $peer
}
Capture-SettingsUi 0 'host-party-normal'
Capture-SettingsUi 1 'guest-party-normal'
Probe 0 'ui-box|430|330' | Out-Null
Capture-SettingsUi 0 'host-party-narrow'

foreach ($label in @($toggles.Values) + $stock) {
    $layout = Probe 0 "crew-settings-ui|inspect|$label"
    Check ($layout -match 'fits=True') "Narrow layout fits $label ($($layout -split '\r?\n' | Select-Object -Last 1))"
}

foreach ($option in $toggles.Keys) {
    $label = $toggles[$option]
    Check ((Probe 0 "crew-settings-ui|inspect|$label") -match 'buttons=\[Off:True:True,On:True:False\]') "$label starts on the Off choice"
    Set-PartyOption $option $label On 1
    Check ((Probe 0 "crew-settings-ui|inspect|$label") -match 'buttons=\[Off:True:False,On:True:True\]') "$label highlights the On choice"
    foreach ($other in $toggles.Keys | Where-Object { $_ -ne $option }) {
        if (!(World-Value 0 $other 0)) { throw "$option changed $other" }
    }
    Set-PartyOption $option $label Off 0
    Check ((Probe 0 "crew-settings-ui|inspect|$label") -match 'buttons=\[Off:True:True,On:True:False\]') "$label highlights the Off choice again"
}

Check ((Probe 0 "crew-settings-ui|click|$stock|-") -match 'CREW-UI disabled') 'Shop stock cannot go below Off'
foreach ($value in 25,50,75,100) { Set-PartyOption ShopStockIncrease $stock '+' $value }
Check ((Probe 0 "crew-settings-ui|click|$stock|+") -match 'CREW-UI disabled') 'Shop stock cannot go above 100%'
Set-PartyOption ShopStockIncrease $stock '-' 75
Open-NumberEditor $stock '75%'
Type-SettingNumber 100
Save-SettingNumber Apply ShopStockIncrease 100
Open-NumberEditor $stock '100%'
Type-SettingNumber 80
Check ((Probe 0 'crew-settings-ui|editor-click|Apply') -match 'CREW-UI disabled') 'Unsupported party percentages cannot be applied'
Save-SettingNumber Default ShopStockIncrease 0
Set-PartyOption ShopStockIncrease $stock '+' 25
Set-PartyOption HelpWithWork $toggles.HelpWithWork On 1
Set-PartyOption CrewMeals $toggles.CrewMeals On 1
Check ((Probe 1 "crew-settings-ui|click|$($toggles.CrewMeals)|Off") -match 'CREW-UI no button') 'The guest cannot turn off a host setting'

Probe 0 'world-option-reload' | Out-Null
foreach ($peer in 0,1) {
    foreach ($option in $toggles.Keys) {
        $expected = [int]($option -in @('HelpWithWork','CrewMeals'))
        Check (World-Value $peer $option $expected) "Player $peer retains $option=$expected after settings reload"
    }
    Check (World-Value $peer ShopStockIncrease 25) "Player $peer retains 25% stock scaling after settings reload"
}
Probe 0 'ui-box|full' | Out-Null
Capture-SettingsUi 0 'host-party-mixed'
Capture-SettingsUi 1 'guest-party-mixed'

foreach ($peer in 0,1) { Probe $peer 'world-ui|choose|Resources' | Out-Null }
$refill = 'Fish refill interval (game hours)'
Open-NumberEditor $refill 'Default \([^)]+\)'
Type-SettingNumber 100
Capture-SettingsUi 0 'host-number-editor'
Save-SettingNumber Apply FishHours 100
Check ((Probe 1 "crew-settings-ui|inspect|$refill") -match 'values=\[100\] buttons=\[\]') 'Guest sees 100 hours with no editing controls'
Check ((Probe 0 "crew-settings-ui|click|$refill|+") -match 'CREW-UI clicked') 'The increment button still works after direct entry'
Check (Wait-SettingsUi { World-Value 1 FishHours 101 }) 'The guest receives the incremented interval'
Check ((Probe 0 "crew-settings-ui|click|$refill|-") -match 'CREW-UI clicked') 'The decrement button still works after direct entry'
Check (Wait-SettingsUi { World-Value 1 FishHours 100 }) 'The guest receives the decremented interval'
Open-NumberEditor $refill '100'
Type-SettingNumber 1000
Check ((Probe 0 'crew-settings-ui|editor-click|Apply') -match 'CREW-UI disabled') 'Out-of-range intervals cannot be applied'
Save-SettingNumber Default FishHours 0

Probe 0 'world-ui|choose|Pacing' | Out-Null
Open-NumberEditor 'Crop growth speed' 'Default \(100%\)'
Type-SettingNumber 175
Save-SettingNumber Apply CropSpeed 175
Open-NumberEditor 'Bonus at 1000 units' '\+\d+%'
Type-SettingNumber 500
Save-SettingNumber Apply ProductionTier5 500

Probe 0 'world-ui|choose|Player' | Out-Null
Open-NumberEditor 'Shift-to-run speed' 'Off'
Type-SettingNumber 200
Save-SettingNumber Apply SprintSpeed 200
Open-NumberEditor 'Shift-to-run speed' '200%'
Type-SettingNumber 0
Save-SettingNumber Apply SprintSpeed 0

Probe 0 'world-option-reload' | Out-Null
Check (World-Value 0 CropSpeed 175) 'The typed crop speed is saved for the world'
Check (World-Value 0 ProductionTier5 500) 'The typed production milestone is saved for the world'
