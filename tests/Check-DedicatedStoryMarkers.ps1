$bridge = 'intro_scout_bridge'
$bridgeQuest = '2_intro_scout_bridge'
$cheese = 'intro_scout_chees'
$cheeseQuest = '2_intro_scout_chees'
$unrelated = 'tp_RT_prison_enter'

foreach ($peer in $slots) {
    Probe $peer "server-operator|marker-fixture|$bridge|work|$bridgeQuest|InProgress" | Out-Null
    Probe $peer "server-operator|marker-fixture|$cheese|work|$cheeseQuest|Completed" | Out-Null
    Probe $peer "server-operator|marker-fixture|$unrelated|test_work" | Out-Null
    Assert ((Probe $peer "server-operator|marker-state|$cheese") -match 'eligible=True') "The $peer completed cue fixture is missing."
}
Probe Host 'server-operator|marker-rules' | Set-Content -LiteralPath (Join-Path $evidence 'marker-rules.txt')

$grant = & $launcher -Action GrantOperator -Operator FirstGuest -Permissions Save -ConfigPath $config
Wait-For 10 'owner pairing to be processed' { !(Test-Path -LiteralPath "$config.operator-command") }
Set-Content -LiteralPath (Join-Path $evidence 'Client/pairing-test.txt') -Value $grant.PairingCode
Remove-Variable grant
Wait-For 15 'operator challenge' { (Probe Client 'server-operator|state') -eq 'OP available=True operator=False' }
Probe Client 'server-operator|pair' | Out-Null
Wait-For 10 'save-only permission' { (Probe Client 'server-operator|permissions') -eq 'OP permissions=1' }
Assert ((Probe Client 'server-operator|story-without-permission|CheckMarkers') -eq 'OP sent=True') 'The signed permission request was not sent.'
Start-Sleep -Seconds 2
Assert ((Probe Third "server-operator|marker-state|$cheese") -match 'eligible=True') 'A save-only operator ran the marker check.'
Record 'PASS a save-only operator cannot hide markers'

Set-ClientPermissions 'StoryRecovery' 32
Probe Client 'server-operator|menu|ServerStory' | Out-Null
Wait-For 10 'quest markers in Story recovery' { (Probe Client 'world-ui|inspect') -match '<Quest markers>' }
Choose-OperatorButton 'Quest markers'
Wait-For 10 'quest marker page' { (Probe Client 'world-ui|inspect') -match '<Check quest markers>' }
Choose-OperatorButton 'Check quest markers'
Wait-For 10 'local marker report' { (Probe Client 'server-operator|marker-feedback') -match 'Hidden [1-9]\d* . Kept [2-9]\d*' }
Capture-OperatorPage 'quest-markers'
foreach ($peer in $slots) {
    Wait-For 10 "$peer checked markers" {
        (Probe $peer "server-operator|marker-state|$cheese") -match 'eligible=False event=work tracked=False' -and
        (Probe $peer "server-operator|marker-state|$bridge") -match 'eligible=True event=work' -and
        (Probe $peer "server-operator|marker-state|$unrelated") -match 'eligible=True event=test_work'
    }
    Assert ((Probe $peer "story-quests|^$bridgeQuest$") -match '=InProgress$') "Audit changed the $peer active quest."
    Assert ((Probe $peer "story-quests|^$cheeseQuest$") -match '=Completed$') "Audit changed the $peer completed quest."
}
Record 'PASS the operator check hides a completed magnifier for both guests and preserves current and unknown cues, events and quest states'

foreach ($peer in $slots) {
    Probe $peer "server-operator|marker-fixture|$bridge|work|$bridgeQuest|Completed" | Out-Null
    Assert ((Probe $peer "server-operator|marker-state|$bridge") -match 'eligible=False event=work') "$peer did not hide a marker using its authored quest completion."
    Probe $peer "server-operator|marker-fixture|$bridge|work|$bridgeQuest|InProgress" | Out-Null
    Assert ((Probe $peer "server-operator|marker-state|$bridge") -match 'eligible=True event=work') "$peer did not restore a marker after its quest became active."
}
Record 'PASS authored completion hides the bridge cue and reactivating the quest brings it back'

Probe Third go-to-menu | Out-Null
Wait-For 45 'second guest main menu after disconnect' { (Probe Third menu-status) -match 'listening=False.*gameState=MainMenu' }
Join-Guest Third
Probe Third "server-operator|marker-fixture|$cheese|work|$cheeseQuest|Completed" | Out-Null
Wait-For 10 'returning guest reapplies marker check' {
    (Probe Third "server-operator|marker-state|$cheese") -match 'eligible=False event=work tracked=False'
}
Record 'PASS rejoining reapplies the marker check to the returning guest'
Stop-Server
