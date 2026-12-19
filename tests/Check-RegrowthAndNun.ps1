. "$PSScriptRoot/GameplayProbe/AnimationEvidence.ps1"

foreach ($peer in 0,1) {
    Probe $peer close-windows | Out-Null
    $logFile = Join-Path $paths[$peer] 'BepInEx/LogOutput.log'
    Check ((Get-Content -LiteralPath $logFile -Raw) -notmatch 'CoopTutorialProgress\.Tick \(') "Peer $peer loads a saved world without the tutorial startup exception"
}

Probe 1 'teleport-wgo|scene:Prison' | Out-Null
Check (Wait-AnimationEvidence 20 { (Probe 1 where) -match 'scene=Prison' -and (Probe 0 where) -match 'scene=RuinedTemple' }) 'The two players start in separate scenes'

function Growth-State([int]$peer, [string]$id) {
    [regex]::Match((Probe $peer "native-regrowth|state|$id"), '(?m)^GROWTH (\S+) type=(\S+) scene=(\S+) next=(\S+) stages=(\d+)').Value
}

foreach ($fixture in @(
    @{ Empty = 'tree_empty'; Recipe = 'tree_fir_clr1_xs'; Later = 'tree_fir_clr1_s'; Offset = 3 },
    @{ Empty = 'tree_empty'; Recipe = 'tree_linden_clr1_xs'; Later = 'tree_linden_clr1_s'; Offset = 6 },
    @{ Empty = 'bush_empty'; Recipe = 'bush_ordinary_clr1_s'; Later = 'bush_ordinary_clr1_m'; Offset = 9 }
)) {
    Probe 0 'body-to|67.92|-19|1.2' | Out-Null
    $id = [regex]::Match((Probe 0 "native-regrowth|fixture|$($fixture.Empty)|$($fixture.Recipe)|$($fixture.Offset)"), '(?m)^GROWTH ([a-f0-9-]+) ').Groups[1].Value
    Check ($id -and (Wait-AnimationEvidence 12 { (Growth-State 1 $id) -match "next=$($fixture.Recipe)\b" })) "The remote guest receives the native $($fixture.Recipe) growth job"
    Probe 1 "native-regrowth|advance|$id" | Out-Null
    Check ((Growth-State 1 $id) -match "type=$($fixture.Empty)\b") 'Guest time cannot advance a host-run plant independently'
    Probe 0 "native-regrowth|advance|$id" | Out-Null
    if ($fixture.Recipe -eq 'tree_fir_clr1_xs') {
        Check ((Growth-State 0 $id) -match "type=$($fixture.Empty)\b") 'The native spawner defers growth while the host is nearby'
    }
    Probe 0 'body-to|6.5|20|6' | Out-Null
    Check (Wait-AnimationEvidence 15 {
        (Growth-State 0 $id) -match "type=$($fixture.Recipe)\S* .*next=$($fixture.Later)\b"
    }) "The host runs the native first $($fixture.Recipe) transition and queues its successor after leaving"
    Check (Wait-AnimationEvidence 12 { (Growth-State 0 $id) -eq (Growth-State 1 $id) }) 'Both worlds agree on the exact grown variant and next job'
    Check ((Probe 0 "native-regrowth|advance|$id") -match "type=$($fixture.Later)\S* ") 'The native successor grows through a second stage on the same world object'
    Check (Wait-AnimationEvidence 12 { (Growth-State 0 $id) -eq (Growth-State 1 $id) }) 'Both worlds agree after the second transition'
}
foreach ($peer in 0,1) {
    $logFile = Join-Path $paths[$peer] 'BepInEx/LogOutput.log'
    Check ((Get-Content -LiteralPath $logFile -Raw) -notmatch '\(Spawning\(\)\)|could not apply a finished craft') "Peer $peer logs no growth script errors"
}

