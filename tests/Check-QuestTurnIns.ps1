param([int]$DelayMs, [switch]$NativeNun)

$audit = Import-Csv (Join-Path $root 'docs/verification/quest-turn-in-audit.tsv') -Delimiter "`t" |
    Where-Object { $_.'Dialogue item price' }
$expectedCount = @($audit | Where-Object Status -eq 'Candidate').Count
Check ($expectedCount -eq 30) 'The audit lists exactly 30 eligible quests'

function Wait-TurnIn([scriptblock]$Condition) {
    $end = [datetime]::UtcNow.AddSeconds(12)
    do {
        if (& $Condition) { return $true }
        Start-Sleep -Milliseconds 200
    } while ([datetime]::UtcNow -lt $end)
    return $false
}

function Quest-State([string]$Quest, [string]$State) {
    foreach ($peer in 0,1) {
        if ((Probe $peer "story-quests|^$Quest$") -notmatch "(?m)=$State$") { return $false }
    }
    return $true
}

function Set-Rate([int]$Rate) {
    Check ((Probe 0 "world-option|QuestTurnInIncrease|$Rate") -match 'set=True') "The host sets $Rate percent per extra player"
    Check (Wait-TurnIn { (Probe 1 'world-option|QuestTurnInIncrease') -match "(?m)=$Rate$" }) "The guest receives the $Rate percent setting"
}

function Check-Quotes([int]$Rate) {
    foreach ($peer in 0,1) {
        $live = @{}
        foreach ($line in ((Probe $peer 'quest-turn-in|quotes') -split "`n")) {
            if ($line -match '^QUOTE (\S+) (.*)') { $live[$Matches[1]] = $Matches[2].Trim() }
        }
        $differences = foreach ($row in $audit) {
            $id = $row.'Quest ID'
            $expected = foreach ($entry in ($row.'Dialogue item price' -split ', ')) {
                $good, $base = $entry -split ' ×', 2
                $count = if ($row.Status -eq 'Candidate') { [math]::Ceiling([int]$base * (100 + $Rate) / 100) } else { [int]$base }
                "$good=$count"
            }
            if ($live[$id] -ne ($expected -join ',')) { "$id expected $($expected -join ',') got $($live[$id])" }
        }
        Check (!$differences) "Player $peer has the correct $Rate percent quotes for all 30 eligible and 39 unchanged hand-ins. $differences"
    }
}

function Price([int]$Peer, [string]$Expected, [bool]$Available) {
    $details = Probe $Peer 'answer-details'
    $details -match "accepts=$Available.*cost=$([regex]::Escape($Expected))(?: |$)"
}

function Open-TurnIn([string]$Quest) {
    Probe 0 "quest-start|$Quest" | Out-Null
    Check (Wait-TurnIn { Quest-State $Quest 'InProgress' }) "Both players have $Quest active"
    foreach ($peer in 0,1) {
        Probe $peer 'quest-turn-in|close' | Out-Null
        Probe $peer "quest-turn-in|open|$Quest" | Out-Null
    }
}

function Item-Count([int]$Peer, [string]$Item) {
    $line = Probe $Peer "count|$Item"
    if ($line -notmatch 'player=(\d+)') { throw "Missing inventory count: $line" }
    return [int]$Matches[1]
}

function Stock([int]$Peer, [string]$Item, [int]$Count) {
    $extra = $Count - (Item-Count $Peer $Item)
    if ($extra -lt 0) { throw "The fixture unexpectedly has $Item stock above $Count." }
    if ($extra -gt 0) { Probe $Peer "give|$Item|$extra" | Out-Null }
    Check ((Item-Count $Peer $Item) -eq $Count) "Player $Peer starts with $Count $Item"
}

