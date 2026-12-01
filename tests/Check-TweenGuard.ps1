function Until([int]$seconds,[scriptblock]$condition){
    $until=(Get-Date).AddSeconds($seconds)
    do{if(& $condition){return $true};Start-Sleep -Milliseconds 350}while((Get-Date) -lt $until)
    return $false
}

Probe 1 close-windows | Out-Null
Check (Until 8 {(Probe 1 tween-guard) -match 'character=False pause=False controls=True'}) 'The guest starts with gameplay controls available'
Check ((Probe 1 'tween-guard|duplicate') -match 'killed=1 laterCompleted=True .*stale entries skipped=[2-9]\d*') 'Repeated animation cleanup runs the callback once and later animations finish'
Probe 1 'tween-guard|press|inventory' | Out-Null
Check (Until 8 {(Probe 1 tween-guard) -match 'character=True'}) 'The guest inventory opens through the character-window input after the error fixture'
Probe 1 close-windows | Out-Null
Check (Until 8 {(Probe 1 tween-guard) -match 'character=False pause=False controls=True'}) 'Closing inventory releases the UI lock'
Probe 1 'tween-guard|press|pause' | Out-Null
Check (Until 8 {(Probe 1 tween-guard) -match 'pause=True'}) 'The guest pause menu opens through the in-game menu input after the error fixture'
Probe 1 close-windows | Out-Null
Check (Until 8 {(Probe 1 tween-guard) -match 'character=False pause=False controls=True'}) 'The pause menu also releases input on close'
