[CmdletBinding()]
param(
    [ValidateSet('Start', 'Status', 'Save', 'Stop', 'Backup', 'Backups', 'Restore', 'GrantOperator', 'Operators', 'SetOperatorPermissions', 'RevokeOperator')]
    [string]$Action = 'Start',

    [string]$ConfigPath = (Join-Path $PSScriptRoot 'GK2Server.cfg'),

    [string]$GamePath = $PSScriptRoot,

    [string]$Operator,

    [string]$OperatorId,

    [string]$BackupName,

    [ValidateSet('Save', 'WorldSettings', 'ManagePlayers', 'StopServer', 'GiveItems', 'StoryRecovery', 'GrantZombiePoints', 'All')]
    [string[]]$Permissions
)

$ErrorActionPreference = 'Stop'
$config = (Resolve-Path -LiteralPath $ConfigPath).Path
$archiveFolder = $config + '.backups'
$operatorPermissions = [ordered]@{ Save = 1; WorldSettings = 2; ManagePlayers = 4; StopServer = 8; GiveItems = 16; StoryRecovery = 32; GrantZombiePoints = 64 }

function Format-OperatorPermissions([int]$Mask) {
    ($operatorPermissions.Keys | Where-Object { $Mask -band $operatorPermissions[$_] }) -join ', '
}

function Get-OperatorPermissionMask {
    $includeAll = $Permissions -contains 'All'
    $mask = 0
    foreach ($permission in $operatorPermissions.Keys) {
        if ($includeAll -or $Permissions -contains $permission) {
            $mask = $mask -bor $operatorPermissions[$permission]
        }
    }
    if ($mask) { return $mask }
    if ($Action -eq 'GrantOperator') { return 7 }
    throw 'Pass at least one permission, or use RevokeOperator to remove all access.'
}

function Read-SharedFile([string]$Path) {
    $stream = [IO.File]::Open($Path, 'Open', 'Read', [IO.FileShare]::ReadWrite -bor [IO.FileShare]::Delete)
    $reader = [IO.StreamReader]::new($stream)
    try { $reader.ReadToEnd() }
    finally { $reader.Dispose() }
}

function Write-Command([string]$Path, [string]$Body) {
    $temporary = $Path + '.' + [guid]::NewGuid().ToString('N')
    [IO.File]::WriteAllText($temporary, $Body)
    try { [IO.File]::Move($temporary, $Path) }
    finally { if (Test-Path -LiteralPath $temporary) { [IO.File]::Delete($temporary) } }
}

function Read-ServerConfig {
    $values = @{}
    $section = ''
    foreach ($line in [IO.File]::ReadAllLines($config)) {
        if ($line -match '^\s*\[([^\]]+)\]\s*$') { $section = $Matches[1]; continue }
        if ($section -ceq 'Server' -and $line -cmatch '^\s*(SaveSlot|DataDirectory)\s*=\s*(.*?)\s*$') {
            $values[$Matches[1]] = $Matches[2]
        }
    }
    if ($values.SaveSlot -cnotmatch '^[A-Za-z0-9_-]{1,80}$' -or $values.SaveSlot -match '^GK2Coop_[0-9a-f]{16}$') {
        throw 'Set SaveSlot to a valid host slot in GK2Server.cfg.'
    }
    return $values
}

function Open-OfflineLock([string]$Path) {
    try { [IO.File]::Open($Path, 'OpenOrCreate', 'ReadWrite', 'None') }
    catch [IO.IOException] { throw 'Stop the server and close any other server using this world before restoring it.' }
}