function Race([string]$Quest, [string]$Phrase, [System.Collections.IDictionary]$Prices, [int]$HostDelay = 0) {
    $click = "answer-click|0"
    $at = [datetime]::UtcNow.AddSeconds(3)
    Probe 1 "at|$($at.Ticks)|$click" | Out-Null
    Probe 0 "at|$($at.AddMilliseconds($HostDelay).Ticks)|$click" | Out-Null
    Start-Sleep -Milliseconds (3300 + $HostDelay)
    foreach ($peer in 0,1) {
        $resultPath = Join-Path $paths[$peer] 'BepInEx/GK2Coop.Probe.command.result'
        $reply = Get-Content -LiteralPath $resultPath -Raw
        Add-Content (Join-Path $evidence 'race.txt') "Player $peer $reply"
        Check ($reply -match "(?m)^ANSWER-CLICK $Phrase$") "Player $peer pressed the enabled $Phrase button in the race"
    }
    Check (Wait-TurnIn { Quest-State $Quest 'Completed' }) "$Quest completes in both journals"
    $payers = foreach ($peer in 0,1) {
        $remaining = @($Prices.Keys | ForEach-Object { Item-Count $peer $_ })
        $amounts = @($Prices.Values)
        if (!($remaining | Where-Object { $_ -ne 0 })) { $peer }
        elseif (($remaining -join ',') -ne ($amounts -join ',')) { throw "Player $peer was charged part of the price or received extra stock." }
    }
    Check (@($payers).Count -eq 1) "Player $payers paid the full price once. The other player's inventory is unchanged."
    if ($HostDelay) {
        Check ($payers -eq 1) 'The guest gets the authorization before the host presses'
        $log = Get-Content -LiteralPath (Join-Path $paths[0] 'BepInEx/LogOutput.log') -Raw
        Check ($log -match 'Another player is handing in this quest\.') 'The host rejected a second payment while the guest was still handing in'
    }
}

if ($NativeNun) {
    foreach ($peer in 0,1) {
        Probe $peer 'close-windows' | Out-Null
        Probe $peer 'world-ui|click' | Out-Null
    }
    Probe 0 'world-ui|choose|World' | Out-Null
    Check ((Probe 0 'world-ui|choose|World settings') -match 'chose World settings') 'The host opens the editable world settings'
    Check ((Probe 1 'world-ui|choose|World rules') -match 'chose World rules') 'The guest opens read-only world rules'
    foreach ($peer in 0,1) {
        Check (Wait-TurnIn {
            if ((Probe $peer 'world-ui|inspect') -match 'Quest turn-in increase per extra player') { return $true }
            Probe $peer 'world-ui|choose|Party' | Out-Null
            return $false
        }) "Player $peer opens the Party settings"
    }
    Check ((Probe 0 'world-ui|inspect') -match 'Quest turn-in increase per extra player.*<->.*<Off>.*<\+>') 'The host Party menu shows Off and step controls'
    Check ((Probe 1 'world-ui|inspect') -match 'Quest turn-in increase per extra player.*\| Off \|') 'The guest Party menu shows Off as a read-only value'
    foreach ($step in 1,2) {
        Check (Wait-TurnIn {
            if ((Probe 0 'world-option|QuestTurnInIncrease') -match "(?m)=$($step * 25)$") { return $true }
            Probe 0 'world-ui|choose|+' | Out-Null
            return $false
        }) "The host advances the rate using the settings button ($step)"
    }
    Check (Wait-TurnIn { (Probe 1 'world-option|QuestTurnInIncrease') -match '(?m)=50$' }) 'The two UI changes reach the guest as 50 percent'
    foreach ($peer in 0,1) { Probe $peer 'world-ui|close' | Out-Null }

    $writing = '42_crossroad_nun_writing'
    $phrase = '42_crossroad_nun_supplies_1'
    if (!(Quest-State $writing 'InProgress')) { Probe 0 "quest-start|$writing" | Out-Null }
    Check (Wait-TurnIn { Quest-State $writing 'InProgress' }) 'The writing objective is available in both copies'
    $supplies = @{ clean_paper = 8; ink = 3 }
    foreach ($peer in 0,1) {
        foreach ($good in $supplies.GetEnumerator()) {
            $extra = $good.Value - (Item-Count $peer $good.Key)
            if ($extra -gt 0) { Probe $peer "give|$($good.Key)|$extra" | Out-Null }
        }
        Probe $peer 'teleport-wgo|npc_nun' | Out-Null
    }
    Check (Wait-TurnIn { (Probe 1 where) -match 'scene=RuinedTemple' }) 'The guest reaches the actual Nun'
    $before = foreach ($peer in 0,1) { @(Item-Count $peer 'clean_paper'; Item-Count $peer 'ink') }
    Probe 1 'party-talk|npc_nun' | Out-Null
    Check (Wait-TurnIn {
        $scene = Probe 0 'scene-share'
        if ($scene -match 'watching=.*:npc_nun:') { return $true }
        if ($scene -match 'offer from .*\(npc_nun\)') { Probe 0 'scene-answer|watch' | Out-Null }
        return $false
    }) "The host watches the guest's native Nun conversation"
    Check (Wait-TurnIn {
        if ((Probe 1 'answer-details') -match "ANSWER $phrase accepts=True.*cost=clean_paper=8,ink=3") { return $true }
        Probe 1 'story-advance' | Out-Null
        return $false
    }) 'The real conversation shows 8 paper and 3 ink'
    $answers = [regex]::Match((Probe 1 'answers'), '(?m)^ANSWERS (.+)').Groups[1].Value.Trim() -split ' ; '
    $index = [array]::IndexOf($answers, $phrase)
    Check ($index -ge 0 -and (Probe 1 "answer-click|$index") -match "ANSWER-CLICK $phrase") 'The guest chooses the real hand-in answer'
    Check (Wait-TurnIn { Quest-State $writing 'Completed' }) 'The native conversation completes the writing objective on both copies'
    $after = foreach ($peer in 0,1) { @(Item-Count $peer 'clean_paper'; Item-Count $peer 'ink') }
    Check ($after[0] -eq $before[0] -and $after[1] -eq $before[1] -and
        $after[2] -eq ($before[2]-8) -and $after[3] -eq ($before[3]-3)) 'The guest pays once and the watcher keeps all of their supplies'
    return
}

