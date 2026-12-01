if ($PlayerCount -ne 2 -or $Headless) { throw 'Shared animation checks require two rendered private game copies.' }

function Wait-Animation([scriptblock]$condition) {
    $deadline = [DateTime]::UtcNow.AddSeconds(20)
    do {
        if (& $condition) { return $true }
        Start-Sleep -Milliseconds 250
    } while ([DateTime]::UtcNow -lt $deadline)
    return $false
}

function Sample-Action([int]$actor, [string]$name, [string]$start, [string]$end, [scriptblock]$visible) {
    $viewer = 1 - $actor
    $role = if ($actor -eq 0) { 'Host to guest' } else { 'Guest to host' }
    $actorId = [regex]::Match((Probe $actor party-state), '\bid=(\d+)').Groups[1].Value
    $local = Join-Path $evidence "$actor-$name-local.csv"
    $remote = Join-Path $evidence "$actor-$name-remote.csv"
    Probe $viewer "sample-animations|$remote|7" | Out-Null
    Probe $actor "sample-animations|$local|7" | Out-Null
    Probe $actor $start | Out-Host
    if ($end) {
        Start-Sleep -Seconds 2
        Probe $actor $end | Out-Host
    }
    Check (Wait-Animation { (Test-Path $local) -and (Test-Path $remote) }) "$role captures both $name views"
    $localRows = @(Import-Csv $local | Where-Object owner -eq $actorId)
    $remoteRows = @(Import-Csv $remote | Where-Object owner -eq $actorId)
    $actorVisible = if ($name -eq 'sprint') { { $_.view -eq 'Walk' } } else { $visible }
    Check (@($localRows | Where-Object $actorVisible).Count -gt 0) "$role $name played on the actor"
    Check (@($remoteRows | Where-Object $visible).Count -gt 0) "$role $name played on the viewer"
    if ($name -eq 'ladder') {
        $steps = @($remoteRows | Where-Object $visible | Select-Object -ExpandProperty phase -Unique)
        Check ($steps.Count -gt 1) "$role climb clip advances with the actor"
    }
    if ($name -eq 'sermon') {
        Check (Wait-Animation { (Probe $viewer "animation-fixture|remote-sermon|$actorId") -match 'active=False' }) "$role sermon clears from the remote view"
    } else {
        $last = $remoteRows | Select-Object -Last 1
        Check ($last -and @($last | Where-Object $visible).Count -eq 0) "$role $name clears from the remote view"
    }
}

foreach ($peer in 0,1) { Probe $peer close-windows | Out-Null }
foreach ($peer in 0,1) {
    $playerLog = Join-Path $paths[$peer] 'BepInEx\LogOutput.log'
    Probe $peer scene-fall-test | Out-Null
    Check (Wait-Animation { (Get-Content -LiteralPath $playerLog -Tail 150) -match 'recovered the local player to ground' }) "Peer $peer recovers from a native physics fall"
}
Check ((Probe 1 'animation-fixture|replay-window') -match 'locked=True released=True modal=False') 'A completed replay releases its modal and guest movement'
Check ((Probe 1 'animation-fixture|replay-window|tech') -match 'locked=True released=True modal=False') 'The replay closes the native tech tree and returns guest controls'
Probe 0 'party-talent-value|talent_green|10' | Out-Null
foreach ($actor in 0,1) {
    Sample-Action $actor 'armored' 'animation-fixture|armor|true|true' 'animation-fixture|armor|false' {
        $_.armor -eq 'True' -and $_.armorLayer -in '7','8','9','10'
    }
    Sample-Action $actor 'armor-no-helmet' 'animation-fixture|armor|true|false' 'animation-fixture|armor|false' {
        $_.armor -eq 'True' -and $_.armorLayer -eq '18'
    }
    $bed = [regex]::Match((Probe 0 'repair-fixture|garden_empty'),'REPAIR ([0-9a-f-]+)').Groups[1].Value
    foreach ($peer in 0,1) { Probe $peer "reliability-near|$bed" | Out-Null }
    Start-Sleep -Seconds 1
    Sample-Action $actor 'planting' "garden|use|$bed|beet_seed|supply" '' { $_.clip -match 'planting' }
    Sample-Action $actor 'rest' 'animation-fixture|rest|start' 'animation-fixture|rest|stop' { $_.view -eq 'Wait' }
    Sample-Action $actor 'sermon' "animation-fixture|sermon|$($actor -eq 0)" '' { $_.sermon -eq 'True' }
}

$spot = [regex]::Match((Probe 0 'reliability-objects|fishing_place_forest'),
    'OBJ ([0-9a-f-]+) fishing_place_forest ').Groups[1].Value
Check ([bool]$spot) 'The forest fishing spot is present'
foreach ($peer in 0,1) { Probe $peer "world-fish|position|$spot" | Out-Null }
Start-Sleep -Seconds 2
foreach ($actor in 0,1) {
    Sample-Action $actor 'fishing' "animation-fixture|fishing-start|$spot" 'animation-fixture|fishing-end' { $_.clip -match 'fishing' }
    $actorId = [regex]::Match((Probe $actor party-state), '\bid=(\d+)').Groups[1].Value
    $remote = Import-Csv (Join-Path $evidence "$actor-fishing-remote.csv") | Where-Object owner -eq $actorId
    Check (@($remote | Where-Object line -eq True).Count -gt 0) "Player $actor displays the remote fishing line"
    Check (($remote | Select-Object -Last 1).line -eq 'False') "Player $actor clears the remote fishing line"
}
foreach ($actor in 0,1) {
    Sample-Action $actor 'sword' 'animation-fixture|sword' 'animation-fixture|sword-end' { $_.combat -match 'attack|sword' }
    Sample-Action $actor 'ladder' 'animation-fixture|ladder|start' 'animation-fixture|ladder|stop' { $_.clip -match 'climb' }
}
