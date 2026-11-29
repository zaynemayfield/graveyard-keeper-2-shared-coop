for ($peer = 0; $peer -lt 2; $peer++) { Probe $peer close-windows | Out-Null }

try {
    Check ((Probe 1 'control-help|state') -match 'enabled=False') 'Control Help is off by default'
    Probe 1 'control-help|open' | Out-Null
    Check ((Probe 1 'control-help|state') -match 'text= action=None styled=False') 'Disabled Control Help stays hidden'
    Probe 1 'pause-coop|click|entry' | Out-Null
    Start-Sleep -Milliseconds 400
    Probe 1 'pause-coop|choose|Help & Recovery' | Out-Null
    Start-Sleep -Milliseconds 400
    Probe 1 'pause-coop|choose|Off' | Out-Null
    Start-Sleep -Milliseconds 400
    Check ((Probe 1 'control-help|state') -match 'enabled=True') 'Turning on Control Help enables it for the guest'
    Probe 1 'pause-coop|choose|Back' | Out-Null
    Start-Sleep -Milliseconds 400
    Probe 1 'pause-coop|choose|Close' | Out-Null
    Probe 1 'control-help|lock|ByWork' | Out-Null
    Probe 1 'stick|1|0|1.6' | Out-Null
    Start-Sleep -Seconds 2
    Check ((Probe 1 'control-help|state') -match 'holding your controls.*StopWork.*styled=True') 'Attempting to move explains a guest work lock'
    Probe 1 "screenshot|$(Join-Path $evidence 'control-help-work.png')" | Out-Null
    Probe 1 'control-help|click|Release work controls' | Out-Null
    Start-Sleep -Milliseconds 600
    Check ((Probe 1 'control-help|state') -match 'action=None.*controls=True paused=False') 'The recovery button restores guest input'

    Probe 0 'control-help|enable|true' | Out-Null
    Probe 0 'control-help|lock|ByTeleport' | Out-Null
    Probe 0 'control-help|open' | Out-Null
    Start-Sleep -Milliseconds 600
    Check ((Probe 0 'control-help|state') -match 'Waiting for the area to load.*action=None') 'Control help explains an area transition without clearing it'
} finally {
    Probe 0 'control-help|unlock|ByTeleport' | Out-Null
    Probe 1 'control-help|unlock|ByWork' | Out-Null
    for ($peer = 0; $peer -lt 2; $peer++) { Probe $peer 'control-help|enable|false' | Out-Null }
}