Check ((Probe 0 'world-option|QuestTurnInIncrease') -match '(?m)=0$' -and
    (Probe 1 'world-option|QuestTurnInIncrease') -match '(?m)=0$') 'A new two-player world defaults to Off'
Check ((Probe 1 'world-option|QuestTurnInIncrease|100') -match 'set=False') 'A guest cannot change the host setting'
Check ((Probe 0 'world-option|QuestTurnInIncrease|30') -match 'set=False') 'Unsupported percentages are rejected'
Check-Quotes 0
$pottery = '9_village_brothers_pottery'
foreach ($peer in 0,1) { Stock $peer 'ceramic_1' 6 }
Open-TurnIn $pottery
Check ((Price 0 'ceramic_1=6' $true) -and (Price 1 'ceramic_1=6' $true)) 'Both active buttons show the native cost with scaling Off'
Race $pottery '9_village_brothers_pottery_1' ([ordered]@{ ceramic_1 = 6 })

foreach ($rate in 25,75,100,50) {
    Set-Rate $rate
    Check-Quotes $rate
}

$writing = '42_crossroad_nun_writing'
Stock 0 'clean_paper' 8
Stock 0 'ink' 3
Stock 1 'clean_paper' 7
Stock 1 'ink' 3
Open-TurnIn $writing
Check ((Price 0 'clean_paper=8,ink=3' $true) -and (Price 1 'clean_paper=8,ink=3' $false)) 'The scaled multi-item price is visible and insufficient stock disables the answer'
Check ((Probe 1 'answer-click|0') -match 'ANSWER-CLICK unavailable') 'The short-stock guest cannot turn in'
Check ((Item-Count 1 'clean_paper') -eq 7 -and (Item-Count 1 'ink') -eq 3 -and
    (Quest-State $writing 'InProgress')) 'An unaffordable attempt consumes nothing and leaves the quest active'
Stock 1 'clean_paper' 8
Check (Wait-TurnIn { Price 1 'clean_paper=8,ink=3' $true }) 'The open guest answer becomes available at exact stock'
$delay = if ($DelayMs) { [math]::Round($DelayMs * 1.8) } else { 0 }
Race $writing '42_crossroad_nun_supplies_1' ([ordered]@{ clean_paper = 8; ink = 3 }) $delay

$beer = '102_town_captain_beer'
foreach ($peer in 0,1) { Stock $peer 'beer' 4 }
Open-TurnIn $beer
Check ((Price 0 'beer=3' $true) -and (Price 1 'beer=3' $true)) 'Both players see the current 50 percent quote'
Set-Rate 100
Probe 1 'answer-click|0' | Out-Null
Probe 0 'answer-click|0' | Out-Null
Start-Sleep -Seconds 1
Check ((Item-Count 0 'beer') -eq 4 -and (Item-Count 1 'beer') -eq 4 -and
    (Quest-State $beer 'InProgress')) 'A setting change prevents both stale prices from charging'
foreach ($peer in 0,1) {
    Probe $peer 'quest-turn-in|close' | Out-Null
    Probe $peer "quest-turn-in|open|$beer" | Out-Null
    Check (Wait-TurnIn { Price $peer 'beer=4' $true }) "Player $peer gets the new 100 percent price after reopening"
}
Race $beer '102_town_captain_beer_1' ([ordered]@{ beer = 4 })
Probe 0 'world-option-reload' | Out-Null
Check ((Probe 0 'world-option|QuestTurnInIncrease') -match '(?m)=100$') 'The host reloads the saved setting from the world'