$quest = '19_base_ceremony_quality'
Check ((Probe 0 "story-quests|^$quest$") -match '=InProgress') 'The checkpoint has the original church quality objective'
if ((Probe 0 'story-quests|^19_base_ceremony_church_first$') -match '=InProgress') {
    Probe 0 'teleport-wgo|tp_RT_church_exit' | Out-Null
    Check (Wait-AnimationEvidence 40 {
        $offer = Probe 1 scene-share
        if ($offer -match 'offer from .*\(Event_19_Base_Ceremony\)') { Probe 1 'scene-answer|decline' | Out-Null }
        Probe 0 story-advance | Out-Null
        (Probe 0 'story-quests|^19_base_ceremony_church_first$') -match '=Completed' -and
        (Probe 0 sleep-state) -match 'control=True.*flow=True.*teleport=True'
    }) 'The host enters the church and completes its native introduction'
}
Probe 1 'scene-answer|stop' | Out-Null
Probe 1 'teleport-wgo|scene:Prison' | Out-Null
Check (Wait-AnimationEvidence 15 { (Probe 1 where) -match 'scene=Prison' }) 'The guest starts the Nun check away from the church'
foreach ($peer in 0,1) { Probe $peer 'sermon-ready-fixture|prayer_base:1' | Out-Null }
Probe 0 'body-to|-100.50|-181.22|0.38' | Out-Null
Probe 0 'nun-walk-fixture|-102.56|0|-188.80' | Out-Null
Probe 1 'nun-walk-fixture|-103.04|0|-102.20' | Out-Null
Probe 1 'scene-test-offer|ask' | Out-Null
$before = Probe 0 'nun-walk-fixture'
Probe 0 'party-talk|npc_nun' | Out-Null
Check (Wait-AnimationEvidence 16 {
    $scene = Probe 1 scene-share
    if ($scene -match 'watching=.*:npc_nun:') { return $true }
    if ($scene -match 'offer from .*\(npc_nun\)') { Probe 1 'scene-answer|watch' | Out-Null }
    return $false
}) 'The guest joins the native Nun scene from another area'
Check (Wait-AnimationEvidence 35 {
    $answers = [regex]::Match((Probe 0 answers), '(?m)^ANSWERS (.+)').Groups[1].Value.Trim() -split ' ; '
    $index = [Array]::IndexOf($answers, '19_base_ceremony_ready_1')
    if ($index -ge 0) { return (Probe 0 "answer-click|$index") -match '(?m)^ANSWER-CLICK 19_base_ceremony_ready_1$' }
    Probe 0 story-advance | Out-Null
    Probe 1 story-advance | Out-Null
    return $false
}) 'The host chooses the native church readiness dialogue'
Check (Wait-AnimationEvidence 100 {
    foreach ($peer in 0,1) { Probe $peer story-advance | Out-Null }
    (Probe 0 "story-quests|^$quest$") -match '=Completed' -and
    (Probe 1 "story-quests|^$quest$") -match '=Completed' -and
    (Probe 0 'resource|sermon_ready') -match '=1\b' -and (Probe 1 'resource|sermon_ready') -match '=1\b' -and
    (Probe 0 sleep-state) -match 'flow=True.*teleport=True' -and
    (Probe 1 sleep-state) -match 'flow=True.*teleport=True'
}) 'Both journals complete the readiness quest and the native scene releases its controls'
foreach ($peer in 0,1) { Probe $peer 'keeper-tutorial-window|dismiss' | Out-Null }
Check (Wait-AnimationEvidence 12 {
    (Probe 0 sleep-state) -match 'control=True.*flow=True.*teleport=True' -and
    (Probe 1 sleep-state) -match 'control=True.*flow=True.*teleport=True'
}) 'Both players regain control after dismissing any first-sermon tutorial'
function Nun-Position([string]$state) {
    $position = [regex]::Match($state, 'position=\((-?\d+\.\d+), (-?\d+\.\d+), (-?\d+\.\d+)\)')
    if (!$position.Success) { throw 'The Nun has no readable position.' }
    $position.Groups[1..3] | ForEach-Object { [double]::Parse($_.Value, [cultureinfo]::InvariantCulture) }
}
$departure = Nun-Position $before
Check (Wait-AnimationEvidence 12 {
    $hostNun = Probe 0 'nun-walk-fixture'
    $guestNun = Probe 1 'nun-walk-fixture'
    $hostPosition = Nun-Position $hostNun
    $guestPosition = Nun-Position $guestNun
    $hostNun -match 'scene=RuinedTemple.*moving=False' -and $guestNun -match 'scene=RuinedTemple.*moving=False' -and
    [Math]::Abs($hostPosition[2] - $departure[2]) -gt 1 -and
    [Math]::Abs($hostPosition[0] - $guestPosition[0]) -lt 0.15 -and
    [Math]::Abs($hostPosition[2] - $guestPosition[2]) -lt 0.15
}) "Both copies agree on the Nun's final position within movement sync tolerance"
foreach ($peer in 0,1) {
    $logFile = Join-Path $paths[$peer] 'BepInEx/LogOutput.log'
    Check ((Get-Content -LiteralPath $logFile -Raw) -notmatch 'Cannot calculate recast graph path for \[npc_nun\]|\[npc_nun\] cannot reach destination') "Peer $peer logs no failed Nun route"
}