function Restore-World([string]$Slot, [string]$DataDirectory, [string]$Archive) {
    if (!$DataDirectory) { throw 'Set DataDirectory to a dedicated server world folder before restoring a backup.' }
    if (![IO.Path]::IsPathRooted($DataDirectory)) { $DataDirectory = Join-Path (Split-Path $config) $DataDirectory }
    $world = (Resolve-Path -LiteralPath $DataDirectory).Path
    if (!(Test-Path -LiteralPath $world -PathType Container)) { throw 'The server world folder does not exist.' }
    Add-Type -AssemblyName System.IO.Compression
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $files = @("$Slot.dat", "$Slot.info", "GK2Coop/world-rules/$Slot.txt",
        "GK2Coop/world-rules/$Slot.stack-limits.txt", "GK2Coop/world-rules/$Slot.regrowth.tsv")
    $profiles = "GK2Coop/players/$Slot"
    foreach ($relative in @('GK2Coop', 'GK2Coop/world-rules', 'GK2Coop/players', $profiles) + $files) {
        $existing = Get-Item -LiteralPath (Join-Path $world $relative) -Force -ErrorAction SilentlyContinue
        if ($existing -and ($existing.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Restore paths must be regular files or folders. Check '$relative'."
        }
    }
    $staging = Join-Path $world ('.gk2-restore-' + [guid]::NewGuid().ToString('N'))
    $incoming = Join-Path $staging 'incoming'
    $previous = Join-Path $staging 'previous'
    [IO.Directory]::CreateDirectory($incoming) | Out-Null
    $seen = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    $profilePattern = '^' + [regex]::Escape($profiles) + '/[0-9a-f]{32}\.(dat|txt)$'
    $zip = [IO.Compression.ZipFile]::OpenRead($Archive)
    try {
        foreach ($entry in $zip.Entries) {
            $relative = $entry.FullName
            if (($relative -cnotin $files -and $relative -cnotmatch $profilePattern) -or !$seen.Add($relative)) {
                throw 'The backup contains an unexpected or repeated file.'
            }
            if ($relative -cin @("$Slot.dat", "$Slot.info") -and $entry.Length -eq 0) {
                throw 'The backup has an empty save file.'
            }
            $destination = Join-Path $incoming $relative
            [IO.Directory]::CreateDirectory((Split-Path $destination)) | Out-Null
            [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, $destination)
        }
    }
    finally { $zip.Dispose() }
    if (!$seen.Contains("$Slot.dat") -or !$seen.Contains("$Slot.info")) { throw 'The backup is missing one or both save files.' }

    # Keep the files displaced by the restore together. Roll back in reverse order if a move fails.
    $journal = $config + '.restoring'
    $retry = Test-Path -LiteralPath $journal
    if (!$retry) { Write-Command $journal $staging }
    $moved = [Collections.Generic.List[object]]::new()
    try {
        foreach ($relative in $files + @($profiles)) {
            $target = Join-Path $world $relative
            $operation = [pscustomobject]@{
                Target = $target
                Source = Join-Path $incoming $relative
                Previous = Join-Path $previous $relative
                Removed = $false
                Installed = $false
            }
            $moved.Add($operation)
            if (Test-Path -LiteralPath $target) {
                [IO.Directory]::CreateDirectory((Split-Path $operation.Previous)) | Out-Null
                Move-Item -LiteralPath $target -Destination $operation.Previous
                $operation.Removed = $true
            }
            if (Test-Path -LiteralPath $operation.Source) {
                [IO.Directory]::CreateDirectory((Split-Path $target)) | Out-Null
                Move-Item -LiteralPath $operation.Source -Destination $target
                $operation.Installed = $true
            }
        }
    }
    catch {
        try {
            for ($index = $moved.Count - 1; $index -ge 0; $index--) {
                $operation = $moved[$index]
                if ($operation.Installed) { Move-Item -LiteralPath $operation.Target -Destination $operation.Source }
                if ($operation.Removed) { Move-Item -LiteralPath $operation.Previous -Destination $operation.Target }
            }
        }
        catch { throw "Restore interrupted. The before and after files are under '$staging'. $($_.Exception.Message)" }
        if (!$retry) { [IO.File]::Delete($journal) }
        throw
    }
    [IO.File]::Delete($journal)
    [pscustomobject]@{ Restored = [IO.Path]::GetFileName($Archive); PreviousFiles = $previous }
}

if ($Action -in 'Backups', 'Restore') {
    if ($Action -eq 'Backups') {
        $settings = Read-ServerConfig
        $pattern = '^' + [regex]::Escape($settings.SaveSlot) + '-[0-9]{8}-[0-9]{9}-[0-9a-f]{8}\.zip$'
        if (Test-Path -LiteralPath $archiveFolder -PathType Container) {
            Get-ChildItem -LiteralPath $archiveFolder -File | Where-Object Name -CMatch $pattern |
                Sort-Object Name -Descending | Select-Object Name, LastWriteTime, Length
        }
        return
    }
    $lock = Open-OfflineLock ($config + '.lock')
    $slotLock = $null
    try {
        $settings = Read-ServerConfig
        $pattern = '^' + [regex]::Escape($settings.SaveSlot) + '-[0-9]{8}-[0-9]{9}-[0-9a-f]{8}\.zip$'
        if ($BackupName -cnotmatch $pattern) { throw 'Pass a backup filename from -Action Backups using -BackupName.' }
        if (!$settings.DataDirectory) { throw 'Set DataDirectory to the dedicated server world folder before restoring a backup.' }
        $folder = $settings.DataDirectory
        if (![IO.Path]::IsPathRooted($folder)) { $folder = Join-Path (Split-Path $config) $folder }
        $slotLock = Open-OfflineLock (Join-Path $folder ('.' + $settings.SaveSlot + '.gk2server.lock'))
        Restore-World $settings.SaveSlot $folder (Join-Path $archiveFolder $BackupName)
    }
    finally {
        if ($slotLock) { $slotLock.Dispose() }
        $lock.Dispose()
    }
    return
}

if ($Action -eq 'Operators') {
    $registry = $config + '.operators'
    if (Test-Path -LiteralPath $registry -PathType Leaf) {
        $entries = (Read-SharedFile $registry) -split '\r?\n'
        foreach ($row in $entries | Select-Object -Skip 1) {
            $fields = $row -split '\|', 4
            if ($fields.Count -in 3,4) {
                $mask = if ($fields.Count -eq 4) { [int]$fields[3] } else { 7 }
                [pscustomobject]@{ Id = $fields[0]; Operator = $fields[1]; Permissions = Format-OperatorPermissions $mask }
            }
        }
    }
    return
}

if ($Action -eq 'Start') {
    if (Test-Path -LiteralPath ($config + '.restoring')) {
        throw 'A backup restore was interrupted. Complete the restore before starting the server.'
    }
    $lockPath = $config + '.lock'
    if (Test-Path -LiteralPath $lockPath -PathType Leaf) {
        try { [IO.File]::Open($lockPath, 'Open', 'ReadWrite', 'None').Dispose() }
        catch [IO.IOException] { throw "Could not open the server lock for '$config'. Check whether that server is already running." }
    }
    $game = (Resolve-Path -LiteralPath $GamePath).Path
    $exe = Join-Path $game 'GraveyardKeeper2.exe'
    if (!(Test-Path -LiteralPath $exe -PathType Leaf)) {
        throw 'Pass the folder containing GraveyardKeeper2.exe with -GamePath.'
    }
    if (!(Test-Path -LiteralPath (Join-Path $game 'BepInEx/core/BepInEx.dll') -PathType Leaf) -or
        !(Get-ChildItem -LiteralPath (Join-Path $game 'BepInEx/plugins') -Filter GK2Coop.dll -Recurse -File -ErrorAction SilentlyContinue | Select-Object -First 1)) {
        throw 'Install BepInEx 5 and the GK2 Shared Co-op plugin in the game folder before starting the server.'
    }
    $arguments = @('-batchmode', '-nographics', '-gk2-server',
        ('"{0}"' -f $config), '-logFile', ('"{0}.unity.log"' -f $config))
    Start-Process -FilePath $exe -WorkingDirectory $game -WindowStyle Hidden -ArgumentList $arguments -PassThru
    return
}

$statusPath = $config + '.status'
if (!(Test-Path -LiteralPath $statusPath -PathType Leaf)) { throw 'The server has not written a status file.' }
$status = (Read-SharedFile $statusPath).TrimEnd() -split "\r?\n"
if ($status.Count -lt 5 -or $status[1] -notmatch '^[0-9a-f]{32}$' -or $status[3] -notmatch '^\d{1,10}$') {
    throw 'The server status is unreadable. Try again.'
}
$state = $status[0]
if ($state -notin 'stopped', 'failed') {
    $process = Get-Process -Id ([int]$status[3]) -ErrorAction SilentlyContinue
    if (!$process -or $process.ProcessName -ne 'GraveyardKeeper2') { $state = 'offline' }
}
if ($Action -eq 'Status') {
    $detail = if ($status.Count -gt 5) { $status[5] } else { '' }
    [pscustomobject]@{ State = $state; SaveSlot = $status[2]; ProcessId = $status[3]; Endpoint = $status[4]; Detail = $detail }
    return
}
if ($state -notin 'ready', 'saved', 'saving') { throw "The server is $state." }
if ($Action -eq 'GrantOperator') {
    if ($Operator -cnotmatch '^[A-Za-z0-9][A-Za-z0-9 _.-]{0,39}$') { throw 'Pass a label of 1 to 40 characters with -Operator.' }
    if (!(Test-Path -LiteralPath ($config + '.operators') -PathType Leaf)) { throw 'The server has no operator registry.' }
    $mask = Get-OperatorPermissionMask
    $bytes = [byte[]]::new(16)
    $random = [Security.Cryptography.RandomNumberGenerator]::Create()
    try { $random.GetBytes($bytes) } finally { $random.Dispose() }
    $code = [BitConverter]::ToString($bytes).Replace('-', '').ToLowerInvariant()
    Write-Command ($config + '.operator-command') "$($status[1])|grant|$code|$Operator|$mask"
    [pscustomobject]@{ Operator = $Operator; PairingCode = $code; ExpiresInMinutes = 10; Permissions = Format-OperatorPermissions $mask }
    return
}
if ($Action -in 'SetOperatorPermissions', 'RevokeOperator') {
    if ($OperatorId -cnotmatch '^[0-9a-f]{32}$') { throw 'Pass an operator ID from -Action Operators using -OperatorId.' }
    if ($Action -eq 'SetOperatorPermissions') {
        $mask = Get-OperatorPermissionMask
        Write-Command ($config + '.operator-command') "$($status[1])|permissions|$OperatorId|$mask"
        Write-Output 'Permission change queued. Check -Action Operators.'
    } else {
        Write-Command ($config + '.operator-command') "$($status[1])|revoke|$OperatorId"
        Write-Output 'Revocation queued. Check -Action Operators.'
    }
    return
}
Write-Command ($config + '.command') "$($status[1]) $($Action.ToLowerInvariant())"
Write-Output 'Request queued. Use -Action Status to check when it finishes.'
