function Wait-Achievement([int]$Seconds, [scriptblock]$Condition) {
    $timeout = [datetime]::UtcNow.AddSeconds($Seconds)
    do {
        if (& $Condition) { return $true }
        Start-Sleep -Milliseconds 300
    } while ([datetime]::UtcNow -lt $timeout)
    return $false
}

function Both-Achievement([string]$Pattern) {
    (Probe 0 'crew-options|achievements') -match $Pattern -and (Probe 1 'crew-options|achievements') -match $Pattern
}

function Open-Crew([int]$Peer) {
    Probe $Peer 'world-ui|click' | Out-Null
    return (Wait-Achievement 12 {
        if ((Probe $Peer 'world-ui|inspect') -match '\[Crew\]') { return $true }
        Probe $Peer 'world-ui|choose|Crew' | Out-Null
        return $false
    })
}

function Set-AchievementRule([string]$Rule, [int]$Value) {
    Check ((Probe 0 "world-option|$Rule|$Value") -match 'set=True') "Host sets $Rule to $Value"
    Check (Wait-Achievement 12 { (Probe 1 "world-option|$Rule") -match "(?m)=$Value$" }) "Guest receives $Rule=$Value"
}

function Happiness {
    [double][regex]::Match((Probe 0 'resource|happiness'), '=(\d+(?:\.\d+)?)').Groups[1].Value
}

foreach ($rule in 'CrewAchievements','CrewAchievementRewards') {
    Check (((Probe 0 "world-option|$rule") -match '(?m)=0$') -and
        ((Probe 1 "world-option|$rule") -match '(?m)=0$')) "$rule starts off on both players"
    Check ((Probe 1 "world-option|$rule|1") -match 'set=False') "Guest cannot set $rule"
}

Set-AchievementRule HelpWithWork 1
Set-AchievementRule CrewAchievements 1
Probe 0 'setres|happiness|0' | Out-Null
$before = Happiness

Probe 0 'teleport-wgo|tp_RT_home_enter' | Out-Null
Start-Sleep -Seconds 2
$horse = [regex]::Match((Probe 0 'repair-fixture|sawhorse'), 'REPAIR ([a-f0-9-]+)').Groups[1].Value
Check ($horse -and (Wait-Achievement 14 { (Probe 1 "work-progress|state|$horse") -match 'type=sawhorse' })) 'The two players see the same ordinary workshop'
foreach ($peer in 0,1) {
    Probe $peer "reliability-near|$horse" | Out-Null
    Probe $peer "work-progress|equip|$horse" | Out-Null
    Probe $peer "work-progress|recipe|$horse|flitch|learn" | Out-Null
    Probe $peer "work-progress|qualify|$horse|flitch" | Out-Null
    Probe $peer 'rest-energy|1' | Out-Null
}
Probe 1 'profile-upload-now' | Out-Null
Probe 0 "work-progress|stock|$horse|wood|1" | Out-Null
Check ((Probe 0 "work-progress|start|$horse|flitch|use-stock") -match 'start=True') 'The host starts one native batch'
Check (Wait-Achievement 12 { (Probe 1 "work-progress|state|$horse") -match 'recipe=flitch ticks=0/5' }) 'The guest sees the batch'
Probe 0 "crew-options|extend-work|$horse" | Out-Null
Check (Wait-Achievement 12 { (Probe 1 "work-progress|state|$horse") -match 'ticks=0/30' }) 'The fixture has room for work from both players'
Probe 0 "crew-options|work|$horse" | Out-Null
Check (Wait-Achievement 12 { Both-Achievement 'Earned=0 Crew=0 Rewarded=0 Hands=1' }) 'One player advances the shared progress without earning Many Hands'
foreach ($peer in 0,1) {
    Check ((Open-Crew $peer) -and (Probe $peer 'world-ui|inspect') -match 'Many Hands · 1/2') "Player $peer sees the incomplete batch in the Crew menu"
    Probe $peer 'world-ui|close' | Out-Null
}
Probe 1 "crew-options|work|$horse" | Out-Null
Check (Wait-Achievement 12 { Both-Achievement 'Earned=0 Crew=0 Rewarded=0 Hands=2' }) 'Two contributors show on both screens before completion'
for ($i=0; $i -lt 14; $i++) {
    if ((Probe 0 "work-progress|state|$horse") -match 'ticks=27/30') { break }
    Probe 0 "crew-options|work|$horse" | Out-Null
}
Probe 1 "crew-options|work|$horse" | Out-Null
Check (Wait-Achievement 14 { Both-Achievement 'Earned=1 Crew=1 Rewarded=0' }) 'Finishing that one batch gives both contributors Many Hands'
Check ((Happiness) -eq $before) 'Achievement tracking works with gameplay rewards turned off'
Set-AchievementRule CrewAchievementRewards 1
Check ((Happiness) -eq $before) 'Turning rewards on applies to future crew unlocks'

