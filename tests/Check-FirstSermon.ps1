function Wait-Sermon([int]$seconds, [scriptblock]$condition) {
    $until = (Get-Date).AddSeconds($seconds)
    do {
        if (& $condition) { return $true }
        Start-Sleep -Milliseconds 350
    } while ((Get-Date) -lt $until)
    return $false
}

function SermonQuestOnBoth([string]$quest, [string]$state) {
    foreach ($peer in 0,1) {
        if ((Probe $peer "story-quests|^$quest$") -notmatch "=$state\s*$") { return $false }
    }
    return $true
}

$declined = [System.Collections.Generic.HashSet[string]]::new()
function Decline-SermonOffer {
    $offer = [regex]::Match((Probe 1 scene-share), 'offer from .*?\(([^)]+)\)')
    if ($offer.Success -and (Probe 1 'scene-answer|decline') -match 'answered decline') {
        $declined.Add($offer.Groups[1].Value) | Out-Null
    }
}

Check (SermonQuestOnBoth '19_base_ceremony_sermon' InProgress) 'Both journals have the first sermon objective'
Check ((Probe 0 'count|prayer_base:1') -match 'player=1 containers=') 'The host has the single earned prayer'
Probe 1 'body-to|67.92|-19.0|1.2' | Out-Null
Probe 0 'body-to|-100|-180.9|0.38' | Out-Null
Start-Sleep -Milliseconds 750
Check ((Probe 0 'prison-interact|church_tribune') -match 'has=True handled=True') 'The host opens the native sermon panel'
Check (Wait-Sermon 15 { (Probe 0 'sermon-window|start|prayer_base:1') -match 'started=True' }) 'The host selects the earned prayer and starts the sermon'
Check (Wait-Sermon 90 {
    Decline-SermonOffer
    if ((Probe 0 'sermon-window|report') -match 'report closed') { return $true }
    Probe 0 story-advance | Out-Null
    return $false
}) 'The host completes the native sermon and closes its report'
Check (Wait-Sermon 100 {
    Decline-SermonOffer
    if ((SermonQuestOnBoth '19_base_ceremony_sermon' Completed) -and
        (SermonQuestOnBoth '42_crossroad_nun_writing' InProgress) -and
        (Probe 0 sleep-state) -match 'control=True.*flow=True.*teleport=True' -and
        (Probe 1 sleep-state) -match 'control=True.*flow=True.*teleport=True') { return $true }
    Probe 0 story-advance | Out-Null
    return $false
}) 'Both journals complete the sermon and unlock the writing quest'
Check ($declined.Contains('System_Pray') -and $declined.Contains('Event_19_Base_Ceremony')) 'The guest declines both of the sermon offers'
Check ((Probe 1 where) -match 'WHERE 6[78]\.\d+ -19\.\d+') 'The guest stays away from the church'

$logs = @(foreach ($peer in 0,1) { Join-Path $paths[$peer] 'GK2Coop-Artifacts/Player-test.log' })
foreach ($item in 'town_gratitude','story:1','hero_clothes_9008') {
    Check (@(Select-String -LiteralPath $logs -Pattern "^DropItem: $item 1\s*$").Count -eq 1) "The sermon issues $item exactly once"
}
Check (!(Select-String -LiteralPath $logs -SimpleMatch -Quiet -Pattern "Quest with id 42_crossroad_nun_writing can't be started because quest status is already")) 'Mirroring a parent does not restart its active follow-up'
