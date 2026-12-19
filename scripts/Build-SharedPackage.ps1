[CmdletBinding()]
param([string]$Configuration = 'Release')
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$version = (dotnet msbuild "$root\src\GK2Coop\GK2Coop.csproj" -getProperty:Version).Trim()
& dotnet build "$root\src\GK2Coop\GK2Coop.csproj" -c $Configuration --nologo -v:q
if ($LASTEXITCODE) { throw 'Mod build failed.' }
$stage = Join-Path $root ('artifacts\shared-package-' + [guid]::NewGuid().ToString('N'))
$plugins = Join-Path $stage 'BepInEx\plugins\GK2SharedCoop'
New-Item -ItemType Directory -Path $plugins -Force | Out-Null
Copy-Item -LiteralPath "$root\src\GK2Coop\bin\$Configuration\net472\GK2Coop.dll" -Destination $plugins
Copy-Item -LiteralPath "$root\LICENSE" -Destination (Join-Path $plugins 'LICENSE.txt')
Copy-Item -LiteralPath "$root\THIRD-PARTY-NOTICES.txt" -Destination $plugins
# Keep links to source-only guides and notices usable after extracting the ZIP.
$source = "https://github.com/zaynemayfield/graveyard-keeper-2-shared-coop/blob/v$version"
foreach ($page in 'README.md','CREDITS.md','CHANGELOG.md') {
    $markdown = [IO.File]::ReadAllText((Join-Path $root $page))
    $markdown = $markdown -replace '\]\((?!https?://|#)([^)]+)\)', ("](" + $source + '/$1)')
    [IO.File]::WriteAllText((Join-Path $stage $page), $markdown)
}
Copy-Item -LiteralPath "$root\package\INSTALL-SHARED.txt" -Destination (Join-Path $stage 'INSTALL.txt')
Copy-Item -LiteralPath "$root\package\Disable-GK2EpicOverlay.ps1" -Destination $stage
Copy-Item -LiteralPath "$root\scripts\GK2Server.ps1","$root\package\GK2Server.cfg" -Destination $stage
$docs = Join-Path $stage 'docs'
New-Item -ItemType Directory -Path $docs | Out-Null
Copy-Item -LiteralPath "$root\docs\headless-server.md" -Destination $docs
@{ schemaVersion = 1; id = 'gk2sharedcoop'; name = 'GK2 Shared Co-op (development)'; version = $version } |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $stage 'modinfo.json') -Encoding UTF8
$dist = Join-Path $root 'dist'
New-Item -ItemType Directory -Path $dist -Force | Out-Null
$zip = Join-Path $dist "GK2SharedCoop-$version-experimental.zip"
Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $zip -Force
Add-Type -AssemblyName System.IO.Compression.FileSystem
$archive = [IO.Compression.ZipFile]::OpenRead($zip)
try {
    $dlls = @($archive.Entries | Where-Object { $_.FullName.EndsWith('.dll') })
    if ($dlls.Count -ne 1 -or $dlls[0].Name -ne 'GK2Coop.dll') { throw 'Package contains an unexpected DLL.' }
    if (@($archive.Entries | Where-Object { $_.FullName -match 'testbed|Probe|dev.props|Save' }).Count) { throw 'Package contains development-only data.' }
    foreach ($file in 'GK2Server.ps1','GK2Server.cfg','docs/headless-server.md') {
        if ($file -notin ($archive.Entries.FullName -replace '\\','/')) { throw "Missing package file $file." }
    }
} finally { $archive.Dispose() }
Get-FileHash -LiteralPath $zip | Select-Object Path,Hash
