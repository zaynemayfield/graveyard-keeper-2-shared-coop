for($i=0;$i -lt $PlayerCount;$i++){Probe $i close-windows | Out-Null}
Probe 0 'pause-coop|click|entry' | Out-Null
Start-Sleep -Seconds 1
Probe 0 'pause-coop|choose|Help & Recovery' | Out-Null
Start-Sleep -Milliseconds 400
Check ((Probe 0 pause-coop) -match 'Host recovery' ) 'The host has a recovery entry in the native Co-op menu'
Probe 0 'pause-coop|choose|Host recovery' | Out-Null
Start-Sleep -Seconds 2
$status=Probe 0 pause-coop
Check ($status -match 'No shared scene' -and $status -match 'Reliability1: Connected') 'The recovery panel shows the live roster and current scene state'
Probe 0 ('shot|'+(Join-Path $evidence 'host-recovery.png')) | Out-Null
Probe 0 'pause-coop|choose|Export diagnostics' | Out-Null
Start-Sleep -Seconds 1
Add-Type -AssemblyName System.IO.Compression.FileSystem
function ReportPath([int]$peer){
    $state=Probe $peer recovery-state
    [regex]::Match($state,'RECOVERY report=([^\r\n]+)').Groups[1].Value
}
function ReadReportEntry($zip,[string]$name){
    $reader=[IO.StreamReader]::new($zip.GetEntry($name).Open())
    try{$reader.ReadToEnd()}finally{$reader.Dispose()}
}
function CheckReport([int]$peer){
    $report=ReportPath $peer
    Check ($report.StartsWith($paths[$peer]+'\',[StringComparison]::OrdinalIgnoreCase) -and (Test-Path -LiteralPath $report)) "Peer $peer exports inside its own private game folder"
    $zip=[IO.Compression.ZipFile]::OpenRead($report)
    try{
        Check ($zip.Entries.Count -eq 3 -and @($zip.Entries | Where-Object {$_.Name -match 'session.txt|BepInEx-recent.log|Unity-recent.log'}).Count -eq 3) "Peer $peer archive contains only the snapshot and recent logs"
        $content=ReadReportEntry $zip 'session.txt'
        Check ($content -match 'Mod: \d+\.\d+\.\d+' -and $content -match 'Protocol: \d+' -and $content -match 'transfers:') "Peer $peer report records version, protocol and diagnostic state"
        Check (@($zip.Entries | Where-Object {$_.Length -gt 512KB}).Count -eq 0) "Peer $peer export keeps log tails bounded"
    }finally{$zip.Dispose()}
    Copy-Item -LiteralPath $report -Destination (Join-Path $evidence "diagnostics-peer$peer.zip")
}
CheckReport 0
Probe 1 'pause-coop|click|entry' | Out-Null
Start-Sleep -Seconds 1
Probe 1 'pause-coop|choose|Help & Recovery' | Out-Null
Start-Sleep -Milliseconds 400
$guest=Probe 1 pause-coop
Check ($guest -match 'Export diagnostics' -and $guest -notmatch 'Host recovery') 'Guests can export diagnostics and do not receive host recovery controls'
Probe 1 'pause-coop|choose|Export diagnostics' | Out-Null
Start-Sleep -Seconds 1
CheckReport 1
Probe 1 'pause-coop|choose|Back' | Out-Null
Start-Sleep -Milliseconds 400
Probe 1 'pause-coop|choose|Close' | Out-Null

function CollectF9 {
    $prior=ReportPath 0
    Probe 0 diagnostics-f9 | Out-Null
    $deadline=(Get-Date).AddSeconds(20)
    do{$report=ReportPath 0}while($report -eq $prior -and (Get-Date) -lt $deadline)
    Check ($report -ne $prior -and (Test-Path -LiteralPath $report)) 'Host F9 writes a new diagnostics ZIP'
    $report
}
$marker=[guid]::NewGuid().ToString('N')
for($i=1;$i -lt $PlayerCount;$i++){Probe $i "diagnostics-marker|$marker-$i" | Out-Null}
Probe 1 'diagnostics-input|false' | Out-Null
try {
    Probe 1 diagnostics-f9 | Out-Null
    $report=CollectF9 | Select-Object -Last 1
    $zip=[IO.Compression.ZipFile]::OpenRead($report)
    try {
        $hostSession=ReadReportEntry $zip 'session.txt'
        Check ($hostSession -match 'detailed logging=True' -and $hostSession -match 'Host F9 collection') 'Host F9 captures detailed logging by default'
        $timeline=ReadReportEntry $zip 'timeline.txt'
        Check ($timeline -match '(?s)\[Guest \d+ \(Reliability1\)\] control taken \[BySelf\].*\[Guest \d+ \(Reliability1\)\] Guest pressed F9[^\r\n]*Input locks: [^\r\n]*BySelf.*\[Host\] Host pressed F9') 'The merged timeline orders the guest lock, guest F9 marker and host F9'
        $guests=@($zip.Entries | Where-Object FullName -like 'guests/*/session.txt')
        Check ($guests.Count -eq $PlayerCount-1) 'F9 gathers a snapshot from every guest'
        foreach($guest in $guests){
            $snapshot=ReadReportEntry $zip $guest.FullName
            $peer=[regex]::Match($snapshot,'(?m)^Player: Reliability(\d+)').Groups[1].Value
            $folder=$guest.FullName.Substring(0,$guest.FullName.LastIndexOf('/')+1)
            Check ($peer -ne '' -and $snapshot -match 'Snapshot UTC:' -and $snapshot -match 'detailed logging=True') 'Guest snapshot is identified, timestamped and detailed by default'
            Check ((ReadReportEntry $zip ($folder+'BepInEx-recent.log')) -match "BepInEx marker $marker-$peer" -and
                (ReadReportEntry $zip ($folder+'Unity-recent.log')) -match "Unity marker $marker-$peer") "Guest $peer archive contains both of its own recent logs"
            if($peer -eq '1'){Check ($snapshot -match 'Input locks: [^\r\n]*BySelf') 'Host F9 records a lock that exists only on the guest'}
        }
    } finally {$zip.Dispose()}
    Copy-Item -LiteralPath $report -Destination (Join-Path $evidence 'diagnostics-f9.zip')
} finally {Probe 1 'diagnostics-input|true' | Out-Null}
$hostLog=Join-Path $paths[0] 'BepInEx\LogOutput.log'
$deadline=(Get-Date).AddSeconds(20)
do {
    Start-Sleep -Milliseconds 500
    $relayed=Select-String -LiteralPath $hostLog -Pattern "\[guest \d+\].*BepInEx marker $marker-1"
} while(-not $relayed -and (Get-Date) -lt $deadline)
Check ([bool]$relayed) 'Continuous guest relay preserves a long non-ASCII diagnostic line without losing the relay'
Probe 1 'diagnostics-relay|false' | Out-Null
try {
    $report=CollectF9 | Select-Object -Last 1
    $zip=[IO.Compression.ZipFile]::OpenRead($report)
    try {
        $hostSession=ReadReportEntry $zip 'session.txt'
        Check ($hostSession -match '\(Reliability1\): log sharing disabled by guest' -and
            @($zip.Entries | Where-Object FullName -like 'guests/*/session.txt').Count -eq $PlayerCount-2) 'Guest opt-out is recorded without collecting its files'
        Check ((ReadReportEntry $zip 'timeline.txt') -notmatch '\[Guest \d+ \(Reliability1\)\]') 'An opted-out guest contributes no timeline entries to the report'
    } finally {$zip.Dispose()}
} finally {Probe 1 'diagnostics-relay|true' | Out-Null}

Probe 1 sleep | Out-Null
Start-Sleep -Seconds 3
Check ((Probe 0 recovery-state) -match '(?m)^Waiting for sleep:[^\r\n]*\b(Host|Reliability0)\b') 'The host sees which player is still needed for sleep'
Probe 1 sleep-wake-button | Out-Null
Probe 1 'fire-script-event|Event_124_Village_Money|124_village_money_chest_1' | Out-Null
Start-Sleep -Seconds 4
Check ((Probe 0 recovery-state) -match 'Scene controller: Reliability1') 'The panel identifies the actual guest scene controller'
Start-Sleep -Seconds 1
Check ((Probe 0 pause-coop) -match 'Release my scene view') 'A viewing host can request its existing local viewing release'
Probe 0 'pause-coop|choose|Release my scene view' | Out-Null
Start-Sleep -Seconds 2
Check ((Probe 0 scene-share) -match 'stopped=[1-9]') 'The recovery button releases the host viewer through the normal scene stop path'
for($i=0;$i -lt $PlayerCount;$i++){Probe $i 'party-clear-intro|Event_124_Village_Money' | Out-Null}

$departed=$PlayerCount-1
Probe $departed 'diagnostics-input|false' | Out-Null
Start-Sleep -Seconds 6
Probe $departed menu-disconnect | Out-Null
$deadline=(Get-Date).AddSeconds(15)
do {$roster=Probe 0 recovery-state} while($roster -match "Reliability${departed}: Connected" -and (Get-Date) -lt $deadline)
$report=CollectF9 | Select-Object -Last 1
$zip=[IO.Compression.ZipFile]::OpenRead($report)
try {
    $cached=@($zip.Entries | Where-Object FullName -like 'guests/*/last-known.txt')
    Check ($cached.Count -eq 1) 'Host F9 includes a last-known report for a guest who disconnected before F9'
    $content=ReadReportEntry $zip $cached[0].FullName
    Check ($content -match "Player: Reliability$departed" -and $content -match 'Last received \(not live\):' -and
        $content -match 'Input locks: [^\r\n]*BySelf' -and $content -match 'control taken \[BySelf\]') 'The departed guest report preserves its last reported lock and recent events'
    Check ((ReadReportEntry $zip 'timeline.txt') -match "\(Reliability$departed\) disconnected") 'The merged timeline shows when the host saw the guest disconnect'
} finally {$zip.Dispose()}
Copy-Item -LiteralPath $report -Destination (Join-Path $evidence 'diagnostics-f9-after-disconnect.zip')