Set-AchievementRule CrewOrders 1
Probe 0 'crew-options|request|order' | Out-Null
$board = Probe 0 'crew-options|board'
$day = [int][regex]::Match($board, 'Order=(\d+)').Groups[1].Value
Check ($day -gt 0 -and $board -match 'Keepers=2') 'A two-player crew order is open'
$goods = if ($day % 2) { 'flour','beet','fillet_fish_sea' } else { 'bread','carrot','fillet_fish_river' }
Probe 0 "give|$($goods[0])|4" | Out-Null
Probe 0 "crew-options|contribute|order:$day|$($goods[0])|4" | Out-Null
Check (Wait-Achievement 12 { Both-Achievement 'Earned=1 Crew=1 Rewarded=0.*Contributors=1' }) 'One accepted contributor is tracked'
Probe 1 "give|$($goods[1])|4" | Out-Null
Probe 1 "crew-options|contribute|order:$day|$($goods[1])|4" | Out-Null
Check (Wait-Achievement 14 { Both-Achievement 'Earned=1 Crew=1 Rewarded=0.*Contributors=2' }) 'Both contributions show before the order is filled'
Probe 0 "give|$($goods[2])|2" | Out-Null
Probe 0 "crew-options|contribute|order:$day|$($goods[2])|2" | Out-Null
Check (Wait-Achievement 14 { Both-Achievement 'Earned=3 Crew=3 Rewarded=2' }) 'Everybody Pitched In is earned by the two contributing keepers'
Check ((Happiness) -eq $before + 3) 'The town receives the ordinary +2 and one +1 achievement reward'

Set-AchievementRule CrewMeals 1
foreach ($peer in 0,1) {
    Probe $peer 'teleport-wgo|tp_RT_home_exit' | Out-Null
    Check (Wait-Achievement 18 { (Probe $peer 'crew-options|home') -match 'eligible=True' }) "Player $peer reaches the table"
    Probe $peer 'rest-energy|0.25' | Out-Null
}
$day = [int][regex]::Match((Probe 0 'crew-options|board'), 'Day=(\d+)').Groups[1].Value
Probe 1 'give|bread|2' | Out-Null
Probe 1 "crew-options|contribute|meal:$day|bread|2" | Out-Null
Check (Wait-Achievement 14 { (Probe 0 'crew-options|board') -match 'Supplied=2 Served=0 Seats=2' }) 'Two native servings are available'
Probe 0 'crew-options|request|meal' | Out-Null
Check (Wait-Achievement 14 { Both-Achievement 'Earned=3 Crew=3 Rewarded=2.*Servings=1 Seats=2' }) 'One serving advances the shared table without unlocking it'
Probe 1 'crew-options|request|meal' | Out-Null
Check (Wait-Achievement 14 { Both-Achievement 'Earned=7 Crew=7 Rewarded=6.*Servings=2 Seats=2' }) 'Both keepers earn the meal achievement on the second serving'
Check ((Happiness) -eq $before + 4) 'The meal grants a single +1 achievement reward'
foreach ($peer in 0,1) { Probe $peer 'crew-options|request|meal' | Out-Null }
Check ((Happiness) -eq $before + 4) 'Retrying a serving does not duplicate the reward'

foreach ($peer in 0,1) {
    Check (Open-Crew $peer) "Player $peer opens the Crew menu"
    $menu = Probe $peer 'world-ui|inspect'
    Check ($menu -match 'Many Hands.*Earned.*Everybody Pitched In.*Earned.*The Crew.s Table.*Earned') "Player $peer sees each personal unlock"
}
Probe 0 "screenshot|$(Join-Path $evidence 'crew-achievements.png')" | Out-Null

Set-AchievementRule CrewAchievements 0
Set-AchievementRule CrewAchievements 1
Check (Wait-Achievement 14 { Both-Achievement 'Earned=7 Crew=7 Rewarded=6' }) 'Switching achievement tracking off and on keeps earned credit'
if (Get-Command Restart-AchievementGuest -ErrorAction SilentlyContinue) {
    Restart-AchievementGuest
    Check (Wait-Achievement 20 { Both-Achievement 'Earned=7 Crew=7 Rewarded=6' }) 'A guest rejoins with all three personal unlocks and the same crew rewards'
    Check ((Happiness) -eq $before + 4) 'Rejoining does not reissue any rewards'
}
